import Foundation

/// Finds the wide picture Steam keeps on this Mac for each game. Nothing is copied or downloaded.
public enum GameArt {
    public static let steamCache = FileManager.default.homeDirectoryForCurrentUser
        .appending(path: "Library/Application Support/Steam/appcache/librarycache")

    private static func steamID(_ k: GameKind) -> String {
        switch k {
        case .hitman: "1659040"
        case .balatro: "2379780"
        case .stardew: "413150"
        case .terraria: "105600"
        case .shapez: "1318690"
        }
    }

    /// Steam keeps the picture beside the game's other artwork, or in a folder of its own after an update.
    public static func header(_ k: GameKind, in cache: URL = steamCache) -> URL? {
        let folder = cache.appending(path: steamID(k))
        let files = FileManager.default.enumerator(at: folder, includingPropertiesForKeys: nil)?.compactMap { $0 as? URL } ?? []
        return files.filter { ["header.jpg", "library_header.jpg"].contains($0.lastPathComponent) }
            .min { $0.path < $1.path }
    }
}
