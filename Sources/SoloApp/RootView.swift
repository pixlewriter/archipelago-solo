import SoloCore
import SwiftUI

struct RootView: View {
    @Bindable var model: AppModel

    var body: some View {
        Group {
            if model.isPlaying { PlayingView(model: model) }
            else if !model.isReady { ProgressView().controlSize(.large).frame(maxWidth: .infinity, maxHeight: .infinity) }
            else if model.screen == .newGame, let form = model.form { NewGameView(model: model, form: form) }
            else { StartView(model: model) }
        }
        .frame(minWidth: 820, minHeight: 600)
        .background(Color.page)
        .tint(.hitmanRed)
        .preferredColorScheme(.dark)
        .alert("Quit HITMAN first", isPresented: .constant(model.sequence.phase == .needsHitmanClosed)) {
            Button("Try Again") { Task { await model.tryAgain() } }
            Button("Cancel", role: .cancel) { model.sequence.cancel() }
        } message: { Text("Quit HITMAN, then try again. This keeps each game's checks separate.") }
        .alert("Another game is still running", isPresented: .constant(leftovers)) {
            Button("Stop Them and Continue") { Task { await model.sequence.stopLeftoversAndPlay() } }
            Button("Cancel", role: .cancel) { model.sequence.cancel() }
        } message: { Text("Parts of another game are still running. Stop them and continue? Progress is saved.") }
        .alert("HITMAN solo archipelago", isPresented: Binding(get: { model.message != nil }, set: { if !$0 { model.message = nil } })) {
            Button("OK") {}
        } message: { Text(model.message ?? "") }
    }

    private var leftovers: Bool { if case .needsLeftoversStopped = model.sequence.phase { true } else { false } }
}
