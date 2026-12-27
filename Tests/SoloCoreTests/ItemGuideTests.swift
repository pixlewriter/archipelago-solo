import Foundation
import Testing
@testable import SoloCore

private let house = GuideItem(id: 1, name: "Progressive House", group: "Other", text: "Upgrades your farmhouse.", steps: ["Kitchen", "Nursery", "Cellar"], total: 3)
private let lockpick = GuideItem(id: 2, name: "Tool - Lockpick", group: "Gear", text: "Opens locked doors.", steps: [], total: 1)
private let trap = GuideItem(id: 3, name: "Bomb Trap", group: "Traps", text: "A bomb goes off.", steps: [], total: 0)

@Suite struct ItemGuideTests {
    @Test func saysHowFarAlongAProgressiveItemIs() {
        #expect(house.standing(have: 0) == "You don't have any yet. Next: Kitchen.")
        #expect(house.standing(have: 1) == "You have 1 of 3. Next: Nursery.")
        #expect(house.standing(have: 3) == "You have all 3.")
    }

    @Test func saysWhetherASingleItemIsThere() {
        #expect(lockpick.standing(have: 0) == "You don't have this yet.")
        #expect(lockpick.standing(have: 1) == "You have this.")
        #expect(trap.standing(have: 0) == "This isn't in your run.")
    }

    @Test func promisesNoNextStepWhenTheRunsSettingsAreUnknown() {
        let unknown = GuideItem(id: 1, name: "Progressive House", group: "Other", text: "", steps: ["Kitchen", "Nursery"], total: nil)
        #expect(unknown.standing(have: 1) == "You have 1.")
        #expect(unknown.standing(have: 0) == "You don't have this yet.")
    }

    @Test func searchesNamesAsTheyAreShown() {
        let g = ItemGuide(items: [house, trap, lockpick])
        #expect(g.shown("lock", group: nil, game: .hitman).map(\.id) == [2])
        #expect(g.shown("tool", group: nil, game: .hitman).isEmpty)
        #expect(g.shown("", group: "Traps", game: .stardew).map(\.id) == [3])
        #expect(g.shown(" ", group: nil, game: .stardew).map(\.id) == [3, 1, 2])
    }

    @Test func putsTrapsAndOtherLast() {
        #expect(ItemGuide(items: [house, trap, lockpick]).groups == ["Gear", "Other", "Traps"])
    }

    @Test func findsAnItemByItsFullName() {
        let g = ItemGuide(items: [house, lockpick])
        #expect(g["Tool - Lockpick"]?.id == 2)
        #expect(g["Lockpick"] == nil)
    }

    @Test func theHelperExplainsARealGame() async throws {
        let home = FileManager.default.homeDirectoryForCurrentUser
        let script = URL(filePath: #filePath).deletingLastPathComponent().appending(path: "../../helper/solo_helper.py").standardized
        let helper = HelperClient(python: home.appending(path: "Archipelago/venv/bin/python"), script: script)
        let g = try await helper.guide(to: .shapez, run: nil, slot: 1)
        #expect(g["Cutter"]?.text == "Cuts a shape into a left half and a right half.")
    }
}
