using System.Diagnostics;
using ArchipelagoSolo.Windows;
namespace ArchipelagoSolo.App;

public enum Screen { Start, Picker, NewGame, Spoiler, Join, Room }

/// Joins the parts together and decides which screen shows. Used from the screen's thread only.
public sealed class AppModel : IDisposable
{
    private readonly IHelper helper;
    internal IServices Services { get; }
    internal IOverlays Overlays { get; }
    private readonly HitmanExtras extras;
    private bool extrasOn;
    private readonly CancellationTokenSource closing = new();
    private Guid? feedGame;
    private Screen screen;
    private string? message;

    public LaunchSequence Sequence { get; }
    public RunFeed Feed { get; } = new();
    public HintBoard Hints { get; } = new();
    public GameStore Store { get; }
    public IReadOnlyList<Game> Games { get; private set; } = [];
    public Dictionary<Guid, Progress> Progress { get; } = [];
    /// How everyone is doing, in the runs shared with others.
    public Dictionary<Guid, SharedState> Shared { get; } = [];
    private readonly Dictionary<Guid, DateTime> askedWebsite = [];
    /// The room found on the join screen.
    public RoomLookup? Found { get; private set; }
    public bool IsLookingUp { get; private set; }
    /// A shared run to ask about before it is opened for the first time, and why.
    public (Game Game, string Text)? Warning { get => warning; set { warning = value; Tell(); } }
    private (Game, string)? warning;
    /// The run whose new room is on screen.
    public Game? RoomGame { get; private set; }
    public bool IsMakingRoom { get; private set; }
    public string? RoomProblem { get; private set; }
    /// Opens a web page. Samples and tests replace it.
    internal Action<string> Browse = page => { using var p = Process.Start(new ProcessStartInfo(page) { UseShellExecute = true }); };
    internal TimeSpan BrowserWait = TimeSpan.FromSeconds(3);
    /// What the items in the run being played do.
    public ItemGuide? Guide { get; private set; }
    public bool GuideFailed { get; private set; }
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
        Hints.Changed += Tell;
        Feed.Changed += () => { extras.Update(Feed.Items); Tell(); };
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static AppModel Real()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var storage = AppStorage.Of(AppContext.BaseDirectory, home, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        var logs = Path.Combine(storage.Support, "Logs");
        var config = Live.Config(home, logs, () => Live.Steam);
        // Test copies can use a stand-in for the website.
        var arguments = Environment.GetCommandLineArgs();
        var at = Array.IndexOf(arguments, "--site");
        string[] site = !storage.IsReal && at >= 0 && at + 1 < arguments.Length ? ["--site", arguments[at + 1]] : [];
        config = config with { RelayCommand = [.. config.RelayCommand, .. site] };
        var services = new LiveServices(config, new WindowsPrograms(config.Python));  // also makes the log folder
        var helper = new HelperClient(config.Python, Path.Combine(AppContext.BaseDirectory, "helper", "solo_helper.py"), Path.Combine(logs, "helper.log"))
            { Balatro = () => Live.Steam.Game("Balatro", "Balatro.exe") is { } f ? Path.Combine(f, "Balatro.exe") : null };
        var web = new HelperClient(config.Python, Path.Combine(AppContext.BaseDirectory, "helper", "solo_helper.py"), Path.Combine(logs, "website.log"), site);
        return new(helper, services, new(storage.Runs, storage.Support, helper, RecycleBin.Move, web), new Overlays(),
            Path.Combine(config.PeacockFolder, "plugins", "archipelago.plugin.js"), HitmanExtras.CurrentContract);
    }

    public void Dispose() { closing.Cancel(); (Overlays as IDisposable)?.Dispose(); (helper as IDisposable)?.Dispose(); Store.Dispose(); }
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
        foreach (var g in Games.Where(g => !g.IsShared))
            try { Progress[g.Id] = await Store.ProgressOf(g); } catch (Exception) { Progress.Remove(g.Id); }
        Games = Store.Games();  // some may have turned out to be damaged
        Tell();
        _ = Attempt(UpdateAllShared);  // the website can be slow, and solo runs shouldn't wait for it
    }

    private async Task UpdateAllShared()
    {
        foreach (var g in Games.Where(g => g is { IsShared: true, IsReadable: true, NeedsRoom: false }).ToList()) await UpdateShared(g);
    }

    /// Asks the website, which has news about once a minute.
    private async Task UpdateShared(Game g)
    {
        if (askedWebsite.TryGetValue(g.Id, out var last) && last > DateTime.UtcNow.AddSeconds(-60) && Shared.ContainsKey(g.Id)) return;
        askedWebsite[g.Id] = DateTime.UtcNow;
        SharedState s;
        try { s = await Store.SharedOf(g); } catch (Exception) { return; }
        (Shared[g.Id], Progress[g.Id]) = (s, s.Progress);
        if (feedGame == g.Id) Feed.SetSaved(s.Received);
        Tell();
    }

    // Joining a room

    public void OpenJoin() { Found = null; Screen = Screen.Join; }

    public async Task LookUp(string link)
    {
        if (IsLookingUp) return;
        (IsLookingUp, Found) = (true, null);
        Tell();
        try
        {
            await FindMissing();
            Found = await Store.RoomAt(link);
        }
        finally { IsLookingUp = false; Tell(); }
    }

    /// Why a player in the room can't be played here, or null.
    public string? Obstacle(RoomLookup.Player p) => p.Kind is not { } k ? "Not in this app" : p.Blocked ?? Unavailable.GetValueOrDefault(k);

    public async Task Join(int n)
    {
        if (Found is not { } room || room.Players[n].Kind is not { } kind) return;
        await Store.Join(room.Info(n), kind);
        Screen = Screen.Start;
        await Refresh();
    }

    // Rooms this app makes

    public void OpenRoom(Game g) { (RoomGame, RoomProblem) = (g, null); Screen = Screen.Room; }

    public Task MakeRoom(Game g) => Finish(g, () => Store.FinishMaking(g), true);
    public Task UseRoom(string link, Game g) => Finish(g, () => Store.UseRoom(link, g), false);

    private async Task Finish(Game g, Func<Task<Game>> work, bool isUpload)
    {
        if (IsMakingRoom) return;
        IsMakingRoom = isUpload;
        Tell();
        try
        {
            var made = await work();
            if (RoomGame?.Id == g.Id) RoomGame = made;
            await Refresh();
        }
        catch (Exception e) { if (isUpload) RoomProblem = e.Message; else Message = e.Message; }
        finally { IsMakingRoom = false; Tell(); }
    }

    /// The copy for uploading by hand has no spoiler log. The run's own file does.
    public void ShowUploadFile(Game g)
    {
        var file = Path.Combine(g.Folder, "Game to upload.zip");
        if (!File.Exists(file)) { Message = "Press Try again first. The file is made then."; return; }
        _ = Attempt(() =>
        {
            using var p = OperatingSystem.IsWindows() ? Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file}\"")) : Process.Start("open", ["-R", file]);
            return Task.CompletedTask;
        });
    }

    public async Task OpenInBrowser(Game g)
    {
        if (Store.OwnerPage is not { } owner || g.Room is not { } room) return;
        Browse(owner);
        await Task.Delay(BrowserWait);  // the browser has to be signed in before it opens the room
        Browse(room.Link);
    }

    public async Task StartOver(Game g)
    {
        var made = await Store.StartOver(g);
        Games = Store.Games();
        OpenRoom(made);
        await MakeRoom(made);
    }

    public async Task AddFriends(SharedSetup setup, IEnumerable<string> files)
    {
        foreach (var f in files)
        {
            await setup.Add(f);
            if (setup.Refusal is not null) return;
        }
    }

    public async Task SaveSettings(SettingsForm form, string file)
    {
        var player = form.Setup.Player;
        try { await helper.Export(form.Settings, form.Game, player, file); Store.RememberName(player.Name); }
        catch (Exception e) { Message = $"The file couldn't be saved. {e.Message}"; }
    }

    public static string Checks(int n) => $"{n} check{(n == 1 ? "" : "s")}";
    public static string Names(IEnumerable<string> names)
    {
        var all = names.ToList();
        return all.Count < 3 ? string.Join(" and ", all) : $"{string.Join(", ", all[..^1])}, and {all[^1]}";
    }

    private async Task FindMissing()
    {
        foreach (var k in GameKinds.All)
            if (await Services.Missing(k) is { } m) Unavailable[k] = m; else Unavailable.Remove(k);
    }

    public async Task OpenPicker()
    {
        await FindMissing();
        Screen = Screen.Picker;
    }

    public async Task OpenNewGame(GameKind k)
    {
        try
        {
            var form = new SettingsForm(k, await helper.Describe(k), Store.LastSettings(k), helper, Store.PlayerName, Store.LastHintPrice);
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
        if (g.NeedsRoom) { OpenRoom(g); await MakeRoom(g); return; }
        Screen = Screen.Start;
        await Play(g);
    }

    public Task Play(Game g)
    {
        if (g.NeedsRoom) { OpenRoom(g); return Task.CompletedTask; }
        if (g.LastPlayed is null && Shared.GetValueOrDefault(g.Id)?.Warning is { } text) { Warning = (g, text); return Task.CompletedTask; }
        return PlayAnyway(g);
    }

    public async Task PlayAnyway(Game g)
    {
        await Sequence.Play(g);
        await UpdateFeed();
    }

    public async Task TryAgain()
    {
        if (Sequence.Game is not { } g) return;
        Sequence.Cancel();
        await PlayAnyway(g);
    }

    /// Follows whichever run is being played.
    public async Task UpdateFeed()
    {
        if (!IsPlaying || Sequence.Game is not { } g)
        {
            if (feedGame is not null) { feedGame = null; extrasOn = false; extras.Stop(); Guide = null; Feed.Clear(); Hints.Clear(); }
            return;
        }
        if (feedGame != g.Id)
        {
            feedGame = g.Id;
            extrasOn = false;
            extras.Stop();
            Feed.Clear();
            Guide = null;
            Hints.Clear();
            _ = Attempt(async () => { await LoadHintList(g); await LoadGuide(g); });
            await LoadReceived(g);
            if (feedGame != g.Id) return;
        }
        // A room only says what was received before once it is connected. That mustn't pop up as new.
        if (!g.IsShared) await StartExtras(g);
        Feed.Read(Sequence.Log(Part.Server), g.Player, Sequence.Parts[Part.Server] == PartState.Running, g.IsShared);
        ReadHints(g);
        if (g.IsShared && Sequence.Phase == Phase.Playing) await StartExtras(g);
    }

    private void ReadHints(Game g) => Hints.ReadFile(Services.HearsHints && Sequence.Parts[Part.Server] == PartState.Running ? Services.HintLog(g.IsShared) : null);

    /// Only whoever created a shared run has its file.
    private static string? FileOf(Game g) => g.Room?.Mine != false && File.Exists(g.GameFile) ? g.GameFile : null;

    private async Task LoadGuide(Game g)
    {
        GuideFailed = false;
        ItemGuide? l = null;
        try { l = await helper.Guide(g.Kind, FileOf(g), g.Room?.Slot ?? 1); } catch (Exception) { }  // the screen says so
        if (feedGame != g.Id) return;
        (Guide, GuideFailed) = (l, l is null);
        Tell();
    }

    public async Task RetryGuide()
    {
        if (Sequence.Game is { } g && feedGame == g.Id && Guide is null) await LoadGuide(g);
    }

    private static Dictionary<string, int> Count(IEnumerable<LogItem> items) => items.GroupBy(i => i.Item).ToDictionary(x => x.Key, x => x.Count());
    /// Copies of each item received in the run being played.
    internal Dictionary<string, int> Have() => Count(Feed.Items);

    /// The guide for a game, or for one run with what the player has. Null after a problem, which is then on screen.
    internal async Task<GuidePage?> OpenGuide(GameKind k, Game? g, int? item)
    {
        try
        {
            if (g is not null && feedGame == g.Id && Guide is { } now) return new(k, g, now, Have(), item);
            var l = await helper.Guide(k, g is null ? null : FileOf(g), g?.Room?.Slot ?? 1);
            var has = g is null ? [] : feedGame == g.Id ? Have() : Count(g.IsShared ? Shared.GetValueOrDefault(g.Id)?.Received.Items ?? [] : (await helper.ReceivedIn(g.GameFile, k)).Items);
            return new(k, g, l, has, item);
        }
        catch (Exception e) { Message = $"The item guide couldn't be opened. {e.Message}"; return null; }
    }

    private async Task LoadHintList(Game g)
    {
        var file = FileOf(g);
        HintList? l = null;
        try { l = await helper.HintItems(file, g.Kind, g.Room?.Slot ?? 1); } catch (Exception) { }  // the screen says so
        if (feedGame == g.Id) Hints.SetList(l);
    }

    public async Task AskHint(HintItem item)
    {
        if (Sequence.Game is not { } g) return;
        await Hints.Ask(item, () => Services.AskHint(item.Id));
        while (Hints.Asking is not null && feedGame == g.Id)
        {
            await Task.Delay(200);
            if (feedGame == g.Id) ReadHints(g);
        }
    }

    public async Task RestartHints()
    {
        await Services.RestartHints();
        await RetryHintList();
    }

    public async Task RetryHintList()
    {
        if (Sequence.Game is { } g && feedGame == g.Id && Hints.List is null) await LoadHintList(g);
    }

    private async Task StartExtras(Game g)
    {
        if (extrasOn || !GameDefinition.Of(g.Kind).HasPopups || feedGame != g.Id) return;
        extrasOn = true;
        await extras.Start(g, Feed.Items);
    }

    private async Task LoadReceived(Game g)
    {
        if (g.IsShared)
        {
            if (Shared.GetValueOrDefault(g.Id) is { } s) Feed.SetSaved(s.Received);
            _ = Attempt(() => UpdateShared(g));
            return;
        }
        try { var r = await helper.ReceivedIn(g.GameFile, g.Kind); if (feedGame == g.Id) Feed.SetSaved(r); } catch (Exception) { }
    }

    public async Task UpdatePlayingProgress()
    {
        if (Sequence.Game is not { } g) return;
        if (feedGame == g.Id) await LoadReceived(g);
        if (!g.IsShared) try { Progress[g.Id] = await helper.ProgressOf(g.GameFile, g.Kind); Tell(); } catch (Exception) { }
    }

    public async Task<StopResult> SaveAndStop()
    {
        var (title, game) = (Sequence.Definition.Title, Sequence.Game);
        var result = await Sequence.SaveAndStop();
        switch (result)
        {
            case StopResult.GameOpen: Message = $"Quit {title} first, so your last checks are saved."; break;
            case StopResult.Stopped:
                if (game is { IsShared: true } g)
                {
                    askedWebsite.Remove(g.Id);
                    if (GameStore.UnsentOf(g) is > 0 and var n) Message = $"{Checks(n)} couldn't be sent to the room yet. They're kept, and sent the next time you open this run.";
                }
                await UpdateFeed(); await Refresh(); break;
            case StopResult.Failed: Message = Sequence.StopProblem; break;
        }
        return result;
    }

    public void Rename(Game g, string name) => Change(() => Store.Rename(g, name));
    /// For a solo run, whether it is being played or not.
    public void SetHintPrice(Game g, int percent)
    {
        Change(() => Store.SetHintPrice(g, percent));
        if (Sequence.Game?.Id == g.Id) Sequence.SetHintPrice(percent);
    }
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
            Spoiler = (g, await helper.SpoilerIn(g.GameFile, g.Kind, g.Room?.Slot ?? 1));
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
