using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
namespace ArchipelagoSolo.App;

/// A run's spoiler log: what every place gives, an order that finishes the run, and its settings.
internal sealed class SpoilerView : View
{
    private readonly Game game;
    private readonly ItemsControl list;
    private readonly DockPanel filters;
    private readonly TextBox search = new() { PlaceholderText = "Search places and items", Width = 280 };
    private readonly CheckBox left = new() { Content = "Not found yet" }, key = new() { Content = "Key items" };
    private readonly TextBlock count = Ui.Text("", color: Ui.Soft), nothing = Ui.Text("Nothing matches.", color: Ui.Soft);
    private readonly ScrollViewer scroller;
    private readonly List<Button> tabs = [];
    private readonly Dictionary<string, bool> found = [];
    public SpoilerLog Log { get; }

    public SpoilerView(AppModel model, Game game, SpoilerLog log)
    {
        (this.game, Log) = (game, log);
        foreach (var p in log.Places) found[p.Place] = p.Found;
        list = new()
        {
            ItemsPanel = new FuncTemplate<Panel?>(() => new VirtualizingStackPanel()),
            ItemTemplate = new FuncDataTemplate<Func<AControl>>((make, _) => make?.Invoke()),
        };
        AutomationProperties.SetName(search, "Search places and items");
        search.TextChanged += (_, _) => ShowPlaces();
        left.IsCheckedChanged += (_, _) => ShowPlaces();
        key.IsCheckedChanged += (_, _) => ShowPlaces();

        var back = Ui.Button("Back", () => model.Screen = Screen.Start);
        back.HotKey = new KeyGesture(Key.Escape);
        var top = Ui.Spread(8, Ui.Column(3, Ui.Heading("Spoiler log"), Ui.Text(game.Name, color: Ui.Soft, wrap: false)),
            Ui.Button("Open as text", () => _ = model.ShowSpoilerText(game)), back);
        var bar = Ui.Line_(7);
        string[] names = ["Places", .. log.Steps.Count > 0 ? ["Walkthrough"] : Array.Empty<string>(), .. log.More.Select(m => m.Title), .. log.Settings.Count > 0 ? ["Settings"] : Array.Empty<string>()];
        foreach (var name in names)
        {
            var b = Ui.Button(name, () => Choose(name));
            b.Classes.Add("tab");
            tabs.Add(b);
            bar.Children.Add(b);
        }
        filters = new() { Margin = new(0, 0, 0, 12) };
        DockPanel.SetDock(count, Dock.Right);
        filters.Children.AddRange([count, Ui.Line_(18, search, left, key)]);
        (nothing.HorizontalAlignment, nothing.IsVisible) = (HorizontalAlignment.Center, false);
        scroller = new() { Content = list };

        var page = new DockPanel { Margin = new(26) };
        foreach (var c in new AControl[] { top, bar, filters }) DockPanel.SetDock(c, Dock.Top);
        bar.Margin = new(0, 16);
        page.Children.AddRange([top, bar, filters, Ui.Card(new Panel { Children = { scroller, nothing } }, 16)]);
        Content = page;
        Choose("Places");
    }

    public override void Update() { }

    private void Choose(string tab)
    {
        foreach (var b in tabs)
        {
            var on = (string?)b.Content == tab;
            b.Classes.Set("chosen", on);
            AutomationProperties.SetItemStatus(b, on ? "Selected" : "");
        }
        filters.IsVisible = tab == "Places";
        if (tab == "Places") ShowPlaces();
        else if (tab == "Walkthrough") Show(Walkthrough());
        else if (tab == "Settings") Show(Log.Settings.Select(s => (Func<AControl>)(() => SettingRow(s))));
        else Show(Log.More.First(m => m.Title == tab).Lines.Select(l => (Func<AControl>)(() => Line(l))));
    }

    private void Show(IEnumerable<Func<AControl>> rows)
    {
        list.ItemsSource = rows.ToList();
        nothing.IsVisible = list.ItemCount == 0;
        scroller.Offset = default;
    }

    private void ShowPlaces()
    {
        var shown = Log.PlacesMatching(search.Text ?? "", left.IsChecked == true, key.IsChecked == true, game.Kind);
        count.Text = shown.Count == Log.Places.Count ? $"{shown.Count} places" : $"{shown.Count} of {Log.Places.Count}";
        Show(shown.Select(p => (Func<AControl>)(() => Row(p, p.Found))));
    }

    private IEnumerable<Func<AControl>> Walkthrough()
    {
        yield return () => Ui.Text("One order that finishes this run. Yours can be different.", color: Ui.Soft);
        var starts = Log.Steps[0].All(e => e.Place == "");
        for (var i = 0; i < Log.Steps.Count; i++)
        {
            var title = i == 0 && starts ? "You start with" : $"Step {i + (starts ? 0 : 1)}";
            yield return () => Title(title);
            // Some steps, such as beating a boss, aren't places that are checked.
            foreach (var e in Log.Steps[i]) yield return () => Row(e, found.TryGetValue(e.Place, out var f) ? f : null);
        }
    }

    private static AControl Title(string text)
    {
        var t = Ui.Heading(text, 14);
        t.Margin = new(0, 14, 0, 5);
        return t;
    }

    private static AControl Line(string l)
    {
        if (!l.StartsWith('\t')) return Title(l.TrimEnd(':'));
        var t = Ui.Text(l.Trim());
        t.Margin = new(18, 4, 0, 4);
        return t;
    }

    private static AControl SettingRow(SpoilerLog.Setting s)
    {
        var g = new Grid { ColumnDefinitions = new("270,*"), ColumnSpacing = 18, Margin = new(0, 8) };
        var value = Ui.Text(s.Value);
        Grid.SetColumn(value, 1);
        g.Children.AddRange([Ui.Text(s.Name, color: Ui.Soft), value]);
        return Ui.Column(0, g, Ui.Rule());
    }

    /// The place on the left and what it gives on the right.
    private AControl Row(SpoilerLog.Entry e, bool? done)
    {
        var item = new Border { BorderBrush = Ui.KindColor(e.Kind), BorderThickness = new(3, 0, 0, 0), Padding = new(10, 0, 0, 0), Child = Ui.ItemTitle(e.Log, game.Kind), VerticalAlignment = VerticalAlignment.Center };
        if (e.Place == "") { item.Margin = new(0, 5); return item; }
        var mark = Ui.Text(done == true ? "✓" : done == false ? "○" : "", color: done == true ? Ui.Good : Ui.Soft);
        if (done is { } d) AutomationProperties.SetName(mark, d ? "Found" : "Not found yet");
        var place = Ui.Text(e.Log.Origin(game.Kind), color: Ui.Soft);
        var g = new Grid { ColumnDefinitions = new("22,*,*"), Margin = new(0, 5, 12, 5) };
        Grid.SetColumn(place, 1);
        Grid.SetColumn(item, 2);
        g.Children.AddRange([mark, place, item]);
        return g;
    }
}
