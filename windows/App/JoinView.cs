using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
namespace ArchipelagoSolo.App;

internal sealed class JoinView : View
{
    private readonly AppModel model;
    private readonly TextBox link;
    private readonly Button find;
    private readonly Live_<(RoomLookup?, bool, string)> found;

    public JoinView(AppModel model)
    {
        this.model = model;
        var back = Ui.Button("Back", () => model.Screen = Screen.Start);
        back.IsCancel = true;
        link = Ui.LinkBox(Find);
        link.TextChanged += (_, _) => Update();
        find = Ui.Button("Find room", Find);
        found = new(() => (model.Found, model.IsLookingUp, string.Join('|', model.Unavailable)), Players);
        var top = Ui.Column(18, Ui.Spread(16, Ui.Heading("Join a room"), back), Ui.Column(8, Ui.Text("Room link", color: Ui.Soft), Ui.Spread(10, link, find)));
        top.Margin = new(0, 0, 0, 18);
        DockPanel.SetDock(top, Dock.Top);
        var page = new DockPanel { Margin = new(26) };
        page.Children.AddRange([top, found]);
        Content = page;
        AttachedToVisualTree += (_, _) => link.Focus();
    }

    public override void Update()
    {
        find.IsEnabled = !string.IsNullOrWhiteSpace(link.Text) && !model.IsLookingUp;
        find.Classes.Set("main", model.Found is null);
        find.Classes.Set("plain", model.Found is not null);
        found.Update();
    }

    private void Find() => _ = model.Attempt(() => model.LookUp(link.Text ?? ""));

    private AControl Players()
    {
        if (model.IsLookingUp)
        {
            var wait = Ui.Text("Looking up the room…", color: Ui.Soft);
            AutomationProperties.SetLiveSetting(wait, AutomationLiveSetting.Polite);
            wait.VerticalAlignment = VerticalAlignment.Top;
            return wait;
        }
        if (model.Found is not { } room) return new Panel();
        var all = Ui.Column(9, Ui.Heading("Which player are you?", 14));
        for (var i = 0; i < room.Players.Length; i++)
        {
            var (n, p) = (i, room.Players[i]);
            AControl end;
            if (model.Obstacle(p) is { } why) { var t = Ui.Text(why, 12.5, Ui.Soft); (t.MaxWidth, t.TextAlignment) = (300, TextAlignment.Right); end = t; }
            else end = Ui.Button("This is me", () => _ = model.Attempt(() => model.Join(n)), main: true, name: $"I'm {p.Name}");
            all.Children.Add(Ui.Player(p.Kind, p.Name, p.Game, end));
        }
        return new ScrollViewer { Content = all, Padding = new(0, 0, 12, 0) };
    }
}
