import SoloCore
import SwiftUI

struct PickerView: View {
    @Bindable var model: AppModel

    var body: some View {
        VStack(alignment: .leading, spacing: 18) {
            HStack {
                Text("Which game?").font(.title.bold()).accessibilityAddTraits(.isHeader)
                Spacer()
                Button("Back") { model.screen = .start }.buttonStyle(SoloButton()).keyboardShortcut(.cancelAction)
            }
            ScrollView {
                LazyVGrid(columns: [GridItem(.adaptive(minimum: 340), spacing: 12)], spacing: 12) {
                    ForEach(GameKind.allCases) { tile($0) }
                }
            }
        }
        .padding(26)
    }

    private func tile(_ k: GameKind) -> some View {
        let game = GameDefinition.of(k), missing = model.unavailable[k]
        return Button { Task { await model.openNewGame(k) } } label: {
            HStack(spacing: 14) {
                GamePicture(kind: k)
                VStack(alignment: .leading, spacing: 2) {
                    Text(game.title).font(.title3.weight(.semibold))
                    Text(missing ?? game.tagline).font(.callout).foregroundStyle(Color.soft)
                        .fixedSize(horizontal: false, vertical: true)
                }
                Spacer(minLength: 0)
            }
            .padding(16).frame(maxWidth: .infinity, minHeight: 80, alignment: .leading)
            .background(Color.panel, in: .rect(cornerRadius: 10)).contentShape(.rect)
        }
        .buttonStyle(.plain).disabled(missing != nil).opacity(missing == nil ? 1 : 0.8)
    }
}
