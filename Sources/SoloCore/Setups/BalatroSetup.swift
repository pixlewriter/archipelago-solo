import Foundation

/// Balatro keeps its saves in the home folder's Library. Each run gets a home folder of its own,
/// so the usual profiles, and the ones Crosswind manages, are never opened.
public struct BalatroSetup: GameSetup {
    let game, mods, world: URL

    private var program: URL { game.appending(path: "Balatro.app/Contents/MacOS/love") }
    private var loader: URL { game.appending(path: "liblovely.dylib") }

    public func missing() -> String? {
        func has(_ url: URL) -> Bool { FileManager.default.fileExists(atPath: url.path) }
        if !has(program) { return "Balatro isn't installed." }
        if !has(loader) || !has(mods.appending(path: "Steamodded/version.lua")) { return "Balatro's mod loader isn't installed." }
        if !has(mods.appending(path: "BalatroAP/randomizer.lua")) || !has(world) { return "Balatro's Archipelago mod isn't installed." }
        return nil
    }

    private struct Connection: Encodable { let APAddress: String, APPort: Int, APSlot, APPassword: String }

    public func prepare(_ r: Run, port: Int) throws {
        let folder = r.saves.appending(path: "Library/Application Support/Balatro")
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let c = Connection(APAddress: "localhost", APPort: port, APSlot: r.player, APPassword: "")
        try JSONEncoder().encode(c).write(to: folder.appending(path: "APSettings.json"), options: .atomic)
    }

    public func open(_ r: Run) -> OpenCommand {
        OpenCommand(program: program.path, environment: [
            "DYLD_INSERT_LIBRARIES": loader.path, "LOVELY_MOD_DIR": mods.path, "CFFIXED_USER_HOME": r.saves.path,
        ], folder: game)
    }

    public func matches(path: String, command: String) -> Bool { path.hasSuffix("Balatro.app/Contents/MacOS/love") }
}
