using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
namespace ArchipelagoSolo.App;

internal sealed class NewGameView : View
{
    private readonly AppModel model;
    private readonly MainWindow window;
    private readonly SettingsForm form;
    private readonly Live_<string> sidebar, title, fields, problems, footer;
    private readonly ScrollViewer scroller;
    private readonly List<FieldRow> rows = [];
    private PlayersPane? players;
    private string section;
    public SettingsForm Form => form;

    public NewGameView(AppModel model, MainWindow window, SettingsForm form)
    {
        (this.model, this.window, this.form, section) = (model, window, form, form.Sections[0]);
        sidebar = new(() => section + string.Join('|', form.Sections.Select(s => form.ProblemsIn(s).Any())), Sidebar);
        problems = new(() => string.Join('\n', form.ProblemsIn(section).Select(p => p.Message)), () => Ui.Column(8, [.. form.ProblemsIn(section).Select(p => Problem(p.Message))]));
        title = new(() => section, () => { var t = Ui.Heading(section); t.Margin = new(0, 0, 0, 10); return t; });
        fields = new(() => section + '\n' + string.Join('\n', form.Fields(section).Select(f => f.Id)) + form.HintPrice + form.Setup.WithFriends, Fields);
        footer = new(() => $"{form.CreationError}|{form.Problems.FirstOrDefault()?.Message}|{form.Summary}|{form.CanPlay}|{form.IsCreating}|{form.IsChecking}|{form.Setup.WithFriends}|{form.Setup.Count}|{form.Setup.Problem}", Footer);

        var reset = Ui.Button("Reset", form.Reset);
        ToolTip.SetTip(reset, form.Layout.ResetHelp);
        reset.HorizontalAlignment = HorizontalAlignment.Left;
        DockPanel.SetDock(reset, Dock.Bottom);
        var guide = Ui.Button("Item guide", () => _ = model.Attempt(() => window.ShowGuide(form.Game)));
        ToolTip.SetTip(guide, "What every item in this game does");
        (guide.HorizontalAlignment, guide.Margin) = (HorizontalAlignment.Left, new(0, 8, 0, 8));
        DockPanel.SetDock(guide, Dock.Bottom);
        var left = new DockPanel { Margin = new(12) };
        left.Children.AddRange([reset, guide, new ScrollViewer { Content = sidebar }]);
        var side = new Border { Width = 185, Background = Ui.Panel, Child = left };
        DockPanel.SetDock(side, Dock.Left);
        DockPanel.SetDock(footer, Dock.Bottom);
        scroller = new() { Content = new Border { Padding = new(26), Child = Ui.Column(0, title, problems, fields) } };
        var page = new DockPanel();
        page.Children.AddRange([footer, side, scroller]);
        Content = page;
    }

    public void Show(string s) { section = s; scroller.Offset = default; Update(); }

    public override void Update()
    {
        IsEnabled = !form.IsCreating;
        sidebar.Update(); title.Update(); fields.Update(); problems.Update(); footer.Update();
        foreach (var r in rows) r.Update();
        players?.Update();
    }

    private AControl Sidebar()
    {
        var title = Ui.Text(GameDefinition.Of(form.Game).Title, 14, bold: true);
        title.Margin = new(12, 8);
        var all = Ui.Column(3, title);
        foreach (var s in form.Sections)
        {
            var wrong = form.ProblemsIn(s).Any();
            var b = Ui.Button("", () => { Show(s); }, name: wrong ? $"{s}, needs fixing" : s);
            b.Classes.Remove("plain");
            b.Classes.Add("section");
            if (s == section) { b.Classes.Add("chosen"); AutomationProperties.SetItemStatus(b, "Selected"); }
            b.Content = Ui.Spread(8, Ui.Text(s), wrong ? new Border { Width = 8, Height = 8, CornerRadius = new(4), Background = s == section ? Brushes.White : Ui.Red } : null);
            all.Children.Add(b);
            if (s == section) b.AttachedToVisualTree += (_, _) => { if (window.UsedKeyboard) b.Focus(); };
        }
        return all;
    }

    private static AControl Problem(string text) => new Border
    {
        Background = new SolidColorBrush(Color.FromRgb(204, 33, 41), 0.3), CornerRadius = new(7), Padding = new(12, 9), Margin = new(0, 0, 0, 8), Child = Ui.Text("⚠  " + text),
    };

    private AControl Fields()
    {
        rows.Clear();
        players = null;
        if (section == SettingsForm.Players) return players = new PlayersPane(window, form);
        var all = Ui.Column(0);
        if (form.Note(section) is { } note) { var n = Ui.Text(note, color: Ui.Soft); n.Margin = new(0, 0, 0, 6); all.Children.Add(n); }
        foreach (var f in form.Fields(section))
        {
            var r = new FieldRow(form, f, () => window.ShowDialog(new ItemPicker(form, f, window.CloseDialog)));
            rows.Add(r);
            all.Children.AddRange([r, Ui.Rule()]);
            if (f.Id == "name") all.Children.AddRange([Price(), Ui.Rule()]);
        }
        return all;
    }

    private Border Price()
    {
        const string Label = "Hint price";
        var help = form.Setup.WithFriends ? "How many checks earn a hint. Everyone in the room pays the same, and it can't be changed later."
            : "How many checks earn a hint. You can change this later.";
        var all = HintPrice.Offered(form.HintPrice);
        var box = new ComboBox { MinWidth = 150, ItemsSource = all.Select(p => HintPrice.Label(p, null)).ToList(), SelectedIndex = all.IndexOf(form.HintPrice) };
        AutomationProperties.SetName(box, Label);
        AutomationProperties.SetHelpText(box, help);
        box.SelectionChanged += (_, _) => { if (box.SelectedIndex >= 0) form.HintPrice = all[box.SelectedIndex]; };
        return new() { Padding = new(0, 10), Child = Ui.Spread(20, Ui.Column(2, Ui.Text(Label), Ui.Text(help, 12.5, Ui.Soft)), box) };
    }

    private AControl Footer()
    {
        var back = Ui.Button("Back", () => _ = model.Attempt(model.OpenPicker));
        back.IsCancel = true;
        var friends = form.Setup.WithFriends;
        var wrong = form.CreationError ?? form.Problems.FirstOrDefault()?.Message;
        var words = Ui.Text(wrong ?? (!friends ? form.Summary : form.Setup.Problem ?? $"{form.Setup.Count} players. This uploads the game to archipelago.gg."), color: wrong is null ? Ui.Soft : Ui.Bad);
        (words.TextAlignment, words.MaxLines, words.Margin) = (TextAlignment.Center, 3, new(16, 0));
        AutomationProperties.SetLiveSetting(words, AutomationLiveSetting.Polite);
        var play = Ui.Button(form.IsCreating ? "Creating…" : friends ? "Create room" : "Play", () => _ = model.Attempt(model.CreateAndPlay), main: true);
        (play.IsEnabled, play.MinWidth) = (form.CanPlay && !form.IsCreating, 120);
        DockPanel.SetDock(back, Dock.Left);
        DockPanel.SetDock(play, Dock.Right);
        var line = new DockPanel();
        line.Children.AddRange([back, play]);
        if (friends)
        {
            var save = Ui.Button("Save settings file", () => _ = model.Attempt(() => window.SaveSettingsFile(form)));
            ToolTip.SetTip(save, "For a friend who is creating the room");
            (save.IsEnabled, save.Margin) = (form.Setup.NameProblem is null && form.Problems.Count == 0 && !form.IsChecking, new(0, 0, 10, 0));
            DockPanel.SetDock(save, Dock.Right);
            line.Children.Add(save);
        }
        line.Children.Add(words);
        return new Border { Background = Ui.Panel, Padding = new(26, 15), Child = line };
    }
}

/// One setting. It is built once, then follows the form.
internal sealed class FieldRow : UserControl
{
    private readonly SettingsForm form;
    private readonly List<Action> follow = [];
    private bool updating;
    public Field Field { get; }

    public FieldRow(SettingsForm form, Field field, Action choose)
    {
        (this.form, Field) = (form, field);
        Content = new Border { Padding = new(0, 10), Child = Build(choose) };
        Update();
    }

    public void Update()
    {
        updating = true;
        foreach (var f in follow) f();
        updating = false;
    }

    private SettingValue? Value => form.Settings.GetValueOrDefault(Field.Id);
    private void Set(SettingValue v) { if (!updating) form.Set(Field.Id, v); }
    private T Named<T>(T c, string? name = null) where T : AControl { AutomationProperties.SetName(c, name ?? Field.Label); if (Field.Help is { } h) AutomationProperties.SetHelpText(c, h); return c; }
    private AControl Title() => Ui.Column(2, Ui.Text(Field.Label), Field.Help is null ? null : Ui.Text(Field.Help, 12.5, Ui.Soft));
    private AControl Line(AControl c) => Ui.Spread(20, Title(), c);

    private AControl Build(Action choose)
    {
        switch (Field.Control)
        {
            case Control.Text:
                var name = Named(new TextBox { Width = 240, MaxLength = 200, Text = form.Name });
                name.TextChanged += (_, _) => form.Name = name.Text ?? "";
                return Line(name);
            case Control.Toggle:
                return Line(Switch(Field.Label, () => Value?.Bool == true, on => Set(on)));
            case Control.Picker p:
                var box = Named(new ComboBox { MinWidth = 150, MaxWidth = 330, ItemsSource = p.Choices, ItemTemplate = new FuncDataTemplate<Choice>((c, _) => new TextBlock { Text = c?.Label }) });
                box.SelectionChanged += (_, _) => { if (box.SelectedItem is Choice c) Set(c.Value); };
                follow.Add(() =>
                {
                    // Some lists follow another setting, such as the missions to start in.
                    var now = form.Sections.SelectMany(form.Fields).FirstOrDefault(f => f.Id == Field.Id)?.Control is Control.Picker q ? q.Choices : p.Choices;
                    if (!now.SequenceEqual((IEnumerable<Choice>)box.ItemsSource!)) box.ItemsSource = now;
                    box.SelectedItem = now.FirstOrDefault(c => c.Value == Value?.Text);
                });
                return Line(box);
            case Control.Number n: return Line(Number(n.Min, n.Max, 120));
            case Control.NamedNumber n:
                var number = Number(n.Min, n.Max, 140);
                var word = Ui.Text("", color: Ui.Soft);
                follow.Add(() =>
                {
                    var outside = Value is { } v && (v.Int < n.Min || v.Int > n.Max) ? n.Choices.FirstOrDefault(c => c.Value == $"{v.Int}") : null;
                    (number.IsVisible, word.IsVisible, word.Text) = (outside is null, outside is not null, outside?.Label);
                });
                var menu = new MenuFlyout();
                foreach (var c in n.Choices)
                {
                    var v = int.Parse(c.Value);
                    var item = new MenuItem { Header = v >= n.Min && v <= n.Max ? $"{c.Label} ({c.Value})" : c.Label };
                    item.Click += (_, _) => Set(v);
                    menu.Items.Add(item);
                }
                var presets = Named(new Button { Content = "Presets", Flyout = menu }, $"Presets for {Field.Label}");
                presets.Classes.Add("plain");
                return Line(Ui.Line_(6, number, word, presets));
            case Control.Missions: return Missions();
            case Control.Frequency f:
                return Group(f.Choices, c => Ui.Line_(4, [.. new[] { ("Never", 0), ("Normal", 1), ("Often", 3) }.Select(o =>
                {
                    var r = Named(new RadioButton { Content = o.Item1, GroupName = $"{Field.Id} {c.Value}", MinWidth = 0, Margin = new(0, 0, 10, 0) }, $"{c.Label}: {o.Item1}");
                    r.IsCheckedChanged += (_, _) => { if (r.IsChecked == true) Weigh(c.Value, o.Item2); };
                    follow.Add(() => r.IsChecked = Weight(c.Value) == o.Item2);
                    return r;
                })]));
            case Control.Switches s: return Group(s.Choices, c => Switch(c.Label, () => Weight(c.Value) > 0, on => Weigh(c.Value, on ? 1 : 0)));
            case Control.Set s: return Group(s.Choices, c => Switch(c.Label, () => Has(c.Value), on => Put(c.Value, on, s.Choices.Select(x => x.Value))));
            default:
                var text = Ui.Text("", color: Ui.Soft, wrap: false);
                text.MaxWidth = 220;
                follow.Add(() => { var l = Value?.List ?? []; text.Text = l.Count switch { 0 => "Nothing", 1 => l[0], var x => $"{x} items" }; });
                return Line(Ui.Line_(10, text, Ui.Button("Choose…", choose, name: $"Choose, {Field.Label}")));
        }
    }

    private ToggleSwitch Switch(string name, Func<bool> get, Action<bool> set)
    {
        var t = Named(new ToggleSwitch(), name);
        t.IsCheckedChanged += (_, _) => { if (!updating) set(t.IsChecked == true); };
        follow.Add(() => t.IsChecked = get());
        return t;
    }

    private NumericUpDown Number(int min, int max, double width)
    {
        var n = Named(new NumericUpDown { Minimum = min, Maximum = max, Increment = 1, FormatString = "0", Width = width, ClipValueToMinMax = true });
        // An empty box keeps the last number until something is typed.
        n.ValueChanged += (_, e) => { if (e.NewValue is { } v) Set((int)v); };
        n.LostFocus += (_, _) => Update();
        follow.Add(() => { if (Value is { } v && v.Int >= min && v.Int <= max && !(n.IsKeyboardFocusWithin && n.Value is null)) n.Value = v.Int; });
        return n;
    }

    private AControl Group(IReadOnlyList<Choice> choices, Func<Choice, AControl> control)
    {
        var all = Ui.Column(6, Title());
        foreach (var c in choices) { var l = Ui.Spread(20, Ui.Text(c.Label, color: Ui.Soft), control(c)); l.Margin = new(14, 0, 0, 0); all.Children.Add(l); }
        return all;
    }

    private AControl Missions()
    {
        var count = Ui.Text("", color: Ui.Soft);
        var clear = Ui.Button("Clear", () => Set(Array.Empty<string>()));
        var order = form.Levels.Select(l => l.Key).ToList();
        follow.Add(() => { var n = Value?.List.Count ?? 0; (count.Text, clear.IsEnabled) = ($"{n} of {order.Count}", n > 0); });
        var chips = new WrapPanel();
        foreach (var l in form.Levels)
        {
            var b = Named(new ToggleButton { Content = l.Name }, l.Name);
            b.Classes.Add("chip");
            b.IsCheckedChanged += (_, _) => { if (!updating) Put(l.Key, b.IsChecked == true, order); };
            follow.Add(() => { b.IsChecked = Has(l.Key); b.Content = (b.IsChecked == true ? "✓ " : "+ ") + l.Name; });
            chips.Children.Add(b);
        }
        return Ui.Column(10, Ui.Spread(12, Title(), count, clear), chips);
    }

    private int Weight(string key) => Value?.Weights.GetValueOrDefault(key) ?? 0;
    private void Weigh(string key, int n) { if (!updating) Set(new Dictionary<string, int>(Value?.Weights ?? new Dictionary<string, int>()) { [key] = n }); }
    private bool Has(string value) => Value?.List.Contains(value) == true;
    private void Put(string value, bool on, IEnumerable<string> order)
    {
        var picked = (Value?.List ?? []).ToHashSet();
        if (on) picked.Add(value); else picked.Remove(value);
        Set(order.Where(picked.Contains).ToArray());
    }
}

/// Chooses from the hundreds of items in HITMAN.
internal sealed class ItemPicker : UserControl
{
    public ItemPicker(SettingsForm form, Field field, Action done)
    {
        IReadOnlyList<string> Picked() => form.Settings.GetValueOrDefault(field.Id)?.List ?? [];
        var count = Ui.Text("", color: Ui.Soft);
        var none = Ui.Text("No items match.", color: Ui.Soft);
        none.HorizontalAlignment = HorizontalAlignment.Center;
        var list = new ItemsControl { ItemsPanel = new FuncTemplate<Panel?>(() => new VirtualizingStackPanel()) };
        var clear = Ui.Button("Clear", () => { });
        void Count() { var n = Picked().Count; (count.Text, clear.IsEnabled) = ($"{n} chosen", n > 0); }
        list.ItemTemplate = new FuncDataTemplate<string>((item, _) =>
        {
            var box = new CheckBox { Content = item, IsChecked = item is not null && Picked().Contains(item) };
            box.IsCheckedChanged += (_, _) =>
            {
                form.Set(field.Id, (box.IsChecked == true ? Picked().Append(item!).Distinct() : Picked().Where(i => i != item)).Order(StringComparer.Ordinal).ToArray());
                Count();
            };
            return box;
        });
        var search = new TextBox { PlaceholderText = "Search items" };
        AutomationProperties.SetName(search, "Search items");
        void Find()
        {
            var words = search.Text?.Trim() ?? "";
            var found = form.PickableItems.Where(i => i.Contains(words, StringComparison.CurrentCultureIgnoreCase)).ToList();
            (list.ItemsSource, none.IsVisible) = (found, found.Count == 0);
        }
        search.TextChanged += (_, _) => Find();
        clear.Click += (_, _) => { form.Set(field.Id, Array.Empty<string>()); Count(); list.ItemsSource = null; Find(); };
        var ok = Ui.Button("Done", done, main: true);
        (ok.IsDefault, ok.IsCancel) = (true, true);
        var bottom = Ui.Spread(10, count, clear, ok);
        var title = Ui.Heading(field.Label, 20);
        var grid = new Grid { RowDefinitions = new("Auto,Auto,*,Auto"), RowSpacing = 12, Width = 470, Height = 450 };
        var middle = new Panel { Children = { new ScrollViewer { Content = list }, none } };
        AControl[] all = [title, search, middle, bottom];
        for (var i = 0; i < all.Length; i++) { Grid.SetRow(all[i], i); grid.Children.Add(all[i]); }
        Content = grid;
        Find(); Count();
        AttachedToVisualTree += (_, _) => search.Focus();
    }
}
