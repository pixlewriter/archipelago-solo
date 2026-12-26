import Foundation
import Testing
@testable import SoloCore

let python = home.appending(path: "Archipelago/venv/bin/python").path

func alive(_ pid: Int32) -> Bool { kill(pid, 0) == 0 }
func eventually(_ seconds: Double = 8, isolation: isolated (any Actor)? = #isolation, _ test: () async -> Bool) async -> Bool {
    let end = Date.now + seconds
    while .now < end { if await test() { return true }; try? await Task.sleep(for: .milliseconds(50)) }
    return await test()
}
func text(_ url: URL) -> String { (try? String(contentsOf: url, encoding: .utf8)) ?? "" }

/// Stand-ins for the real programs, each in a folder with spaces in its name.
struct Stage {
    let dir: URL
    let port = Int.random(in: 42000...48000)
    var config: MacConfig

    init() throws {
        dir = try temporaryFolder()
        let logs = dir.appending(path: "ap logs")
        try FileManager.default.createDirectory(at: logs, withIntermediateDirectories: true)
        config = MacConfig.live(resources: dir, logs: dir.appending(path: "logs"))
        config.logs = dir.appending(path: "logs")
        config.archipelagoLogs = logs
        config.serverFolder = dir; config.peacockFolder = dir
        config.port = port
        config.steamIsOpen = { true }; config.steamSettle = 0
        config.openSteam = ["/usr/bin/true"]
        config.popupCommand = ["/bin/sleep", "0.1"]
        config.hintCommand = ["/bin/sleep", "0.1"]
        config.dataSettle = 0.1; config.checkSettle = 0.1
        config.peacockLimit = 2; config.clientLimit = 2; config.exitLimit = 1; config.stopLimit = 5
        config.wrapper = projectRoot.appending(path: "scripts/patcher-wrapper.sh")
    }

    func script(_ name: String, _ body: String) throws -> String {
        let url = dir.appending(path: name)
        try body.write(to: url, atomically: true, encoding: .utf8)
        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: url.path)
        return url.path
    }

    func server(ignoreExit: Bool = false) throws -> [String] {
        _ = try script("MultiServer.py", """
        import signal, socket, sys, threading
        out = open("server events", "a", buffering=1)
        def term(*a): out.write("TERM\\n"); sys.exit()
        signal.signal(signal.SIGTERM, term)
        s = socket.create_server(("127.0.0.1", \(port)))
        threading.Thread(target=lambda: [s.accept() for _ in iter(int, 1)], daemon=True).start()
        out.write("args " + " ".join(sys.argv[1:]) + "\\n")
        for line in sys.stdin:
            out.write(line)
            if line.strip() == "/exit" and not \(ignoreExit ? "True" : "False"): sys.exit()
        while True: signal.pause()
        """)
        return [python, "MultiServer.py", "--port", "\(port)"]
    }
    var events: String { text(dir.appending(path: "server events")) }
}

@Suite struct MacServicesTests {
    @Test func serverStopsWithExitCommand() async throws {
        var stage = try Stage()
        stage.config.serverCommand = try stage.server()
        let s = MacServices(config: stage.config)
        try await s.startServer(stage.dir.appending(path: "AP_1.zip"))
        #expect(await s.isAlive(.server))
        try await s.stopPart(.server)
        #expect(await !s.isAlive(.server))
        #expect(stage.events == "args --port \(stage.port) \(stage.dir.path)/AP_1.zip\n/exit\n")
    }

    @Test func serverGetsTermWhenExitIsIgnored() async throws {
        var stage = try Stage()
        stage.config.serverCommand = try stage.server(ignoreExit: true)
        let s = MacServices(config: stage.config)
        try await s.startServer(stage.dir.appending(path: "AP_1.zip"))
        try await s.stopPart(.server)
        #expect(stage.events.hasSuffix("/exit\nTERM\n"))
        #expect(await !s.isAlive(.server))
    }

    @Test func busyPortExplains() async throws {
        var stage = try Stage()
        stage.config.serverCommand = try stage.server()
        let first = MacServices(config: stage.config), second = MacServices(config: stage.config)
        try await first.startServer(stage.dir.appending(path: "AP_1.zip"))
        await #expect(throws: SoloError("Something else is using the game's connection.")) {
            try await second.startServer(stage.dir.appending(path: "AP_2.zip"))
        }
        try await first.stopPart(.server)
    }

    @Test func serverThatQuitsIsReported() async throws {
        var stage = try Stage()
        stage.config.serverCommand = ["/usr/bin/false"]
        await #expect(throws: SoloError("The game server stopped while starting. Try again, or open its log.")) {
            try await MacServices(config: stage.config).startServer(stage.dir.appending(path: "AP_1.zip"))
        }
    }

    @Test func leftoverServerIsFoundAndStopped() async throws {
        var stage = try Stage()
        stage.config.serverCommand = try stage.server()
        let before = MacServices(config: stage.config), after = MacServices(config: stage.config)
        try await before.startServer(stage.dir.appending(path: "AP_1.zip"))
        let pid = try #require(await before.processID(.server))
        #expect(await !before.leftovers().contains { $0.pid == pid })
        // Only ever stop this test's own server, whatever else is running on this Mac.
        let found = await after.leftovers().filter { $0.pid == pid }
        #expect(found.count == 1)
        #expect(found.first?.canStop == true)
        try await after.stop(found)
        #expect(stage.events.hasSuffix("TERM\n"))
        #expect(await !before.isAlive(.server))
    }

    @Test func leftoverMatchingIsCareful() {
        func part(_ c: String) -> Part? { MacServices.leftoverPart(command: c, port: 38281) }
        #expect(part("/x/venv/bin/python MultiServer.py --host localhost --port 38281 /a b/AP_1.zip") == .server)
        #expect(part("/x/Python.app/Contents/MacOS/Python MultiServer.py /a/AP_1.zip") == .server)
        #expect(part("python MultiServer.py --port 40000 /a/AP_1.zip") == nil)
        #expect(part("/x/bin/node --enable-source-maps --harmony chunk0.js --hmr") == .peacock)
        #expect(part("./venv/bin/python Launcher.py HITMAN World of Assassination Client -- --connect localhost:38281") == .client)
        #expect(part("./venv/bin/python Launcher.py") == .client)
        #expect(part("./venv/bin/python Launcher.py Minecraft Client") == nil)
        #expect(part("/x/Python -c from multiprocessing.spawn import spawn_main; spawn_main(tracker_fd=5, pipe_handle=7) --multiprocessing-fork") == .client)
        #expect(part("/x/Python -c from multiprocessing.resource_tracker import main;main(4)") == nil)
        #expect(part("sudo /p/PeacockPatcher --disable-dynamic-resources") == .patcher)
        #expect(part("/p/PeacockPatcher --disable-dynamic-resources") == .patcher)
        #expect(part("vim MultiServer.py") == nil)
        #expect(part("grep chunk0.js") == nil)
        #expect(part("/bin/zsh -c cd ~/Archipelago && python MultiServer.py") == nil)
    }

    /// The old Archipelago launcher opens each client window as a separate process.
    @Test func clientWindowsFromTheOldLauncherAreStoppedToo() async throws {
        let stage = try Stage(), other = try Stage()
        let body = """
        import multiprocessing as m, time
        def window(): time.sleep(60)
        if __name__ == "__main__":
            m.set_start_method("spawn"); m.Process(target=window).start(); time.sleep(60)
        """
        func launch(_ s: Stage) throws -> Process {
            _ = try s.script("Launcher.py", body)
            let p = Process()
            p.executableURL = URL(filePath: python); p.arguments = ["Launcher.py"]; p.currentDirectoryURL = s.dir
            try p.run()
            return p
        }
        let mine = try launch(stage), unrelated = try launch(other)
        defer { mine.terminate(); unrelated.terminate() }
        let s = MacServices(config: stage.config)
        #expect(await eventually { await s.leftovers().filter { $0.part == .client }.count == 2 })
        let found = await s.leftovers().filter { $0.part == .client }
        #expect(found.contains { $0.pid == mine.processIdentifier })
        #expect(!found.contains { $0.pid == unrelated.processIdentifier })
        try await s.stop(found)
        #expect(await eventually { found.allSatisfy { !alive($0.pid) } })
        #expect(unrelated.isRunning)
        for x in await MacServices(config: other.config).leftovers() where x.part == .client { kill(x.pid, SIGTERM) }
    }

    @Test func aReusedProcessNumberIsLeftAlone() async throws {
        let stage = try Stage(), p = Process()
        p.executableURL = URL(filePath: "/bin/sleep"); p.arguments = ["30"]
        try p.run()
        defer { p.terminate() }
        try await MacServices(config: stage.config).stop([Leftover(part: .server, pid: p.processIdentifier, canStop: true)])
        #expect(p.isRunning)
    }

    @Test func hitmanCountsAsOpenWhenThatCantBeChecked() async throws {
        var stage = try Stage()
        #expect(await !MacServices(config: stage.config).gameIsRunning(.hitman) || MacServices.processes().contains { $0.path.hasSuffix(HitmanSetup.program) })
        stage.config.ps = "/usr/bin/false"
        #expect(await MacServices(config: stage.config).gameIsRunning(.hitman))
    }

    @Test func peacockTimeoutExplains() async throws {
        var stage = try Stage()
        stage.config.peacockCommand = ["/bin/sleep", "30"]
        stage.config.peacockURL = URL(string: "http://127.0.0.1:\(stage.port)/_wf/archipelago")!
        let s = MacServices(config: stage.config)
        await #expect(throws: SoloError("Peacock didn't start. Try again, or open its log.")) { try await s.startPeacock() }
        #expect(await !s.isAlive(.peacock))
    }

    @Test func peacockStartsAndStops() async throws {
        var stage = try Stage()
        stage.config.peacockCommand = [python, "-m", "http.server", "\(stage.port)", "--bind", "127.0.0.1"]
        stage.config.peacockURL = URL(string: "http://127.0.0.1:\(stage.port)/")!
        stage.config.peacockLimit = 10
        let s = MacServices(config: stage.config)
        try await s.startPeacock()
        #expect(await s.isAlive(.peacock))
        try await s.stopPart(.peacock)
        #expect(await !s.isAlive(.peacock))
    }

    @Test func clientReadyNeedsAFreshLine() async throws {
        var stage = try Stage()
        let line = "[Client at now]: Goal information sent.\\n"
        try "[Client at now]: Goal information sent.\n".write(to: stage.config.archipelagoLogs.appending(path: "Launcher_old.txt"),
                                                              atomically: true, encoding: .utf8)
        try await Task.sleep(for: .milliseconds(1100))
        stage.config.clientCommand = ["/bin/sh", "-c", "exec sleep 30"]
        let silent = MacServices(config: stage.config)
        await #expect(throws: SoloError("The HITMAN client didn't connect. Try again, or open its log.")) { try await silent.startClient(player: "Agent47") }
        #expect(await !silent.isAlive(.client))

        stage.config.clientCommand = ["/bin/sh", "-c", "sleep 0.3; printf '\(line)' > \"$0\"; exec sleep 30",
                                      stage.config.archipelagoLogs.appending(path: "Launcher_new.txt").path]
        let good = MacServices(config: stage.config)
        try await good.startClient(player: "Agent47")
        #expect(await good.isAlive(.client))
        try await good.stopPart(.client)
        #expect(await !good.isAlive(.client))
    }

    @Test func namesThatLookLikeOptionsArePassedWhole() async throws {
        var stage = try Stage()
        let said = stage.config.archipelagoLogs.appending(path: "Launcher_new.txt")
        stage.config.clientCommand = ["/bin/sh", "-c", "echo \"$@ Goal information sent.\" > \"$0\"; exec sleep 30", said.path]
        let s = MacServices(config: stage.config)
        try await s.startClient(player: "-Sam-")
        #expect(try String(contentsOf: said, encoding: .utf8) == "--name=-Sam- Goal information sent.\n")
        try await s.stopPart(.client)
    }

    @Test func clientThatClosesAfterSendingIsNotReady() async throws {
        var stage = try Stage()
        stage.config.dataSettle = 0.6
        stage.config.clientCommand = ["/bin/sh", "-c", "echo 'Goal information sent.' > \"$0\"; sleep 0.3",
                                      stage.config.archipelagoLogs.appending(path: "Launcher_new.txt").path]
        await #expect(throws: SoloError("The HITMAN client closed. Try again, or open its log.")) {
            try await MacServices(config: stage.config).startClient(player: "Agent47")
        }
    }

    @Test func steamsSettingsDontReachThePrograms() {
        let env = MacServices.cleanEnvironment(["HOME": "/h", "DYLD_INSERT_LIBRARIES": "/steam.dylib", "SteamAppId": "1",
                                                "TMPDIR": "/t", "PATH": "/usr/bin"])
        #expect(env["DYLD_INSERT_LIBRARIES"] == nil && env["SteamAppId"] == nil)
        #expect(env["HOME"] == "/h" && env["TMPDIR"] == "/t")
        #expect(env["PYTHONUNBUFFERED"] == "1")
    }

    // MARK: Patcher, run here without administrator rights

    private func patcherStage(_ output: String = "ready", ignoresTerm: Bool = false) throws -> Stage {
        var stage = try Stage()
        stage.config.patcher = URL(filePath: try stage.script("Fake Patcher \(stage.port)", "#!/bin/sh\n\(ignoresTerm ? "trap '' TERM\n" : "")echo \"\(output) $1\"\nwhile :; do sleep 0.2; done\n"))
        stage.config.runAsAdmin = { command in
            let p = Process()
            p.executableURL = URL(filePath: command[0]); p.arguments = Array(command.dropFirst())
            try p.run()
            return .started
        }
        return stage
    }

    @Test func wrapperStopsOnFile() async throws {
        let stage = try patcherStage()
        let s = MacServices(config: stage.config)
        #expect(try await s.startPatcher() == .started)
        #expect(await s.isAlive(.patcher))
        #expect(await eventually { text(s.log(for: .patcher)).contains("ready --disable-dynamic-resources") })
        #expect(await s.trouble(.patcher) == nil)
        try await s.stopPart(.patcher)
        #expect(await !s.isAlive(.patcher))
        #expect(try await s.startPatcher() == .started)  // an old stop signal doesn't end the next one
        try await Task.sleep(for: .seconds(1.5))
        #expect(await s.isAlive(.patcher))
        try await s.stopPart(.patcher)
    }

    /// macOS starts administrator programs with the normal stop signal switched off.
    @Test func patcherThatIgnoresTheStopSignalStillStops() async throws {
        let stage = try patcherStage(ignoresTerm: true)
        let s = MacServices(config: stage.config)
        #expect(try await s.startPatcher() == .started)
        #expect(await eventually { text(s.log(for: .patcher)).contains("ready") })
        defer { for x in MacServices.processes() where x.command.contains("Fake Patcher \(stage.port)") { kill(x.pid, SIGKILL) } }
        try await s.stopPart(.patcher)
        #expect(await !s.isAlive(.patcher))
    }

    @Test func wrapperStopsWhenAppIsGone() async throws {
        let stage = try patcherStage()
        let app = Process(), wrapper = Process()
        app.executableURL = URL(filePath: "/bin/sleep"); app.arguments = ["60"]
        try app.run()
        wrapper.executableURL = stage.config.wrapper
        wrapper.arguments = [stage.config.patcher.path, "\(app.processIdentifier)", stage.dir.appending(path: "stop").path,
                             stage.dir.appending(path: "patcher log").path]
        try wrapper.run()
        try await Task.sleep(for: .milliseconds(600))
        #expect(wrapper.isRunning)
        app.terminate()
        #expect(await eventually { !wrapper.isRunning })
        #expect(await eventually { !MacServices.processes().contains { $0.command.contains("Fake Patcher \(stage.port)") } })
    }

    @Test func cancelledPasswordIsNotAnError() async throws {
        var stage = try patcherStage()
        stage.config.runAsAdmin = { _ in .cancelled }
        #expect(try await MacServices(config: stage.config).startPatcher() == .cancelled)
    }

    @Test func patcherThatCantHandleTheGameIsReported() async throws {
        let stage = try patcherStage()
        let s = MacServices(config: stage.config)
        _ = try await s.startPatcher()
        let log = s.log(for: .patcher), line = "[patcher] Failed to identify game version for PID 9\n"
        try String(repeating: line, count: 20).write(to: log, atomically: false, encoding: .utf8)
        #expect(await s.trouble(.patcher) == nil)  // normal while HITMAN is still loading
        try String(repeating: line, count: 100).write(to: log, atomically: false, encoding: .utf8)
        #expect(await s.trouble(.patcher) == "The patcher doesn't recognize this version of HITMAN. It may need an update.")
        try FileManager.default.setAttributes([.modificationDate: Date.now - 60], ofItemAtPath: log.path)
        #expect(await s.trouble(.patcher) == nil)  // it stopped complaining
        try await s.stopPart(.patcher)
    }

    @Test func passwordScriptQuotesPaths() {
        let args = MacServices.adminScript(["/a b/wrap'per.sh", "$(x)"])
        #expect(args.last == "$(x)")
        #expect(args.contains { $0.contains("quoted form of") })
        #expect(args.contains { $0.contains("with administrator privileges") })
    }

    @Test func scriptPassesAwkwardPathsUnchanged() async throws {
        let dir = try temporaryFolder()
        let out = dir.appending(path: "it's $(here) \"now\"")
        let args = MacServices.adminScript(["/bin/sh", "-c", "printf %s \"$1\" > \"$0\"", out.path, "a'b $(c)"])
            .map { $0.replacing(/\ with prompt .*$/, with: "") }
        let p = Process()
        p.executableURL = URL(filePath: "/usr/bin/osascript"); p.arguments = args
        try p.run(); p.waitUntilExit()
        #expect(p.terminationStatus == 0)
        #expect(await eventually { text(out) == "a'b $(c)" })
    }

    @Test func passwordScriptIsValidAppleScript() throws {
        let source = MacServices.adminScript([]).filter { $0 != "-e" }.joined(separator: "\n")
        let p = Process()
        p.executableURL = URL(filePath: "/usr/bin/osacompile")
        p.arguments = ["-o", try temporaryFolder().appending(path: "x.scpt").path, "-e", source]
        try p.run(); p.waitUntilExit()
        #expect(p.terminationStatus == 0)
    }

    @Test func findsNodeOnThisMac() async {
        let node = MacConfig.findNode(home: home)
        #expect(FileManager.default.isExecutableFile(atPath: node))
    }
}
