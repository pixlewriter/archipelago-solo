namespace ArchipelagoSolo.App;

/// SOLO_DEMO=1 shows sample games and starts nothing real. The screen tests use it too.
internal static class Demo
{
    public static readonly bool IsOn = Environment.GetEnvironmentVariable("SOLO_DEMO") is { Length: > 0 };

    private sealed class SampleHelper(HelperClient real) : IHelper
    {
        public Task<Description> Describe(GameKind k) => real.Describe(k);
        public Task<List<Problem>> Validate(Settings s, GameKind k) => real.Validate(s, k);
        public async Task<MadeGame> Generate(Settings s, GameKind k, string into)
        {
            var f = Path.Combine(into, "AP_1.zip");
            await File.WriteAllBytesAsync(f, []);
            return new(f, k == GameKind.Hitman ? "Agent47" : "S-Ab12Cd34");
        }
        public Task<Received> ReceivedIn(string f, GameKind k) => Task.FromResult(new Received(k == GameKind.Hitman
            ? [new("Level - Mendoza", "Starting item", "key"), new("Melee - Claw Hammer", "Itempickup - Crowbar"), new("Level - Paris", "Disguise - Chef (Mendoza)", "key")]
            : Enumerable.Range(1, 14).Select(n => new LogItem(n % 5 == 0 ? "Progressive Pickaxe" : $"Resource Pack: {n * 10} Wood", $"Quest {n}: a check with rather a long name",
                new[] { "", "key", "useful", "trap" }[n % 4])).ToList(), []));
        public Task<MissingChecks> MissingIn(string f, GameKind k) => Task.FromResult(new MissingChecks([], ""));
        /// SOLO_SPOILERS=<folder with hitman.zip and so on> shows real logs in the pictures.
        public Task<SpoilerLog> SpoilerIn(string f, GameKind k) => Environment.GetEnvironmentVariable("SOLO_SPOILERS") is { Length: > 0 } folder
            ? real.SpoilerIn(Path.Combine(folder, k.Id() + ".zip"), k)
            : Task.FromResult(new SpoilerLog(["Level - Mendoza"],
                [new("Itempickup - Crowbar", "Level - Paris", "key", true), new("Disguise - Mendoza - Chef", "Melee - Claw Hammer", ""), new("Paris Completed", "Contract Piece", "key")],
                [[new("", "Level - Mendoza", "key")], [new("Itempickup - Crowbar", "Level - Paris", "key")], [new("Boss", "Boss", "key")]],
                [new("Goal Amount", "10")], [new("Community Center", ["[Pantry] Dry Bundle (1 required):", "\t1x Corn"])]));
        public async Task<Progress> ProgressOf(string f, GameKind k)
        {
            var info = await File.ReadAllTextAsync(Path.Combine(Path.GetDirectoryName(f)!, "game.json"));
            if (k != GameKind.Hitman) return new("checks", 61, 240, info.Contains("Quick one"), "", 61, 240);
            if (info.Contains("Paris")) return new("contract_collection", 2, 5, false, "casual", 9);
            return info.Contains("Silent") ? new("level_completion", 1, 1, true, "master", 80) : new("number_of_completions", 4, 10, false, "professional", 41);
        }
    }

    private sealed class SampleServices : IServices
    {
        public readonly HashSet<Part> Alive = [];
        private async Task Start(Part p) { await Task.Delay(150); Alive.Add(p); }
        public Task<string?> Missing(GameKind k) => Task.FromResult(k == GameKind.Shapez ? "shapez's Archipelago mod isn't installed." : null);
        public Task<bool> GameIsRunning(GameKind k) => IsAlive(Part.Game);
        public Task AfterClose(Run r) => Task.CompletedTask;
        public Task<IReadOnlyList<Leftover>> Leftovers() => Task.FromResult<IReadOnlyList<Leftover>>([]);
        public Task Stop(IReadOnlyList<Leftover> l) => Task.CompletedTask;
        public Task StartPeacock() => Start(Part.Peacock);
        public Task StartServer(string f) => Start(Part.Server);
        public Task StartClient() => Start(Part.Client);
        public async Task<PatcherResult> StartPatcher() { await Start(Part.Patcher); return PatcherResult.Started; }
        public Task OpenGame(Run r) { Alive.Add(Part.Game); return Task.CompletedTask; }
        public Task<bool> IsAlive(Part p) => Task.FromResult(Alive.Contains(p));
        public void SaveBeforeShutdown(TimeSpan limit) => Alive.Remove(Part.Server);
        public async Task StopPart(Part p) { await Task.Delay(50); Alive.Remove(p); }
        public Task<string?> Trouble(Part p) => Task.FromResult<string?>(null);
        public string Log(Part p) => Path.Combine(Path.GetTempPath(), "nowhere");
    }

    internal sealed class Overlays : IOverlays
    {
        public readonly List<string> Popups = [];
        public void Popup(string title, string detail) => Popups.Add(title);
        public void List(string title, IReadOnlyList<string> items) { }
    }

    /// Reads the real mods' settings, so all sample models can share one helper.
    private static readonly Lazy<HelperClient> Real = new(() =>
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Archipelago", "venv");
        return new(OperatingSystem.IsWindows() ? Path.Combine(folder, "Scripts", "python.exe") : Path.Combine(folder, "bin", "python"),
                   Path.Combine(AppContext.BaseDirectory, "helper", "solo_helper.py"));
    });

    public static AppModel Model()
    {
        var folder = Directory.CreateTempSubdirectory("solo demo ").FullName;
        var helper = new SampleHelper(Real.Value);
        // Sample runs never reach the real Recycle Bin.
        return new(helper, new SampleServices(), new(Path.Combine(folder, "Runs"), Path.Combine(folder, "Support"), helper, f => Directory.Delete(f, true)),
            new Overlays(), Path.Combine(folder, "no plugin"), () => Task.FromResult<string?>(null));
    }

    public static void OpenGame(AppModel m) => ((SampleServices)m.Services).Alive.Add(Part.Game);
    public static void CloseGame(AppModel m) => ((SampleServices)m.Services).Alive.Remove(Part.Game);

    public static async Task AddSamples(AppModel m)
    {
        foreach (var (k, name) in new[]
        {
            (GameKind.Terraria, "First world"), (GameKind.Shapez, "Factory"), (GameKind.Stardew, "Community Center run"), (GameKind.Balatro, "Quick one"),
            (GameKind.Hitman, "Silent Assassin only"), (GameKind.Hitman, "Quick Paris run with a very long name that keeps going well past the edge of the window"),
            (GameKind.Balatro, "Jokers first"), (GameKind.Hitman, "Freelancer-style"),
        }) m.Store.MarkPlayed(await m.Store.Create(name, k, []));
        await m.Refresh();
        m.Screen = Screen.Start;
    }
}
