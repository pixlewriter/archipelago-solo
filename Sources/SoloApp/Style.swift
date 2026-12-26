import SoloCore
import SwiftUI

extension Color {
    static let hitmanRed = Color(red: 0.80, green: 0.13, blue: 0.16)
    static let page = Color(red: 0.08, green: 0.08, blue: 0.09)
    static let panel = Color(red: 0.13, green: 0.13, blue: 0.145)
    static let line = Color.white.opacity(0.1)
    static let good = Color(red: 0.35, green: 0.82, blue: 0.5)
    static let warning = Color(red: 1, green: 0.6, blue: 0.58)
    static let soft = Color(red: 0.70, green: 0.70, blue: 0.73)
}

/// The game's picture from Steam. A plain symbol stands in when Steam has none on this Mac,
/// and for a friend's game that isn't one of the app's (`kind` is nil).
struct GamePicture: View {
    enum Size {
        case large, small
        var width: CGFloat { self == .large ? 128 : 64 }
        var height: CGFloat { self == .large ? 60 : 30 }
    }
    let kind: GameKind?
    var size = Size.large
    @MainActor private static var loaded: [GameKind: NSImage] = [:]
    /// Sample screens can point at an empty folder to show the symbols.
    private static let cache = Demo.isOn ? ProcessInfo.processInfo.environment["SOLO_ART"].map { URL(filePath: $0) } ?? GameArt.steamCache
                                         : GameArt.steamCache
    private var image: NSImage? {
        guard let kind else { return nil }
        if let i = Self.loaded[kind] { return i }
        let i = GameArt.header(kind, in: Self.cache).flatMap { NSImage(contentsOf: $0) }
        Self.loaded[kind] = i
        return i
    }
    var body: some View {
        Group {
            if let image {
                Image(nsImage: image).resizable().interpolation(.high).aspectRatio(contentMode: .fill)
            } else {
                Image(systemName: "gamecontroller.fill").font(size == .large ? .title2 : .callout).foregroundStyle(Color.soft)
                    .frame(width: size.width, height: size.height).background(Color.white.opacity(0.07))
            }
        }
        .frame(width: size.width, height: size.height)
        .clipShape(.rect(cornerRadius: size == .large ? 7 : 4)).accessibilityHidden(true)
    }
}

struct SoloButton: ButtonStyle {
    var main = false
    @Environment(\.isEnabled) private var enabled
    @Environment(\.isFocused) private var focused
    func makeBody(configuration c: Configuration) -> some View {
        c.label
            .font(.body.weight(.semibold))
            .foregroundStyle(.white.opacity(enabled ? 1 : 0.45))
            .padding(.horizontal, main ? 20 : 14).padding(.vertical, 7)
            .background(main ? Color.hitmanRed.opacity(enabled ? 1 : 0.35) : Color.white.opacity(enabled ? 0.14 : 0.06),
                        in: .rect(cornerRadius: 7))
            .overlay(RoundedRectangle(cornerRadius: 7).stroke(.white.opacity(focused ? 0.8 : 0), lineWidth: 2))
            .brightness(c.isPressed ? -0.1 : 0)
            .contentShape(.rect)
    }
}

/// Lays chips out in rows, wrapping like text.
struct Flow: Layout {
    var gap: CGFloat = 7
    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let rows = arrange(subviews, width: proposal.width ?? .infinity)
        return CGSize(width: proposal.width ?? rows.map(\.x).max() ?? 0, height: rows.last.map { $0.y + $0.height } ?? 0)
    }
    func placeSubviews(in b: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        for (s, r) in zip(subviews, arrange(subviews, width: b.width)) {
            s.place(at: CGPoint(x: b.minX + r.x, y: b.minY + r.y), proposal: .unspecified)
        }
    }
    private func arrange(_ subviews: Subviews, width: CGFloat) -> [(x: CGFloat, y: CGFloat, height: CGFloat)] {
        var x: CGFloat = 0, y: CGFloat = 0, row: CGFloat = 0
        return subviews.map { s in
            let size = s.sizeThatFits(.unspecified)
            if x > 0, x + size.width > width { x = 0; y += row + gap; row = 0 }
            defer { x += size.width + gap; row = max(row, size.height) }
            return (x, y, size.height)
        }
    }
}

/// Stays red when the window isn't in front, so on and off are always easy to tell apart.
struct RedSwitch: ToggleStyle {
    func makeBody(configuration c: Configuration) -> some View {
        Button { c.isOn.toggle() } label: {
            Capsule().fill(c.isOn ? Color.hitmanRed : Color.white.opacity(0.22)).frame(width: 38, height: 22)
                .overlay(alignment: c.isOn ? .trailing : .leading) { Circle().fill(.white).padding(2) }
                .animation(.easeOut(duration: 0.12), value: c.isOn)
        }
        .buttonStyle(FocusRing())
        .accessibilityRepresentation { Toggle(isOn: c.$isOn) { c.label } }
    }
}

/// One of a row of choices.
struct Chip: ToggleStyle {
    func makeBody(configuration c: Configuration) -> some View {
        Button { c.isOn = true } label: {
            c.label.font(.callout.weight(.medium)).foregroundStyle(c.isOn ? Color.black : .white)
                .padding(.horizontal, 11).padding(.vertical, 4).background(c.isOn ? Color.white.opacity(0.92) : .white.opacity(0.13), in: .capsule)
        }
        .buttonStyle(FocusRing())
        .accessibilityAddTraits(c.isOn ? .isSelected : [])
    }
}

struct FocusRing: ButtonStyle {
    @Environment(\.isFocused) private var focused
    func makeBody(configuration c: Configuration) -> some View {
        c.label.padding(2).overlay(Capsule().stroke(.white.opacity(focused ? 0.8 : 0), lineWidth: 2)).contentShape(.rect)
    }
}

struct RedBar: View {
    let value: Double
    var body: some View {
        GeometryReader { g in
            Capsule().fill(Color.white.opacity(0.16))
                .overlay(alignment: .leading) { Capsule().fill(Color.hitmanRed).frame(width: g.size.width * min(max(value, 0), 1)) }
        }
        .frame(height: 6).accessibilityHidden(true)
    }
}

/// How key items, useful items and traps are marked everywhere.
enum ItemKind {
    static func word(_ kind: String) -> String? {
        switch kind {
        case "key": "Key item"
        case "useful": "Useful"
        case "trap": "Trap"
        default: nil
        }
    }

    static func color(_ kind: String) -> Color {
        switch kind {
        case "key": Color(red: 0.95, green: 0.76, blue: 0.35)
        case "useful": Color(red: 0.45, green: 0.70, blue: 0.98)
        case "trap": Color(red: 1, green: 0.6, blue: 0.58)
        default: Color.white.opacity(0.25)
        }
    }
}

struct ItemTitle: View {
    let item: LogItem
    let game: GameKind
    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: 6) {
            Text(item.title(in: game)).fontWeight(.semibold)
            if let word = ItemKind.word(item.kind) { Text(word).font(.caption).foregroundStyle(ItemKind.color(item.kind)).fixedSize() }
        }
    }
}
