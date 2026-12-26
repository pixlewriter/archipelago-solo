import CommonCrypto
import Foundation

/// The names Terraria shows for a character and world, read from their files.
struct TerrariaSave: Equatable {
    let character, world: String

    /// The ones played last, or nil until both exist.
    static func last(in saves: URL) -> TerrariaSave? {
        guard let c = newest("plr", in: saves.appending(path: "Players")), let character = characterName(c),
              let w = newest("wld", in: saves.appending(path: "Worlds")), let world = worldName(w) else { return nil }
        return TerrariaSave(character: character, world: world)
    }

    /// What tModLoader needs to open this save, or nil if it could open another one instead:
    /// it goes by name alone, and also looks through saves in Steam Cloud.
    func openArgument(cloud: URL) -> String? {
        guard !character.contains(":"), !character.hasPrefix("-"), !character.hasPrefix("+") else { return nil }
        let fm = FileManager.default
        for user in (try? fm.contentsOfDirectory(atPath: cloud.path)) ?? [] {
            let folder = cloud.appending(path: "\(user)/105600/remote/tModLoader")
            for f in Self.files("plr", in: folder.appending(path: "players")) {
                guard let name = Self.characterName(f), name != character else { return nil }
            }
            for f in Self.files("wld", in: folder.appending(path: "worlds")) {
                guard let name = Self.worldName(f), name != world else { return nil }
            }
        }
        return "\(character):\(world)"
    }

    private static func files(_ type: String, in folder: URL) -> [URL] {
        ((try? FileManager.default.contentsOfDirectory(at: folder, includingPropertiesForKeys: [.contentModificationDateKey])) ?? [])
            .filter { $0.pathExtension == type }
    }

    private static func newest(_ type: String, in folder: URL) -> URL? {
        func age(_ f: URL) -> Date { (try? f.resourceValues(forKeys: [.contentModificationDateKey]).contentModificationDate) ?? .distantPast }
        return files(type, in: folder).max { age($0) < age($1) }
    }

    private static func start(of f: URL) -> [UInt8]? {
        guard let h = try? FileHandle(forReadingFrom: f) else { return nil }
        defer { try? h.close() }
        return (try? h.read(upToCount: 4096)).map { [UInt8]($0) }
    }

    /// Both files begin with a version, then this word.
    private static func isTerraria(_ b: [UInt8]) -> Bool { b.count > 26 && Array(b[4..<11]) == Array("relogic".utf8) }

    static func characterName(_ f: URL) -> String? {
        guard let b = start(of: f), let plain = crypt(Data(b.prefix(b.count / 16 * 16)), encrypt: false) else { return nil }
        let p = [UInt8](plain)
        return isTerraria(p) ? text(p, at: 24) : nil
    }

    static func worldName(_ f: URL) -> String? {
        guard let b = start(of: f), isTerraria(b), b.count > 30 else { return nil }
        return text(b, at: (0..<4).reduce(0) { $0 | Int(b[26 + $1]) << (8 * $1) })
    }

    private static func text(_ b: [UInt8], at start: Int) -> String? {
        var i = start, length = 0, shift = 0
        while true {
            guard i < b.count, shift < 21 else { return nil }
            length |= Int(b[i] & 0x7f) << shift
            shift += 7; i += 1
            if b[i - 1] < 0x80 { break }
        }
        guard length > 0, i + length <= b.count else { return nil }
        return String(bytes: b[i..<i + length], encoding: .utf8)
    }

    /// Terraria scrambles character files with a fixed, publicly known key.
    static func crypt(_ d: Data, encrypt: Bool) -> Data? {
        let key = [UInt8]("h3y_gUyZ".utf16.flatMap { [UInt8($0 & 0xff), UInt8($0 >> 8)] })
        var out = [UInt8](repeating: 0, count: d.count), n = 0
        let s = CCCrypt(CCOperation(encrypt ? kCCEncrypt : kCCDecrypt), CCAlgorithm(kCCAlgorithmAES), 0,
                        key, key.count, key, [UInt8](d), d.count, &out, out.count, &n)
        return s == kCCSuccess ? Data(out.prefix(n)) : nil
    }
}
