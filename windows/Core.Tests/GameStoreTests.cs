using System.Text.Json;
namespace ArchipelagoSolo.Tests;

public sealed class GameStoreTests : IDisposable
{
    private readonly TempFolder dir = new();
    private readonly FakeHelper helper = new();
    private readonly GameStore store;
    private string Root => dir["Games"];
    private string Support => dir["Support"];

    public GameStoreTests() { Directory.CreateDirectory(dir["Bin"]); store = Store(helper); }
    private GameStore Store(IHelper h) => new(Root, Support, h, f => Directory.Move(f, Path.Combine(dir["Bin"], Path.GetFileName(f))));
    public void Dispose() => dir.Dispose();
    private Task<Game> Create(string name, GameKind k = GameKind.Hitman, Settings? s = null) => store.Create(name, k, s ?? []);

    [Fact] public async Task CreateMovesFinishedGameIntoPlace()
    {
        var settings = new Settings { ["goal_amount"] = 3, ["random_targets"] = true, ["missions"] = new[] { "paris" } };
        var g = await Create("Quick Paris run", GameKind.Hitman, settings);
        Assert.Equal(["AP_1.zip", "game.json", "settings.json"], T.Contents(g.Folder));
        Assert.Equal([g.Id.ToString().ToUpperInvariant()], T.Contents(Root));
        Assert.Equal([g], store.Games());
        Assert.True(store.LastSettings(GameKind.Hitman)!.SameAs(settings));
        Assert.True(JsonSerializer.Deserialize<Settings>(File.ReadAllText(Path.Combine(g.Folder, "settings.json")))!.SameAs(settings));
    }

    [Fact] public async Task FailedCreateAddsNothing()
    {
        helper.Fails = true;
        Assert.Equal("Not enough levels", (await Assert.ThrowsAsync<SoloException>(() => Create("x"))).Message);
        Assert.Empty(store.Games());
        Assert.Empty(T.Contents(Root));
    }

    [Fact] public async Task DamagedSaveIsShownAsUnreadable()
    {
        var g = await Create("hurt");
        helper.Damaged = true;
        await Assert.ThrowsAsync<DamagedGameException>(() => store.ProgressOf(g));
        Assert.False(store.Games().Single().IsReadable);
        Assert.Equal("hurt", store.Games().Single().Name);
        helper.Damaged = false;
        await store.ProgressOf(g);
        Assert.True(store.Games().Single().IsReadable);
    }

    [Fact] public async Task StoppedHelperDoesNotMarkGamesDamaged()
    {
        var g = await Create("fine");
        helper.Stopped = true;
        await Assert.ThrowsAsync<SoloException>(() => store.ProgressOf(g));
        Assert.True(store.Games().Single().IsReadable);
    }

    [Fact] public async Task RealTruncatedSaveAndZipAreDamaged()
    {
        using var h = T.RealHelper();
        var real = Store(h);
        var g = await real.Create("real", GameKind.Hitman, (await h.Describe(GameKind.Hitman)).Defaults);
        Assert.Equal(0, (await real.ProgressOf(g)).Done);
        var save = Path.ChangeExtension(g.GameFile, "apsave");
        File.WriteAllBytes(save, [0x78, 0x9c, 1, 2, 3]);
        await Assert.ThrowsAsync<DamagedGameException>(() => real.ProgressOf(g));
        File.Delete(save);
        File.WriteAllText(g.GameFile, "not a zip");
        await Assert.ThrowsAsync<DamagedGameException>(() => real.ProgressOf(g));
    }

    [Fact] public async Task ALockedSaveIsNotCalledDamaged()
    {
        var g = await Create("busy");
        var save = Path.ChangeExtension(g.GameFile, "apsave");
        File.WriteAllText(save, "progress");
        var hold = new FileStream(save, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        _ = Task.Run(async () => { await Task.Delay(700); hold.Dispose(); });
        await store.Prepare(g);
        Assert.Equal("progress", File.ReadAllText(Path.Combine(g.Folder, "Progress backup.apsave")));
        Assert.True(store.Games().Single().IsReadable);
    }

    [Fact] public async Task ASaveLockedTooLongStopsTheStart()
    {
        var g = await Create("busy");
        var save = Path.ChangeExtension(g.GameFile, "apsave");
        File.WriteAllText(save, "progress");
        helper.Damaged = true;  // what the helper would say about a file it can't open
        using (new FileStream(save, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var e = await Assert.ThrowsAsync<SoloException>(() => store.Prepare(g));
            Assert.Equal("Another program is using this run's files. Try again in a moment.", e.Message);
        }
        Assert.True(store.Games().Single().IsReadable);
        Assert.Equal("progress", File.ReadAllText(save));
        Assert.False(File.Exists(Path.Combine(g.Folder, "Progress backup.apsave")));
    }

    [Fact] public async Task ABrieflyLockedRunIsListedAsUsual()
    {
        var g = await store.Create("busy", GameKind.Balatro, new() { ["x"] = 1 });
        Hold.For(Path.Combine(g.Folder, "game.json"), 500);
        var seen = Assert.Single(store.Games());
        Assert.Equal(("busy", GameKind.Balatro, true), (seen.Name, seen.Kind, seen.IsReadable));
        Hold.For(Path.Combine(g.Folder, "game.json"), 500);
        store.Rename(g, "new name");
        Assert.Equal("new name", store.Games().Single().Name);
        Hold.For(Path.Combine(g.Folder, "settings.json"), 500);
        Assert.True(store.RunFor(g).Settings!.ContainsKey("x"));
    }

    [Fact] public async Task ARunLockedForLongKeepsItsNameAndGame()
    {
        var g = await store.Create("busy", GameKind.Balatro, []);
        using var hold = new Hold(Path.Combine(g.Folder, "game.json"));
        var seen = Assert.Single(store.Games());
        Assert.Equal(("busy", GameKind.Balatro, true), (seen.Name, seen.Kind, seen.IsReadable));
    }

    [Fact] public async Task UnreadableSettingsAreNotTakenForNone()
    {
        var g = await Create("x");
        File.WriteAllText(Path.Combine(g.Folder, "settings.json"), "{broken");
        Assert.Null(store.RunFor(g).Settings);
        File.Delete(Path.Combine(g.Folder, "settings.json"));
        Assert.Empty(store.RunFor(g).Settings!);
    }

    [Fact] public async Task AFolderThatCannotBeOpenedDoesNotHideTheOthers()
    {
        if (OperatingSystem.IsWindows()) return;  // folder permissions work differently there
        await Create("fine");
        var shut = Directory.CreateDirectory(Path.Combine(Root, Guid.NewGuid().ToString("D"))).FullName;
        File.SetUnixFileMode(shut, UnixFileMode.None);
        try { Assert.Equal(["fine", "Unreadable game"], store.Games().Select(g => g.Name)); }
        finally { File.SetUnixFileMode(shut, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); }
    }

    [Fact] public async Task AwkwardNames()
    {
        var names = new[] { "a/b", "🎯", new string('n', 300), "same", "same" };
        foreach (var n in names) await Create(n);
        Assert.Equal("My new run", (await Create("   ")).Name);
        Assert.Equal(names.Append("My new run").Order(StringComparer.Ordinal), store.Games().Select(g => g.Name).Order(StringComparer.Ordinal));
    }

    [Fact] public async Task MostRecentlyPlayedComesFirst()
    {
        var a = await Create("a");
        await Create("b");
        await Task.Delay(20);
        store.MarkPlayed(a);
        Assert.Equal(["a", "b"], store.Games().Select(g => g.Name));
    }

    [Fact] public async Task DamagedGameIsListedNotRemoved()
    {
        var bad = await Create("bad");
        await Create("good");
        await Create("good too");
        File.WriteAllText(Path.Combine(bad.Folder, "game.json"), "{");
        Assert.Equal(3, store.Games().Count);
        Assert.Equal([bad.Id], store.Games().Where(g => !g.IsReadable).Select(g => g.Id));
        Assert.Equal(bad.Id, store.Games()[^1].Id);
        Assert.Contains("AP_1.zip", T.Contents(bad.Folder));
    }

    [Fact] public async Task GameWithoutItsFileIsUnreadable()
    {
        var g = await Create("half deleted");
        File.Delete(g.GameFile);
        Assert.False(store.Games().Single().IsReadable);
        Assert.Equal("half deleted", store.Games().Single().Name);
    }

    /// Both apps write the same files, so a run's folder means the same on either.
    [Fact] public async Task ReadsWhatTheMacAppWrites()
    {
        var g = await Create("x");
        File.WriteAllText(Path.Combine(g.Folder, "game.json"),
            """{"name":"Mac run","created":788918400.5,"lastPlayed":788918460,"kind":"terraria","player":"T-abc"}""");
        var read = store.Games().Single();
        Assert.Equal(("Mac run", GameKind.Terraria, "T-abc"), (read.Name, read.Kind, read.Player));
        Assert.Equal(new DateTime(2026, 1, 1, 0, 1, 0, DateTimeKind.Utc), read.LastPlayed);
        store.Rename(read, "again");
        Assert.Contains("788918460", File.ReadAllText(Path.Combine(g.Folder, "game.json")));
    }

    [Fact] public async Task GameWithoutAKindIsHitman()
    {
        var g = await Create("old");
        File.WriteAllText(Path.Combine(g.Folder, "game.json"), """{"name":"old","created":0}""");
        var read = store.Games().Single();
        Assert.True(read.IsReadable);
        Assert.Equal((GameKind.Hitman, "Agent47"), (read.Kind, read.Player));
    }

    [Fact] public async Task KindAndPlayerAreKept()
    {
        await Create("s", GameKind.Stardew);
        store.Rename(store.Games().Single(), "renamed");
        var read = store.Games().Single();
        Assert.Equal((GameKind.Stardew, "stardew-1", "renamed"), (read.Kind, read.Player, read.Name));
    }

    [Fact] public async Task RememberedSettingsAreKeptPerGame()
    {
        await Create("h", GameKind.Hitman, new() { ["a"] = 1 });
        await Create("t", GameKind.Terraria, new() { ["a"] = 2 });
        Assert.Equal(1, store.LastSettings(GameKind.Hitman)!.Int("a"));
        Assert.Equal(2, store.LastSettings(GameKind.Terraria)!.Int("a"));
        Assert.Null(store.LastSettings(GameKind.Shapez));
        Assert.Equal(["last-settings-terraria.json", "last-settings.json"], T.Contents(Support));
    }

    [Fact] public async Task RenameKeepsFolder()
    {
        var g = await Create("before");
        store.Rename(g, "after");
        Assert.Equal(g with { Name = "after" }, store.Games().Single());
    }

    [Fact] public async Task DeleteMovesToTheRecycleBin()
    {
        var g = await Create("x");
        store.Delete(g);
        Assert.Empty(store.Games());
        Assert.Equal([Path.GetFileName(g.Folder)], T.Contents(dir["Bin"]));
    }

    [Fact] public void DamagedLastSettingsAreIgnored()
    {
        store.Remember(new() { ["a"] = 1 }, GameKind.Hitman);
        Assert.NotNull(store.LastSettings(GameKind.Hitman));
        foreach (var bad in new[] { "nope", "{\"a\":1.5}", "{\"a\":null}", "null" })
        {
            File.WriteAllText(Path.Combine(Support, "last-settings.json"), bad);
            Assert.Null(store.LastSettings(GameKind.Hitman));
        }
    }

    [Fact] public async Task RealGameReadsItsSpoilerLog()
    {
        using var h = T.RealHelper();
        var real = Store(h);
        var g = await real.Create("Zoë's", GameKind.Hitman, (await h.Describe(GameKind.Hitman)).Defaults);
        Assert.Equal(10, (await real.ProgressOf(g)).Needed);
        Assert.Contains("Goal Amount:                     10", GameStore.SpoilerLog(g));
        File.WriteAllText(g.GameFile, "x");
        Assert.Equal("This game has no spoiler log.", Assert.Throws<SoloException>(() => GameStore.SpoilerLog(g)).Message);
    }

    private static Game Fake(GameKind k, string name, double? played, double created = 0, bool readable = true) =>
        new(Guid.NewGuid(), k, "p", name, DateTime.UnixEpoch.AddSeconds(created),
            played is { } p ? DateTime.UnixEpoch.AddSeconds(p) : null, "/x", "/x", readable);

    [Fact] public void GroupsFollowTheLatestPlay()
    {
        var groups = GameStore.Grouped([Fake(GameKind.Hitman, "h1", 50), Fake(GameKind.Balatro, "b1", 10),
            Fake(GameKind.Balatro, "b2", 90), Fake(GameKind.Stardew, "s new", null, 70)]);
        Assert.Equal([GameKind.Balatro, GameKind.Stardew, GameKind.Hitman], groups.Select(g => g.Kind));
        Assert.Equal(["b2", "b1"], groups[0].Games.Select(g => g.Name));
    }

    [Fact] public void UnreadableRunsComeLast()
    {
        var groups = GameStore.Grouped([Fake(GameKind.Hitman, "bad", 99, readable: false), Fake(GameKind.Hitman, "good", 1), Fake(GameKind.Shapez, "z", 5)]);
        Assert.Equal([GameKind.Shapez, GameKind.Hitman], groups.Select(g => g.Kind));
        Assert.Equal(["good", "bad"], groups[^1].Games.Select(g => g.Name));
        Assert.Empty(GameStore.Grouped([]));
    }

    [Fact] public void OtherCopiesUseTestRuns()
    {
        var home = dir["Home"];
        var solo = Path.Combine(home, "Archipelago Solo");
        var real = AppStorage.Of(Path.Combine(solo, "App") + Path.DirectorySeparatorChar, home, dir["Local"]);
        Assert.True(real.IsReal);
        Assert.Equal((Path.Combine(solo, "Runs"), Path.Combine(dir["Local"], "Archipelago Solo")), (real.Runs, real.Support));
        foreach (var app in new[] { Path.Combine(solo, "App", "old"), dir["Downloads"], solo })
        {
            var test = AppStorage.Of(app, home, dir["Local"]);
            Assert.False(test.IsReal);
            Assert.Equal((Path.Combine(app, "test-runs", "Runs"), Path.Combine(app, "test-runs", "Support")), (test.Runs, test.Support));
        }
    }
}
