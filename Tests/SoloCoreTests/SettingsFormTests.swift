import Foundation
import Testing
@testable import SoloCore

private let shared = Task { try await realHelper().describe(.hitman) }

/// Answers each check only when told to, so replies can arrive out of order.
private actor SlowHelper: Helper {
    var checks: [(Settings, CheckedContinuation<[Problem], Never>)] = []
    func describe(_ game: GameKind) async throws -> Description { fatalError("unused") }
    func generate(_ s: Settings, game: GameKind, into: URL) async throws -> MadeGame { fatalError("unused") }
    func progress(of gameFile: URL, game: GameKind) async throws -> SoloCore.Progress { fatalError("unused") }
    func validate(_ s: Settings, game: GameKind) async throws -> [Problem] {
        await withCheckedContinuation { checks.append((s, $0)) }
    }
    func waitFor(_ n: Int) async { while checks.count < n { try? await Task.sleep(for: .milliseconds(10)) } }
    func answer(_ i: Int, _ message: String) {
        checks[i].1.resume(returning: message.isEmpty ? [] : [Problem(section: "Goal", message: message)])
    }
}

@MainActor struct SettingsFormTests {
    func form(last: Settings? = nil, helper: Helper? = nil, change: (inout Description) -> Void = { _ in }) async throws -> SettingsForm {
        var d = try await shared.value
        change(&d)
        return SettingsForm(game: .hitman, description: d, last: last, helper: helper ?? FakeHelper())
    }
    func settle(_ f: SettingsForm) async throws {
        let end = Date.now + 10
        while f.isChecking, .now < end { try await Task.sleep(for: .milliseconds(20)) }
    }

    @Test func everyDescribedOptionIsPlacedOnce() async throws {
        let f = try await form()
        #expect(f.unknownOptions.isEmpty)
        let placed = f.sections.flatMap { f.allFields(in: $0) }.map(\.id).filter { $0 != "name" }
        #expect(placed.count == Set(placed).count)
        #expect(Set(placed) == Set(try await shared.value.options.keys))
        #expect(f.allFields(in: .dlc).count == 14)
    }

    @Test func unknownOptionIsLeftAlone() async throws {
        let f = try await form { $0.options["brand_new"] = .init(kind: "toggle", default: .bool(true)) }
        #expect(f.unknownOptions == ["brand_new"])
        #expect(f.settings["brand_new"] == nil)
    }

    @Test func optionTheModRemovedIsHidden() async throws {
        let f = try await form { $0.options["include_eminem_items"] = nil }
        #expect(!f.fields(in: .dlc).contains { $0.id == "include_eminem_items" })
        #expect(f.settings["include_eminem_items"] == nil)
    }

    @Test(arguments: [
        ("level_completion", ["goal_mode", "goal_level", "goal_rating", "remove_goal_level_locations"]),
        ("contract_collection", ["goal_mode", "goal_required_contract_pieces", "goal_additional_contract_pieces"]),
        ("contract_collection_level_completion", ["goal_mode", "goal_required_contract_pieces", "goal_additional_contract_pieces",
                                                  "goal_level", "goal_rating", "remove_goal_level_locations"]),
        ("number_of_completions", ["goal_mode", "goal_amount", "goal_rating"]),
    ]) func goalFieldsFollowGoalMode(mode: String, expected: [String]) async throws {
        let f = try await form()
        f.settings["goal_mode"] = .string(mode)
        #expect(f.fields(in: .goal).map(\.id) == expected)
    }

    @Test func dependentFieldsHide() async throws {
        let f = try await form()
        #expect(f.fields(in: .missions).contains { $0.id == "max_number_of_targets" })
        f.settings["random_targets"] = .bool(false)
        f.settings["random_complications"] = .bool(false)
        #expect(!f.fields(in: .missions).contains { $0.id == "max_number_of_targets" })
        #expect(f.fields(in: .complications).map(\.id) == ["random_complications"])
    }

    @Test func startingChoicesAreTheIncludedMissions() async throws {
        let f = try await form()
        f.settings["missions"] = .list(["paris", "miami"])
        let field = try #require(f.fields(in: .missions).first { $0.id == "starting_location" })
        guard case .picker(let choices) = field.control else { Issue.record("not a picker"); return }
        #expect(choices.map(\.label) == ["Surprise me", "Paris", "Miami"])
    }

    @Test func itemPickersNeverOfferMissionsOrContractPieces() async throws {
        let f = try await form()
        #expect(!f.pickableItems.contains { $0.hasPrefix("Level - ") || $0 == "Contract Piece" })
        #expect(f.pickableItems.count > 500)
    }

    @Test func startsWithLastSettings() async throws {
        var last = try await shared.value.defaults
        last["game_difficulty"] = .string("casual")
        last["missions"] = .list(["paris", "berlin"])
        let f = try await form(last: last)
        #expect(f.settings == last)
    }

    @Test func resetRestoresDefaults() async throws {
        var last = try await shared.value.defaults
        last["goal_amount"] = .int(2)
        let f = try await form(last: last)
        f.name = "Mine"
        f.reset()
        #expect(f.settings == (try await shared.value.defaults))
        #expect(f.name == "Mine")
    }

    @Test func staleLastSettingsAreCleaned() async throws {
        let d = try await shared.value.defaults
        var last = d
        last["gone"] = .bool(true)
        last["game_difficulty"] = .string("impossible")
        last["goal_amount"] = .int(99)
        last["random_targets"] = .string("yes")
        last["missions"] = .list(["paris", "atlantis"])
        last["excluded_items"] = .list(["Not an item"])
        let f = try await form(last: last)
        var expected = d
        expected["missions"] = .list(["paris"])
        #expect(f.settings == expected)
    }

    @Test func problemsDisablePlay() async throws {
        let f = try await form(helper: realHelper())
        try await settle(f)
        #expect(f.canPlay)
        f.settings["goal_amount"] = .int(21)
        #expect(!f.canPlay)
        try await settle(f)
        #expect(f.problems == [Problem(section: "Goal", message: "You need 21 missions to win, but only 20 are included.")])
        #expect(!f.canPlay)
        f.settings["goal_amount"] = .int(10)
        try await settle(f)
        #expect(f.canPlay)
    }

    @Test func newestCheckWins() async throws {
        let slow = SlowHelper()
        let f = try await form(helper: slow)
        await slow.waitFor(1)
        f.settings["goal_amount"] = .int(21)
        await slow.waitFor(2)
        await slow.answer(1, "newest")
        try await settle(f)
        await slow.answer(0, "oldest")
        try await Task.sleep(for: .milliseconds(50))
        #expect(f.problems.map(\.message) == ["newest"])
    }

    @Test func summaries() async throws {
        let f = try await form()
        #expect(f.summary == "Professional · 20 missions · complete 10 to win")
        f.settings["goal_level"] = .string("paris")
        f.settings["goal_mode"] = .string("level_completion")
        #expect(f.summary == "Professional · 20 missions · finish Paris to win")
        f.settings["goal_mode"] = .string("contract_collection")
        #expect(f.summary == "Professional · 20 missions · collect 5 Contract Pieces to win")
        f.settings["goal_mode"] = .string("contract_collection_level_completion")
        #expect(f.summary == "Professional · 20 missions · collect 5 Contract Pieces, then finish Paris to win")
    }

    @Test func everyChoiceHasAPlainLabel() async throws {
        let f = try await form()
        f.settings["goal_mode"] = .string("contract_collection_level_completion")
        for section in f.sections {
            for field in f.allFields(in: section) {
                var labels = [field.label]
                switch field.control {
                case .picker(let c), .frequency(let c), .switches(let c), .set(let c): labels += c.map(\.label)
                default: break
                }
                #expect(!labels.contains { $0.contains("_") || $0.isEmpty }, "\(field.id): \(labels)")
            }
        }
    }
}
