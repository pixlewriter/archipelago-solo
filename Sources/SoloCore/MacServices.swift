import Darwin
import Foundation

/// Every path, port and time limit, so tests can use stand-ins.
public struct MacConfig: Sendable {
    public var logs: URL
    public var peacockCommand: [String]
    public var peacockFolder: URL
    public var peacockURL: URL
    public var serverCommand: [String]
    /// Takes the server's place in a shared run.
    public var relayCommand: [String]
    public var serverFolder: URL
    public var port: Int
    public var popupCommand: [String]
    /// Listens for a solo run's hints. In a shared run the relay does this.
    public var hintCommand: [String]
    public var clientCommand: [String]
    public var archipelagoLogs: URL
    public var patcher: URL
    public var wrapper: URL
    public var runAsAdmin: @Sendable ([String]) async throws -> PatcherResult
    public var setups: [GameKind: any GameSetup]
    /// Whether Steam is ready to start games. The games check in with it as they open.
    public var steamIsOpen: @Sendable () -> Bool = MacServices.steamIsOpen
    public var openSteam = ["/usr/bin/open", "-a", "Steam"]
    /// Steam's window appears a little before it has signed in.
    public var steamLimit = 60.0, steamSettle = 5.0
    public var peacockLimit = 60.0, clientLimit = 60.0, serverLimit = 30.0
    /// A sleeping room takes up to a minute to wake.
    public var roomLimit = 80.0
    /// After the goal is sent, the finished checks follow at once. This covers them.
    public var dataSettle = 2.0
    /// The client collects new checks from Peacock every 3 seconds.
    public var checkSettle = 4.0
    public var ps = "/bin/ps"
    public var exitLimit = 15.0, stopLimit = 10.0

    public static func live(resources: URL, logs: URL) -> MacConfig {
        let home = FileManager.default.homeDirectoryForCurrentUser
        let ap = home.appending(path: "Archipelago"), folder = home.appending(path: "HITMAN-Archipelago")
        let steam = home.appending(path: "Library/Application Support/Steam/steamapps/common")
        let python = ap.appending(path: "venv/bin/python").path
        return MacConfig(
            logs: logs,
            peacockCommand: [findNode(home: home), "--enable-source-maps", "--harmony", "chunk0.js", "--hmr"],
            peacockFolder: home.appending(path: "Peacock-AP"),
            peacockURL: URL(string: "http://127.0.0.1/_wf/archipelago")!,
            serverCommand: [python, "MultiServer.py", "--host", "localhost", "--port", "38281"],
            relayCommand: [python, "-B", resources.appending(path: "relay.py").path, "--port", "38281"],
            serverFolder: ap, port: 38281,
            popupCommand: [python, folder.appending(path: "Item Popups/watch_items.py").path],
            hintCommand: [python, "-B", resources.appending(path: "hints.py").path, "--port", "38281"],
            clientCommand: [python, "Launcher.py", "HITMAN World of Assassination Client", "--",
                            "--connect", "localhost:38281"],
            archipelagoLogs: ap.appending(path: "logs"),
            patcher: home.appending(path: "peacock-src/patcher-darwin/build/PeacockPatcher"),
            wrapper: resources.appending(path: "patcher-wrapper.sh"),
            runAsAdmin: MacServices.askForPassword,
            setups: [.hitman: HitmanSetup(needs: [
                (home.appending(path: "Peacock-AP/chunk0.js"), "Peacock isn't installed."),
                (ap.appending(path: "custom_worlds/hitman_woa.apworld"), "The HITMAN Archipelago mod isn't installed."),
            ]), .balatro: BalatroSetup(game: steam.appending(path: "Balatro"), mods: folder.appending(path: "Mods/Balatro"),
                                       world: ap.appending(path: "custom_worlds/balatro.apworld")),
                .shapez: ShapezSetup(app: steam.appending(path: "shapez.io/shapez.app"),
                                     normal: home.appending(path: "Library/Preferences/shapez.io")),
                .terraria: TerrariaSetup(game: steam.appending(path: "tModLoader"),
                                         workshop: steam.deletingLastPathComponent().appending(path: "workshop/content/1281930"),
                                         cloud: TerrariaSetup.steamCloud,
                                         backups: folder.appending(path: "Save backups/terraria cloud")),
                .stardew: StardewSetup(game: steam.appending(path: "Stardew Valley/Contents/MacOS"),
                                       mods: folder.appending(path: "Mods/Stardew Valley"))])
    }

    /// Steam gives apps a short PATH, so look in the usual places.
    static func findNode(home: URL) -> String {
        let fm = FileManager.default
        let nvm = home.appending(path: ".nvm/versions/node")
        let versions = ((try? fm.contentsOfDirectory(atPath: nvm.path)) ?? [])
            .sorted { $0.compare($1, options: .numeric) == .orderedDescending }
            .map { nvm.appending(path: "\($0)/bin/node").path }
        let all = versions + ["/opt/homebrew/bin/node", "/usr/local/bin/node"]
        return all.first(where: fm.isExecutableFile) ?? "/usr/local/bin/node"
    }
}

public actor MacServices: Services {
    private let config: MacConfig
    private var running: [Part: Process] = [:]
    private var serverInput: FileHandle?
    private var popups: Process?
    private var hints: (process: Process, input: FileHandle)?
    private var hintPlayer: String?
    private var patcherIsOurs = false

    public init(config: MacConfig) {
        self.config = config
        signal(SIGPIPE, SIG_IGN)
        try? FileManager.default.createDirectory(at: config.logs, withIntermediateDirectories: true)
    }

    public nonisolated func log(for p: Part) -> URL { config.logs.appending(path: "\(p).log") }

    // MARK: Starting

    public func startPeacock() async throws {
        guard await !answers() else { throw SoloError("Something else is using Peacock's connection.") }
        let p = try launch(.peacock, config.peacockCommand, in: config.peacockFolder)
        guard await wait(config.peacockLimit, while: p, until: answers) else {
            await end(p)
            throw SoloError("Peacock didn't start. Try again, or open its log.")
        }
    }

    private func answers() async -> Bool {
        var r = URLRequest(url: config.peacockURL)
        r.timeoutInterval = 2
        r.cachePolicy = .reloadIgnoringLocalCacheData
        guard let (_, response) = try? await URLSession.shared.data(for: r) else { return false }
        return (response as? HTTPURLResponse)?.statusCode == 200
    }

    public func startServer(_ g: Game, popups wanted: Bool) async throws {
        guard !portAnswers() else { throw SoloError("Something else is using the game's connection.") }
        let input = Pipe()
        let p = try launch(.server, g.isShared ? config.relayCommand + ["--run", g.folder.path] : config.serverCommand + [g.gameFile.path], in: config.serverFolder, input: input)
        serverInput = input.fileHandleForWriting
        guard await wait(config.serverLimit, while: p, until: { self.portAnswers() }) else {
            await end(p)
            throw SoloError("The game server stopped while starting. Try again, or open its log.")
        }
        if g.isShared { try await waitForRoom(p) }
        await endHints()
        hintPlayer = g.isShared ? nil : g.player
        if let price = g.hintPrice { await setHintPrice(price) }
        startHints()
        guard wanted else { return }
        popups = try? spawn(config.popupCommand + ["--name=\(g.player)", "--parent-pid", "\(p.processIdentifier)"], in: config.serverFolder,
                            log: config.logs.appending(path: "popups.log"))
    }

    /// The game only opens once its room is there.
    private func waitForRoom(_ p: Process) async throws {
        var problem: String?
        let connected = await wait(config.roomLimit, while: p) {
            let l = RelayLog((try? String(contentsOf: self.log(for: .server), encoding: .utf8)) ?? "", player: "")
            problem = l.room?.problem ?? l.trouble
            return l.room == .connected || problem != nil
        }
        if connected, problem == nil { return }
        await end(p)
        throw SoloError(problem ?? "archipelago.gg can't be reached.")
    }

    private func portAnswers() -> Bool {
        let s = socket(AF_INET, SOCK_STREAM, 0)
        defer { close(s) }
        var a = sockaddr_in()
        a.sin_family = sa_family_t(AF_INET)
        a.sin_port = in_port_t(config.port).bigEndian
        a.sin_addr.s_addr = inet_addr("127.0.0.1")
        return withUnsafePointer(to: &a) {
            $0.withMemoryRebound(to: sockaddr.self, capacity: 1) { connect(s, $0, socklen_t(MemoryLayout<sockaddr_in>.size)) == 0 }
        }
    }

    public func startClient(player: String) async throws {
        let existing = Set(launcherLogs())
        let p = try launch(.client, config.clientCommand + ["--name=\(player)"], in: config.serverFolder)
        let sent = await wait(config.clientLimit, while: p) {
            self.launcherLogs().contains { url in
                !existing.contains(url)
                    && ((try? String(contentsOf: url, encoding: .utf8))?.contains("Goal information sent.") ?? false)
            }
        }
        if sent { try? await Task.sleep(for: .seconds(config.dataSettle)) }
        guard p.isRunning else { throw SoloError("The HITMAN client closed. Try again, or open its log.") }
        guard sent else {
            await end(p)
            throw SoloError("The HITMAN client didn't connect. Try again, or open its log.")
        }
    }

    private func launcherLogs() -> [URL] {
        ((try? FileManager.default.contentsOfDirectory(at: config.archipelagoLogs, includingPropertiesForKeys: nil)) ?? [])
            .filter { $0.lastPathComponent.hasPrefix("Launcher_") }
    }

    private var stopFile: URL { config.logs.appending(path: "stop-patcher") }

    public func startPatcher() async throws -> PatcherResult {
        try await stopPart(.patcher)
        try? FileManager.default.removeItem(at: stopFile)
        FileManager.default.createFile(atPath: log(for: .patcher).path, contents: nil)
        let result = try await config.runAsAdmin([config.wrapper.path, config.patcher.path, "\(getpid())",
                                                  stopFile.path, log(for: .patcher).path])
        guard result == .started else { return result }
        patcherIsOurs = true
        guard await wait(5, until: { self.patcherRuns() }) else {
            throw SoloError("The patcher stopped while starting. Try again, or open its log.")
        }
        return .started
    }

    public func missing(_ k: GameKind) async -> String? {
        guard let setup = config.setups[k] else { return "\(GameDefinition.of(k).title) isn't set up yet." }
        return setup.missing()
    }

    public func openGame(_ r: Run) async throws {
        let title = GameDefinition.of(r.game.kind).title
        if let missing = await missing(r.game.kind) { throw SoloError(missing) }
        guard let setup = config.setups[r.game.kind] else { return }
        let c = setup.open(r)
        if c.handsOver, await gameIsRunning(r.game.kind) { return }
        if !c.handsOver {
            try await openSteam()
            // Opened from Steam in the meantime, it would be the person's own copy, not this run.
            if await gameIsRunning(r.game.kind) { throw SoloError("Quit \(title) first, then try again.") }
        }
        try setup.prepare(r, port: config.port)
        let p = try spawn([c.program] + c.arguments, in: c.folder, log: log(for: .game), environment: c.environment)
        guard c.handsOver else { return }
        guard await wait(20, until: { !p.isRunning }), p.terminationStatus == 0 else {
            throw SoloError("Steam couldn't open \(title). Check Steam, then try again.")
        }
    }

    private func openSteam() async throws {
        if config.steamIsOpen() { return }
        _ = try spawn(config.openSteam, in: URL(filePath: "/"), log: config.logs.appending(path: "steam.log"))
        guard await wait(config.steamLimit, until: { self.config.steamIsOpen() }) else {
            throw SoloError("Steam didn't open. Open Steam, then try again.")
        }
        try? await Task.sleep(for: .seconds(config.steamSettle))
    }

    static func steamIsOpen() -> Bool {
        let paths = processes().map(\.path)
        return paths.contains { $0.hasSuffix("/steam_osx") } && paths.contains { $0.hasSuffix("/Steam Helper") }
    }

    public func afterClose(_ r: Run) async throws { try config.setups[r.game.kind]?.afterClose(r) }

    // MARK: State

    func processID(_ p: Part) -> Int32? { running[p]?.processIdentifier }

    /// If the list of programs can't be read, assume the game is open: that's the answer that protects progress.
    public func gameIsRunning(_ k: GameKind) async -> Bool {
        guard let setup = config.setups[k] else { return false }
        let all = Self.processes(ps: config.ps)
        return all.isEmpty || all.contains { setup.matches(path: $0.path, command: $0.command) }
    }

    private func patcherRuns() -> Bool { Self.processes().contains { $0.path == config.patcher.path || $0.command.contains(config.patcher.path + " --") } }

    public func isAlive(_ p: Part) async -> Bool {
        switch p {
        case .patcher: patcherRuns()
        default: running[p]?.isRunning ?? false
        }
    }

    public func trouble(_ p: Part) async -> String? {
        guard p == .patcher, patcherIsOurs else { return nil }
        let url = log(for: .patcher)
        // It fails a few times while HITMAN loads. Only a long, still growing list is a problem.
        guard let changed = try? FileManager.default.attributesOfItem(atPath: url.path)[.modificationDate] as? Date,
              changed > .now - 30, let text = try? String(contentsOf: url, encoding: .utf8),
              text.components(separatedBy: "Failed to identify game version").count > 100
        else { return nil }
        return "The patcher doesn't recognize this version of HITMAN. It may need an update."
    }

    // MARK: Stopping

    public func stopPart(_ p: Part) async throws {
        switch p {
        case .game: return  // never closed by the app
        case .patcher:
            guard patcherIsOurs else { return }
            FileManager.default.createFile(atPath: stopFile.path, contents: nil)
            guard await wait(config.stopLimit, until: { !self.patcherRuns() }) else { throw Self.stillClosing("The patcher") }
            patcherIsOurs = false
        case .server:
            await endHints()
            guard let s = running[.server], s.isRunning else { return }
            try? serverInput?.write(contentsOf: Data("/exit\n".utf8))
            if await !wait(config.exitLimit, until: { !s.isRunning }) {
                s.terminate()  // this also saves
                guard await wait(config.stopLimit, until: { !s.isRunning }) else { throw Self.stillClosing("The game server") }
            }
            serverInput = nil
        case .client:
            guard let c = running[.client], c.isRunning else { return }
            try? await Task.sleep(for: .seconds(config.checkSettle))
            await end(c)
            if c.isRunning { throw Self.stillClosing("The HITMAN client") }
        case .peacock:
            guard let x = running[.peacock], x.isRunning else { return }
            await end(x)
            if x.isRunning { throw Self.stillClosing("Peacock") }
        }
    }

    private static func stillClosing(_ what: String) -> SoloError { SoloError("\(what) is still closing. Try again in a moment.") }

    private func end(_ p: Process) async {
        guard p.isRunning else { return }
        p.terminate()
        _ = await wait(config.stopLimit) { !p.isRunning }
    }

    // MARK: Hints

    public nonisolated func hintLog(shared: Bool) -> URL { shared ? log(for: .server) : config.logs.appending(path: "hints.log") }

    /// The game doesn't need this, so a problem here never stops it.
    private func startHints() {
        guard let player = hintPlayer else { return }
        let input = Pipe()
        guard let p = try? spawn(config.hintCommand + ["--name=\(player)"], in: config.serverFolder, log: hintLog(shared: false), input: input) else { return }
        hints = (p, input.fileHandleForWriting)
    }

    private func endHints() async {
        guard let h = hints else { return }
        hints = nil
        guard h.process.isRunning else { return }
        try? h.input.write(contentsOf: Data("/exit\n".utf8))
        if await !wait(2, until: { !h.process.isRunning }) { await end(h.process) }
    }

    /// The server would go on with the price it saved. A room has its own.
    public func setHintPrice(_ percent: Int) async {
        guard hintPlayer != nil, running[.server]?.isRunning == true else { return }
        try? serverInput?.write(contentsOf: Data("/option hint_cost \(percent)\n".utf8))
    }

    public func restartHints() async {
        guard running[.server]?.isRunning == true else { return }
        await endHints()
        startHints()
    }

    public func hearsHints() async -> Bool {
        running[.server]?.isRunning == true && (hintPlayer == nil || hints?.process.isRunning == true)
    }

    public func askHint(_ item: Int) async -> Bool {
        guard await hearsHints(), let to = hintPlayer == nil ? serverInput : hints?.input else { return false }
        return (try? to.write(contentsOf: Data("/hint \(item)\n".utf8))) != nil
    }

    // MARK: Leftovers

    public func leftovers() async -> [Leftover] {
        let ours = Set(running.values.filter(\.isRunning).map(\.processIdentifier))
        return Self.processes(ps: config.ps).compactMap { x in
            guard !ours.contains(x.pid), let part = Self.leftoverPart(command: x.command, port: config.port) else { return nil }
            // Other programs also have a Launcher.py. Ours always runs in the Archipelago folder.
            if part == .client, Self.folder(of: x.pid)?.path != config.serverFolder.resolvingSymlinksInPath().path { return nil }
            return Leftover(part: part, pid: x.pid, canStop: x.uid == getuid())
        }
    }

    public func stop(_ l: [Leftover]) async throws {
        // Look again: some may have closed since, and their numbers may belong to other programs now.
        let now = await leftovers()
        // The client goes first, so its last checks reach the server.
        for x in l.filter(now.contains).sorted(by: { ($0.part == .client ? 0 : 1) < ($1.part == .client ? 0 : 1) }) {
            kill(x.pid, SIGTERM)
            guard await wait(config.exitLimit + config.stopLimit, until: { await !self.leftovers().contains(x) }) else {
                throw SoloError("Part of another game wouldn't stop. Close its window, then try again.")
            }
        }
    }

    /// Programs this app or the old launchers would start. leftovers() also checks a client's folder.
    static func leftoverPart(command c: String, port: Int) -> Part? {
        let python = #"^\S*[Pp]ython[\d.]*( -\S+)* (\S*/)?"#
        func has(_ pattern: String) -> Bool { c.range(of: pattern, options: .regularExpression) != nil }
        if has(python + #"MultiServer\.py( |$)"#) {
            return !c.contains("--port") || has(#"--port[ =]\#(port)( |$)"#) ? .server : nil
        }
        if has(#"^\S*[Pp]ython[\d.]*( -B)? (/.*/)?relay\.py --port \#(port)( |$)"#) { return .server }
        // The old launcher's own window, the HITMAN client, or a client window the launcher opened.
        if has(python + #"Launcher\.py( HITMAN World of Assassination Client.*)?$"#) { return .client }
        if has(#"^\S*[Pp]ython[\d.]*( -\S+)* from multiprocessing\.spawn import spawn_main"#) { return .client }
        if has(#"^\S*node( -\S+)* (\S*/)?chunk0\.js( |$)"#) { return .peacock }
        if has(#"^(sudo )?\S*/PeacockPatcher( |$)"#) { return .patcher }
        return nil
    }

    /// The folder a program is working in, or nil if it isn't ours to ask about.
    static func folder(of pid: Int32) -> URL? {
        var info = proc_vnodepathinfo()
        let size = Int32(MemoryLayout<proc_vnodepathinfo>.size)
        guard proc_pidinfo(pid, PROC_PIDVNODEPATHINFO, 0, &info, size) == size else { return nil }
        let path = withUnsafeBytes(of: &info.pvi_cdir.vip_path) { String(decoding: $0.prefix { $0 != 0 }, as: UTF8.self) }
        return path.isEmpty ? nil : URL(filePath: path).resolvingSymlinksInPath()
    }

    struct Running: Sendable { let pid: Int32; let uid: uid_t; let path, command: String }

    static func processes(ps: String = "/bin/ps") -> [Running] {
        func list(_ field: String) -> [Int32: (uid_t, String)] {
            let p = Process(), out = Pipe()
            p.executableURL = URL(filePath: ps)
            p.arguments = ["-axww", "-o", "pid=,uid=,\(field)="]
            p.standardOutput = out
            guard (try? p.run()) != nil else { return [:] }
            let text = String(decoding: out.fileHandleForReading.readDataToEndOfFile(), as: UTF8.self)
            p.waitUntilExit()
            var found: [Int32: (uid_t, String)] = [:]
            for line in text.split(separator: "\n") {
                let f = line.split(separator: " ", maxSplits: 2, omittingEmptySubsequences: true)
                if f.count == 3, let pid = Int32(f[0]), let uid = uid_t(f[1]) {
                    found[pid] = (uid, f[2].trimmingCharacters(in: .whitespaces))
                }
            }
            return found
        }
        let paths = list("comm")
        guard !paths.isEmpty else { return [] }
        return list("command").map { Running(pid: $0, uid: $1.0, path: paths[$0]?.1 ?? "", command: $1.1) }
    }

    // MARK: Running programs

    private func launch(_ part: Part, _ command: [String], in folder: URL, input: Pipe? = nil) throws -> Process {
        let p = try spawn(command, in: folder, log: log(for: part), input: input)
        running[part] = p
        return p
    }

    /// Output goes to a file, never a pipe, so programs keep working if the app quits unexpectedly.
    private func spawn(_ command: [String], in folder: URL, log: URL, input: Pipe? = nil,
                       environment: [String: String] = [:]) throws -> Process {
        FileManager.default.createFile(atPath: log.path, contents: nil)
        let out = try FileHandle(forWritingTo: log)
        let p = Process()
        p.executableURL = URL(filePath: command[0])
        p.arguments = Array(command.dropFirst())
        p.currentDirectoryURL = folder
        p.environment = Self.cleanEnvironment(ProcessInfo.processInfo.environment).merging(environment) { $1 }
        p.standardInput = input ?? FileHandle.nullDevice
        p.standardOutput = out
        p.standardError = out
        do { try p.run() } catch { throw SoloError("\(command[0]) couldn't be opened. Is it still installed?") }
        return p
    }

    /// Steam adds its overlay to everything it starts. The game's helpers shouldn't inherit it.
    static func cleanEnvironment(_ e: [String: String]) -> [String: String] {
        var out = e.filter { ["HOME", "USER", "LOGNAME", "SHELL", "TMPDIR", "PATH", "LANG", "LC_ALL"].contains($0.key) }
        out["PATH"] = (out["PATH"].map { $0 + ":" } ?? "") + "/usr/bin:/bin:/usr/sbin:/sbin"
        out["LANG"] = out["LANG"] ?? "en_US.UTF-8"
        out["PYTHONUNBUFFERED"] = "1"
        return out
    }

    /// Checks until the test passes, time runs out, or the program quits.
    private func wait(_ seconds: Double, while p: Process? = nil, until test: () async -> Bool) async -> Bool {
        let end = Date.now + seconds
        while true {
            if await test() { return true }
            if .now >= end || p?.isRunning == false { return false }
            try? await Task.sleep(for: .milliseconds(100))
        }
    }

    // MARK: Administrator rights

    /// macOS shows its own password box. The app never sees the password.
    static func adminScript(_ command: [String]) -> [String] {
        let lines = [
            "on run argv",
            "set c to \"\"",
            "repeat with a in argv",
            "set c to c & quoted form of (a as text) & \" \"",
            "end repeat",
            "do shell script c & \">/dev/null 2>&1 </dev/null &\" with prompt \"Archipelago needs your password to connect HITMAN to Peacock.\" with administrator privileges",
            "end run",
        ]
        return lines.flatMap { ["-e", $0] } + command
    }

    static func askForPassword(_ command: [String]) async throws -> PatcherResult {
        let p = Process(), errors = Pipe()
        p.executableURL = URL(filePath: "/usr/bin/osascript")
        p.arguments = adminScript(command)
        p.standardError = errors
        p.standardOutput = FileHandle.nullDevice
        let status: Int32 = try await withCheckedThrowingContinuation { c in
            p.terminationHandler = { c.resume(returning: $0.terminationStatus) }
            do { try p.run() } catch { p.terminationHandler = nil; c.resume(throwing: error) }
        }
        if status == 0 { return .started }
        let text = String(decoding: errors.fileHandleForReading.readDataToEndOfFile(), as: UTF8.self)
        if text.contains("-128") { return .cancelled }
        throw SoloError("The patcher couldn't start. \(text.trimmingCharacters(in: .whitespacesAndNewlines))")
    }
}
