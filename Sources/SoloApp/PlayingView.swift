import SoloCore
import SwiftUI

struct PlayingView: View {
    @Bindable var model: AppModel
    @State var showsHints = false
    private var sequence: LaunchSequence { model.sequence }

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            VStack(alignment: .leading, spacing: 6) {
                Text(sequence.game?.name ?? "").font(.title.bold()).lineLimit(2).accessibilityAddTraits(.isHeader)
                Text(headline).foregroundStyle(Color.soft)
            }.padding(.bottom, 18)
            HStack(alignment: .top, spacing: 26) {
                ScrollView { status }.frame(maxWidth: .infinity)
                VStack(alignment: .leading, spacing: 12) {
                    Picker("Items", selection: $showsHints) {
                        Text("Received").tag(false)
                        Text("Hints").tag(true)
                    }.pickerStyle(.segmented).labelsHidden()
                    if showsHints, let g = sequence.game { HintsView(model: model, game: g) }
                    else { ItemLogView(model: model, items: model.feed.items, game: sequence.definition.kind) }
                }
                .padding(14).frame(width: 340).frame(maxHeight: .infinity, alignment: .top)
                .background(Color.panel, in: .rect(cornerRadius: 9))
            }.frame(maxHeight: .infinity)
            HStack {
                Text("Progress saves automatically.").foregroundStyle(Color.soft)
                Spacer()
                Button("Item guide") { if let g = sequence.game { Task { await model.openGuide(g.kind, run: g) } } }.buttonStyle(SoloButton())
                Button(sequence.phase == .stopping ? "Saving…" : "Save and stop") { Task { _ = await model.saveAndStop() } }
                    .buttonStyle(SoloButton()).disabled(sequence.phase != .playing)
            }.padding(.top, 14)
        }
        .padding(26)
        .task {
            while !Task.isCancelled {
                await model.updatePlayingProgress()
                try? await Task.sleep(for: .seconds(15))
            }
        }
    }

    private var status: some View {
        VStack(alignment: .leading, spacing: 0) {
            ForEach(sequence.definition.parts, id: \.self) { p in
                row(p)
                Divider().overlay(Color.line)
            }
            HStack {
                Text("Archipelago connection")
                Spacer()
                Circle().fill(model.feed.connected ? Color.good : Color.soft.opacity(0.6)).frame(width: 8, height: 8).accessibilityHidden(true)
                Text(model.feed.connected ? "Connected" : "Not connected").foregroundStyle(model.feed.connected ? Color.good : Color.soft)
            }.padding(.vertical, 12).accessibilityElement(children: .combine)
            if !sequence.steps.isEmpty {
                VStack(alignment: .leading, spacing: 9) {
                    Text("In the game").font(.headline).accessibilityAddTraits(.isHeader)
                    ForEach(sequence.steps, id: \.text) { step in
                        HStack(spacing: 12) {
                            Text(step.text).fixedSize(horizontal: false, vertical: true)
                            Spacer(minLength: 0)
                            if let text = step.copy { CopyButton(text: text) }
                        }
                    }
                }
                .padding(14).background(Color.panel, in: .rect(cornerRadius: 9)).padding(.top, 4)
            }
            if let g = sequence.game, let s = model.shared[g.id] { players(s, me: g.player) }
            else if let g = sequence.game, let p = model.progress[g.id] {
                HStack {
                    Text("Progress")
                    Spacer()
                    RedBar(value: p.fraction).frame(width: 110)
                    Text(p.text)
                }.padding(.vertical, 14)
            }
        }
    }

    private func players(_ s: SharedState, me: String) -> some View {
        VStack(alignment: .leading, spacing: 0) {
            Text("Players").font(.headline).accessibilityAddTraits(.isHeader).padding(.top, 14).padding(.bottom, 4)
            ForEach(Array(s.players.enumerated()), id: \.offset) { _, p in
                HStack(spacing: 12) {
                    VStack(alignment: .leading, spacing: 1) {
                        Text(p.name == me ? "You" : p.name).fontWeight(.semibold)
                        Text(p.game).font(.callout).foregroundStyle(Color.soft).lineLimit(1)
                    }
                    Spacer()
                    RedBar(value: p.complete ? 1 : p.total > 0 ? Double(p.done) / Double(p.total) : 0).frame(width: 90)
                    Text(p.complete ? "Finished" : "\(p.done) of \(p.total)").monospacedDigit().frame(width: 90, alignment: .trailing)
                }.padding(.vertical, 8).accessibilityElement(children: .combine)
                Divider().overlay(Color.line)
            }
            Text(s.old ? "archipelago.gg can't be reached, so this may be out of date." : "Updated about once a minute.")
                .font(.callout).foregroundStyle(Color.soft).padding(.top, 8)
        }
    }

    private var isShared: Bool { sequence.game?.isShared == true }

    private var headline: String {
        switch sequence.phase {
        case .stopping: return "Saving your game…"
        case .starting where sequence.parts[.patcher] == .starting: return "Type your Mac password in the box that appears."
        case .starting: return "Getting everything ready…"
        default: break
        }
        let title = sequence.definition.title
        if sequence.parts[.patcher] == .stopped { return "The patcher needs your Mac password before HITMAN can open." }
        if sequence.parts.values.contains(where: { if case .problem = $0 { true } else { false } }) { return "Something needs your attention." }
        if let message = sequence.serverMessage { return message }
        if sequence.parts[.game] == .stopped { return "\(title) is closed. Reopen it, or save and stop." }
        if model.feed.room == .reconnecting { return "The room is reconnecting. You can keep playing, and your checks are kept." }
        return sequence.steps.isEmpty ? "\(title) is running." : "Follow the steps below in \(title)."
    }

    private func row(_ p: Part) -> some View {
        let state = sequence.parts[p] ?? .stopped
        return HStack(spacing: 12) {
            VStack(alignment: .leading, spacing: 2) {
                Text(name(p))
                if case .problem(let why) = state {
                    Text(why).font(.callout).foregroundStyle(Color(red: 1, green: 0.6, blue: 0.58))
                }
                if p == .server, isShared, state == .running {
                    if let why = model.feed.room?.problem ?? (model.feed.isUnsaved ? "Checks can't be saved on this computer, so keep this open until they're sent. The disk may be full." : nil) {
                        Text(why).font(.callout).foregroundStyle(Color(red: 1, green: 0.6, blue: 0.58))
                    } else if model.feed.unsent > 0 {
                        Text("\(AppModel.checks(model.feed.unsent)) waiting to be sent").font(.callout).foregroundStyle(Color.soft)
                    }
                }
            }
            Spacer()
            if p != .game { Button("Show log") { model.showLog(p) }.buttonStyle(.link).accessibilityLabel("Show log for \(name(p))") }
            if sequence.phase == .playing, canRetry(p, state) {
                Button(p == .game && state == .stopped ? "Reopen \(sequence.definition.title)" : "Try again") { Task { await sequence.retry(p) } }
                    .buttonStyle(SoloButton(main: true))
            }
            Group {
                if p == .server, isShared, state == .running { roomStatus } else { status(state) }
            }.frame(width: 100, alignment: .trailing)
        }.padding(.vertical, 12)
    }

    /// While starting, only the part that stopped the chain can be retried.
    private func canRetry(_ p: Part, _ state: PartState) -> Bool {
        switch state {
        case .problem: return true
        case .stopped: return sequence.definition.parts.prefix { $0 != p }.allSatisfy { sequence.parts[$0] == .running }
        default: return false
        }
    }

    private func name(_ p: Part) -> String {
        switch p {
        case .peacock: "Peacock"
        case .server where isShared: sequence.definition.hasPopups ? "Room and item popups" : "Room"
        case .server: sequence.definition.hasPopups ? "Your game and item popups" : "Game server"
        case .client: "HITMAN client"
        case .patcher: "Patcher"
        case .game: sequence.definition.title
        }
    }

    @ViewBuilder private var roomStatus: some View {
        switch model.feed.room {
        case .connected: Text("Connected").foregroundStyle(Color.good)
        case .reconnecting, .connecting: Text("Reconnecting").foregroundStyle(ItemKind.color("key"))
        default: Text("Not connected").foregroundStyle(Color.soft)
        }
    }

    @ViewBuilder private func status(_ s: PartState) -> some View {
        switch s {
        case .running: Text("Running").foregroundStyle(Color.good)
        case .starting: HStack(spacing: 6) { ProgressView().controlSize(.small); Text("Starting") }.fixedSize()
        case .stopped: Text(sequence.phase == .starting ? "Waiting" : "Stopped").foregroundStyle(Color.soft)
        case .problem: Text("Problem").foregroundStyle(Color(red: 1, green: 0.6, blue: 0.58))
        }
    }
}

/// Everything the run has received, newest first.
struct ItemLogView: View {
    let model: AppModel
    let items: [LogItem]
    let game: GameKind

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack {
                Text("Items received").font(.headline).accessibilityAddTraits(.isHeader)
                Spacer()
                Text("\(items.count)").foregroundStyle(Color.soft).monospacedDigit()
            }
            if items.isEmpty {
                Text("New items will show up here.").foregroundStyle(Color.soft)
                Spacer(minLength: 0)
            } else {
                ScrollView {
                    LazyVStack(alignment: .leading, spacing: 11) {
                        ForEach(Array(items.enumerated().reversed()), id: \.offset) { i in ExplainedRow(model: model, name: i.element.item, kind: game) { row(i.element) } }
                    }.frame(maxWidth: .infinity, alignment: .leading)
                }
            }
        }
        .frame(maxHeight: .infinity, alignment: .top)
    }

    private func row(_ i: LogItem) -> some View {
        HStack(alignment: .top, spacing: 10) {
            Capsule().fill(ItemKind.color(i.kind)).frame(width: 3)
            VStack(alignment: .leading, spacing: 2) {
                ItemTitle(item: i, game: game)
                Text(i.origin(in: game)).font(.callout).foregroundStyle(Color.soft)
            }.frame(maxWidth: .infinity, alignment: .leading)
        }.fixedSize(horizontal: false, vertical: true).accessibilityElement(children: .combine)
    }
}

struct CopyButton: View {
    let text: String
    var label: String?
    @State private var copied = false
    var body: some View {
        Button(copied ? "Copied" : label ?? "Copy \(text)") {
            NSPasteboard.general.clearContents()
            NSPasteboard.general.setString(text, forType: .string)
            copied = true
            Task { try? await Task.sleep(for: .seconds(2)); copied = false }
        }.buttonStyle(SoloButton())
    }
}
