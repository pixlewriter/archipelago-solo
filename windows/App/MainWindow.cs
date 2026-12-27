using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
namespace ArchipelagoSolo.App;

public sealed class MainWindow : Window
{
    private readonly AppModel model;
    private readonly ContentControl page = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    private readonly Border cover = new() { Background = new SolidColorBrush(Colors.Black, 0.6), IsVisible = false };
    /// What the open question is about, so the same question isn't built twice.
    private string? asking;
    private bool waiting, canClose;
    internal bool UsedKeyboard { get; private set; }

    public MainWindow(AppModel model)
    {
        this.model = model;
        (Title, Width, Height, MinWidth, MinHeight, Background) = ("Archipelago", 900, 660, 820, 600, Ui.Page);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = new(typeof(MainWindow).Assembly.GetManifestResourceStream("App.ico")!);
        Content = new Panel { Children = { page, cover } };
        model.Changed += Later;
        AddHandler(KeyDownEvent, (_, _) => UsedKeyboard = true, RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, (_, _) => UsedKeyboard = false, RoutingStrategies.Tunnel);
        Refresh();
        Opened += (_, _) => _ = model.Attempt(model.Begin);
    }

    /// Several changes in a row are shown once.
    private void Later()
    {
        if (waiting) return;
        waiting = true;
        Dispatcher.UIThread.Post(() => { waiting = false; Refresh(); });
    }

    private void Refresh()
    {
        View? now = page.Content as View, next =
            model.IsPlaying ? now as PlayingView ?? new PlayingView(model, this)
            : !model.IsReady ? null
            : model is { Screen: Screen.NewGame, Form: { } form } ? now is NewGameView n && n.Form == form ? n : new NewGameView(model, this, form)
            : model is { Screen: Screen.Spoiler, Spoiler: { } s } ? now is SpoilerView v && v.Log == s.Log ? v : new SpoilerView(model, s.Game, s.Log)
            : model.Screen == Screen.Join ? now as JoinView ?? new JoinView(model)
            : model is { Screen: Screen.Room, RoomGame: { } made } ? now is RoomReadyView w && w.Run == made.Id ? w : new RoomReadyView(model, made.Id)
            : model.Screen == Screen.Picker ? now as PickerView ?? new PickerView(model)
            : now as StartView ?? new StartView(model, this);
        if (next is null) page.Content = page.Content ?? new ProgressBar { IsIndeterminate = true, Width = 200, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        else { next.Update(); if (next != now) page.Content = next; }
        AskIfNeeded();
    }

    internal void ShowSection(string s) { Refresh(); (page.Content as NewGameView)?.Show(s); }

    // Questions

    private void AskIfNeeded()
    {
        var phase = model.Sequence.Phase;
        if (model.Message is { } m) Ask("message " + m, "Archipelago", m, ("OK", true, () => model.Message = null));
        else if (model.Warning is { } w)
            Ask("warning " + w.Text, "Before you play", w.Text, ("Continue", true, () => { model.Warning = null; _ = model.Attempt(() => model.PlayAnyway(w.Game)); }), ("Cancel", false, () => model.Warning = null));
        else if (phase is { Kind: PhaseKind.NeedsGameClosed, Game: { } k })
        {
            var title = GameDefinition.Of(k).Title;
            Ask("close " + title, $"Quit {title} first", $"Quit {title}, then try again. This keeps each game's checks separate.",
                ("Try Again", true, () => _ = model.Attempt(model.TryAgain)), ("Cancel", false, model.Sequence.Cancel));
        }
        else if (phase.Kind == PhaseKind.NeedsLeftoversStopped)
            Ask("leftovers", "Another game is still running", $"These are still running from another game: {Names()}. Stop them and continue? Progress is saved.",
                ("Stop Them and Continue", true, () => _ = model.Attempt(model.Sequence.StopLeftoversAndPlay)), ("Cancel", false, model.Sequence.Cancel));
        else if (asking is not null && asking != "") CloseDialog();
    }

    private string Names()
    {
        var all = model.Sequence.Blocking.Select(p => p switch
        {
            Part.Peacock => "Peacock", Part.Server => "the game server", Part.Client => "Archipelago and its client windows", Part.Patcher => "the patcher", _ => "the game",
        }).ToList();
        return all.Count < 3 ? string.Join(" and ", all) : $"{string.Join(", ", all[..^1])}, and {all[^1]}";
    }

    internal void AskToRename(Game g)
    {
        var name = new TextBox { Text = g.Name, MaxLength = 200 };
        AutomationProperties.SetName(name, "Name");
        Ask("", "Rename game", null, name, ("Rename", true, () => model.Rename(g, name.Text ?? "")), ("Cancel", false, () => { }));
        name.Focus();
        name.SelectAll();
    }

    internal void AskToDelete(Game g) => Ask("", $"Move \"{g.Name}\" to the Recycle Bin?",
        (g is { IsShared: true, NeedsRoom: false } ? "The room stays online. " : "") + (g.Kind == GameKind.Hitman ? "You can get it back from there." : "This also moves its farm, world or save. You can get it back from there."),
        ("Move to Recycle Bin", true, () => model.Delete(g)), ("Cancel", false, () => { }));

    internal void AskToManage(Game g) => Ask("", "Manage this room in your browser?",
        "Your browser will be signed in to archipelago.gg as this app. Rooms you made in that browser yourself will no longer be yours there.",
        ("Continue", true, () => _ = model.Attempt(() => model.OpenInBrowser(g))), ("Cancel", false, () => { }));

    internal void Copy(string text) => _ = model.Attempt(async () => { if (Clipboard is { } board) await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(board, text); });

    // Files

    private static readonly FilePickerFileType SettingsFiles = new("Archipelago settings") { Patterns = ["*.yaml", "*.yml"] };

    internal Task AddFriends(SharedSetup setup) => model.Attempt(async () =>
    {
        var picked = await StorageProvider.OpenFilePickerAsync(new() { Title = "Choose your friends' Archipelago settings files", AllowMultiple = true, FileTypeFilter = [SettingsFiles] });
        await model.AddFriends(setup, picked.Select(f => f.TryGetLocalPath()).OfType<string>());
    });

    internal async Task SaveSettingsFile(SettingsForm form)
    {
        var player = form.Setup.Player;
        var to = await StorageProvider.SaveFilePickerAsync(new() { Title = "Save the file for the friend who is creating the room", SuggestedFileName = SuggestedName(player.Name),
            DefaultExtension = "yaml", FileTypeChoices = [SettingsFiles] });
        if (to?.TryGetLocalPath() is { } file) await model.SaveSettings(form, file);
    }

    /// Player names can have signs that file names can't.
    internal static string SuggestedName(string player) => string.Concat(player.Select(c => c < ' ' || "\"<>|:*?\\/".Contains(c) ? '_' : c)) + ".yaml";

    private void Ask(string about, string title, string? words, params (string, bool, Action)[] answers) => Ask(about, title, words, null, answers);

    /// The last answer is also what Esc gives.
    private void Ask(string about, string title, string? words, AControl? extra, params (string Label, bool Main, Action Act)[] answers)
    {
        if (about != "" && asking == about) return;
        var buttons = Ui.Line_(10);
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        for (var i = answers.Length - 1; i >= 0; i--)
        {
            var (label, main, act) = answers[i];
            var b = Ui.Button(label, () => { CloseDialog(); act(); }, main);
            (b.IsDefault, b.IsCancel) = (main, i == answers.Length - 1);
            buttons.Children.Add(b);
        }
        var body = Ui.Column(14, Ui.Heading(title, 19), words is null ? null : Ui.Text(words), extra, buttons);
        body.Width = 400;
        ShowDialog(body);
        asking = about;
        if (extra is null) buttons.Children[^1].Focus();
    }

    /// Covers the page, which can't be used until this closes.
    internal void ShowDialog(AControl inside)
    {
        asking = "";
        page.IsEnabled = false;
        var box = new Border { Background = Ui.Panel, BorderBrush = Ui.Line, BorderThickness = new(1), CornerRadius = new(11), Padding = new(22), Child = inside,
                               HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetControlTypeOverride(box, Avalonia.Automation.Peers.AutomationControlType.Window);
        (cover.Child, cover.IsVisible) = (box, true);
    }

    internal async Task ShowGuide(GameKind k, Game? run = null, int? item = null)
    {
        // Something else may have come up while it loaded.
        if (await model.OpenGuide(k, run, item) is { } p && !cover.IsVisible) ShowDialog(new GuideView(p, CloseDialog));
    }

    internal void CloseDialog()
    {
        (asking, cover.Child, cover.IsVisible, page.IsEnabled) = (null, null, false, true);
        Later();  // another question may be waiting
    }

    // Closing

    internal void AllowClosing() => canClose = true;

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (canClose || !model.IsPlaying) return;
        // Windows allows about five seconds, then ends the server too, which would lose its last minute.
        if (e.CloseReason == WindowCloseReason.OSShutdown) { model.Services.SaveBeforeShutdown(TimeSpan.FromSeconds(4)); return; }
        e.Cancel = true;
        if (model.Sequence.Phase != Phase.Playing) Ask("", "Your game is still starting or saving.", "Try again in a moment.", ("OK", true, () => { }));
        else Ask("", "Save and stop your game?", "Your game needs this app to be open while you play.", ("Save and Stop", true, () => _ = model.Attempt(async () =>
        {
            if (await model.SaveAndStop() != StopResult.Stopped) return;
            canClose = true;
            Close();
        })), ("Keep Playing", false, () => { }));
    }
}
