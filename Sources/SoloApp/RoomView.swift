import SoloCore
import SwiftUI

/// A new room: being made, ready to share, or not made yet and what to do about it.
struct RoomView: View {
    @Bindable var model: AppModel
    let game: Game
    @State var link = ""

    var body: some View {
        VStack(alignment: .leading, spacing: 18) {
            if !game.needsRoom { ready } else if model.isMakingRoom { making } else { failed }
            Spacer(minLength: 0)
        }.padding(26).frame(maxWidth: .infinity, alignment: .leading)
    }

    private func title(_ text: String, _ under: String) -> some View {
        VStack(alignment: .leading, spacing: 6) {
            Text(text).font(.title.bold()).accessibilityAddTraits(.isHeader)
            Text(under).foregroundStyle(Color.soft)
        }
    }

    @ViewBuilder private var making: some View {
        title("Making your room", "Uploading \(game.name) to archipelago.gg…")
        ProgressView().controlSize(.large)
    }

    @ViewBuilder private var ready: some View {
        title("Your room is ready", "Send this link to your friends. It is saved with the run.")
        HStack(spacing: 12) {
            Text(game.room?.link ?? "").font(.body.monospaced()).lineLimit(1).truncationMode(.middle).textSelection(.enabled)
            Spacer(minLength: 0)
            CopyButton(text: game.room?.link ?? "", label: "Copy link")
        }.padding(14).background(Color.panel, in: .rect(cornerRadius: 9))
        Text("Anyone with this link can join as any player.").foregroundStyle(Color.soft)
        VStack(alignment: .leading, spacing: 6) {
            Text("What friends do").font(.headline).accessibilityAddTraits(.isHeader)
            Text("With this app: choose Join a room, then paste the link.")
            Text("With another Archipelago setup: open the link and use the address shown there.")
        }.foregroundStyle(Color.soft).padding(14).frame(maxWidth: .infinity, alignment: .leading).background(Color.panel, in: .rect(cornerRadius: 9))
        HStack {
            Button("Play now") { model.screen = .start; Task { await model.play(game) } }.buttonStyle(SoloButton(main: true)).keyboardShortcut(.defaultAction)
            Button("Later") { model.screen = .start }.buttonStyle(SoloButton()).keyboardShortcut(.cancelAction)
        }
    }

    @ViewBuilder private var failed: some View {
        title("The room isn't made yet", "\(model.roomProblem ?? "Your game was created, but its room wasn't.") Your game is kept.")
        HStack {
            Button("Try again") { Task { await model.makeRoom(game) } }.buttonStyle(SoloButton(main: true))
            Button("Later") { model.screen = .start }.buttonStyle(SoloButton()).keyboardShortcut(.cancelAction)
        }
        VStack(alignment: .leading, spacing: 10) {
            Text("Or make it yourself").font(.headline).accessibilityAddTraits(.isHeader)
            HStack {
                Text("1. Upload the game's file at archipelago.gg/uploads.")
                Spacer(minLength: 0)
                Button("Show the file") { model.showUploadFile(game) }.buttonStyle(SoloButton())
            }
            Text("2. Choose Create New Room there, then paste the room's link here.")
            HStack(spacing: 10) {
                TextField("Room link", text: $link, prompt: Text("https://archipelago.gg/room/…")).labelsHidden().textFieldStyle(.roundedBorder)
                    .onSubmit(use)
                Button("Use this room", action: use).buttonStyle(SoloButton())
                    .disabled(link.trimmingCharacters(in: .whitespaces).isEmpty)
            }
        }.padding(14).background(Color.panel, in: .rect(cornerRadius: 9))
    }

    private func use() { Task { await model.useRoom(link, for: game) } }
}
