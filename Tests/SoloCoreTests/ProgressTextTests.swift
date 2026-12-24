import Testing
@testable import SoloCore

struct ProgressTextTests {
    @Test(arguments: [
        ("number_of_completions", 4, 10, false, "4 of 10 missions"),
        ("number_of_completions", 0, 1, false, "0 of 1 mission"),
        ("contract_collection", 2, 5, false, "2 of 5 Contract Pieces"),
        ("contract_collection_level_completion", 2, 5, false, "2 of 5 Contract Pieces"),
        ("contract_collection_level_completion", 5, 5, false, "Final mission not finished"),
        ("level_completion", 0, 1, false, "Final mission not finished"),
        ("number_of_completions", 10, 10, true, "Complete"),
    ]) func text(mode: String, done: Int, needed: Int, complete: Bool, expected: String) {
        #expect(Progress(goalMode: mode, done: done, needed: needed, complete: complete, difficulty: "casual", checks: 0).text == expected)
    }
    @Test func fractionIsFullWhenComplete() {
        #expect(Progress(goalMode: "level_completion", done: 1, needed: 1, complete: true, difficulty: "", checks: 0).fraction == 1)
        #expect(Progress(goalMode: "number_of_completions", done: 1, needed: 4, complete: false, difficulty: "", checks: 0).fraction == 0.25)
    }
}
