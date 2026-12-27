import SoloCore
import SwiftUI

/// What every item in a game does. For a run, also how many of each the player has.
struct GuideView: View {
    let page: AppModel.GuidePage
    @State var search = ""
    @State var group: String?
    @State var chosen: Int?
    @Environment(\.dismiss) private var dismiss

    private var shown: [GuideItem] { page.guide.shown(search, group: group, game: page.kind) }
    private var item: GuideItem? { shown.first { $0.id == chosen } }

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack(alignment: .firstTextBaseline) {
                Text("Item guide").font(.title2.bold()).accessibilityAddTraits(.isHeader)
                Text(page.run?.name ?? GameDefinition.of(page.kind).title).foregroundStyle(Color.soft).lineLimit(1)
                Spacer()
                Button("Done") { dismiss() }.buttonStyle(SoloButton()).keyboardShortcut(.cancelAction)
            }
            TextField("Search items", text: $search).textFieldStyle(.roundedBorder)
            if page.guide.groups.count > 1 {
                Flow {
                    chip("All", nil)
                    ForEach(page.guide.groups, id: \.self) { chip($0, $0) }
                }
            }
            HStack(alignment: .top, spacing: 14) {
                ScrollViewReader { list in
                    List(shown, selection: $chosen) { i in
                        HStack {
                            Text(i.title(in: page.kind))
                            Spacer()
                            if let n = page.have[i.name] {
                                Text(n == 1 ? "Have it" : "Have \(n)").font(.callout).foregroundStyle(Color.good).fixedSize()
                            }
                        }.padding(.vertical, 3).accessibilityElement(children: .combine)
                    }
                    .overlay { if shown.isEmpty { Text("No item matches that.").foregroundStyle(Color.soft) } }
                    .onAppear { if let chosen { list.scrollTo(chosen, anchor: .center) } }
                }
                ScrollView {
                    if let item { ItemExplanation(item: item, kind: page.kind, have: page.run == nil ? nil : page.have[item.name] ?? 0) }
                    else { Text("Choose an item to see what it does.").foregroundStyle(Color.soft).frame(maxWidth: .infinity, alignment: .leading) }
                }
                .padding(16).frame(width: 290).frame(maxHeight: .infinity).background(Color.panel, in: .rect(cornerRadius: 9))
            }
        }
        .padding(22).frame(width: 720, height: 560).background(Color.page).tint(.hitmanRed).preferredColorScheme(.dark)
    }

    private func chip(_ title: String, _ value: String?) -> some View {
        Toggle(title, isOn: Binding { group == value } set: { _ in group = value }).toggleStyle(Chip())
    }
}

/// One item in words: what it does, what each copy gives, and how far along the player is.
struct ItemExplanation: View {
    let item: GuideItem
    let kind: GameKind
    /// Copies the player has. Nil when no run is open.
    let have: Int?

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            VStack(alignment: .leading, spacing: 2) {
                Text(item.title(in: kind)).font(.headline).accessibilityAddTraits(.isHeader)
                Text(item.group).font(.callout).foregroundStyle(Color.soft)
            }
            Text(item.text)
            if !item.steps.isEmpty {
                VStack(alignment: .leading, spacing: 5) {
                    ForEach(Array(item.steps.enumerated()), id: \.offset) { n, step in
                        let has = item.total != nil && n < (have ?? 0)
                        HStack(alignment: .firstTextBaseline, spacing: 8) {
                            if has { Image(systemName: "checkmark").font(.callout.bold()).foregroundStyle(Color.good).frame(width: 18).accessibilityLabel("Have it") }
                            else { Text("\(n + 1).").foregroundStyle(Color.soft).monospacedDigit().frame(width: 18, alignment: .trailing) }
                            Text(step).foregroundStyle(has ? Color.soft : .white)
                        }.accessibilityElement(children: .combine)
                    }
                }
            }
            if let have { Text(item.standing(have: have)).font(.callout).foregroundStyle(Color.soft) }
        }
        .fixedSize(horizontal: false, vertical: true).frame(maxWidth: .infinity, alignment: .leading).textSelection(.enabled)
    }
}

/// A row in the run's lists that says what its item does when clicked.
struct ExplainedRow<Content: View>: View {
    let model: AppModel
    let name: String
    let kind: GameKind
    @ViewBuilder let content: Content
    @State private var isOpen = false

    var body: some View {
        Button { isOpen = true } label: { content.contentShape(.rect) }
            .buttonStyle(.plain).help("What does this do?").accessibilityHint("Says what this item does")
            .popover(isPresented: $isOpen, arrowEdge: .leading) {
                VStack(alignment: .leading, spacing: 14) {
                    if let item = model.guide?[name] {
                        ItemExplanation(item: item, kind: kind, have: model.have[name] ?? 0)
                        Button("Open item guide") {
                            isOpen = false
                            Task { await model.openGuide(kind, run: model.sequence.game, item: item.id) }
                        }.buttonStyle(SoloButton())
                    } else {
                        Text(model.guideFailed ? "The item guide couldn't be loaded." : model.guide == nil ? "Loading the item guide…" : "The item guide doesn't cover this one.").foregroundStyle(Color.soft)
                        if model.guideFailed { Button("Try again") { Task { await model.retryGuide() } }.buttonStyle(SoloButton()) }
                    }
                }.padding(16).frame(width: 300).preferredColorScheme(.dark)
            }
    }
}
