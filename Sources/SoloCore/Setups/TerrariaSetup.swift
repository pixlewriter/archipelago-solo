import Foundation

/// tModLoader can keep everything, including which mods are on, in a folder of its own.
public struct TerrariaSetup: GameSetup {
    let game, workshop: URL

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
        func write(_ value: some Encodable, _ path: String) throws {
            let file = r.saves.appending(path: path)
            try FileManager.default.createDirectory(at: file.deletingLastPathComponent(), withIntermediateDirectories: true)
            try JSONEncoder().encode(value).write(to: file, options: .atomic)
        }
        try write(mods, "Mods/enabled.json")
        try write(Connection(name: r.player, address: "localhost", port: port), "ModConfigs/SeldomArchipelago_Config.json")
    }

    public func open(_ r: Run) -> OpenCommand {
        OpenCommand(program: program.path, arguments: ["-tmlsavedirectory", r.saves.path], folder: game)
    }

    public func matches(path: String, command: String) -> Bool {
        command.contains("tModLoader.dll") && !command.contains(" -server")
    }

    static func isFirstTime(_ saves: URL) -> Bool {
        let worlds = (try? FileManager.default.contentsOfDirectory(atPath: saves.appending(path: "Worlds").path)) ?? []
        return !worlds.contains { $0.hasSuffix(".wld") }
    }
}
