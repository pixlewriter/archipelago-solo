import SoloCore
import SwiftUI

struct JoinView: View {
    @Bindable var model: AppModel
    @State var link = ""
    @FocusState private var isTyping: Bool

    var body: some View {
        VStack(alignment: .leading, spacing: 18) {
            HStack {
                Text("Join a room").font(.title.bold()).accessibilityAddTraits(.isHeader)
                Spacer()
                Button("Back") { model.screen = .start }.buttonStyle(SoloButton()).keyboardShortcut(.cancelAction)
            }
            VStack(alignment: .leading, spacing: 8) {
                Text("Room link").foregroundStyle(Color.soft)
                HStack(spacing: 10) {
                    TextField("https://archipelago.gg/room/…", text: $link).textFieldStyle(.roundedBorder).focused($isTyping)
                        .accessibilityLabel("Room link").onSubmit(find)
                    Button("Find room", action: find).buttonStyle(SoloButton(main: model.found == nil))
                        .disabled(link.trimmingCharacters(in: .whitespaces).isEmpty || model.isLookingUp)
                }
            }
            if model.isLookingUp {
                HStack(spacing: 8) { ProgressView().controlSize(.small); Text("Looking up the room…").foregroundStyle(Color.soft) }
            }
            if let room = model.found {
                Text("Which player are you?").font(.headline).accessibilityAddTraits(.isHeader)
                ScrollView {
                    LazyVStack(spacing: 9) { ForEach(Array(room.players.enumerated()), id: \.offset) { row($0.offset, $0.element) } }
                }
            }
            Spacer(minLength: 0)
        }
        .padding(26)
        .onAppear { isTyping = true }
    }

    private func find() { Task { await model.lookUp(link) } }

    private func row(_ n: Int, _ p: RoomLookup.Player) -> some View {
        let obstacle = model.obstacle(p)
        return HStack(spacing: 14) {
            GamePicture(kind: p.kind, size: .small)
            VStack(alignment: .leading, spacing: 2) {
                Text(p.name).font(.title3.weight(.semibold)).lineLimit(1)
                Text(p.game).font(.callout).foregroundStyle(Color.soft).lineLimit(1)
            }
            Spacer(minLength: 0)
            if let obstacle {
                Text(obstacle).font(.callout).foregroundStyle(Color.soft).multilineTextAlignment(.trailing).frame(maxWidth: 300, alignment: .trailing)
            } else {
                Button("This is me") { Task { await model.join(n) } }.buttonStyle(SoloButton(main: true)).accessibilityLabel("I'm \(p.name)")
            }
        }
        .padding(.horizontal, 18).padding(.vertical, 12).background(Color.panel, in: .rect(cornerRadius: 9))
    }
}
