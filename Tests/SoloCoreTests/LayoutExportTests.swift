import Foundation
import Testing
@testable import SoloCore

/// The Windows app reads its settings screens from shared/layouts.json, so both apps say the same.
struct LayoutExportTests {
    private struct Exported: Encodable {
        struct Row: Encodable { let id, label: String; let help: String? }
        struct Section: Encodable { let id: String; let note: String?; let rows: [Row] }
        let title, letter, tagline, afterServerStops, resetHelp: String
        let parts: [String]
        let hasMore: Bool
        let sections: [Section]
        let labels: [String: String]
        let optionLabels: [String: [String: String]]
        init(_ d: GameDefinition) {
            title = d.title; letter = d.letter; tagline = d.tagline; afterServerStops = d.afterServerStops
            parts = d.parts.map { "\($0)" }; resetHelp = d.layout.resetHelp; hasMore = d.layout.hasMore
            sections = d.layout.sections.map { s in
                Section(id: s.id.rawValue, note: s.note, rows: s.rows.map { Row(id: $0.id, label: $0.label, help: $0.help) })
            }
            labels = d.layout.labels; optionLabels = d.layout.optionLabels
        }
    }

    /// After changing a settings screen, run this once with UPDATE_LAYOUTS=1.
    @Test func sharedLayoutsMatchTheApp() throws {
        let e = JSONEncoder()
        e.outputFormatting = [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]
        let all = Dictionary(uniqueKeysWithValues: GameKind.allCases.map { ($0.rawValue, Exported(.of($0))) })
        let now = String(decoding: try e.encode(all), as: UTF8.self) + "\n"
        let file = projectRoot.appending(path: "shared/layouts.json")
        if ProcessInfo.processInfo.environment["UPDATE_LAYOUTS"] != nil {
            try FileManager.default.createDirectory(at: file.deletingLastPathComponent(), withIntermediateDirectories: true)
            try now.write(to: file, atomically: true, encoding: .utf8)
        }
        #expect((try? String(contentsOf: file, encoding: .utf8)) == now, "Run once with UPDATE_LAYOUTS=1.")
    }
}
