using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
namespace ArchipelagoSolo.App;

/// A new room: being made, ready to share, or not made yet and what to do about it.
internal sealed class RoomReadyView : View
{
    private readonly AppModel model;
    private readonly Live_<string> body;
    private string typed = "";
    internal Guid Run { get; }

    public RoomReadyView(AppModel model, Guid run)
    {
        (this.model, Run) = (model, run);
        body = new(() => $"{model.RoomGame}|{model.IsMakingRoom}|{model.RoomProblem}", () => model.RoomGame is not { } g ? new Panel()
            : !g.NeedsRoom ? Ready(g) : model.IsMakingRoom ? Making(g) : Failed(g));
        Content = new ScrollViewer { Content = body, Padding = new(26) };
    }

    public override void Update() => body.Update();

    private static AControl Title(string text, string under)
    {
        var line = Ui.Text(under, color: Ui.Soft);
        AutomationProperties.SetLiveSetting(line, AutomationLiveSetting.Polite);
        return Ui.Column(6, Ui.Heading(text), line);
    }

    private Button Later()
    {
        var b = Ui.Button("Later", () => model.Screen = Screen.Start);
        b.IsCancel = true;
        return b;
    }

    private static AControl Making(Game g) => Ui.Column(18, Title("Making your room", $"Uploading {g.Name} to archipelago.gg…"),
        new ProgressBar { IsIndeterminate = true, Width = 200, HorizontalAlignment = HorizontalAlignment.Left });

    private AControl Ready(Game g)
    {
        var link = new SelectableTextBlock { Text = g.Room!.Link, FontFamily = new("Consolas, Menlo, monospace"), TextTrimming = TextTrimming.CharacterEllipsis };
        var play = Ui.Button("Play now", () => { model.Screen = Screen.Start; _ = model.Attempt(() => model.Play(g)); }, main: true);
        play.IsDefault = true;
        return Ui.Column(18, Title("Your room is ready", "Send this link to your friends. It is saved with the run."),
            Ui.Card(Ui.Spread(12, link, Ui.CopyButton(g.Room.Link, "Copy link"))),
            Ui.Text("Anyone with this link can join as any player.", color: Ui.Soft),
            Ui.Card(Ui.Column(6, Ui.Heading("What friends do", 14), Ui.Text("With this app: choose Join a room, then paste the link.", color: Ui.Soft),
                Ui.Text("With another Archipelago setup: open the link and use the address shown there.", color: Ui.Soft))),
            Ui.Line_(10, play, Later()));
    }

    private AControl Failed(Game g)
    {
        TextBox link = null!;
        void Use() => _ = model.Attempt(() => model.UseRoom(link.Text ?? "", g));
        link = Ui.LinkBox(Use);
        link.Text = typed;
        var use = Ui.Button("Use this room", Use);
        use.IsEnabled = !string.IsNullOrWhiteSpace(typed);
        link.TextChanged += (_, _) => { typed = link.Text ?? ""; use.IsEnabled = !string.IsNullOrWhiteSpace(typed); };
        return Ui.Column(18, Title("The room isn't made yet", $"{model.RoomProblem ?? "Your game was created, but its room wasn't."} Your game is kept."),
            Ui.Line_(10, Ui.Button("Try again", () => _ = model.Attempt(() => model.MakeRoom(g)), main: true), Later()),
            Ui.Card(Ui.Column(10, Ui.Heading("Or make it yourself", 14),
                Ui.Spread(12, Ui.Text("1. Upload the game's file at archipelago.gg/uploads."), Ui.Button("Show the file", () => model.ShowUploadFile(g))),
                Ui.Text("2. Choose Create New Room there, then paste the room's link here."), Ui.Spread(10, link, use))));
    }
}
