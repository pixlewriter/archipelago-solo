import Foundation
import Testing
@testable import SoloCore

private func hint(_ id: Int, _ item: String = "Lockpick", at place: String = "Barn", from: String = "Robin", mine: Bool = true, found: Bool = false) -> Hint {
    Hint(id: id, item: item, place: place, from: from, to: mine ? "Robin" : "Sam", mine: mine, found: found, kind: "key")
}
private func state(points: Int = 64, cost: Int = 20, each: Int = 1, have: [String: Int] = [:], _ list: Hint...) -> HintState {
    HintState(points: points, cost: cost, each: each, have: have, list: list)
}
private func line(_ s: HintState) -> String { "{\"hints\": \(String(decoding: try! JSONEncoder().encode(s), as: UTF8.self))}\n" }
private let lockpick = HintItem(id: 5, name: "Tool - Lockpick", group: "Gear", count: 1)

@Suite struct HintStateTests {
    @Test(arguments: [(64, 20, 1, 3, 0), (19, 20, 1, 0, 1), (0, 37, 1, 0, 37), (5, 20, 4, 0, 4), (20, 20, 1, 1, 0), (0, 0, 1, 1, 0), (0, 10, 0, 0, 0)])
    func readyAndLeft(points: Int, cost: Int, each: Int, ready: Int, left: Int) {
        let s = state(points: points, cost: cost, each: each)
        #expect(s.ready == ready && s.checksLeft == left)
    }

    @Test func theBarStaysWithinItsEnds() {
        #expect(state(points: 10).fraction == 0.5 && state(points: 90).fraction == 1 && state(points: 0, cost: 0).fraction == 1 && state(points: -3).fraction == 0)
    }

    @Test func hintsAreSorted() {
        let s = state(hint(1), hint(2, found: true), hint(3, mine: false), hint(4, mine: false, found: true))
        #expect(s.toFind.map(\.id) == [1] && s.friends.map(\.id) == [3] && s.found.map(\.id) == [2, 4])
    }

    @Test func wordsReadNaturally() {
        #expect(hint(1, "Level - Berlin", at: "Itempickup - Crowbar").title(in: .hitman) == "New mission: Berlin")
        #expect(hint(1, at: "Itempickup - Crowbar").whereabouts(me: "Robin") == "Pick up: Crowbar")
        #expect(hint(1, at: "Itempickup - Crowbar", from: "Sam").whereabouts(me: "Robin") == "Sam's game: Pick up: Crowbar")
        #expect(hint(1, at: "Disguise - Chef").whereabouts(me: "Robin") == "Wear disguise: Chef")
        #expect(hint(1, "Level - Berlin", at: "Shop Item 5", mine: false).title(in: .hitman) == "Level - Berlin")
    }
}

@Suite struct HintListTests {
    let list = HintList(items: [HintItem(id: 1, name: "Level - Berlin", group: "Missions", count: 1), lockpick,
                                HintItem(id: 6, name: "Tool - Café key", group: "Gear", count: 2), HintItem(id: 7, name: "Suit - Red", group: "Outfits", count: 1)], known: true)
    private func shown(_ search: String = "", _ group: String? = nil, _ s: HintState = state()) -> [Int] { list.shown(search, group: group, state: s, game: .hitman).map(\.id) }

    @Test func receivedItemsAreHidden() {
        #expect(shown("", nil, state(have: ["5": 1, "6": 1])) == [6, 1, 7])
        #expect(shown("", nil, state(have: ["6": 2])) == [5, 1, 7])
    }

    @Test func searching() {
        #expect(shown("cafe") == [6] && shown("BERLIN") == [1] && shown("new mission") == [1] && shown(" lock ") == [5] && shown("zzz") == [])
        #expect(shown("", "Gear") == [6, 5] && shown("berlin", "Gear") == [])
    }

    @Test func groupsWithNothingLeftAreHidden() {
        #expect(list.groups(state: state(have: ["7": 1])) == ["Gear", "Missions"])
    }

    @Test func aHintedItemWaitsUnlessMoreCopiesAreLeft() {
        let two = list.items[2]
        #expect(state(hint(5)).isWaiting(lockpick) && !state(hint(5, found: true)).isWaiting(lockpick) && !state(hint(5, mine: false)).isWaiting(lockpick))
        #expect(!state(hint(6)).isWaiting(two) && state(hint(6), hint(6, at: "Well")).isWaiting(two))
        #expect(state(have: ["6": 1], hint(6)).isWaiting(two))
    }

    @Test func anUnknownNumberOfCopiesStaysListed() {
        let some = HintItem(id: 5, name: "Mime", group: "Jokers", count: nil), l = HintList(items: [some], known: false)
        let s = state(have: ["5": 3], hint(5))
        #expect(l.shown("", group: nil, state: s, game: .balatro) == [some] && !s.isWaiting(some) && s.openHints(some) == 1)
    }
}

@MainActor @Suite struct HintBoardTests {
    let board = HintBoard()
    let start = Date(timeIntervalSince1970: 1000)

    @Test func theLastStateWins() {
        board.read(line(state(points: 1)) + "Traceback nonsense\n" + line(state(points: 2)) + "{\"hints\": {\"poi", now: start)
        #expect(board.state?.points == 2)
        board.read(line(state(points: 2)) + "{\"hints\": null}\n", now: start)
        #expect(board.state == nil)
    }

    @Test func aNewHintIsShown() async {
        let before = line(state(hint(5, at: "Barn")))
        board.read(before, now: start)
        await board.ask(lockpick, now: start) { true }
        #expect(board.asking == lockpick)
        board.read(before, now: start)
        #expect(board.asking == lockpick)
        board.read(before + line(state(points: 44, hint(5, at: "Barn"), hint(5, at: "Well"))) + "{\"asked\": 5, \"answer\": \"new\"}\n", now: start)
        #expect(board.asking == nil && board.notice == nil && board.successes == 1)
        #expect(board.state?.toFind.filter(board.isNew).map(\.place) == ["Well"])
    }

    @Test(arguments: [("already", "You already have a hint for this, and there are no more to find. No points were used."), ("busy", "Still waiting for the answer to your last request. Try again in a moment."),
                      ("nothing", "That item isn't left to find in this run. No points were used."), ("poor", "You need 1 more point."),
                      ("away", "Not connected right now. No points were used."), ("dropped", "The connection dropped. Check your hints before asking again.")])
    func otherAnswersAreExplained(answer: String, words: String) async {
        board.read(line(state(points: 19)), now: start)
        await board.ask(lockpick, now: start) { true }
        board.read(line(state(points: 19)) + "{\"asked\": 5, \"answer\": \"\(answer)\"}\n", now: start)
        #expect(board.asking == nil && board.notice == words && board.successes == 0)
    }

    @Test func anOldAnswerIsNotThisOne() async {
        let old = line(state()) + "{\"asked\": 5, \"answer\": \"nothing\"}\n"
        board.read(old, now: start)
        #expect(board.notice == nil)
        await board.ask(lockpick, now: start) { true }
        board.read(old, now: start)
        #expect(board.asking == lockpick && board.notice == nil)
    }

    @Test func aLateAnswerToAnEarlierRequestIsNotThisOne() async {
        let before = line(state())
        board.read(before, now: start)
        await board.ask(HintItem(id: 6, name: "x", group: "Gear", count: 1), now: start) { true }
        board.read(before, now: start + 16)
        await board.ask(lockpick, now: start + 17) { true }
        board.read(before + "{\"asked\": 6, \"answer\": \"new\"}\n", now: start + 18)
        #expect(board.asking == lockpick && board.successes == 0)
        board.read(before + "{\"asked\": 6, \"answer\": \"new\"}\n{\"asked\": 5, \"answer\": \"nothing\"}\n", now: start + 19)
        #expect(board.asking == nil && board.notice?.contains("isn't left") == true)
    }

    @Test func aListThatCannotBeLoadedIsSaid() {
        board.setList(nil)
        #expect(board.listFailed)
        board.setList(HintList(items: [lockpick], known: true))
        #expect(!board.listFailed)
        board.setList(nil)
        #expect(!board.listFailed && board.list != nil)
    }

    @Test func nowhereToSendIt() async {
        board.read(line(state()), now: start)
        await board.ask(lockpick, now: start) { false }
        #expect(board.asking == nil && board.notice == "Not connected right now. No points were used.")
    }

    @Test func onlyOneAtATime() async {
        board.read(line(state()), now: start)
        await board.ask(lockpick, now: start) { true }
        var sent = false
        await board.ask(HintItem(id: 6, name: "x", group: "Gear", count: 1), now: start) { sent = true; return true }
        #expect(!sent && board.asking == lockpick)
    }

    @Test func aMissingAnswerEndsTheWait() async {
        board.read(line(state()), now: start)
        await board.ask(lockpick, now: start) { true }
        board.read(line(state()), now: start + 14)
        #expect(board.asking != nil)
        board.read(line(state()), now: start + 16)
        #expect(board.asking == nil && board.notice == "The connection dropped. Check your hints before asking again.")
    }

    @Test func aLogThatStartedOverEndsTheWait() async {
        board.read("{\"asked\": 1, \"answer\": \"new\"}\n" + line(state()), now: start)
        await board.ask(lockpick, now: start) { true }
        board.read("", now: start)
        #expect(board.asking == nil && board.notice == "The connection dropped. Check your hints before asking again.")
    }

    @Test func clearing() async {
        board.read(line(state()), now: start)
        board.setList(HintList(items: [lockpick], known: true))
        await board.ask(lockpick, now: start) { true }
        board.clear()
        #expect(board.state == nil && board.list == nil && board.asking == nil && board.notice == nil)
    }
}

@Suite struct HintItemsTests {
    /// The real helper, asked the way the app does.
    @Test func aJoinedRunListsTheWholeGame() async throws {
        let helper = HelperClient(python: URL(filePath: python), script: projectRoot.appending(path: "helper/solo_helper.py"))
        let l = try await helper.hintItems(in: nil, game: .terraria, slot: 1)
        #expect(!l.known && l.items.contains { $0.name == "Post-Skeletron" && $0.group == "Bosses" && $0.count == nil })
    }
}
