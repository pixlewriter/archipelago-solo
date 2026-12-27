using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
namespace ArchipelagoSolo.App;

internal sealed class StartView : View
{
    private readonly AppModel model;
    private readonly MainWindow window;
    private readonly Live_<string> list;

    public StartView(AppModel model, MainWindow window)
    {
        (this.model, this.window) = (model, window);
        list = new(() => DateTime.Today + string.Join('\n', model.Games.Select(g => $"{g} {model.Progress.GetValueOrDefault(g.Id)} {IsGone(g)} {GameStore.UnsentOf(g)}")), Build);
        var add = Ui.Button("New game", () => _ = model.Attempt(model.OpenPicker));
        var join = Ui.Button("Join a room", model.OpenJoin);
        join.HotKey = new KeyGesture(Key.J, KeyModifiers.Control);
        add.HotKey = new KeyGesture(Key.N, KeyModifiers.Control);
        var page = new DockPanel { Margin = new(26) };
        var top = Ui.Spread(10, Ui.Heading("Continue game"), join, add);
        top.Margin = new(0, 0, 0, 18);
        DockPanel.SetDock(top, Dock.Top);
        page.Children.AddRange([top, list]);
        Content = page;
    }

    public override void Update() => list.Update();

    private AControl Build()
    {
        if (model.Games.Count == 0)
            return new Panel { Children = { new TextBlock { Text = "You don't have any games yet.", Foreground = Ui.Soft, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } } };
        var all = Ui.Column(9);
        foreach (var group in GameStore.Grouped(model.Games))
        {
            var title = Ui.Heading(GameDefinition.Of(group.Kind).Title, 14, Ui.Soft);
            title.Margin = new(0, 8, 0, 0);
            all.Children.Add(title);
            all.Children.AddRange(group.Games.Select(Row));
        }
        return new ScrollViewer { Content = all, Padding = new(0, 0, 12, 0) };
    }

    private bool IsGone(Game g) => model.Shared.GetValueOrDefault(g.Id)?.Gone == true;

    private AControl Row(Game g)
    {
        var p = model.Progress.GetValueOrDefault(g.Id);
        AControl name = Ui.Text(g.Name, 16, bold: true, wrap: false);
        if (g.IsShared)
        {
            var tag = new Border { Background = new SolidColorBrush(Color.FromRgb(46, 74, 99)), CornerRadius = new(5), Padding = new(7, 2), Margin = new(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                                   Child = Ui.Text("Shared", 11, new SolidColorBrush(Color.FromRgb(207, 230, 250)), bold: true) };
            // The tag follows the name, and a long name is cut before it.
            var line = new Grid { ColumnDefinitions = new("*,Auto"), HorizontalAlignment = HorizontalAlignment.Left };
            Grid.SetColumn(tag, 1);
            line.Children.AddRange([name, tag]);
            name = line;
        }
        var words = Ui.Column(3, name, Ui.Text(Details(g, p), 12.5, Ui.Soft));
        if (GameDefinition.Of(g.Kind).SaveName(Path.Combine(g.Folder, "Saves")) is { } save) words.Children.Add(Ui.Text(save, 12.5, Ui.Soft, wrap: false));
        words.VerticalAlignment = VerticalAlignment.Center;
        words.Margin = new(18, 0, 0, 0);
        var row = new DockPanel();
        row.Children.AddRange([Ui.Picture(g.Kind), words]);

        AControl? bar = p is null ? null : Ui.Column(6, Ui.Text(p.Text, 12.5), Ui.RedBar(p.Fraction, 185));
        if (bar is not null) bar.Width = 185;
        var word = p?.Complete == true ? "Open" : "Continue";
        Button? play = g.IsReadable ? Ui.Button(word, () => _ = model.Attempt(() => model.Play(g)), main: p?.Complete != true, name: $"{word} {g.Name}") : null;
        if (g.NeedsRoom) play = Ui.Button("Finish…", () => model.OpenRoom(g), main: true, name: $"Finish making the room for {g.Name}");
        if (play is not null) (play.MinWidth, play.IsEnabled) = (104, !IsGone(g));
        return Ui.Card(Ui.Spread(18, row, bar, play, More(g)));
    }

    private Button More(Game g)
    {
        MenuItem Item(string label, Action act) { var i = new MenuItem { Header = label }; i.Click += (_, _) => act(); return i; }
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        if (g.IsReadable)
        {
            menu.Items.Add(Item("Rename…", () => window.AskToRename(g)));
            if (!g.IsShared)
            {
                var price = new MenuItem { Header = "Hint Price" };
                foreach (var i in HintsView.PriceChoices(g.HintPrice ?? HintPrice.Usual, model.Progress.GetValueOrDefault(g.Id)?.Total, p => model.SetHintPrice(g, p))) price.Items.Add(i);
                menu.Items.Add(price);
            }
            menu.Items.Add(Item("Item Guide", () => _ = model.Attempt(() => window.ShowGuide(g.Kind, g.NeedsRoom ? null : g))));
            if (g is { NeedsRoom: false, Room: { } room }) menu.Items.Add(Item("Copy Room Link", () => window.Copy(room.Link)));
            if (model.Store.CanManage(g)) menu.Items.Add(Item("Manage Room in Browser…", () => window.AskToManage(g)));
            if (IsGone(g) && GameStore.CanStartOver(g)) menu.Items.Add(Item("New Game with the Same Players", () => _ = model.Attempt(() => model.StartOver(g))));
            if (File.Exists(g.GameFile)) menu.Items.Add(Item("Show Spoiler Log", () => _ = model.OpenSpoilerLog(g)));
            menu.Items.Add(new Separator());
        }
        menu.Items.Add(Item("Delete…", () => window.AskToDelete(g)));
        var b = new Button { Content = "•••", Flyout = menu, Padding = new(10, 7) };
        b.Classes.Add("plain");
        AutomationProperties.SetName(b, $"More for {g.Name}");
        return b;
    }

    private string Details(Game g, Progress? p)
    {
        if (!g.IsReadable) return "This game's files can't be read. They haven't been changed.";
        if (g.NeedsRoom) return "Room not made yet";
        if (IsGone(g)) return "This room no longer exists.";
        if (GameStore.UnsentOf(g) is > 0 and var waiting) return $"{AppModel.Checks(waiting)} waiting to be sent";
        var played = g.LastPlayed is { } d ? $"last played {Day(d.ToLocalTime().Date)}" : "not played yet";
        if (g.Room is { } room)
        {
            var names = room.Others.Select(o => o.Name).ToList();
            return $"{AppModel.Names(["You", .. names.Count > 3 ? [names[0], names[1], $"{names.Count - 2} others"] : names])} · {played}";
        }
        var detail = p is null ? "" : GameDefinition.Of(g.Kind).Layout.Label(p.Detail);
        return detail == "" ? char.ToUpperInvariant(played[0]) + played[1..] : $"{detail} · {played}";
    }

    private static string Day(DateTime d) => (DateTime.Today - d).Days switch
    {
        0 => "today", 1 => "yesterday", _ => d.ToString("MMM d", CultureInfo.CurrentCulture),
    };
}
