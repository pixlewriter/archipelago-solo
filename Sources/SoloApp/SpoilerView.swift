import SoloCore
import SwiftUI

/// A run's spoiler log: what every place gives, an order that finishes the run, and its settings.
struct SpoilerView: View {
    @Bindable var model: AppModel
    let game: Game
    let log: SpoilerLog
    @State var tab = "Places"
    @State private var search = ""
    @State private var onlyLeft = false
    @State private var onlyKey = false

    private var tabs: [String] {
        ["Places"] + (log.steps.isEmpty ? [] : ["Walkthrough"]) + log.more.map(\.title) + (log.settings.isEmpty ? [] : ["Settings"])
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            HStack(alignment: .top) {
                VStack(alignment: .leading, spacing: 3) {
                    Text("Spoiler log").font(.title.bold()).accessibilityAddTraits(.isHeader)
                    Text(game.name).foregroundStyle(Color.soft).lineLimit(1)
                }
                Spacer()
                Button("Open as text") { model.showSpoilerText(game) }.buttonStyle(SoloButton())
                Button("Back") { model.screen = .start }.buttonStyle(SoloButton()).keyboardShortcut(.cancelAction)
            }
            HStack(spacing: 7) {
                ForEach(tabs, id: \.self) { t in
                    Button { tab = t } label: {
                        Text(t).fontWeight(.medium).padding(.horizontal, 13).padding(.vertical, 6)
                            .background(t == tab ? Color.hitmanRed : Color.white.opacity(0.1), in: .capsule)
                    }.buttonStyle(FocusRing()).accessibilityAddTraits(t == tab ? .isSelected : [])
                }
            }
            switch tab {
            case "Places": places
            case "Walkthrough": walkthrough
            case "Settings": settings
            default: part
            }
        }
        .padding(26).frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
    }

    private var places: some View {
        let shown = log.places(matching: search, onlyLeft: onlyLeft, onlyKey: onlyKey, in: game.kind)
        return VStack(alignment: .leading, spacing: 12) {
            HStack(spacing: 18) {
                TextField("Search places and items", text: $search).textFieldStyle(.roundedBorder).frame(maxWidth: 300)
                Toggle("Not found yet", isOn: $onlyLeft).toggleStyle(.checkbox)
                Toggle("Key items", isOn: $onlyKey).toggleStyle(.checkbox)
                Spacer()
                Text(shown.count == log.places.count ? "\(shown.count) places" : "\(shown.count) of \(log.places.count)")
                    .foregroundStyle(Color.soft).monospacedDigit()
            }
            if shown.isEmpty {
                Text("Nothing matches.").foregroundStyle(Color.soft).frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                list { ForEach(shown, id: \.place) { p in row(p.log, found: p.found) } }
            }
        }
    }

    private var walkthrough: some View {
        list {
            Text("One order that finishes this run. Yours can be different.").foregroundStyle(Color.soft)
            ForEach(Array(log.steps.enumerated()), id: \.offset) { n, step in
                // One view per step: rows numbered from 0 in every step would be mistaken for each other.
                VStack(alignment: .leading, spacing: 9) {
                    Text(n == 0 && startsWithItems ? "You start with" : "Step \(n + (startsWithItems ? 0 : 1))")
                        .font(.headline).padding(.top, 10).accessibilityAddTraits(.isHeader)
                    ForEach(Array(step.enumerated()), id: \.offset) { row($0.element.log, found: found[$0.element.place]) }
                }
            }
        }
    }

    private var startsWithItems: Bool { log.steps.first?.allSatisfy { $0.place.isEmpty } ?? false }
    /// Some steps, such as beating a boss, aren't places that are checked.
    private var found: [String: Bool] { Dictionary(log.places.map { ($0.place, $0.found) }) { a, _ in a } }

    private var settings: some View {
        list {
            ForEach(Array(log.settings.enumerated()), id: \.offset) { _, s in
                HStack(alignment: .firstTextBaseline, spacing: 18) {
                    Text(s.name).foregroundStyle(Color.soft).frame(width: 270, alignment: .leading)
                    Text(s.value).frame(maxWidth: .infinity, alignment: .leading)
                }.accessibilityElement(children: .combine)
                Divider().overlay(Color.line)
            }
        }
    }

    private var part: some View {
        list {
            ForEach(Array((log.more.first { $0.title == tab }?.lines ?? []).enumerated()), id: \.offset) { _, line in
                if line.hasPrefix("\t") {
                    Text(line.trimmingCharacters(in: .whitespaces)).padding(.leading, 18)
                } else {
                    Text(line.hasSuffix(":") ? String(line.dropLast()) : line).font(.headline).padding(.top, 10)
                }
            }
        }
    }

    private func list(@ViewBuilder _ content: () -> some View) -> some View {
        ScrollView {
            LazyVStack(alignment: .leading, spacing: 9, content: content).frame(maxWidth: .infinity, alignment: .leading).padding(16)
        }
        .textSelection(.enabled)
        .background(Color.panel, in: .rect(cornerRadius: 9))
    }

    /// The place on the left and what it gives on the right.
    private func row(_ i: LogItem, found: Bool?) -> some View {
        HStack(alignment: .firstTextBaseline, spacing: 10) {
            if !i.source.isEmpty {
                Image(systemName: found == true ? "checkmark.circle.fill" : "circle")
                    .foregroundStyle(found == true ? Color.good : Color.soft.opacity(0.5)).opacity(found == nil ? 0 : 1)
                    .accessibilityLabel(found == true ? "Found" : "Not found yet").accessibilityHidden(found == nil)
                Text(i.origin(in: game.kind)).foregroundStyle(Color.soft).frame(maxWidth: .infinity, alignment: .leading)
            }
            Capsule().fill(ItemKind.color(i.kind)).frame(width: 3, height: 14)
            ItemTitle(item: i, game: game.kind).frame(maxWidth: .infinity, alignment: .leading)
        }.accessibilityElement(children: .combine)
    }
}
