import SoloCore
import SwiftUI

struct StartView: View {
    @Bindable var model: AppModel
    @State private var renaming: Game?
    @State private var deleting: Game?
    @State private var newName = ""

    var body: some View {
        VStack(alignment: .leading, spacing: 18) {
            HStack {
                Text("Continue game").font(.title.bold()).accessibilityAddTraits(.isHeader)
                Spacer()
                Button("Join a room") { model.openJoin() }.buttonStyle(SoloButton()).keyboardShortcut("j")
                Button("New game") { Task { await model.openPicker() } }.buttonStyle(SoloButton()).keyboardShortcut("n")
            }
            if model.importIsWaiting {
                HStack {
                    Text("Your HITMAN runs will appear here once the old app is closed. If a game is running there, save and stop it first.")
                    Spacer()
                    Button("Check again") { Task { await model.refresh() } }.buttonStyle(SoloButton())
                }
                .padding(14).background(Color.panel, in: .rect(cornerRadius: 9))
            }
            if model.games.isEmpty {
                Text("You don't have any games yet.").foregroundStyle(Color.soft)
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                ScrollView {
                    LazyVStack(alignment: .leading, spacing: 9) {
                        ForEach(GameStore.grouped(model.games), id: \.kind) { group in
                            Text(GameDefinition.of(group.kind).title).font(.headline).foregroundStyle(Color.soft)
                                .padding(.top, 8).accessibilityAddTraits(.isHeader)
                            ForEach(group.games) { row($0) }
                        }
                    }
                }
            }
        }
        .padding(26)
        .alert("Rename game", isPresented: Binding(get: { renaming != nil }, set: { if !$0 { renaming = nil } }), presenting: renaming) { g in
            TextField("Name", text: $newName)
            Button("Rename") { model.rename(g, to: newName) }
            Button("Cancel", role: .cancel) {}
        }
        .alert("Move \"\(deleting?.name ?? "")\" to the Trash?", isPresented: Binding(get: { deleting != nil }, set: { if !$0 { deleting = nil } }),
               presenting: deleting) { g in
            Button("Move to Trash", role: .destructive) { model.delete(g) }
            Button("Cancel", role: .cancel) {}
        } message: { g in
            Text((g.isShared && !g.needsRoom ? "The room stays online. " : "") + (g.kind == .hitman ? "You can get it back from there."
                 : "This also moves its farm, world or save. You can get it back from there."))
        }
    }

    private func row(_ g: Game) -> some View {
        let p = model.progress[g.id]
        return HStack(spacing: 18) {
            GamePicture(kind: g.kind)
            VStack(alignment: .leading, spacing: 3) {
                HStack(spacing: 8) {
                    Text(g.name).font(.title3.weight(.semibold)).lineLimit(1).truncationMode(.tail)
                    if g.isShared {
                        Text("Shared").font(.caption.weight(.semibold)).padding(.horizontal, 7).padding(.vertical, 2)
                            .foregroundStyle(Color(red: 0.81, green: 0.90, blue: 0.98)).background(Color(red: 0.18, green: 0.29, blue: 0.39), in: .rect(cornerRadius: 5)).fixedSize()
                    }
                }
                Text(details(g, p)).font(.callout).foregroundStyle(Color.soft)
                if let save = GameDefinition.of(g.kind).saveName(g.folder.appending(path: "Saves")) {
                    Text(save).font(.callout).foregroundStyle(Color.soft).lineLimit(1)
                }
            }
            Spacer(minLength: 0)
            if let p {
                VStack(alignment: .leading, spacing: 6) {
                    Text(p.text).font(.callout)
                    RedBar(value: p.fraction)
                }.frame(width: 185)
            }
            if g.needsRoom {
                Button { model.openRoom(g) } label: { Text("Finish…").frame(width: 64) }.buttonStyle(SoloButton(main: true))
                    .accessibilityLabel("Finish making the room for \(g.name)")
            } else if g.isReadable {
                Button { Task { await model.play(g) } } label: { Text(p?.complete == true ? "Open" : "Continue").frame(width: 64) }
                    .buttonStyle(SoloButton(main: p?.complete != true)).disabled(model.shared[g.id]?.gone == true)
                    .accessibilityLabel("\(p?.complete == true ? "Open" : "Continue") \(g.name)")
            }
            Menu {
                if g.isReadable {
                    Button("Rename…") { newName = g.name; renaming = g }
                    if !g.isShared {
                        Menu("Hint Price") {
                            HintPriceChoices(now: g.hintPrice ?? HintPrice.usual, total: p?.total) { n in Task { await model.setHintPrice(g, to: n) } }
                        }
                    }
                    Button("Item Guide") { Task { await model.openGuide(g.kind, run: g.needsRoom ? nil : g) } }
                    if g.isShared, !g.needsRoom { Button("Copy Room Link") { model.copyRoomLink(g) } }
                    if model.store.canManage(g) { Button("Manage Room in Browser…") { model.managing = g } }
                    if model.shared[g.id]?.gone == true, model.store.canStartOver(g) {
                        Button("New Game with the Same Players") { Task { await model.startOver(g) } }
                    }
                    if FileManager.default.fileExists(atPath: g.gameFile.path) {
                        Button("Show Spoiler Log") { Task { await model.openSpoilerLog(g) } }
                    }
                    Divider()
                }
                Button("Delete…", role: .destructive) { deleting = g }
            } label: { Image(systemName: "ellipsis.circle").font(.title3) }
                .menuStyle(.borderlessButton).menuIndicator(.hidden).fixedSize()
                .accessibilityLabel("More for \(g.name)")
        }
        .padding(.horizontal, 18).padding(.vertical, 14)
        .background(Color.panel, in: .rect(cornerRadius: 9))
    }

    private func details(_ g: Game, _ p: SoloCore.Progress?) -> String {
        guard g.isReadable else { return "This game's files can't be read. They haven't been changed." }
        if g.needsRoom { return "Room not made yet" }
        if model.shared[g.id]?.gone == true { return "This room no longer exists." }
        let waiting = model.store.unsent(of: g)
        if waiting > 0 { return "\(AppModel.checks(waiting)) waiting to be sent" }
        let played = g.lastPlayed.map { "last played \(day($0))" } ?? "not played yet"
        if let room = g.room {
            let names = room.others.map(\.name), shown = names.count > 3 ? Array(names.prefix(2)) + ["\(names.count - 2) others"] : names
            return "\((["You"] + shown).formatted(.list(type: .and))) · \(played)"
        }
        guard let p else { return played.prefix(1).uppercased() + played.dropFirst() }
        let detail = GameDefinition.of(g.kind).layout.label(p.detail)
        return detail.isEmpty ? played.prefix(1).uppercased() + played.dropFirst() : "\(detail) · \(played)"
    }

    private func day(_ d: Date) -> String {
        if Calendar.current.isDateInToday(d) { return "today" }
        if Calendar.current.isDateInYesterday(d) { return "yesterday" }
        return d.formatted(.dateTime.month(.abbreviated).day())
    }
}
