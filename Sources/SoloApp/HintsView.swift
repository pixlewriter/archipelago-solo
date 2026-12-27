import SoloCore
import SwiftUI

/// What the player can afford, where to look, and what friends need.
struct HintsView: View {
    let model: AppModel
    let game: Game
    @State private var isChoosing = false
    private var board: HintBoard { model.hints }

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            if let s = board.state {
                points(s)
                if let notice = board.notice, !isChoosing { Text(notice).font(.callout).foregroundStyle(Color.warning) }
                if board.listFailed {
                    HStack {
                        Text("The list of items couldn't be loaded.").font(.callout).foregroundStyle(Color.warning)
                        Spacer(minLength: 0)
                        Button("Try again") { Task { await model.retryHintList() } }.buttonStyle(SoloButton())
                    }
                }
                ScrollView { lists(s) }.frame(maxHeight: .infinity)
            } else {
                Text(model.sequence.phase == .starting ? "Hints show up once your run is connected." : "Hints aren't connected right now.").foregroundStyle(Color.soft)
                if !game.isShared, model.sequence.phase == .playing {
                    Button("Try again") { Task { await model.restartHints() } }.buttonStyle(SoloButton())
                }
                Spacer(minLength: 0)
            }
        }
        .sheet(isPresented: $isChoosing) { HintPicker(model: model, game: game) }
        .onChange(of: board.notice) { if let n = board.notice { announce(n) } }
        .onChange(of: board.successes) {
            for h in (board.state?.toFind ?? []).filter(board.isNew) { announce("\(h.title(in: game.kind)): \(h.whereabouts(me: game.player))") }
        }
    }

    /// Said by VoiceOver, since the answer comes without a click.
    private func announce(_ words: String) { AccessibilityNotification.Announcement(words).post() }

    private func points(_ s: HintState) -> some View {
        VStack(alignment: .leading, spacing: 8) {
            HStack(alignment: .center, spacing: 10) {
                VStack(alignment: .leading, spacing: 1) {
                    Text(s.cost == 0 ? "Hints are free" : s.ready == 0 ? "No hints ready yet" : "\(s.ready) hint\(s.ready == 1 ? "" : "s") ready").font(.headline)
                    if s.cost > 0 {
                        Text("\(s.points) point\(s.points == 1 ? "" : "s") \u{00B7} \(s.cost) each").font(.callout).foregroundStyle(Color.soft).monospacedDigit()
                    }
                }.accessibilityElement(children: .combine)
                Spacer(minLength: 0)
                Button("Ask for a hint") { board.dismissNotice(); isChoosing = true }
                    .buttonStyle(SoloButton(main: true)).fixedSize().disabled(s.ready == 0 || board.list == nil)
            }
            GeometryReader { g in
                Capsule().fill(Color.white.opacity(0.12))
                    .overlay(alignment: .leading) { Capsule().fill(ItemKind.color("key")).frame(width: g.size.width * s.fraction) }
            }.frame(height: 5).accessibilityHidden(true)
            HStack(spacing: 10) {
                Text(explanation(s)).font(.callout).foregroundStyle(Color.soft)
                Spacer(minLength: 0)
                if !game.isShared, let now = s.percent {
                    Menu("Change price") { HintPriceChoices(now: now, total: s.total) { p in Task { await model.setHintPrice(game, to: p) } } }
                        .menuStyle(.borderlessButton).font(.callout).fixedSize()
                }
            }
        }
    }

    private func explanation(_ s: HintState) -> String {
        if s.cost == 0 { return "Ask for as many as you like." }
        if s.each <= 0 { return "Checks don't earn points in this run." }
        if s.ready == 0 { return "\(AppModel.checks(s.checksLeft, more: true)) until your next hint." }
        return "Every check earns \(s.each == 1 ? "a point" : "\(s.each) points")."
    }

    private func lists(_ s: HintState) -> some View {
        LazyVStack(alignment: .leading, spacing: 11) {
            heading("Where to look")
            if s.toFind.isEmpty { Text("Hints you ask for will show up here.").font(.callout).foregroundStyle(Color.soft) }
            ForEach(newestFirst(s.toFind), id: \.self) { h in
                ExplainedRow(model: model, name: h.item, kind: game.kind) { row(h, h.title(in: game.kind), h.whereabouts(me: game.player)) }.padding(board.isNew(h) ? 8 : 0)
                    .background(board.isNew(h) ? Color.white.opacity(0.08) : .clear, in: .rect(cornerRadius: 7))
            }
            if !s.friends.isEmpty {
                heading("Friends need these from you")
                ForEach(s.friends, id: \.self) { row($0, $0.task, "Has \($0.to)'s \($0.item)") }
            }
            if !s.found.isEmpty {
                heading("Found")
                ForEach(s.found, id: \.self) { h in
                    row(h, h.title(in: game.kind), h.mine ? h.whereabouts(me: game.player) : "Sent to \(h.to): \(h.task)").opacity(0.6)
                }
            }
        }.frame(maxWidth: .infinity, alignment: .leading)
    }

    private func newestFirst(_ l: [Hint]) -> [Hint] { l.filter(board.isNew) + l.filter { !board.isNew($0) } }

    private func heading(_ t: String) -> some View {
        Text(t).font(.callout.weight(.semibold)).foregroundStyle(Color.soft).padding(.top, 4).accessibilityAddTraits(.isHeader)
    }

    private func row(_ h: Hint, _ title: String, _ detail: String) -> some View {
        HStack(alignment: .top, spacing: 10) {
            Capsule().fill(ItemKind.color(h.kind)).frame(width: 3)
            VStack(alignment: .leading, spacing: 2) {
                Text(title).fontWeight(.semibold)
                Text(detail).font(.callout).foregroundStyle(Color.soft)
            }.frame(maxWidth: .infinity, alignment: .leading)
        }.fixedSize(horizontal: false, vertical: true).accessibilityElement(children: .combine)
    }
}

/// The prices to choose from, inside a menu.
struct HintPriceChoices: View {
    let now: Int
    let total: Int?
    let choose: (Int) -> Void

    var body: some View {
        Picker("Hint price", selection: Binding { now } set: { if $0 != now { choose($0) } }) {
            ForEach(HintPrice.offered(with: now), id: \.self) { Text(HintPrice.label($0, of: total)).tag($0) }
        }.pickerStyle(.inline).labelsHidden()
        Text("Hints you already have are counted at the new price.")
    }
}

/// Everything the player still needs, to choose one from.
struct HintPicker: View {
    let model: AppModel
    let game: Game
    @State var search = ""
    @State var group: String?
    @State var chosen: Int?
    @Environment(\.dismiss) private var dismiss
    private var board: HintBoard { model.hints }

    private var shown: [HintItem] {
        guard let l = board.list, let s = board.state else { return [] }
        return l.shown(search, group: group, state: s, game: game.kind)
    }
    /// What is asked for is always on screen.
    private var item: HintItem? { shown.first { $0.id == chosen } }

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text("What are you looking for?").font(.title2.bold()).accessibilityAddTraits(.isHeader)
            TextField("Search items", text: $search).textFieldStyle(.roundedBorder)
            if let l = board.list, let s = board.state, case let groups = l.groups(state: s), groups.count > 1 {
                Flow {
                    chip("All", nil)
                    ForEach(groups, id: \.self) { chip($0, $0) }
                }
            }
            List(shown, selection: $chosen) { i in
                HStack {
                    Text(i.title(in: game.kind))
                    Spacer()
                    if let s = board.state, s.openHints(i) > 0 { Text("Hint ready").foregroundStyle(ItemKind.color("key")) }
                    Text(i.group).foregroundStyle(Color.soft)
                }.padding(.vertical, 3).accessibilityElement(children: .combine)
            }
            .overlay { if shown.isEmpty { Text(board.state == nil ? "Hints aren't connected right now." : "No item you still need matches that.").foregroundStyle(Color.soft) } }
            if let item, let about = model.guide?[item.name] {
                Text(about.text).fixedSize(horizontal: false, vertical: true)
            }
            if board.list?.known == false {
                Text("Some of these may not be in this run. Asking for one that isn't uses no points.").font(.callout).foregroundStyle(Color.soft)
            }
            HStack(spacing: 10) {
                Text(board.notice ?? price).foregroundStyle(board.notice == nil ? Color.soft : Color.warning).fixedSize(horizontal: false, vertical: true)
                Spacer()
                Button("Cancel") { dismiss() }.buttonStyle(SoloButton()).keyboardShortcut(.cancelAction)
                Button(board.asking == nil ? "Get hint" : "Asking…") {
                    if let item { Task { await model.askHint(item) } }
                }.buttonStyle(SoloButton(main: true)).keyboardShortcut(.defaultAction).disabled(!canAsk)
            }
        }
        .padding(22).frame(width: 560, height: 580).background(Color.page).tint(.hitmanRed).preferredColorScheme(.dark)
        .onChange(of: board.successes) { dismiss() }
        .onChange(of: chosen) { board.dismissNotice() }
    }

    private var canAsk: Bool {
        guard let item, let s = board.state, board.asking == nil else { return false }
        return s.ready > 0 && !s.isWaiting(item)
    }

    private var price: String {
        guard let s = board.state else { return "" }
        guard let item else { return "Choose an item you still need." }
        if s.isWaiting(item) { return "You already have a hint for this." }
        if s.ready == 0 { return "You need \(s.cost - s.points) more points." }
        return s.cost == 0 ? "Hints are free in this run." : "Uses \(s.cost) of your \(s.points) points."
    }

    private func chip(_ title: String, _ value: String?) -> some View {
        Toggle(title, isOn: Binding { group == value } set: { _ in group = value }).toggleStyle(Chip())
    }
}
