using System.Diagnostics;
using ArchipelagoSolo.Windows;
namespace ArchipelagoSolo.App;

public enum Screen { Start, Picker, NewGame, Spoiler }

/// Joins the parts together and decides which screen shows. Used from the screen's thread only.
public sealed class AppModel : IDisposable
{
    private readonly IHelper helper;
    internal IServices Services { get; }
    internal IOverlays Overlays { get; }
    private readonly HitmanExtras extras;
    private readonly CancellationTokenSource closing = new();
    private Guid? feedGame;
    private Screen screen;
    private string? message;

    public LaunchSequence Sequence { get; }
    public RunFeed Feed { get; } = new();
    public GameStore Store { get; }
    public IReadOnlyList<Game> Games { get; private set; } = [];
    public Dictionary<Guid, Progress> Progress { get; } = [];
    public SettingsForm? Form { get; private set; }
    /// The run whose spoiler log is open.
    public (Game Game, SpoilerLog Log)? Spoiler { get; private set; }
    public bool IsReady { get; private set; }
    /// Games that can't be played yet, and what is missing.
    public Dictionary<GameKind, string> Unavailable { get; } = [];
    public Screen Screen { get => screen; set { screen = value; Tell(); } }
    public string? Message { get => message; set { message = value; Tell(); } }
    /// Raised after anything here, in the launch, the items or the form changes.
    public event Action? Changed;

    public AppModel(IHelper helper, IServices services, GameStore store, IOverlays overlays, string plugin, Func<Task<string?>> contract)
    {
        (this.helper, Services, Store, Overlays) = (helper, services, store, overlays);
        extras = new(plugin, contract, helper, overlays);
        Sequence = new(services, store);
        Sequence.Changed += Tell;
        Feed.Changed += () => { extras.Update(Feed.Items); Tell(); };
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static AppModel Real()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var storage = AppStorage.Of(AppContext.BaseDirectory, home, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        var logs = Path.Combine(storage.Support, "Logs");
        var config = Live.Config(home, logs, () => Live.Steam);
        var services = new LiveServices(config, new WindowsPrograms(config.Python));  // also makes the log folder
        var helper = new HelperClient(config.Python, Path.Combine(AppContext.BaseDirectory, "helper", "solo_helper.py"), Path.Combine(logs, "helper.log"));
        return new(helper, services, new(storage.Runs, storage.Support, helper, RecycleBin.Move), new Overlays(),
            Path.Combine(config.PeacockFolder, "plugins", "archipelago.plugin.js"), HitmanExtras.CurrentContract);
    }

    public void Dispose() { closing.Cancel(); (Overlays as IDisposable)?.Dispose(); (helper as IDisposable)?.Dispose(); }
    private void Tell() => Changed?.Invoke();
    public bool IsPlaying => Sequence.Phase.Kind is PhaseKind.Starting or PhaseKind.Playing or PhaseKind.Stopping;

    public async Task Begin()
    {
        await Refresh();
        IsReady = true;
        if (Games.Count == 0) await OpenPicker(); else Tell();
        for (var n = 1; !closing.IsCancellationRequested; n++)
        {
            try { await Task.Delay(2000, closing.Token); } catch (TaskCanceledException) { return; }
            await Attempt(async () =>
            {
                await Sequence.Poll();
                await UpdateFeed();
                await extras.Poll();
                if (n % 8 == 0 && IsPlaying) await UpdatePlayingProgress();
            });
        }
    }

    public async Task Refresh()
    {
        Games = Store.Games();
        foreach (var g in Games)
            try { Progress[g.Id] = await Store.ProgressOf(g); } catch (Exception) { Progress.Remove(g.Id); }
        Games = Store.Games();  // some may have turned out to be damaged
        Tell();
    }

    public async Task OpenPicker()
    {
        foreach (var k in GameKinds.All)
            if (await Services.Missing(k) is { } m) Unavailable[k] = m; else Unavailable.Remove(k);
        Screen = Screen.Picker;
    }

    public async Task OpenNewGame(GameKind k)
    {
        try
        {
            var form = new SettingsForm(k, await helper.Describe(k), Store.LastSettings(k), helper);
            foreach (var o in form.UnknownOptions) Trace.WriteLine($"The mod has a setting this app doesn't know: {o}");
            form.Changed += Tell;
            Form = form;
            Screen = Screen.NewGame;
        }
        catch (Exception e) { Message = $"The settings couldn't be loaded. {e.Message}"; }
    }

    public async Task CreateAndPlay()
    {
        if (Form is null || await Form.Create(Store) is not { } g) return;
        Games = Store.Games();
        Screen = Screen.Start;
        await Play(g);
    }

    public async Task Play(Game g)
    {
        await Sequence.Play(g);
        await UpdateFeed();
    }

    public async Task TryAgain()
    {
        if (Sequence.Game is not { } g) return;
        Sequence.Cancel();
        await Play(g);
    }

    /// Follows whichever run is being played.
    public async Task UpdateFeed()
    {
        if (!IsPlaying || Sequence.Game is not { } g)
        {
            if (feedGame is not null) { feedGame = null; extras.Stop(); Feed.Clear(); }
            return;
        }
        if (feedGame != g.Id)
        {
            feedGame = g.Id;
            extras.Stop();
            Feed.Clear();
            await LoadReceived(g);
            if (GameDefinition.Of(g.Kind).HasPopups && feedGame == g.Id) await extras.Start(g, Feed.Items);
        }
        Feed.Read(Sequence.Log(Part.Server), g.Player, Sequence.Parts[Part.Server] == PartState.Running);
    }

    private async Task LoadReceived(Game g)
    {
        try { var r = await helper.ReceivedIn(g.GameFile, g.Kind); if (feedGame == g.Id) Feed.SetSaved(r); } catch (Exception) { }
    }

    public async Task UpdatePlayingProgress()
    {
        if (Sequence.Game is not { } g) return;
        if (feedGame == g.Id) await LoadReceived(g);
        try { Progress[g.Id] = await helper.ProgressOf(g.GameFile, g.Kind); Tell(); } catch (Exception) { }
    }

    public async Task<StopResult> SaveAndStop()
    {
        var title = Sequence.Definition.Title;
        var result = await Sequence.SaveAndStop();
        switch (result)
        {
            case StopResult.GameOpen: Message = $"Quit {title} first, so your last checks are saved."; break;
            case StopResult.Stopped: await UpdateFeed(); await Refresh(); break;
            case StopResult.Failed: Message = Sequence.StopProblem; break;
        }
        return result;
    }

    public void Rename(Game g, string name) => Change(() => Store.Rename(g, name));
    public void Delete(Game g) => Change(() => Store.Delete(g));
    private void Change(Action work)
    {
        try { work(); } catch (Exception e) { Message = e.Message; }
        Games = Store.Games();
        Tell();
    }

    public async Task OpenSpoilerLog(Game g)
    {
        try
        {
            Spoiler = (g, await helper.SpoilerIn(g.GameFile, g.Kind));
            if (!IsPlaying) Screen = Screen.Spoiler;
        }
        catch (Exception e) { Message = $"The spoiler log couldn't be opened. {e.Message}"; }
    }

    /// The log as Archipelago wrote it.
    public Task ShowSpoilerText(Game g) => Attempt(async () =>
    {
        var file = Path.Combine(Path.GetTempPath(), $"Spoiler log {g.Id.ToString()[..8]}.txt");
        await File.WriteAllTextAsync(file, GameStore.SpoilerLog(g));
        Open(file);
    });

    public void ShowLog(Part p) => _ = Attempt(() => { Open(Sequence.Log(p)); return Task.CompletedTask; });

    private void Open(string file)
    {
        if (!File.Exists(file)) { Message = "There's no log yet."; return; }
        using var p = Process.Start(OperatingSystem.IsWindows() ? "notepad.exe" : "open", OperatingSystem.IsWindows() ? [file] : ["-t", file]);
    }

    /// Runs something a button asked for, and shows any problem instead of closing the app.
    public async Task Attempt(Func<Task> work)
    {
        try { await work(); } catch (Exception e) { Message = e.Message; }
    }
}
