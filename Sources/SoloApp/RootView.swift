import SoloCore
import SwiftUI

struct RootView: View {
    @Bindable var model: AppModel

    var body: some View {
        launchAlerts
        .sheet(item: $model.guidePage) { GuideView(page: $0, chosen: $0.chosen) }
        .alert("Manage this room in your browser?", isPresented: Binding(get: { model.managing != nil }, set: { if !$0 { model.managing = nil } }), presenting: model.managing) { g in
            Button("Continue") { model.openInBrowser(g) }
            Button("Cancel", role: .cancel) {}
        } message: { _ in Text("Your browser will be signed in to archipelago.gg as this app. Rooms you made in that browser yourself will no longer be yours there.") }
        .alert("Before you play", isPresented: Binding(get: { model.warning != nil }, set: { if !$0 { model.warning = nil } }), presenting: model.warning) { w in
            Button("Continue") { Task { await model.sequence.play(w.game) } }
            Button("Cancel", role: .cancel) {}
        } message: { w in Text(w.text) }
        .alert("Archipelago", isPresented: Binding(get: { model.message != nil }, set: { if !$0 { model.message = nil } })) {
            Button("OK") {}
        } message: { Text(model.message ?? "") }
    }

    private var launchAlerts: some View {
        screen
        .alert("Quit \(blockingGame ?? "") first", isPresented: .constant(blockingGame != nil)) {
            Button("Try Again") { Task { await model.tryAgain() } }
            Button("Cancel", role: .cancel) { model.sequence.cancel() }
        } message: { Text("Quit \(blockingGame ?? ""), then try again. This keeps each game's checks separate.") }
        .alert("Another game is still running", isPresented: .constant(leftovers)) {
            Button("Stop Them and Continue") { Task { await model.sequence.stopLeftoversAndPlay() } }
            Button("Cancel", role: .cancel) { model.sequence.cancel() }
        } message: { Text("These are still running from another game: \(leftoverNames). Stop them and continue? Progress is saved.") }
    }

    private var screen: some View {
        Group {
            if model.isPlaying { PlayingView(model: model) }
            else if !model.isReady { ProgressView().controlSize(.large).frame(maxWidth: .infinity, maxHeight: .infinity) }
            else if model.screen == .newGame, let form = model.form { NewGameView(model: model, form: form) }
            else if model.screen == .spoiler, let s = model.spoiler { SpoilerView(model: model, game: s.game, log: s.log).id(s.game.id) }
            else if model.screen == .room, let g = model.roomGame { RoomView(model: model, game: g) }
            else if model.screen == .join { JoinView(model: model) }
            else if model.screen == .picker { PickerView(model: model) }
            else { StartView(model: model) }
        }
        .frame(minWidth: 820, minHeight: 600)
        .background(Color.page)
        .tint(.hitmanRed)
        .preferredColorScheme(.dark)
    }

    private var leftoverNames: String {
        guard case .needsLeftoversStopped(let parts) = model.sequence.phase else { return "" }
        return parts.map {
            switch $0 {
            case .peacock: "Peacock"
            case .server: "the game server"
            case .client: "Archipelago and its client windows"
            case .patcher: "the patcher"
            case .game: "the game"
            }
        }.formatted(.list(type: .and))
    }

    private var blockingGame: String? {
        if case .needsGameClosed(let k) = model.sequence.phase { GameDefinition.of(k).title } else { nil }
    }

    private var leftovers: Bool { if case .needsLeftoversStopped = model.sequence.phase { true } else { false } }
}
