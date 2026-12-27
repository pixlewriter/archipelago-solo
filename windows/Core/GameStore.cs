using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
namespace ArchipelagoSolo;

public sealed record GameGroup(GameKind Kind, IReadOnlyList<Game> Games);

/// Every run has its own folder, named by an ID that never changes. The files in it are the same as the Mac app's.
/// Recycle moves a folder to the Recycle Bin.
public sealed class GameStore : IDisposable
{
    private readonly string root, support;
    private readonly IHelper helper;
    /// Asks the website. It is a helper of its own, so a slow website never holds up solo runs.
    private readonly IHelper web;
    private readonly Action<string> recycle;
    /// Games whose files were found damaged when last read.
    private readonly HashSet<Guid> damaged = [];
    /// What each game's file said when last read, for when another program holds it.
    private readonly Dictionary<Guid, Info> known = [];

    public GameStore(string root, string support, IHelper helper, Action<string> recycle, IHelper? web = null)
    {
        (this.root, this.support, this.helper, this.recycle, this.web) = (root, support, helper, recycle, web ?? helper);
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(support);
    }

    /// Kind and Player are missing in runs made before the Mac app knew other games. Those are HITMAN's.
    private sealed record Info(string Name, [property: JsonConverter(typeof(MacDate))] DateTime Created,
        [property: JsonConverter(typeof(MacDate))] DateTime? LastPlayed = null, GameKind? Kind = null, string? Player = null, int? HintPrice = null);

    /// Most recently played first. Damaged games come last.
    public IReadOnlyList<Game> Games() => NewestFirst(Directory.GetDirectories(root).Select(Read).OfType<Game>());

    private static List<Game> NewestFirst(IEnumerable<Game> games) =>
        games.OrderByDescending(g => g.IsReadable).ThenByDescending(g => g.LastUsed).ToList();

    /// One group per game with runs. The game played most recently comes first.
    public static IReadOnlyList<GameGroup> Grouped(IEnumerable<Game> games) =>
        NewestFirst(games).GroupBy(g => g.Kind).Select(g => new GameGroup(g.Key, [.. g]))
            .OrderByDescending(g => g.Games[0].IsReadable).ThenByDescending(g => g.Games[0].LastUsed).ToList();

    private Game? Read(string folder)
    {
        if (!Guid.TryParseExact(Path.GetFileName(folder), "D", out var id)) return null;
        Info? info = null;
        string? file = null;
        try
        {
            info = JsonSerializer.Deserialize<Info>(SafeFile.Read(InfoFile(folder)), Json.Options);
            if (info?.Name is null) info = null; else known[id] = info;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException or JsonException) { }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { info = known.GetValueOrDefault(id); }
        try { file = NewestGame(folder); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        // With a damaged room it is no solo run either: played as one, its checks would go nowhere.
        var (hasRoom, room) = RoomIn(folder);
        return new(id, info?.Kind ?? GameKind.Hitman, info?.Player ?? "Agent47", info?.Name ?? "Unreadable game",
            info?.Created ?? DateTime.MinValue, info?.LastPlayed, folder, file ?? Path.Combine(folder, "missing.zip"),
            info is not null && (hasRoom ? room is not null : file is not null) && !damaged.Contains(id), room, info?.HintPrice);
    }

    /// What each room's file said when last read, for when another program holds it.
    private readonly Dictionary<string, RoomInfo> rooms = [];

    private (bool, RoomInfo?) RoomIn(string folder)
    {
        try
        {
            var room = JsonSerializer.Deserialize<RoomInfo>(SafeFile.Read(RoomFile(folder)), Json.Options);
            if (room is not { IsComplete: true }) return (true, null);
            rooms[folder] = room;
            return (true, room);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return (false, null); }
        catch (JsonException) { return (true, null); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return (true, rooms.GetValueOrDefault(folder)); }
    }

    public async Task<Game> Create(string name, GameKind kind, Settings settings, int? hintPrice = null)
    {
        var game = await Build(name, kind, async folder =>
        {
            var made = await helper.Generate(settings, kind, folder);
            Save(Path.Combine(folder, "settings.json"), settings);
            return made.Player;
        }, hintPrice);
        Remember(settings, kind);
        RememberHintPrice(hintPrice);
        return game;
    }

    /// Fills a hidden folder first, then moves it into place, so a half-made game is never listed.
    /// Fill puts the run's files there and gives the player's name.
    private async Task<Game> Build(string name, GameKind kind, Func<string, Task<string>> fill, int? hintPrice = null)
    {
        var draft = Path.Combine(root, $".creating-{Guid.NewGuid():D}");
        Directory.CreateDirectory(draft);
        try
        {
            var player = await fill(draft);
            Write(new(Clean(name), DateTime.UtcNow, null, kind, player, hintPrice), draft);
            var folder = Path.Combine(root, Guid.NewGuid().ToString("D").ToUpperInvariant());
            await SafeFile.Retry(() => { Directory.Move(draft, folder); return true; });
            return Read(folder) is { IsReadable: true } game ? game : throw new SoloException("The new game couldn't be saved.");
        }
        catch
        {
            try { if (Directory.Exists(draft)) Directory.Delete(draft, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    private static void Save(string file, object value) => File.WriteAllBytes(file, JsonSerializer.SerializeToUtf8Bytes(value, value.GetType(), Json.Options));

    // Shared runs

    private const string FriendsFolder = "Friends";
    private static string RoomFile(string folder) => Path.Combine(folder, "room.json");
    private string SessionFile => Path.Combine(support, "website-session");
    private string NameFile => Path.Combine(support, "player-name");

    private static string? TextOf(string file)
    {
        try { return System.Text.Encoding.UTF8.GetString(SafeFile.Read(file)).Trim(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    public string PlayerName => TextOf(NameFile) ?? "";
    public void RememberName(string name)
    {
        try { SafeFile.Replace(NameFile, System.Text.Encoding.UTF8.GetBytes(name)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private string HintPriceFile => Path.Combine(support, "hint-price");
    /// The price the last new run got.
    public int LastHintPrice => int.TryParse(TextOf(HintPriceFile), out var p) && p is >= 0 and <= 100 ? p : HintPrice.Usual;
    private void RememberHintPrice(int? p)
    {
        if (p is null) return;
        try { SafeFile.Replace(HintPriceFile, System.Text.Encoding.UTF8.GetBytes($"{p}")); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public Task<RoomLookup> RoomAt(string link) => web.RoomAt(link);

    /// Adds a run for one player in a room, or gives the one that is there already.
    public async Task<Game> Join(RoomInfo r, GameKind kind) =>
        Games().FirstOrDefault(g => g.Room is { } m && m.Room == r.Room && m.Slot == r.Slot) ?? await Build(r.RunName, kind, folder =>
        {
            Save(RoomFile(folder), r);
            if (kind == GameKind.Terraria) Save(Path.Combine(folder, "settings.json"), TerrariaSetup.UsualExtras);
            return Task.FromResult(r.Player);
        });

    /// Creates the game on this computer. Nothing is uploaded until FinishMaking.
    public async Task<Game> CreateShared(string name, GameKind kind, Settings settings, OwnPlayer player, string[] friends)
    {
        var game = await Build(name, kind, async folder =>
        {
            // The friends' files are kept, for making the game again if its room ever goes away.
            var kept = Directory.CreateDirectory(Path.Combine(folder, FriendsFolder)).FullName;
            var copies = friends.Select((f, n) => { var to = Path.Combine(kept, $"{n + 1}.yaml"); File.Copy(f, to); return to; }).ToArray();
            var made = await helper.GenerateShared(settings, kind, player, copies, folder);
            Save(Path.Combine(folder, "settings.json"), settings);
            Save(Path.Combine(folder, "player.json"), player);
            Save(RoomFile(folder), new RoomInfo("", "", made.Seed, made.Slot, player.Name, true, made.Players));
            return player.Name;
        }, player.HintPrice);
        Remember(settings, kind);
        RememberName(player.Name);
        RememberHintPrice(player.HintPrice);
        return game;
    }

    /// Uploads the game and opens its room. Trying again after a failure carries on where it stopped.
    public async Task<Game> FinishMaking(Game g) => g.NeedsRoom ? Put(await web.MakeRoom(g.Folder, SessionFile), g) : g;

    /// Uses a room the person made at the website themselves.
    public async Task<Game> UseRoom(string link, Game g) => Put(await web.UseRoom(link, g.Folder), g);

    private Game Put(MadeRoom made, Game g)
    {
        if (g.Room is not { } room) throw new SoloException("This run isn't shared.");
        SafeFile.Replace(RoomFile(g.Folder), JsonSerializer.SerializeToUtf8Bytes(room with { Room = made.Room, Tracker = made.Tracker }, Json.Options));
        return Read(g.Folder) ?? throw new SoloException("The room couldn't be saved.");
    }

    public void Dispose() { if (web != helper) (web as IDisposable)?.Dispose(); }

    private string? Session => TextOf(SessionFile) is { Length: > 0 } s ? s : null;
    /// Opening this makes a browser the owner of this app's rooms.
    public string? OwnerPage => Session is { } s ? $"https://archipelago.gg/session/{s}" : null;

    private sealed record Making(string? Room);
    /// Whether the room belongs to this app, and not to the browser it was made in.
    public bool CanManage(Game g)
    {
        if (!g.IsShared || g.NeedsRoom || Session is null || TextOf(Path.Combine(g.Folder, "making.json")) is not { } text) return false;
        try { return JsonSerializer.Deserialize<Making>(text, Json.Options)?.Room == g.Room!.Room; } catch (JsonException) { return false; }
    }

    public static bool CanStartOver(Game g) => g.Room is { Mine: true } && Directory.Exists(Path.Combine(g.Folder, FriendsFolder));

    /// The same players and settings in a new game. The old run stays as it is.
    public async Task<Game> StartOver(Game g)
    {
        if (!CanStartOver(g)) throw new SoloException("Only the person who created this game can start it over.");
        var friends = Directory.GetFiles(Path.Combine(g.Folder, FriendsFolder), "*.yaml").OrderBy(f => int.TryParse(Path.GetFileNameWithoutExtension(f), out var n) ? n : 0).ToArray();
        TValue Kept<TValue>(string file) => JsonSerializer.Deserialize<TValue>(SafeFile.Read(Path.Combine(g.Folder, file)), Json.Options)!;
        return await CreateShared(g.Name, g.Kind, Kept<Settings>("settings.json"), Kept<OwnPlayer>("player.json"), friends);
    }

    /// How everyone is doing, or were when the website last answered.
    public Task<SharedState> SharedOf(Game g) => web.SharedIn(g.Folder, g.Kind);

    private sealed record KeptChecks(int[]? Waiting);
    /// Checks from last time that the room hasn't confirmed.
    public static int UnsentOf(Game g)
    {
        if (!g.IsShared || TextOf(Path.Combine(g.Folder, "unsent.json")) is not { } text) return 0;
        try { return JsonSerializer.Deserialize<KeptChecks>(text, Json.Options)?.Waiting?.Length ?? 0; } catch (JsonException) { return 0; }
    }

    private static string SaveOf(Game g) => Path.ChangeExtension(g.GameFile, "apsave");

    /// The run's save, or null before the first one. The helper would call a file that is only busy damaged,
    /// so the app makes sure both can be opened first.
    private static async Task<byte[]?> ReadyFiles(Game g)
    {
        try
        {
            if (File.Exists(g.GameFile)) await SafeFile.Retry(() => { using var f = File.OpenRead(g.GameFile); return true; });
            return File.Exists(SaveOf(g)) ? await SafeFile.Retry(() => SafeFile.ReadOnce(SaveOf(g))) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new SoloException("Another program is using this run's files. Try again in a moment.");
        }
    }

    public async Task<Progress> ProgressOf(Game g)
    {
        if (g.IsShared) return (await SharedOf(g)).Progress;
        await ReadyFiles(g);
        try
        {
            var p = await helper.ProgressOf(g.GameFile, g.Kind);
            damaged.Remove(g.Id);
            return p;
        }
        catch (DamagedGameException) { damaged.Add(g.Id); throw; }
    }

    /// Call before starting the game server. The server treats a damaged save as a new game and
    /// writes over it, so such a game must never start. Also backs up the progress so far.
    public async Task Prepare(Game g)
    {
        if (g.NeedsRoom) throw new SoloException("This run's room isn't made yet.");
        if (g.IsShared) return;  // its progress is in the room
        await ProgressOf(g);
        if (await ReadyFiles(g) is { } save) SafeFile.Replace(Path.Combine(g.Folder, "Progress backup.apsave"), save);
    }

    public void Rename(Game g, string name) => Update(g, i => i with { Name = Clean(name) });
    /// For a solo run, at any time. A room's price was decided when it was made.
    public void SetHintPrice(Game g, int percent)
    {
        if (g.IsShared) throw new SoloException("The price of hints in a shared run can't be changed.");
        Update(g, i => i with { HintPrice = percent });
    }
    public void MarkPlayed(Game g) => Update(g, i => i with { LastPlayed = DateTime.UtcNow });
    public void Delete(Game g) => recycle(g.Folder);

    public static string SpoilerLog(Game g)
    {
        try
        {
            using var zip = ZipFile.OpenRead(g.GameFile);
            if (zip.Entries.FirstOrDefault(e => e.Name.EndsWith("Spoiler.txt", StringComparison.Ordinal)) is { } entry)
            {
                using var text = new StreamReader(entry.Open());
                return text.ReadToEnd();
            }
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { }
        throw new SoloException("This game has no spoiler log.");
    }

    /// HITMAN keeps the file name it has in the Mac app.
    private string LastSettingsFile(GameKind k) => Path.Combine(support, k == GameKind.Hitman ? "last-settings.json" : $"last-settings-{k.Id()}.json");

    public Settings? LastSettings(GameKind k) => ReadSettings(LastSettingsFile(k)) is { Count: > 0 } s ? s : null;
    public void Remember(Settings s, GameKind k)
    {
        try { SafeFile.Replace(LastSettingsFile(k), JsonSerializer.SerializeToUtf8Bytes(s)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// Empty when there is no such file, null when it can't be read.
    private static Settings? ReadSettings(string file)
    {
        try
        {
            var s = JsonSerializer.Deserialize<Settings>(SafeFile.Read(file));
            return s is null || s.Values.Any(v => v is null) ? null : s;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or FormatException) { return null; }
    }

    /// Everything needed to open a game.
    public Run RunFor(Game g)
    {
        var saves = Path.Combine(g.Folder, "Saves");
        return new(g, ReadSettings(Path.Combine(g.Folder, "settings.json")), saves, GameDefinition.Of(g.Kind).IsFirstTime(saves));
    }

    // Files

    private static string InfoFile(string folder) => Path.Combine(folder, "game.json");
    private static void Write(Info info, string folder) => SafeFile.Replace(InfoFile(folder), JsonSerializer.SerializeToUtf8Bytes(info, Json.Options));
    private static void Update(Game g, Func<Info, Info> change) =>
        Write(change(JsonSerializer.Deserialize<Info>(SafeFile.Read(InfoFile(g.Folder)), Json.Options)!), g.Folder);

    private static string Clean(string name) => name.Trim() is { Length: > 0 } t ? t : "My new run";

    private static string? NewestGame(string folder) =>
        Directory.GetFiles(folder, "AP_*.zip").MaxBy(File.GetLastWriteTimeUtc);
}

/// The Mac app writes dates as seconds since the start of 2001.
internal sealed class MacDate : JsonConverter<DateTime>
{
    private static readonly DateTime Start = new(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    public override DateTime Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o)
    {
        if (r.TokenType != JsonTokenType.Number) throw new JsonException("Not a date.");
        // Whole milliseconds, so a date stays the same however often it is read and written.
        try { return Start.AddMilliseconds(Math.Round(r.GetDouble() * 1000)); } catch (ArgumentOutOfRangeException e) { throw new JsonException("Not a date.", e); }
    }
    public override void Write(Utf8JsonWriter w, DateTime v, JsonSerializerOptions o) => w.WriteNumberValue((v.ToUniversalTime() - Start).TotalSeconds);
}
