import Foundation

/// tModLoader can keep everything, including which mods are on, in a folder of its own.
public struct TerrariaSetup: GameSetup {
    let game, workshop: URL
    /// Steam's folder for each user, where cloud saves are kept.
    let cloud: URL
    /// Copies of the person's own cloud saves, which tModLoader can also open.
    let backups: URL

    static let steamCloud = FileManager.default.homeDirectoryForCurrentUser
        .appending(path: "Library/Application Support/Steam/userdata")

    private static let needed = "SeldomArchipelago"
    private static let optional = [
        "mod_recipe_browser": ["RecipeBrowser"], "mod_boss_checklist": ["BossChecklist"],
        "mod_ore_excavator": ["OreExcavator"], "mod_magic_storage": ["MagicStorage", "SerousCommonLib"],
    ]
    private var program: URL { game.appending(path: "start-tModLoader.sh") }

    /// Each Workshop mod has a folder for each game version. 2022.9 is for Terraria before 1.4.4.
    private func isInstalled(_ mod: String) -> Bool {
        let fm = FileManager.default
        return ((try? fm.contentsOfDirectory(atPath: workshop.path)) ?? []).contains { id in
            let item = workshop.appending(path: id)
            return ((try? fm.contentsOfDirectory(atPath: item.path)) ?? []).contains {
                $0.compare("2022.9", options: .numeric) == .orderedDescending
                    && fm.fileExists(atPath: item.appending(path: "\($0)/\(mod).tmod").path)
            }
        }
    }

    public func missing() -> String? {
        if !FileManager.default.fileExists(atPath: program.path) { return "tModLoader isn't installed." }
        return isInstalled(Self.needed) ? nil : "Terraria's Archipelago mod isn't installed. Subscribe to it in the Steam Workshop."
    }

    private struct Connection: Encodable { let name, address: String; let port: Int }

    public func prepare(_ r: Run, port: Int) throws {
        let mods = [Self.needed] + Self.optional.filter { r.settings[$0.key]?.bool == true }.flatMap(\.value).sorted()
        if let gone = mods.first(where: { !isInstalled($0) }) {
            throw SoloError("\(gone) isn't installed. Subscribe to it in the Steam Workshop.")
        }
        do { try backUpCloud() } catch {
            throw SoloError("Your own Terraria saves in Steam Cloud couldn't be backed up, so Terraria wasn't opened.")
        }
        func write(_ value: some Encodable, _ path: String) throws {
            let file = r.saves.appending(path: path)
            try FileManager.default.createDirectory(at: file.deletingLastPathComponent(), withIntermediateDirectories: true)
            try JSONEncoder().encode(value).write(to: file, options: .atomic)
        }
        try write(mods, "Mods/enabled.json")
        try write(Connection(name: r.player, address: "localhost", port: port), "ModConfigs/SeldomArchipelago_Config.json")
    }

    /// Keeps a dated copy whenever the cloud saves have changed since the last one.
    private func backUpCloud() throws {
        let fm = FileManager.default
        let users = ((try? fm.contentsOfDirectory(atPath: cloud.path)) ?? []).sorted()
            .filter { fm.fileExists(atPath: cloud.appending(path: "\($0)/105600/remote").path) }
        guard !users.isEmpty else { return }
        try fm.createDirectory(at: backups, withIntermediateDirectories: true)
        let made = try fm.contentsOfDirectory(atPath: backups.path).filter { !$0.hasPrefix(".") }.sorted()
        if let last = made.last.map({ backups.appending(path: $0) }), users.allSatisfy({
            fm.contentsEqual(atPath: cloud.appending(path: "\($0)/105600/remote").path, andPath: last.appending(path: $0).path)
        }) { return }
        let format = DateFormatter()
        format.locale = Locale(identifier: "en_US_POSIX")
        format.dateFormat = "yyyy-MM-dd HH.mm.ss.SSS"
        let name = format.string(from: Date()), draft = backups.appending(path: ".\(name)")
        try fm.createDirectory(at: draft, withIntermediateDirectories: false)
        for u in users { try fm.copyItem(at: cloud.appending(path: "\(u)/105600/remote"), to: draft.appending(path: u)) }
        try fm.moveItem(at: draft, to: backups.appending(path: name))
    }

    public func open(_ r: Run) -> OpenCommand {
        let last = TerrariaSave.last(in: r.saves)?.openArgument(cloud: cloud)
        return OpenCommand(program: program.path,
                           arguments: ["-tmlsavedirectory", r.saves.path] + (last.map { ["-skipselect", $0] } ?? []), folder: game)
    }

    public func matches(path: String, command: String) -> Bool {
        command.contains("tModLoader.dll") && !command.contains(" -server")
    }

    static func saveName(_ saves: URL) -> String? { TerrariaSave.last(in: saves).map { "\($0.character) in \($0.world)" } }

    static func steps(_ r: Run, cloud: URL = steamCloud) -> [Step] {
        if r.isFirstTime {
            return [Step("Make a new character and world, then open those. Any already listed are your own, so leave them alone.")]
        }
        guard let s = TerrariaSave.last(in: r.saves) else {
            return [Step("Open this run's character and world. Any others listed are your own, so leave them alone.")]
        }
        let names = "your character \(s.character) and world \(s.world)"
        return [Step(s.openArgument(cloud: cloud) != nil
                     ? "Y\(names.dropFirst()) should open by themselves. If they don't, choose them, and leave any others alone."
                     : "Open \(names) yourself. If you see a name twice, choose the one that isn't in the cloud."),
                Step("If tModLoader says mods are missing, press Continue Anyway. This run doesn't need them.")]
    }

    static func isFirstTime(_ saves: URL) -> Bool {
        let worlds = (try? FileManager.default.contentsOfDirectory(atPath: saves.appending(path: "Worlds").path)) ?? []
        return !worlds.contains { $0.hasSuffix(".wld") }
    }
}
