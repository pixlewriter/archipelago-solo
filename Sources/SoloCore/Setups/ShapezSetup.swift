import Foundation

/// shapez keeps saves, mods and mod settings together, in a folder it can be told to look for elsewhere.
public struct ShapezSetup: GameSetup {
    /// `normal` is the usual shapez.io folder. It is only read, to copy the mod.
    let app, normal: URL

    private static let mod = "shapezipelago@"
    private var program: URL { app.appending(path: "Contents/MacOS/shapezio") }

    /// The newest installed copy of the mod, and its version.
    private func installedMod() -> (file: URL, version: String)? {
        let folder = normal.appending(path: "mods")
        return ((try? FileManager.default.contentsOfDirectory(atPath: folder.path)) ?? [])
            .filter { $0.hasPrefix(Self.mod) && $0.hasSuffix(".js") }
            .max { $0.compare($1, options: .numeric) == .orderedAscending }
            .map { (folder.appending(path: $0), String($0.dropFirst(Self.mod.count).dropLast(3))) }
    }

    public func missing() -> String? {
        if !FileManager.default.fileExists(atPath: program.path) { return "shapez isn't installed." }
        return installedMod() == nil ? "shapez's Archipelago mod isn't installed." : nil
    }

    public func prepare(_ r: Run, port: Int) throws {
        guard let mod = installedMod() else { throw SoloError("shapez's Archipelago mod isn't installed.") }
        let fm = FileManager.default
        let mods = r.saves.appending(path: "shapez.io/mods"), saves = r.saves.appending(path: "shapez.io/saves")
        for folder in [mods, saves] { try fm.createDirectory(at: folder, withIntermediateDirectories: true) }
        // Two versions of the mod at once would both load.
        for old in try fm.contentsOfDirectory(atPath: mods.path) where old.hasPrefix(Self.mod) {
            try fm.removeItem(at: mods.appending(path: old))
        }
        try fm.copyItem(at: mod.file, to: mods.appending(path: mod.file.lastPathComponent))

        let file = saves.appending(path: "modsettings_shapezipelago__\(mod.version).json")
        let kept = (try? Data(contentsOf: file)).flatMap { try? JSONSerialization.jsonObject(with: $0) } as? [String: Any]
        let connection: [String: Any] = ["player": r.player, "address": "localhost", "port": port, "password": ""]
        let all = (kept ?? [:]).merging(connection) { $1 }
        try JSONSerialization.data(withJSONObject: all).write(to: file, options: .atomic)
    }

    public func open(_ r: Run) -> OpenCommand {
        OpenCommand(program: program.path, environment: ["APPDATA": r.saves.path], folder: app.deletingLastPathComponent())
    }

    public func matches(path: String, command: String) -> Bool { path.hasSuffix("shapez.app/Contents/MacOS/shapezio") }

    static func isFirstTime(_ saves: URL) -> Bool {
        let all = (try? FileManager.default.contentsOfDirectory(atPath: saves.appending(path: "shapez.io/saves").path)) ?? []
        return !all.contains { $0.hasPrefix("savegame-") }
    }
}
