import SoloCore
import SwiftUI

/// Who plays: only this person, or friends too.
struct PlayersPane: View {
    let model: AppModel
    @Bindable var form: SettingsForm
    private var setup: SharedSetup { form.setup }

    var body: some View {
        @Bindable var setup = form.setup
        VStack(alignment: .leading, spacing: 16) {
            Picker("Who plays", selection: $setup.withFriends) {
                Text("Just me").tag(false)
                Text("With friends").tag(true)
            }.pickerStyle(.segmented).labelsHidden().frame(width: 260)
            if setup.withFriends { friends } else {
                Text("Runs on your own computer.").foregroundStyle(Color.soft)
            }
        }.padding(.top, 6)
    }

    @ViewBuilder private var friends: some View {
        @Bindable var setup = form.setup
        HStack(spacing: 20) {
            Text("Your player name")
            Spacer()
            TextField("Your player name", text: $setup.name, prompt: Text("Shown to your friends")).labelsHidden().textFieldStyle(.roundedBorder).frame(width: 240)
        }
        if setup.canShareDeaths {
            HStack(spacing: 20) {
                VStack(alignment: .leading, spacing: 2) {
                    Text("Shared deaths")
                    Text("When you die, so does everyone else who has this on, and the other way around.").font(.callout).foregroundStyle(Color.soft)
                }
                Spacer()
                Toggle("Shared deaths", isOn: $setup.sharedDeaths).labelsHidden().toggleStyle(RedSwitch())
            }
        }
        VStack(spacing: 8) {
            row(kind: form.game, name: "\(setup.player.name.isEmpty ? "You" : "\(setup.player.name) (you)")", game: GameDefinition.of(form.game).title) { EmptyView() }
            ForEach(setup.friends) { f in
                ForEach(Array(f.players.enumerated()), id: \.offset) { n, p in
                    row(kind: p.kind, name: p.name, game: p.game) {
                        if n == 0 {  // the whole file goes at once
                            Button("Remove") { setup.remove(f) }.buttonStyle(SoloButton())
                                .accessibilityLabel("Remove \(f.players.map(\.name).formatted(.list(type: .and)))")
                        }
                    }
                }
            }
        }
        Button("Add a friend's settings file…") { Task { await model.addFriends() } }.buttonStyle(SoloButton())
        if let refusal = setup.refusal { Text(refusal).foregroundStyle(Color(red: 1, green: 0.6, blue: 0.58)) }
        Text("Friends can make this file in their own copy of this app, or in Archipelago. Their game's add-on must be installed on your computer too.")
            .font(.callout).foregroundStyle(Color.soft).fixedSize(horizontal: false, vertical: true)
        Text("When someone reaches their goal, their remaining items go to everyone else.")
            .font(.callout).foregroundStyle(Color.soft).fixedSize(horizontal: false, vertical: true)
    }

    private func row(kind: GameKind?, name: String, game: String, @ViewBuilder _ end: () -> some View) -> some View {
        HStack(spacing: 14) {
            GamePicture(kind: kind, size: .small)
            VStack(alignment: .leading, spacing: 1) {
                Text(name).fontWeight(.semibold).lineLimit(1)
                Text(game).font(.callout).foregroundStyle(Color.soft).lineLimit(1)
            }
            Spacer(minLength: 0)
            end()
        }
        .padding(.horizontal, 14).padding(.vertical, 9).background(Color.panel, in: .rect(cornerRadius: 9))
    }
}
