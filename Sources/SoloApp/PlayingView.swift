import SoloCore
import SwiftUI

struct PlayingView: View {
    @Bindable var model: AppModel
    private var sequence: LaunchSequence { model.sequence }

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            VStack(alignment: .leading, spacing: 6) {
                Text(sequence.game?.name ?? "").font(.title.bold()).lineLimit(2).accessibilityAddTraits(.isHeader)
                Text(headline).foregroundStyle(Color.soft)
            }.padding(.bottom, 18)
            HStack(alignment: .top, spacing: 26) {
                ScrollView { status }.frame(maxWidth: .infinity)
                ItemLogView(items: model.feed.items, game: sequence.definition.kind).frame(width: 300)
            }.frame(maxHeight: .infinity)
            HStack {
                Text(sequence.definition.parts.contains(.client)
                     ? "Progress saves automatically. To get hints, type in the HITMAN client window."
                     : "Progress saves automatically.").foregroundStyle(Color.soft)
                Spacer()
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
            if let g = sequence.game, let p = model.progress[g.id] {
                HStack {
                    Text("Progress")
                    Spacer()
                    RedBar(value: p.fraction).frame(width: 110)
                    Text(p.text)
                }.padding(.vertical, 14)
            }
        }
    }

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
            }
            Spacer()
            if p != .game { Button("Show log") { model.showLog(p) }.buttonStyle(.link).accessibilityLabel("Show log for \(name(p))") }
            if sequence.phase == .playing, canRetry(p, state) {
                Button(p == .game && state == .stopped ? "Reopen \(sequence.definition.title)" : "Try again") { Task { await sequence.retry(p) } }
                    .buttonStyle(SoloButton(main: true))
            }
            status(state).frame(width: 90, alignment: .trailing)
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
        case .server: sequence.definition.hasPopups ? "Your game and item popups" : "Game server"
        case .client: "HITMAN client"
        case .patcher: "Patcher"
        case .game: sequence.definition.title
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
                        ForEach(Array(items.enumerated().reversed()), id: \.offset) { row($0.element) }
                    }.frame(maxWidth: .infinity, alignment: .leading)
                }
            }
        }
        .padding(14).frame(maxHeight: .infinity, alignment: .top)
        .background(Color.panel, in: .rect(cornerRadius: 9))
    }

    private func row(_ i: LogItem) -> some View {
        HStack(alignment: .top, spacing: 10) {
            Capsule().fill(color(i.kind)).frame(width: 3)
            VStack(alignment: .leading, spacing: 2) {
                HStack(alignment: .firstTextBaseline, spacing: 6) {
                    Text(i.title(in: game)).fontWeight(.semibold)
                    if let word = word(i.kind) { Text(word).font(.caption).foregroundStyle(color(i.kind)) }
                }
                Text(i.origin(in: game)).font(.callout).foregroundStyle(Color.soft)
            }
        }.fixedSize(horizontal: false, vertical: true).accessibilityElement(children: .combine)
    }

    private func word(_ kind: String) -> String? {
        switch kind {
        case "key": "Key item"
        case "useful": "Useful"
        case "trap": "Trap"
        default: nil
        }
    }

    private func color(_ kind: String) -> Color {
        switch kind {
        case "key": Color(red: 0.95, green: 0.76, blue: 0.35)
        case "useful": Color(red: 0.45, green: 0.70, blue: 0.98)
        case "trap": Color(red: 1, green: 0.6, blue: 0.58)
        default: Color.white.opacity(0.25)
        }
    }
}

struct CopyButton: View {
    let text: String
    @State private var copied = false
    var body: some View {
        Button(copied ? "Copied" : "Copy \(text)") {
            NSPasteboard.general.clearContents()
            NSPasteboard.general.setString(text, forType: .string)
            copied = true
            Task { try? await Task.sleep(for: .seconds(2)); copied = false }
        }.buttonStyle(SoloButton())
    }
}
