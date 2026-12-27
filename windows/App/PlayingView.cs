using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
namespace ArchipelagoSolo.App;

internal sealed class PlayingView : View
{
    private readonly AppModel model;
    private readonly Live_<string> top, status, bottom;
    private readonly ItemsControl items;
    private readonly MainWindow window;
    private readonly HintsView hints;
    private readonly TextBlock count = Ui.Text("0", color: Ui.Soft), nothing = Ui.Text("New items will show up here.", color: Ui.Soft);
    private IReadOnlyList<LogItem> shown = [];
    private LaunchSequence Seq => model.Sequence;
    private GameDefinition Def => Seq.Definition;

    public PlayingView(AppModel model, MainWindow window)
    {
        (this.model, this.window) = (model, window);
        top = new(() => $"{Seq.Game?.Name}|{Headline()}", () =>
        {
            var name = Ui.Heading(Seq.Game?.Name ?? "");
            name.MaxLines = 2;
            var line = Ui.Text(Headline(), color: Ui.Soft);
            AutomationProperties.SetLiveSetting(line, AutomationLiveSetting.Polite);
            return Ui.Column(6, name, line);
        });
        status = new(() => $"{Seq.Phase}|{string.Join(',', Seq.Parts)}|{model.Feed.Connected}|{string.Join('|', Seq.Steps)}|{Progress()}|{model.Feed.Room}|{model.Feed.Unsent}|{model.Feed.IsUnsaved}|{(Shared() is { } s ? $"{s.Old}{string.Join(',', s.Players)}" : "")}", Status);
        bottom = new(() => $"{Seq.Phase}{Def.Kind}", Bottom);
        items = new() { ItemsPanel = new FuncTemplate<Panel?>(() => new VirtualizingStackPanel()), ItemTemplate = new FuncDataTemplate<LogItem>((i, _) => i is null ? null : Item(i)) };

        var head = Ui.Spread(8, Ui.Heading("Items received", 14), count);
        DockPanel.SetDock(head, Dock.Top);
        DockPanel.SetDock(nothing, Dock.Top);
        head.Margin = new(0, 0, 0, 10);
        var log = new DockPanel();
        log.Children.AddRange([head, nothing, new ScrollViewer { Content = items }]);
        hints = new(model, window) { IsVisible = false };
        Button received = null!, asking = null!;
        void Show(bool h) { (hints.IsVisible, log.IsVisible) = (h, !h); asking.Classes.Set("chosen", h); received.Classes.Set("chosen", !h); }
        (received, asking) = (Ui.Button("Received", () => Show(false)), Ui.Button("Hints", () => Show(true)));
        received.Classes.Add("tab"); asking.Classes.Add("tab");
        Show(false);
        var tabs = Ui.Line_(7, received, asking);
        tabs.Margin = new(0, 0, 0, 12);
        DockPanel.SetDock(tabs, Dock.Top);
        var side = new DockPanel();
        side.Children.AddRange([tabs, new Panel { Children = { log, hints } }]);
        var right = Ui.Card(side);
        var middle = new Grid { ColumnDefinitions = new("*,340"), ColumnSpacing = 26, Margin = new(0, 18, 0, 0) };
        Grid.SetColumn(right, 1);
        middle.Children.AddRange([new ScrollViewer { Content = status }, right]);
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        var page = new DockPanel { Margin = new(26) };
        page.Children.AddRange([top, bottom, middle]);
        Content = page;
    }

    public override void Update()
    {
        top.Update(); status.Update(); bottom.Update(); hints.Update();
        if (ReferenceEquals(shown, model.Feed.Items)) return;
        shown = model.Feed.Items;
        items.ItemsSource = shown.Reverse().ToList();  // newest first
        (count.Text, nothing.IsVisible) = ($"{shown.Count}", shown.Count == 0);
    }

    private Progress? Progress() => Seq.Game is { } g ? model.Progress.GetValueOrDefault(g.Id) : null;

    private bool IsShared => Seq.Game?.IsShared == true;
    private SharedState? Shared() => Seq.Game is { } g ? model.Shared.GetValueOrDefault(g.Id) : null;

    private string Headline()
    {
        if (Seq.Phase == Phase.Stopping) return "Saving your game…";
        if (Seq.Phase == Phase.Starting) return Seq.Parts.GetValueOrDefault(Part.Patcher) == PartState.Starting ? "If Windows asks for permission, choose Yes." : "Getting everything ready…";
        if (Seq.Parts.TryGetValue(Part.Patcher, out var p) && p == PartState.Stopped) return "The patcher needs permission from Windows before HITMAN can open.";
        if (Seq.Parts.Values.Any(s => s.Kind == PartStateKind.Problem)) return "Something needs your attention.";
        if (Seq.ServerMessage is { } m) return m;
        if (Seq.Parts[Part.Game] == PartState.Stopped) return $"{Def.Title} is closed. Reopen it, or save and stop.";
        if (model.Feed.Room == RoomStatus.Reconnecting) return "The room is reconnecting. You can keep playing, and your checks are kept.";
        return Seq.Steps.Count == 0 ? $"{Def.Title} is running." : $"Follow the steps below in {Def.Title}.";
    }

    private AControl Status()
    {
        var all = Ui.Column(0);
        foreach (var p in Def.Parts) all.Children.AddRange([PartRow(p), Ui.Rule()]);
        var on = model.Feed.Connected;
        var link = Ui.Spread(8, Ui.Text("Archipelago connection"), new Border { Width = 8, Height = 8, CornerRadius = new(4), Background = on ? Ui.Good : Ui.Soft },
            Ui.Text(on ? "Connected" : "Not connected", color: on ? Ui.Good : Ui.Soft));
        link.Margin = new(0, 12);
        all.Children.Add(link);
        if (Seq.Steps.Count > 0)
        {
            var steps = Ui.Column(9, Ui.Heading("In the game", 14));
            steps.Children.AddRange(Seq.Steps.Select(s => Ui.Spread(12, Ui.Text(s.Text), s.Copy is { } c ? Ui.CopyButton(c) : null)));
            var card = Ui.Card(steps);
            card.Margin = new(0, 4, 0, 0);
            all.Children.Add(card);
        }
        if (Shared() is { } together) all.Children.Add(Players(together, Seq.Game!.Player));
        else if (Progress() is { } done)
        {
            var line = Ui.Spread(10, Ui.Text("Progress"), Ui.RedBar(done.Fraction, 110), Ui.Text(done.Text));
            line.Margin = new(0, 14);
            all.Children.Add(line);
        }
        return all;
    }

    private static AControl Players(SharedState s, string me)
    {
        var title = Ui.Heading("Players", 14);
        title.Margin = new(0, 14, 0, 4);
        var all = Ui.Column(0, title);
        foreach (var p in s.Players)
        {
            var count = Ui.Text(p.Complete ? "Finished" : $"{p.Done} of {p.Total}");
            (count.Width, count.TextAlignment) = (90, TextAlignment.Right);
            var row = Ui.Spread(12, Ui.Column(1, Ui.Text(p.Name == me ? "You" : p.Name, bold: true, wrap: false), Ui.Text(p.Game, 12.5, Ui.Soft, wrap: false)),
                Ui.RedBar(p.Complete ? 1 : p.Total > 0 ? (double)p.Done / p.Total : 0, 90), count);
            row.Margin = new(0, 8);
            all.Children.AddRange([row, Ui.Rule()]);
        }
        var note = Ui.Text(s.Old ? "archipelago.gg can't be reached, so this may be out of date." : "Updated about once a minute.", 12.5, Ui.Soft);
        note.Margin = new(0, 8);
        all.Children.Add(note);
        return all;
    }

    private AControl PartRow(Part p)
    {
        var state = Seq.Parts.GetValueOrDefault(p);
        var isRoom = p == Part.Server && IsShared;
        var room = isRoom && state == PartState.Running ? model.Feed.Room : null;
        var name = p switch
        {
            Part.Peacock => "Peacock", Part.Server when isRoom => Def.HasPopups ? "Room and item popups" : "Room", Part.Server => Def.HasPopups ? "Your game and item popups" : "Game server",
            Part.Client => "HITMAN client", Part.Patcher => "Patcher", _ => Def.Title,
        };
        var words = Ui.Column(2, Ui.Text(name), state.Kind == PartStateKind.Problem ? Ui.Text(state.Message ?? "", 12.5, Ui.Bad)
            : (room?.Problem() ?? (room is not null && model.Feed.IsUnsaved ? "Checks can't be saved on this computer, so keep this open until they're sent. The disk may be full." : null)) is { } why ? Ui.Text(why, 12.5, Ui.Bad)
            : room is not null && model.Feed.Unsent > 0 ? Ui.Text($"{AppModel.Checks(model.Feed.Unsent)} waiting to be sent", 12.5, Ui.Soft) : null);
        words.VerticalAlignment = VerticalAlignment.Center;
        Button? log = null, retry = null;
        if (p != Part.Game) { log = Ui.Button("Show log", () => model.ShowLog(p), name: $"Show log for {name}"); log.Classes.Remove("plain"); log.Classes.Add("link"); }
        if (Seq.Phase == Phase.Playing && CanRetry(p, state))
        {
            var reopen = p == Part.Game && state == PartState.Stopped;
            retry = Ui.Button(reopen ? $"Reopen {Def.Title}" : "Try again", () => _ = model.Attempt(() => Seq.Retry(p)), main: true, name: reopen ? null : $"Try again: {name}");
        }
        var (word, color) = state.Kind switch
        {
            PartStateKind.Running when isRoom => room switch
            {
                RoomStatus.Connected => ("Connected", Ui.Good), RoomStatus.Reconnecting or RoomStatus.Connecting => ("Reconnecting", Ui.Gold), _ => ("Not connected", Ui.Soft),
            },
            PartStateKind.Running => ("Running", Ui.Good), PartStateKind.Starting => ("Starting…", Ui.Soft), PartStateKind.Problem => ("Problem", Ui.Bad),
            _ => (Seq.Phase == Phase.Starting ? "Waiting" : "Stopped", Ui.Soft),
        };
        var said = Ui.Text(word, color: color);
        (said.MinWidth, said.TextAlignment) = (72, TextAlignment.Right);
        var row = Ui.Spread(12, words, log, retry, said);
        (row.Margin, row.MinHeight) = (new(0, 6), 34);
        return row;
    }

    /// While starting, only the part that stopped the chain can be retried.
    private bool CanRetry(Part p, PartState s) => s.Kind == PartStateKind.Problem
        || s == PartState.Stopped && Def.Parts.TakeWhile(q => q != p).All(q => Seq.Parts[q] == PartState.Running);

    private AControl Bottom()
    {
        var stop = Ui.Button(Seq.Phase == Phase.Stopping ? "Saving…" : "Save and stop", () => _ = model.Attempt(model.SaveAndStop));
        stop.IsEnabled = Seq.Phase == Phase.Playing;
        var guide = Ui.Button("Item guide", () => _ = model.Attempt(() => window.ShowGuide(Def.Kind, Seq.Game)));
        var line = Ui.Spread(16, Ui.Text("Progress saves automatically.", color: Ui.Soft), guide, stop);
        line.Margin = new(0, 14, 0, 0);
        return line;
    }

    private AControl Item(LogItem i)
    {
        var words = Ui.Column(2, Ui.ItemTitle(i, Def.Kind), Ui.Text(i.Origin(Def.Kind), 12.5, Ui.Soft));
        return new Border { BorderBrush = Ui.KindColor(i.Kind), BorderThickness = new(3, 0, 0, 0), Padding = new(10, 0, 8, 0), Margin = new(0, 0, 0, 11), Child = GuideView.Row(words, i.Item, Def.Kind, model, window) };
    }
}
