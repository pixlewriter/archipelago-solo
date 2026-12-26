import Foundation

/// The mod loader, SMAPI, sits beside the normal game and is only used for these runs.
public struct StardewSetup: GameSetup {
    let game, mods: URL

    private var program: URL { game.appending(path: "StardewModdingAPI") }

    public func missing() -> String? {
        func has(_ url: URL) -> Bool { FileManager.default.fileExists(atPath: url.path) }
        if !has(game.appending(path: "Stardew Valley.dll")) { return "Stardew Valley isn't installed." }
        if !has(program) { return "Stardew Valley's mod loader, SMAPI, isn't installed." }
        return has(mods.appending(path: "StardewArchipelago/manifest.json")) ? nil : "Stardew Valley's Archipelago mod isn't installed."
    }

    public func prepare(_ r: Run, port: Int) throws {
        try FileManager.default.createDirectory(at: r.saves, withIntermediateDirectories: true)
    }

    public func open(_ r: Run) -> OpenCommand {
        OpenCommand(program: program.path, arguments: ["--no-terminal", "--mods-path", mods.path],
                    environment: ["XDG_CONFIG_HOME": r.saves.path], folder: game)
    }

    public func matches(path: String, command: String) -> Bool {
        ["StardewModdingAPI", "Stardew Valley"].contains(URL(filePath: path).lastPathComponent)
    }

    static func isFirstTime(_ saves: URL) -> Bool {
        let farms = saves.appending(path: "StardewValley/Saves")
        return ((try? FileManager.default.contentsOfDirectory(atPath: farms.path)) ?? []).allSatisfy { $0.hasPrefix(".") }
    }
}
