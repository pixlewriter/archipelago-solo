import Foundation
import Testing
@testable import SoloCore

struct GameArtTests {
    private func cache(_ files: [String]) throws -> URL {
        let root = FileManager.default.temporaryDirectory.appending(path: "art \(UUID().uuidString)")
        for f in files {
            let u = root.appending(path: f)
            try FileManager.default.createDirectory(at: u.deletingLastPathComponent(), withIntermediateDirectories: true)
            try Data([1]).write(to: u)
        }
        return root
    }
    private func name(_ k: GameKind, _ files: [String]) throws -> String? {
        let root = try cache(files)
        defer { try? FileManager.default.removeItem(at: root) }
        return GameArt.header(k, in: root)?.pathComponents.suffix(2).joined(separator: "/")
    }

    @Test(arguments: zip(GameKind.allCases, ["1659040", "2379780", "413150", "105600", "1318690"]))
    func everyGameHasASteamPictureName(_ k: GameKind, _ id: String) throws {
        #expect(try name(k, ["\(id)/header.jpg"]) == "\(id)/header.jpg")
    }
    @Test func findsAHeaderBesideTheOtherArtwork() throws {
        #expect(try name(.terraria, ["105600/logo.png", "105600/header.jpg"]) == "105600/header.jpg")
    }
    @Test func findsAHeaderInsideAnUpdateFolder() throws {
        #expect(try name(.hitman, ["1659040/aa/library_hero.jpg", "1659040/bb/library_header.jpg"]) == "bb/library_header.jpg")
    }
    @Test func neverUsesAnotherGamesHeader() throws {
        #expect(try name(.shapez, ["105600/header.jpg", "1318690/logo.png"]) == nil)
    }
    @Test func hasNoPictureWithoutSteamsArtwork() {
        #expect(GameArt.header(.balatro, in: URL(filePath: "/nowhere")) == nil)
    }
}
