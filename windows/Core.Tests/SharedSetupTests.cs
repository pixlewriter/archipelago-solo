using System.Security.AccessControl;
using System.Security.Principal;
namespace ArchipelagoSolo.Tests;

/// Answers like the helper does, and can lose the website.
public sealed class RoomHelper : IHelper
{
    private readonly FakeHelper usual = new();
    public readonly List<string> Calls = [];
    public bool IsDown;
    public async Task<Description> Describe(GameKind k) => (await usual.Describe(k)) with { SharedDeaths = k != GameKind.Hitman };
    public Task<List<Problem>> Validate(Settings s, GameKind k) => usual.Validate(s, k);
    public Task<MadeGame> Generate(Settings s, GameKind k, string into) { Calls.Add("solo"); return usual.Generate(s, k, into); }
    public Task<Progress> ProgressOf(string f, GameKind k) => usual.ProgressOf(f, k);
    public Task<SpoilerLog> SpoilerIn(string f, GameKind k) => usual.SpoilerIn(f, k);
    public Task<Received> ReceivedIn(string f, GameKind k) => usual.ReceivedIn(f, k);
    public Task<MissingChecks> MissingIn(string f, GameKind k) => usual.MissingIn(f, k);
    public Task<RoomLookup.Player[]> PlayersIn(string file) => File.ReadAllText(file) is var name && name == "bad"
        ? throw new SoloException("This isn't an Archipelago settings file.") : Task.FromResult<RoomLookup.Player[]>([new(name, "Balatro", GameKind.Balatro)]);
    public async Task<MadeSharedGame> GenerateShared(Settings s, GameKind k, OwnPlayer player, string[] friends, string into)
    {
        Calls.Add($"shared {player.Name} deaths {player.SharedDeaths}");
        var made = await usual.Generate(s, k, into);
        return new(made.File, Path.GetFileNameWithoutExtension(made.File), 1, [new(player.Name, "shapez"), .. friends.Select(f => new SharedPlayer(File.ReadAllText(f), "Balatro"))]);
    }
    public Task<MadeRoom> MakeRoom(string run, string session)
    {
        Calls.Add("upload");
        return IsDown ? throw new SoloException("The room couldn't be made.") : Task.FromResult(new MadeRoom($"r{Calls.Count}", "t"));
    }
    public Task<MadeRoom> UseRoom(string link, string run) =>
        link.Contains("other") ? throw new SoloException("That room is for a different game.") : Task.FromResult(new MadeRoom("byhand", "t2"));
}

public sealed class SharedSetupTests : IDisposable
{
    private readonly TempFolder dir = new();
    private readonly RoomHelper helper = new();
    private readonly GameStore store;
    public SharedSetupTests() => store = new(dir["Games"], dir["S"], helper, _ => { });
    public void Dispose() => dir.Dispose();

    private async Task<SettingsForm> Form(GameKind k = GameKind.Shapez)
    {
        var f = new SettingsForm(k, await helper.Describe(k), null, helper, store.PlayerName);
        Assert.True(await T.Eventually(() => !f.IsChecking));
        return f;
    }
    private string Friend(string name) => dir.Put($"{Guid.NewGuid()}.yaml", name);
    private async Task<SettingsForm> Ready(params string[] friends)
    {
        var f = await Form();
        (f.Setup.WithFriends, f.Setup.Name) = (true, "Robin");
        foreach (var x in friends) await f.Setup.Add(Friend(x));
        return f;
    }

    [Fact] public async Task JustMeCreatesASoloRun()
    {
        var f = await Form();
        Assert.True(f.Sections[^1] == SettingsForm.Players && !f.Setup.WithFriends && f.CanPlay);
        f.Setup.Name = "way too long for a name";  // doesn't matter alone
        Assert.True(f.CanPlay);
        var g = (await f.Create(store))!;
        Assert.False(g.IsShared);
        Assert.Equal(["AP_1.zip", "game.json", "settings.json"], T.Contents(g.Folder));
        Assert.Equal(["solo"], helper.Calls);
    }

    [Fact] public async Task CreateRoomNeedsTwoPlayers()
    {
        var f = await Ready();
        Assert.False(f.CanPlay);
        Assert.Equal(["Add at least one friend's settings file."], f.ProblemsIn(SettingsForm.Players).Select(p => p.Message));
        await f.Setup.Add(Friend("Sam"));
        Assert.True(f.CanPlay);
        f.Setup.Remove(f.Setup.Friends[0]);
        Assert.False(f.CanPlay);
    }

    [Fact] public async Task NamesAreChecked()
    {
        var s = (await Ready("Sam")).Setup;
        foreach (var (name, problem) in new[] { (" ", "Type your player name."), ("Robin{1}", "Names can't have { } or % in them."), ("A%", "Names can't have { } or % in them."),
                     (new string('a', 17), "Names can have up to 16 characters."), ("sAM", "Two players are called Sam.") })
        {
            s.Name = name;
            Assert.Equal(problem, s.Problem);
        }
        s.Name = " Robin ";
        Assert.Null(s.Problem);
        await s.Add(Friend("SAM"));
        Assert.Equal((1, "Someone called SAM is already in this game."), (s.Friends.Count, s.Refusal));
        await s.Add(Friend("bad"));
        Assert.Equal((1, "This isn't an Archipelago settings file."), (s.Friends.Count, s.Refusal));
        await s.Add(Friend("Alex"));
        Assert.Equal((2, null), (s.Friends.Count, s.Refusal));
    }

    [Fact] public async Task TheNameIsRememberedAndStartsEmpty()
    {
        Assert.Equal("", (await Form()).Setup.Name);
        await (await Ready("Sam")).Create(store);
        Assert.Equal("Robin", (await Form()).Setup.Name);
    }

    [Fact] public async Task AGameThatCannotShareDeathsNeverDoes()
    {
        var s = (await Form(GameKind.Hitman)).Setup;
        s.SharedDeaths = true;
        Assert.False(s.CanShareDeaths || s.Player.SharedDeaths);
    }

    [Fact] public async Task ARoomIsMade()
    {
        var f = await Ready("Sam");
        f.Setup.SharedDeaths = true;
        var g = (await f.Create(store))!;
        Assert.Equal(["shared Robin deaths True"], helper.Calls);  // nothing is uploaded yet
        Assert.True(g is { IsShared: true, NeedsRoom: true, IsReadable: true, Player: "Robin" });
        await Assert.ThrowsAsync<SoloException>(() => store.Prepare(g));
        var made = await store.FinishMaking(g);
        Assert.Equal(new RoomInfo("r2", "t", "AP_1", 1, "Robin", true, [new("Robin", "shapez"), new("Sam", "Balatro")]), made.Room);
        Assert.Equal((false, g.Id), (made.NeedsRoom, made.Id));
        await store.Prepare(made);
    }

    [Fact] public async Task AFailedUploadKeepsTheRun()
    {
        var g = (await (await Ready("Sam")).Create(store))!;
        helper.IsDown = true;
        await Assert.ThrowsAsync<SoloException>(() => store.FinishMaking(g));
        Assert.True(store.Games().Single().NeedsRoom);
        await Assert.ThrowsAsync<SoloException>(() => store.UseRoom("https://archipelago.gg/room/other", g));
        Assert.True(store.Games().Single().NeedsRoom);
        var made = await store.UseRoom("https://archipelago.gg/room/byhand", g);
        Assert.True(made is { NeedsRoom: false, Room: { Room: "byhand", Seed: "AP_1" } });
        Assert.False(store.CanManage(made));  // that room belongs to the browser it was made in
    }

    [Fact] public async Task StartOverMakesANewRun()
    {
        var g = await store.FinishMaking((await (await Ready("Sam")).Create(store))!);
        Directory.CreateDirectory(Path.Combine(g.Folder, "Saves"));
        var (before, room) = (T.Contents(g.Folder), File.ReadAllText(Path.Combine(g.Folder, "room.json")));
        Assert.True(GameStore.CanStartOver(g));
        var made = await store.StartOver(g);
        Assert.NotEqual(g.Id, made.Id);
        Assert.True(made.NeedsRoom && made.Room!.Seed == "AP_2" && made.Name == g.Name && made.Room.Players.SequenceEqual(g.Room!.Players));
        Assert.DoesNotContain("Saves", T.Contents(made.Folder));
        Assert.Equal(before, T.Contents(g.Folder));
        Assert.Equal(room, File.ReadAllText(Path.Combine(g.Folder, "room.json")));
        Assert.False(GameStore.CanStartOver(await store.Join(SharedRunTests.Robins, GameKind.Balatro)));
    }

    /// The real helper and generator, and a stand-in website.
    [Fact] public async Task ARealRoomIsMadeAndConnected()
    {
        using var site = new StandInSite();
        using var web = site.Helper();
        var real = T.SettingsHelper;
        var s = new GameStore(dir["Real"], dir["RS"], real, _ => { }, web);
        await real.Export((await real.Describe(GameKind.Shapez)).Defaults, GameKind.Shapez, new("Sam", false), dir["Sam.yaml"]);
        var f = new SettingsForm(GameKind.Terraria, await real.Describe(GameKind.Terraria), null, real, "Robin");
        Assert.True(f.Setup.CanShareDeaths);
        f.Setup.WithFriends = true;
        await f.Setup.Add(dir["Sam.yaml"]);
        Assert.Equal([GameKind.Shapez], f.Setup.Friends.SelectMany(x => x.Players).Select(p => p.Kind));
        Assert.True(await T.Eventually(() => !f.IsChecking));
        var made = await f.Create(s);
        Assert.True(made is not null, f.CreationError);
        var g = await s.FinishMaking(made!);
        Assert.Contains((await real.SpoilerIn(g.GameFile, GameKind.Terraria, g.Room!.Slot)).Places, p => p.Item.EndsWith(" (for Sam)"));
        Assert.True(s.CanManage(g));
        OnlyTheUserReads(dir["RS/website-session"]);

        using var stage = new Stage();
        stage.Config = stage.Config with { RelayCommand = site.Relay(stage.Port) };
        var services = stage.Services();
        await services.StartServer(g);
        Assert.Equal(["Robin", "Sam"], (await s.SharedOf(g)).Players.Select(p => p.Name).Order());
        await services.StopPart(Part.Server);
    }

    /// Whoever has the session can manage the rooms.
    private static void OnlyTheUserReads(string file)
    {
        if (OperatingSystem.IsWindows()) NoOneElseReads(file);
        else Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void NoOneElseReads(string file)
    {
        SecurityIdentifier[] everyone = [new(WellKnownSidType.WorldSid, null), new(WellKnownSidType.BuiltinUsersSid, null), new(WellKnownSidType.AuthenticatedUserSid, null)];
        var rules = new FileInfo(file).GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier));
        foreach (FileSystemAccessRule r in rules) Assert.False(r.AccessControlType == AccessControlType.Allow && everyone.Contains(r.IdentityReference));
    }
}
