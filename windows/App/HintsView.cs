using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
namespace ArchipelagoSolo.App;

/// What the player can afford, where to look, and what friends need.
internal sealed class HintsView : View
{
    private readonly AppModel model;
    private readonly MainWindow window;
    private readonly Live_<(HintState?, string?, bool, bool, PhaseKind)> top;
    private readonly Live_<HintState?> lists;
    private HintBoard Board => model.Hints;
    private Game? Run => model.Sequence.Game;

    public HintsView(AppModel model, MainWindow window)
    {
        (this.model, this.window) = (model, window);
        top = new(() => (Board.State, Board.Notice, Board.List is null, Board.ListFailed, model.Sequence.Phase.Kind), Top);
        lists = new(() => Board.State, Lists);
        DockPanel.SetDock(top, Dock.Top);
        var all = new DockPanel();
        all.Children.AddRange([top, new ScrollViewer { Content = lists, Margin = new(0, 12, 0, 0) }]);
        Content = all;
    }

    public override void Update() { top.Update(); lists.Update(); }

    private AControl Top()
    {
        if (Board.State is not { } s)
        {
            var starting = model.Sequence.Phase == Phase.Starting;
            var again = Run is { IsShared: false } && model.Sequence.Phase == Phase.Playing ? Ui.Button("Try again", () => _ = model.Attempt(model.RestartHints)) : null;
            return Ui.Column(12, Ui.Text(starting ? "Hints show up once your run is connected." : "Hints aren't connected right now.", color: Ui.Soft), again);
        }
        var ask = Ui.Button("Ask for a hint", () =>
        {
            Board.DismissNotice();
            if (Run is { } g) window.ShowDialog(new HintPicker(model, g, window.CloseDialog));
        }, main: true);
        ask.IsEnabled = s.Ready > 0 && Board.List is not null;
        var words = Ui.Column(1, Ui.Heading(s.Cost == 0 ? "Hints are free" : s.Ready == 0 ? "No hints ready yet" : $"{s.Ready} hint{(s.Ready == 1 ? "" : "s")} ready", 14),
            s.Cost == 0 ? null : Ui.Text($"{s.Points} point{(s.Points == 1 ? "" : "s")} · {s.Cost} each", 12.5, Ui.Soft));
        var bar = new Grid { Height = 5, ColumnDefinitions = [new(s.Fraction, GridUnitType.Star), new(1 - s.Fraction, GridUnitType.Star)] };
        var back = new Border { Background = Ui.Bar, CornerRadius = new(3) };
        Grid.SetColumnSpan(back, 2);
        bar.Children.AddRange([back, new Border { Background = Ui.Gold, CornerRadius = new(3) }]);
        return Ui.Column(8, Ui.Spread(10, words, ask), bar, Ui.Spread(10, Ui.Text(Explanation(s), 12.5, Ui.Soft), Price(s)), Board.Notice is { } n ? Notice(n) : null,
            Board.ListFailed ? Ui.Spread(10, Notice("The list of items couldn't be loaded."), Ui.Button("Try again", () => _ = model.Attempt(model.RetryHintList))) : null);
    }

    /// Only in solo runs. Everyone in a room pays the same.
    private Button? Price(HintState s)
    {
        if (Run is not { IsShared: false } g || s.Percent is not { } now) return null;
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        foreach (var i in PriceChoices(now, s.Total, p => model.SetHintPrice(g, p))) menu.Items.Add(i);
        var b = new Button { Content = "Change price", Flyout = menu, Padding = new(10, 5), FontSize = 12.5 };
        b.Classes.Add("plain");
        return b;
    }

    internal static IEnumerable<AControl> PriceChoices(int now, int? total, Action<int> choose)
    {
        foreach (var p in HintPrice.Offered(now))
        {
            var i = new MenuItem { Header = HintPrice.Label(p, total), ToggleType = MenuItemToggleType.Radio, IsChecked = p == now };
            i.Click += (_, _) => { if (p != now) choose(p); };
            yield return i;
        }
        yield return new Separator();
        yield return new MenuItem { Header = "Hints you already have are counted at the new price.", IsEnabled = false };
    }

    internal static TextBlock Notice(string text)
    {
        var t = Ui.Text(text, 12.5, Ui.Bad);
        AutomationProperties.SetLiveSetting(t, AutomationLiveSetting.Polite);
        return t;
    }

    private static string Explanation(HintState s) =>
        s.Cost == 0 ? "Ask for as many as you like."
        : s.Each <= 0 ? "Checks don't earn points in this run."
        : s.Ready == 0 ? $"{s.ChecksLeft} more check{(s.ChecksLeft == 1 ? "" : "s")} until your next hint."
        : $"Every check earns {(s.Each == 1 ? "a point" : $"{s.Each} points")}.";

    private AControl Lists()
    {
        var all = Ui.Column(11);
        if (Board.State is not { } s || Run is not { } g) return all;
        all.Children.Add(Title("Where to look"));
        if (!s.ToFind.Any()) all.Children.Add(Ui.Text("Hints you ask for will show up here.", 12.5, Ui.Soft));
        foreach (var h in s.ToFind.OrderBy(h => Board.IsNew(h) ? 0 : 1))
        {
            AControl row = GuideView.Row(Row(h, h.Title(g.Kind), h.Whereabouts(g.Player)), h.Item, g.Kind, model, window);
            all.Children.Add(Board.IsNew(h) ? new Border { Background = Ui.Faint, CornerRadius = new(7), Padding = new(8), Child = row } : row);
        }
        if (s.Friends.Any()) all.Children.Add(Title("Friends need these from you"));
        foreach (var h in s.Friends) all.Children.Add(Row(h, h.Task, $"Has {h.To}'s {h.Item}"));
        if (s.Found.Any()) all.Children.Add(Title("Found"));
        foreach (var h in s.Found)
        {
            var row = Row(h, h.Title(g.Kind), h.Mine ? h.Whereabouts(g.Player) : $"Sent to {h.To}: {h.Task}");
            row.Opacity = 0.6;
            all.Children.Add(row);
        }
        return all;
    }

    private static TextBlock Title(string t) { var h = Ui.Heading(t, 12.5, Ui.Soft); h.Margin = new(0, 4, 0, 0); return h; }
    private static Border Row(Hint h, string title, string detail) =>
        new() { BorderBrush = Ui.KindColor(h.Kind), BorderThickness = new(3, 0, 0, 0), Padding = new(10, 0, 0, 0), Child = Ui.Column(2, Ui.Text(title, bold: true), Ui.Text(detail, 12.5, Ui.Soft)) };
}

/// Everything the player still needs, to choose one from.
internal sealed class HintPicker : UserControl
{
    private readonly AppModel model;
    private readonly Game game;
    private readonly Action done;
    private readonly int before;
    private readonly TextBox search = new() { PlaceholderText = "Search items" };
    private readonly ListBox list = new() { Background = Brushes.Transparent, ItemsPanel = new FuncTemplate<Panel?>(() => new VirtualizingStackPanel()) };
    private readonly TextBlock none = Ui.Text("", color: Ui.Soft), unsure = Ui.Text("Some of these may not be in this run. Asking for one that isn't uses no points.", 12.5, Ui.Soft), price = Ui.Text(""), what = Ui.Text("");
    private readonly WrapPanel groups = new();
    private readonly Button ask;
    private string? group;
    /// Kept here because the list is empty while hints aren't connected.
    private int? chosenId;
    private List<string> shownGroups = [];
    private List<(HintItem, bool)> shown = [];
    private bool updating;
    private HintBoard Board => model.Hints;

    public HintPicker(AppModel model, Game game, Action done)
    {
        (this.model, this.game, this.done, before) = (model, game, done, model.Hints.Successes);
        AutomationProperties.SetName(search, "Search items");
        AutomationProperties.SetName(list, "Items");
        AutomationProperties.SetLiveSetting(price, AutomationLiveSetting.Polite);
        none.HorizontalAlignment = HorizontalAlignment.Center;
        list.ItemTemplate = new FuncDataTemplate<(HintItem Item, bool HasHint)>((x, _) => x.Item is null ? null
            : Ui.Spread(10, Ui.Text(x.Item.Title(game.Kind), wrap: false), x.HasHint ? Ui.Text("Hint ready", color: Ui.Gold) : null, Ui.Text(x.Item.Group, color: Ui.Soft)));
        list.SelectionChanged += (_, _) => { if (updating) return; chosenId = Chosen?.Id; Board.DismissNotice(); Update(); };
        search.TextChanged += (_, _) => Update();
        search.KeyDown += (_, e) => { if (e.Key == Key.Down && shown.Count > 0) { e.Handled = true; list.SelectedIndex = Math.Max(0, list.SelectedIndex); list.ContainerFromIndex(list.SelectedIndex)?.Focus(); } };
        ask = Ui.Button("Get hint", () => { if (Chosen is { } i) _ = model.Attempt(() => model.AskHint(i)); }, main: true);
        var cancel = Ui.Button("Cancel", done);
        (ask.IsDefault, cancel.IsCancel) = (true, true);
        var grid = new Grid { RowDefinitions = new("Auto,Auto,Auto,*,Auto,Auto,Auto"), RowSpacing = 12, Width = 500, Height = 500 };
        AControl[] all = [Ui.Heading("What are you looking for?", 20), search, groups, new Panel { Children = { list, none } }, what, unsure, Ui.Spread(10, price, cancel, ask)];
        for (var i = 0; i < all.Length; i++) { Grid.SetRow(all[i], i); grid.Children.Add(all[i]); }
        Content = grid;
        AttachedToVisualTree += (_, _) => { model.Changed += Update; Update(); search.Focus(); };
        DetachedFromVisualTree += (_, _) => model.Changed -= Update;
    }

    private HintItem? Chosen => list.SelectedItem is ValueTuple<HintItem, bool> x ? x.Item1 : null;

    private void Update()
    {
        if (updating) return;
        if (Board.Successes > before || !model.IsPlaying) { done(); return; }
        updating = true;
        try
        {
            var (s, l) = (Board.State, Board.List);
            var now = s is null || l is null ? shownGroups : l.Groups(s);
            if (now.Count < 2) now = [];
            if (group is not null && !now.Contains(group)) group = null;
            if (!now.SequenceEqual(shownGroups) || groups.Children.Count == 0 && now.Count > 0) { shownGroups = now; ShowGroups(); }
            var items = s is null || l is null ? [] : l.Shown(search.Text ?? "", group, s, game.Kind).Select(i => (i, s.OpenHints(i) > 0)).ToList();
            if (!items.SequenceEqual(shown))
            {
                list.ItemsSource = shown = items;
                list.SelectedIndex = items.FindIndex(x => x.i.Id == chosenId);
            }
            (none.Text, none.IsVisible) = (s is null ? "Hints aren't connected right now." : "No item you still need matches that.", items.Count == 0);
            what.Text = Chosen is { } c ? model.Guide?.Find(c.Name)?.Text ?? "" : "";
            what.IsVisible = what.Text != "";
            unsure.IsVisible = l is { Known: false };
            (price.Text, price.Foreground) = (Board.Notice ?? Price(s), Board.Notice is null ? Ui.Soft : Ui.Bad);
            ask.Content = Board.Asking is null ? "Get hint" : "Asking…";
            ask.IsEnabled = Board.Asking is null && s is not null && Chosen is { } i && s.Ready > 0 && !s.IsWaiting(i);
        }
        finally { updating = false; }
    }

    private string Price(HintState? s) =>
        s is null ? "" : Chosen is not { } i ? "Choose an item you still need."
        : s.IsWaiting(i) ? "You already have a hint for this."
        : s.Ready == 0 ? $"You need {s.Cost - s.Points} more points."
        : s.Cost == 0 ? "Hints are free in this run." : $"Uses {s.Cost} of your {s.Points} points.";

    private void ShowGroups()
    {
        groups.Children.Clear();
        foreach (var g in shownGroups.Count == 0 ? [] : shownGroups.Prepend(null))
        {
            var b = Ui.Button(g ?? "All", () => { });
            b.Classes.Add("tab");
            b.Classes.Set("chosen", g == group);
            b.Margin = new(0, 0, 7, 0);
            b.Click += (_, _) => { group = g; Mark(); Update(); };
            groups.Children.Add(b);
        }
    }

    private void Mark()
    {
        var names = shownGroups.Prepend(null).ToList();
        for (var i = 0; i < groups.Children.Count; i++) groups.Children[i].Classes.Set("chosen", names[i] == group);
    }
}
