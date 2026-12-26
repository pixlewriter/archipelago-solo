import Foundation
import Testing
@testable import SoloCore

struct SpoilerLogTests {
    private let log = SpoilerLog(starting: ["Level - Paris"], places: [
        .init(place: "Itempickup - Crowbar", item: "Level - Miami", kind: "key", found: true),
        .init(place: "Disguise - Chef (Paris)", item: "Melee - Claw Hammer", kind: "", found: false),
        .init(place: "Paris Completed", item: "Contract Piece", kind: "key", found: false),
    ], steps: [], settings: [], more: [])

    private func places(_ search: String = "", left: Bool = false, key: Bool = false) -> [String] {
        log.places(matching: search, onlyLeft: left, onlyKey: key, in: .hitman).map(\.place)
    }

    @Test func showsEverythingUntilNarrowed() {
        #expect(places().count == 3)
        #expect(places("  ").count == 3)
        #expect(places(left: true) == ["Disguise - Chef (Paris)", "Paris Completed"])
        #expect(places(key: true) == ["Itempickup - Crowbar", "Paris Completed"])
        #expect(places(left: true, key: true) == ["Paris Completed"])
    }

    @Test func searchFindsPlacesAndItemsAsShown() {
        #expect(places("CROWBAR") == ["Itempickup - Crowbar"])
        #expect(places("claw") == ["Disguise - Chef (Paris)"])
        #expect(places("new mission") == ["Itempickup - Crowbar"])
        #expect(places("paris") == ["Disguise - Chef (Paris)", "Paris Completed"])
        #expect(places("paris piece") == ["Paris Completed"])
        #expect(places("nothing like it").isEmpty)
    }

    @Test func comesFromARealRun() async throws {
        let helper = realHelper()
        let base = try temporaryFolder()
        let store = await GameStore(root: base.appending(path: "Games"), support: base.appending(path: "S"), helper: helper)
        let g = try await store.create(name: "Real", kind: .hitman, settings: helper.describe(.hitman).defaults)
        let log = try await helper.spoiler(in: g.gameFile, game: .hitman)
        #expect(log.places.count > 100)
        #expect(!log.steps.isEmpty)
        #expect(log.settings.contains(.init(name: "Goal Amount", value: "10")))
    }
}
