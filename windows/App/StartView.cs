using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
namespace ArchipelagoSolo.App;

internal sealed class StartView : View
{
    private readonly AppModel model;
    private readonly MainWindow window;
    private readonly Live_<string> list;

    public StartView(AppModel model, MainWindow window)
    {
        (this.model, this.window) = (model, window);
        list = new(() => DateTime.Today + string.Join('\n', model.Games.Select(g => $"{g} {model.Progress.GetValueOrDefault(g.Id)}")), Build);
        var add = Ui.Button("New game", () => _ = model.Attempt(model.OpenPicker));
        add.HotKey = new KeyGesture(Key.N, KeyModifiers.Control);
        var page = new DockPanel { Margin = new(26) };
        var top = Ui.Spread(16, Ui.Heading("Continue game"), add);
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

    private AControl Row(Game g)
    {
        var p = model.Progress.GetValueOrDefault(g.Id);
        var words = Ui.Column(3, Ui.Text(g.Name, 16, bold: true, wrap: false), Ui.Text(Details(g, p), 12.5, Ui.Soft));
        if (GameDefinition.Of(g.Kind).SaveName(Path.Combine(g.Folder, "Saves")) is { } save) words.Children.Add(Ui.Text(save, 12.5, Ui.Soft, wrap: false));
        words.VerticalAlignment = VerticalAlignment.Center;
        words.Margin = new(18, 0, 0, 0);
        var row = new DockPanel();
        row.Children.AddRange([Ui.Picture(g.Kind), words]);

        AControl? bar = p is null ? null : Ui.Column(6, Ui.Text(p.Text, 12.5), Ui.RedBar(p.Fraction, 185));
        if (bar is not null) bar.Width = 185;
        var word = p?.Complete == true ? "Open" : "Continue";
        Button? play = g.IsReadable ? Ui.Button(word, () => _ = model.Attempt(() => model.Play(g)), main: p?.Complete != true, name: $"{word} {g.Name}") : null;
        if (play is not null) play.MinWidth = 104;
        return Ui.Card(Ui.Spread(18, row, bar, play, More(g)));
    }

    private Button More(Game g)
    {
        MenuItem Item(string label, Action act) { var i = new MenuItem { Header = label }; i.Click += (_, _) => act(); return i; }
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        if (g.IsReadable)
        {
            menu.Items.Add(Item("Rename…", () => window.AskToRename(g)));
            menu.Items.Add(Item("Show Spoiler Log", () => _ = model.ShowSpoilerLog(g)));
            menu.Items.Add(new Separator());
        }
        menu.Items.Add(Item("Delete…", () => window.AskToDelete(g)));
        var b = new Button { Content = "•••", Flyout = menu, Padding = new(10, 7) };
        b.Classes.Add("plain");
        AutomationProperties.SetName(b, $"More for {g.Name}");
        return b;
    }

    private static string Details(Game g, Progress? p)
    {
        if (!g.IsReadable) return "This game's files can't be read. They haven't been changed.";
        var played = g.LastPlayed is { } d ? $"last played {Day(d.ToLocalTime().Date)}" : "not played yet";
        var detail = p is null ? "" : GameDefinition.Of(g.Kind).Layout.Label(p.Detail);
        return detail == "" ? char.ToUpperInvariant(played[0]) + played[1..] : $"{detail} · {played}";
    }

    private static string Day(DateTime d) => (DateTime.Today - d).Days switch
    {
        0 => "today", 1 => "yesterday", _ => d.ToString("MMM d", CultureInfo.CurrentCulture),
    };
}
