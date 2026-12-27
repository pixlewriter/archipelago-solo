import SoloCore
import SwiftUI

struct NewGameView: View {
    @Bindable var model: AppModel
    @Bindable var form: SettingsForm
    @State private var section: SectionID
    @State private var choosing: Field?

    init(model: AppModel, form: SettingsForm, section: SectionID? = nil) {
        self.model = model; self.form = form; _section = State(initialValue: section ?? form.sections[0])
    }

    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: 0) {
                sidebar
                ScrollView {
                    VStack(alignment: .leading, spacing: 0) {
                        Text(section.rawValue).font(.title.bold()).padding(.bottom, 10).accessibilityAddTraits(.isHeader)
                        ForEach(form.problems(in: section), id: \.message) { problem($0.message) }
                        if let note = form.note(in: section) {
                            Text(note).foregroundStyle(Color.soft).padding(.bottom, 6)
                        }
                        if section == .players { PlayersPane(model: model, form: form) }
                        ForEach(form.fields(in: section)) { field in
                            FieldRow(form: form, field: field) { choosing = field }
                            Divider().overlay(Color.line)
                            if field.id == "name" {
                                hintPrice
                                Divider().overlay(Color.line)
                            }
                        }
                    }
                    .padding(26).frame(maxWidth: .infinity, alignment: .leading)
                }
                .id(section)
            }
            footer
        }
        .disabled(form.isCreating)
        .sheet(item: $choosing) { ItemPicker(form: form, field: $0) }
    }

    private var hintPrice: some View {
        HStack(spacing: 20) {
            VStack(alignment: .leading, spacing: 2) {
                Text("Hint price")
                Text(friends ? "How many checks earn a hint. Everyone in the room pays the same, and it can't be changed later."
                     : "How many checks earn a hint. You can change this later.").font(.callout).foregroundStyle(Color.soft)
            }
            Spacer(minLength: 0)
            Picker("Hint price", selection: $form.hintPrice) {
                ForEach(HintPrice.offered(with: form.hintPrice), id: \.self) { Text(HintPrice.label($0, of: nil)).tag($0) }
            }.labelsHidden().fixedSize()
        }.padding(.vertical, 10)
    }

    private var sidebar: some View {
        VStack(alignment: .leading, spacing: 3) {
            Text(GameDefinition.of(form.game).title).font(.headline).padding(.horizontal, 12).padding(.vertical, 8)
            ForEach(form.sections) { s in
                Button { section = s } label: {
                    HStack {
                        Text(s.rawValue).fontWeight(s == section ? .semibold : .regular)
                        Spacer()
                        if !form.problems(in: s).isEmpty {
                            Circle().fill(s == section ? .white : .hitmanRed).frame(width: 8, height: 8)
                        }
                    }
                    .padding(.horizontal, 12).padding(.vertical, 8)
                    .background(s == section ? Color.hitmanRed : .clear, in: .rect(cornerRadius: 7))
                    .contentShape(.rect)
                }
                .buttonStyle(.plain)
                .accessibilityLabel(form.problems(in: s).isEmpty ? s.rawValue : "\(s.rawValue), needs fixing")
                .accessibilityAddTraits(s == section ? .isSelected : [])
            }
            Spacer()
            Button("Item guide") { Task { await model.openGuide(form.game) } }.buttonStyle(SoloButton()).help("What every item in this game does")
            Button("Reset") { form.reset() }.buttonStyle(SoloButton()).help(form.layout.resetHelp)
        }
        .padding(12).frame(width: 175).background(Color.panel.opacity(0.7))
    }

    private func problem(_ text: String) -> some View {
        Label(text, systemImage: "exclamationmark.triangle.fill")
            .padding(.horizontal, 12).padding(.vertical, 9).frame(maxWidth: .infinity, alignment: .leading)
            .background(Color.hitmanRed.opacity(0.3), in: .rect(cornerRadius: 7)).padding(.bottom, 8)
    }

    private var friends: Bool { form.setup.withFriends }

    private var footer: some View {
        HStack(spacing: 16) {
            Button("Back") { Task { await model.openPicker() } }.buttonStyle(SoloButton()).keyboardShortcut(.cancelAction)
            Text(form.creationError ?? form.problems.first?.message ?? (friends ? form.setup.problem ?? "\(form.setup.count) players. This uploads the game to archipelago.gg." : form.summary))
                .foregroundStyle(form.creationError == nil && form.problems.isEmpty ? Color.soft : Color(red: 1, green: 0.6, blue: 0.58))
                .frame(maxWidth: .infinity).multilineTextAlignment(.center).lineLimit(3)
            if friends {
                Button("Save settings file") { Task { await model.saveSettingsFile() } }.buttonStyle(SoloButton())
                    .help("For a friend who is creating the room").disabled(form.setup.nameProblem != nil || !form.problems.isEmpty || form.isChecking)
            }
            Button { Task { await model.createAndPlay() } } label: {
                Text(form.isCreating ? "Creating…" : friends ? "Create room" : "Play").frame(minWidth: 80)
            }
            .buttonStyle(SoloButton(main: true)).disabled(!form.canPlay || form.isCreating)
        }
        .padding(.horizontal, 26).padding(.vertical, 15).background(Color.panel)
    }
}

struct FieldRow: View {
    @Bindable var form: SettingsForm
    let field: Field
    let choose: () -> Void

    var body: some View {
        switch field.control {
        case .text:
            row { TextField(field.label, text: $form.name).labelsHidden().textFieldStyle(.roundedBorder).frame(width: 240) }
        case .toggle:
            row { Toggle(field.label, isOn: bool).labelsHidden().toggleStyle(RedSwitch()) }
        case .picker(let choices):
            row {
                Picker(field.label, selection: string) { ForEach(choices) { Text($0.label).tag($0.value) } }
                    .labelsHidden().fixedSize()
            }
        case .number(let range):
            row {
                HStack(spacing: 6) {
                    TextField(field.label, value: number(range), format: .number).labelsHidden()
                        .textFieldStyle(.roundedBorder).multilineTextAlignment(.trailing).frame(width: 58)
                    Stepper(field.label, value: number(range), in: range).labelsHidden()
                }
            }
        case .namedNumber(let range, let names):
            let value = form.settings[field.id]?.int ?? range.lowerBound
            row {
                HStack(spacing: 6) {
                    if !range.contains(value), let name = names.first(where: { $0.value == "\(value)" }) {
                        Text(name.label).foregroundStyle(Color.soft)
                    } else {
                        TextField(field.label, value: number(range), format: .number).labelsHidden()
                            .textFieldStyle(.roundedBorder).multilineTextAlignment(.trailing).frame(width: 70)
                    }
                    Menu("Presets") {
                        ForEach(names) { n in Button(Int(n.value).map(range.contains) == true ? "\(n.label) (\(n.value))" : n.label) { form.settings[field.id] = .int(Int(n.value) ?? value) } }
                    }.fixedSize().accessibilityLabel("Presets for \(field.label)")
                }
            }
        case .missions: missions
        case .frequency(let choices):
            group(choices) { c in
                Picker(c.label, selection: weight(c.value)) {
                    Text("Never").tag(0); Text("Normal").tag(1); Text("Often").tag(3)
                }.pickerStyle(.segmented).labelsHidden().frame(width: 220)
            }
        case .switches(let choices):
            group(choices) { c in
                Toggle(c.label, isOn: Binding { weight(c.value).wrappedValue > 0 } set: { weight(c.value).wrappedValue = $0 ? 1 : 0 })
                    .labelsHidden().toggleStyle(RedSwitch())
            }
        case .set(let choices):
            group(choices) { c in
                Toggle(c.label, isOn: member(c.value, order: choices.map(\.value))).labelsHidden().toggleStyle(RedSwitch())
            }
        case .items:
            let picked = form.settings[field.id]?.list ?? []
            row {
                HStack {
                    Text(picked.isEmpty ? "Nothing" : picked.count == 1 ? picked[0] : "\(picked.count) items")
                        .foregroundStyle(Color.soft).lineLimit(1)
                    Button("Choose…", action: choose).buttonStyle(SoloButton()).accessibilityLabel("Choose, \(field.label)")
                }
            }
        }
    }

    private var title: some View {
        VStack(alignment: .leading, spacing: 2) {
            Text(field.label)
            if let help = field.help { Text(help).font(.callout).foregroundStyle(Color.soft) }
        }
    }

    private func row(@ViewBuilder _ control: () -> some View) -> some View {
        HStack(spacing: 20) { title; Spacer(minLength: 0); control() }.padding(.vertical, 10)
    }

    private func group(_ choices: [Choice], @ViewBuilder _ control: @escaping (Choice) -> some View) -> some View {
        VStack(alignment: .leading, spacing: 9) {
            title
            ForEach(choices) { c in
                HStack { Text(c.label).foregroundStyle(Color.soft); Spacer(); control(c) }.padding(.leading, 14)
            }
        }.padding(.vertical, 10)
    }

    private var missions: some View {
        let picked = form.settings["missions"]?.list ?? [], order = form.levels.map(\.key)
        return VStack(alignment: .leading, spacing: 10) {
            HStack {
                title
                Spacer()
                Text("\(picked.count) of \(order.count)").foregroundStyle(Color.soft)
                Button("Clear") { form.settings["missions"] = .list([]) }.buttonStyle(SoloButton()).disabled(picked.isEmpty)
            }
            Flow {
                ForEach(form.levels, id: \.key) { l in
                    let on = member(l.key, order: order)
                    Button { on.wrappedValue.toggle() } label: {
                        HStack(spacing: 5) {
                            Image(systemName: on.wrappedValue ? "checkmark" : "plus").font(.caption.bold())
                            Text(l.name)
                        }
                        .padding(.horizontal, 10).padding(.vertical, 5)
                        .background(on.wrappedValue ? Color.hitmanRed : Color.white.opacity(0.1), in: .rect(cornerRadius: 6))
                        .contentShape(.rect)
                    }
                    .buttonStyle(.plain).accessibilityAddTraits(on.wrappedValue ? .isSelected : [])
                }
            }
        }.padding(.vertical, 10)
    }

    // MARK: Values

    private var bool: Binding<Bool> {
        Binding { form.settings[field.id]?.bool ?? false } set: { form.settings[field.id] = .bool($0) }
    }
    private var string: Binding<String> {
        Binding { form.settings[field.id]?.string ?? "" } set: { form.settings[field.id] = .string($0) }
    }
    private func number(_ range: ClosedRange<Int>) -> Binding<Int> {
        Binding { form.settings[field.id]?.int ?? range.lowerBound }
            set: { form.settings[field.id] = .int(min(max($0, range.lowerBound), range.upperBound)) }
    }
    private func weight(_ key: String) -> Binding<Int> {
        Binding { form.settings[field.id]?.weights[key] ?? 0 } set: {
            var w = form.settings[field.id]?.weights ?? [:]
            w[key] = $0
            form.settings[field.id] = .weights(w)
        }
    }
    private func member(_ value: String, order: [String]) -> Binding<Bool> {
        Binding { form.settings[field.id]?.list.contains(value) ?? false } set: { on in
            var picked = Set(form.settings[field.id]?.list ?? [])
            if on { picked.insert(value) } else { picked.remove(value) }
            form.settings[field.id] = .list(order.filter(picked.contains))
        }
    }
}

struct ItemPicker: View {
    @Bindable var form: SettingsForm
    let field: Field
    @State private var search = ""
    @Environment(\.dismiss) private var dismiss

    private var picked: [String] { form.settings[field.id]?.list ?? [] }
    private var shown: [String] {
        search.isEmpty ? form.pickableItems : form.pickableItems.filter { $0.localizedStandardContains(search) }
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text(field.label).font(.title2.bold())
            TextField("Search items", text: $search).textFieldStyle(.roundedBorder)
            List(shown, id: \.self) { item in
                Toggle(item, isOn: Binding { picked.contains(item) } set: { on in
                    form.settings[field.id] = .list(on ? (picked + [item]).sorted() : picked.filter { $0 != item })
                }).toggleStyle(.checkbox)
            }
            .overlay { if shown.isEmpty { Text("No items match.").foregroundStyle(Color.soft) } }
            HStack {
                Text("\(picked.count) chosen").foregroundStyle(Color.soft)
                Spacer()
                Button("Clear") { form.settings[field.id] = .list([]) }.buttonStyle(SoloButton()).disabled(picked.isEmpty)
                Button("Done") { dismiss() }.buttonStyle(SoloButton(main: true)).keyboardShortcut(.defaultAction)
            }
        }
        .padding(22).frame(width: 520, height: 520).background(Color.page).tint(.hitmanRed).preferredColorScheme(.dark)
    }
}
