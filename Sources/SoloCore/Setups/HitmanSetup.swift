import Foundation

public struct HitmanSetup: GameSetup {
    static let program = "Hitman WOA.app/Contents/MacOS/Hitman WOA"
    /// Files that must exist, and what to say when one doesn't.
    let needs: [(URL, String)]

    public func missing() -> String? { needs.first { !FileManager.default.fileExists(atPath: $0.0.path) }?.1 }
    public func open(_ r: Run) -> OpenCommand {
        OpenCommand(program: "/usr/bin/open", arguments: ["steam://rungameid/1659040"], folder: URL(filePath: "/"), handsOver: true)
    }
    public func matches(path: String, command: String) -> Bool { path.hasSuffix(Self.program) }
}
