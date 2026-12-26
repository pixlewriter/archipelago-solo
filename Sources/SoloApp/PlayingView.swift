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
            ForEach(sequence.definition.parts, id: \.self) { p in
                row(p)
                Divider().overlay(Color.line)
            }
            if !sequence.steps.isEmpty {
                VStack(alignment: .leading, spacing: 9) {
                    Text("In the game").font(.headline).accessibilityAddTraits(.isHeader)
                    ForEach(sequence.steps, id: \.text) { step in
                        HStack(spacing: 12) {
                            Text(step.text)
                            Spacer(minLength: 0)
                            if let text = step.copy { CopyButton(text: text) }
                        }
                    }
                }
                .padding(14).background(Color.panel, in: .rect(cornerRadius: 9)).padding(.top, 14)
            }
            if let g = sequence.game, let p = model.progress[g.id] {
                HStack {
                    Text("Progress")
                    Spacer()
                    RedBar(value: p.fraction).frame(width: 160)
                    Text(p.text)
                }.padding(.vertical, 14)
            }
            Spacer()
            HStack {
                Text(sequence.definition.parts.contains(.client)
                     ? "Progress saves automatically. To get hints, type in the HITMAN client window."
                     : "Progress saves automatically.").foregroundStyle(Color.soft)
                Spacer()
                Button(sequence.phase == .stopping ? "Saving…" : "Save and stop") { Task { _ = await model.saveAndStop() } }
                    .buttonStyle(SoloButton()).disabled(sequence.phase != .playing)
            }
        }
        .padding(26)
        .task {
            while !Task.isCancelled {
                await model.updatePlayingProgress()
                try? await Task.sleep(for: .seconds(15))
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
        case .running: Text("Running").foregroundStyle(Color(red: 0.35, green: 0.82, blue: 0.5))
        case .starting: HStack(spacing: 6) { ProgressView().controlSize(.small); Text("Starting") }.fixedSize()
        case .stopped: Text(sequence.phase == .starting ? "Waiting" : "Stopped").foregroundStyle(Color.soft)
        case .problem: Text("Problem").foregroundStyle(Color(red: 1, green: 0.6, blue: 0.58))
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
