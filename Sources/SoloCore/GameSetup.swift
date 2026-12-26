import Foundation

/// A program to run, with its own settings.
public struct OpenCommand: Equatable, Sendable {
    public var program: String
    public var arguments: [String] = []
    public var environment: [String: String] = [:]
    public var folder: URL
    /// True when the program only asks Steam to open the game, then ends.
    public var handsOver = false
}

/// How one game is found, prepared and opened on this Mac.
public protocol GameSetup: Sendable {
    /// What still has to be installed, in one line, or nil when the game is ready.
    func missing() -> String?
    /// Called with the server running, before the game opens.
    func prepare(_ r: Run, port: Int) throws
    func open(_ r: Run) -> OpenCommand
    /// Whether a running program is this game.
    func matches(path: String, command: String) -> Bool
    /// Called after the game has closed and everything else has stopped.
    func afterClose(_ r: Run) throws
}

public extension GameSetup {
    func prepare(_ r: Run, port: Int) throws {}
    func afterClose(_ r: Run) throws {}
}
