import Foundation
import Observation

/// Who plays, in a run that is about to be created.
@MainActor @Observable public final class SharedSetup {
    /// One friend's settings file. It can hold more than one player.
    public struct Friend: Identifiable, Equatable, Sendable {
        public let id = UUID()
        public let file: URL
        public let players: [RoomLookup.Player]
    }

    public var withFriends = false { didSet { refusal = nil } }
    /// Never filled in from the computer's account.
    public var name: String
    public var sharedDeaths = false
    public private(set) var friends: [Friend] = []
    /// Why the last file wasn't added.
    public private(set) var refusal: String?
    public let canShareDeaths: Bool
    private let helper: Helper

    init(name: String, canShareDeaths: Bool, helper: Helper) {
        self.name = name; self.canShareDeaths = canShareDeaths; self.helper = helper
    }

    private var ownName: String { name.trimmingCharacters(in: .whitespacesAndNewlines) }
    public var player: OwnPlayer { OwnPlayer(name: ownName, sharedDeaths: canShareDeaths && sharedDeaths) }
    public var count: Int { 1 + friends.reduce(0) { $0 + $1.players.count } }

    public var nameProblem: String? {
        if ownName.isEmpty { return "Type your player name." }
        if ownName.contains(where: "{}%".contains) { return "Names can't have { } or % in them." }
        if ownName.unicodeScalars.count > 16 { return "Names can have up to 16 characters." }
        if let same = friends.flatMap(\.players).first(where: { Self.same($0.name, ownName) }) { return "Two players are called \(same.name)." }
        return nil
    }

    /// Why the room can't be created yet.
    public var problem: String? { nameProblem ?? (friends.isEmpty ? "Add at least one friend's settings file." : nil) }

    public func add(_ file: URL) async {
        do {
            let players = try await helper.players(in: file)
            let here = friends.flatMap(\.players).map(\.name) + (ownName.isEmpty ? [] : [ownName])
            for (n, p) in players.enumerated() where (here + players[..<n].map(\.name)).contains(where: { Self.same($0, p.name) }) {
                refusal = "Someone called \(p.name) is already in this game."
                return
            }
            friends.append(Friend(file: file, players: players))
            refusal = nil
        } catch { refusal = error.localizedDescription }
    }

    public func remove(_ f: Friend) { friends.removeAll { $0.id == f.id }; refusal = nil }

    private static func same(_ a: String, _ b: String) -> Bool { a.compare(b, options: .caseInsensitive) == .orderedSame }
}
