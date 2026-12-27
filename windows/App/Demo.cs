namespace ArchipelagoSolo.App;

/// SOLO_DEMO=1 shows sample games and starts nothing real. The screen tests use it too.
internal static class Demo
{
    public static readonly bool IsOn = Environment.GetEnvironmentVariable("SOLO_DEMO") is { Length: > 0 };

    internal sealed class SampleHelper(HelperClient real) : IHelper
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
        public Task<SharedState> SharedIn(string run, GameKind k) => Task.FromResult(new SharedState(new("checks", 12, 90, false, "", 12, 90),
            [new("Robin", "Balatro", 12, 90, false), new("Sam", "Stardew Valley", 240, 240, true), new("Alex", "Minecraft", 31, 105, false)],
            new([new("Red Deck", "Starting item", "key"), new("Joker", "Ante 1", "useful"), new("Overstock", "From Sam: Quest: Getting Started", "key"), new("Lost Money", "From Alex: Stone Age", "trap")], []),
            Warning, Gone: Gone));
        public Task<RoomLookup> RoomAt(string link) => Task.FromResult(new RoomLookup("aB3dE5", "t", [new("Robin", "Balatro", GameKind.Balatro), new("Sam", "Stardew Valley", GameKind.Stardew),
            new("Alex", "Minecraft", null), new("Kim", "Terraria", GameKind.Terraria, "This run uses Calamity, which this app doesn't set up.")]));
        public Task<RoomLookup.Player[]> PlayersIn(string f) => Task.FromResult<RoomLookup.Player[]>(Path.GetFileName(f) == "a.yaml" ? [new("Sam", "Stardew Valley", GameKind.Stardew)] : [new("Alex", "Minecraft", null)]);
        public async Task<MadeSharedGame> GenerateShared(Settings s, GameKind k, OwnPlayer player, string[] friends, string into) =>
            new((await Generate(s, k, into)).File, "1", 1, [new(player.Name, "Balatro"), .. friends.Select((_, n) => new SharedPlayer(n == 0 ? "Sam" : "Alex", "Stardew Valley"))]);
        public Task<MadeRoom> MakeRoom(string run, string session)
        {
            if (Down) throw new SoloException("The room couldn't be made. archipelago.gg may have changed.");
            File.WriteAllText(session, "sample-session");
            File.WriteAllText(Path.Combine(run, "making.json"), """{"room": "aB3dE5"}""");
            return Task.FromResult(new MadeRoom("aB3dE5", "t"));
        }
        public Task<MadeRoom> UseRoom(string link, string run) => link.Contains("other") ? throw new SoloException("That room is for a different game.") : Task.FromResult(new MadeRoom("byhand", "t"));
        public Task Export(Settings s, GameKind k, OwnPlayer player, string to) => File.WriteAllTextAsync(to, player.Name);
        public bool Down, Gone;
        public string? Warning;
        public Task<HintList> HintItems(string? f, GameKind k, int slot)
        {
            (string, string)[] all = k == GameKind.Hitman
                ? [("Level - Dubai", "Missions"), ("Level - Mumbai", "Missions"), ("Level - Paris", "Missions"), ("Pistol - Silenced Pistol", "Gear"), ("Poison - Emetic Grenade", "Gear"), ("Tool - Lockpick", "Gear"),
                   ("Explosive - An Explosive With A Name That Goes On For Much Longer Than Usual", "Gear"), ("Suit - Tactical Turtleneck", "Outfits"), ("Starting Location - Paris - Attic", "Places"), ("Contract Piece", "Other")]
                : [("Baron", "Jokers"), ("Blueprint", "Jokers"), ("Mime", "Jokers"), ("Ghost Deck", "Decks"), ("Red Stake", "Stakes"), ("The Sun", "Cards"), ("Mega Arcana Pack", "Packs")];
            return Task.FromResult(new HintList(all.Select((x, n) => new HintItem(n, x.Item1, x.Item2, k == GameKind.Hitman ? 1 : null)).ToList(), k == GameKind.Hitman));
        }
        /// The sample runs have no files to read, so they get the numbers a usual run has.
        public async Task<ItemGuide> Guide(GameKind k, string? f, int slot)
        {
            var g = await real.Guide(k, null, 1);
            return f is null ? g : new(g.Items.Select(i => i with { Total = Math.Max(1, i.Steps.Count) }).ToList());
        }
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
        public Task StartServer(Game g) => Start(Part.Server);
        public Task StartClient(string player) => Start(Part.Client);
        public async Task<PatcherResult> StartPatcher() { await Start(Part.Patcher); return PatcherResult.Started; }
        public Task OpenGame(Run r) { Alive.Add(Part.Game); return Task.CompletedTask; }
        public Task<bool> IsAlive(Part p) => Task.FromResult(Alive.Contains(p));
        public void SaveBeforeShutdown(TimeSpan limit) => Alive.Remove(Part.Server);
        public async Task StopPart(Part p) { await Task.Delay(50); Alive.Remove(p); }
        public Task<string?> Trouble(Part p) => Task.FromResult<string?>(null);
        public string Log(Part p) => Path.Combine(Path.GetTempPath(), "nowhere");
        public readonly string Hints = Path.Combine(Path.GetTempPath(), $"solo demo hints {Guid.NewGuid()}");
        public readonly List<int> Asked = [];
        public Task<bool> AskHint(int item) { Asked.Add(item); return Task.FromResult(true); }
        public bool HearsHints { get; set; } = true;
        public Task RestartHints() { HearsHints = true; return Task.CompletedTask; }
        public string HintLog(bool shared) => Hints;
        public readonly List<int> Prices = [];
        public void SetHintPrice(int percent) => Prices.Add(percent);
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

    public static AppModel Model() => Model(out _);
    internal static AppModel Model(out SampleHelper website)
    {
        var folder = Directory.CreateTempSubdirectory("solo demo ").FullName;
        var helper = website = new SampleHelper(Real.Value);
        // Sample runs never reach the real Recycle Bin.
        return new(helper, new SampleServices(), new(Path.Combine(folder, "Runs"), Path.Combine(folder, "Support"), helper, f => Directory.Delete(f, true)),
            new Overlays(), Path.Combine(folder, "no plugin"), () => Task.FromResult<string?>(null)) { Browse = _ => { }, BrowserWait = TimeSpan.Zero };
    }

    public static void OpenGame(AppModel m) => ((SampleServices)m.Services).Alive.Add(Part.Game);
    public static void CloseGame(AppModel m) => ((SampleServices)m.Services).Alive.Remove(Part.Game);

    public static IReadOnlyList<int> Asked(AppModel m) => ((SampleServices)m.Services).Asked;
    /// Adds to what the sample game's server has said about hints.
    public static void Hear(AppModel m, params object[] lines) =>
        File.AppendAllLines(((SampleServices)m.Services).Hints, lines.Select(l => System.Text.Json.JsonSerializer.Serialize(l, Json.Options)));
    public static void SetHearsHints(AppModel m, bool yes) => ((SampleServices)m.Services).HearsHints = yes;
    public static object State(int points, int cost, params Hint[] list) => new { Hints = new HintState(points, cost, 1, [], [.. list], 10, 207) };
    public static IReadOnlyList<int> Prices(AppModel m) => ((SampleServices)m.Services).Prices;
    public static readonly Hint[] SoloHints = [new(5, "Tool - Lockpick", "Itempickup - Crowbar", "Agent47", "Agent47", true, false, "key"), new(90, "Level - Berlin", "Miami Completed", "Agent47", "Agent47", true, true, "key")],
        SharedHints = [new(1, "Blueprint", "Quest: Getting Started", "Sam", "Robin", true, false, "key"), new(91, "Progressive Fishing Rod", "Shop Item 5 at White Stake", "Robin", "Sam", false, false, "useful"),
            new(92, "Rusty Key", "Shop Item 2 at White Stake", "Robin", "Sam", false, true, "key")];

    /// A run shared with two others.
    public static async Task<Game> AddShared(AppModel m)
    {
        var g = await m.Store.Join(new("aB3dE5", "t", null, 1, "Robin", false, [new("Robin", "Balatro"), new("Sam", "Stardew Valley"), new("Alex", "Minecraft")]), GameKind.Balatro);
        m.Store.Rename(g, "Friday group");
        await m.Refresh();
        m.Screen = Screen.Start;
        return m.Games.Single(x => x.Id == g.Id);
    }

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
