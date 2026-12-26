using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
namespace ArchipelagoSolo;

public sealed record GameGroup(GameKind Kind, IReadOnlyList<Game> Games);

/// Every run has its own folder, named by an ID that never changes. The files in it are the same as the Mac app's.
/// Recycle moves a folder to the Recycle Bin.
public sealed class GameStore
{
    private readonly string root, support;
    private readonly IHelper helper;
    private readonly Action<string> recycle;
    /// Games whose files were found damaged when last read.
    private readonly HashSet<Guid> damaged = [];
    /// What each game's file said when last read, for when another program holds it.
    private readonly Dictionary<Guid, Info> known = [];

    public GameStore(string root, string support, IHelper helper, Action<string> recycle)
    {
        (this.root, this.support, this.helper, this.recycle) = (root, support, helper, recycle);
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(support);
    }

    /// Kind and Player are missing in runs made before the Mac app knew other games. Those are HITMAN's.
    private sealed record Info(string Name, [property: JsonConverter(typeof(MacDate))] DateTime Created,
        [property: JsonConverter(typeof(MacDate))] DateTime? LastPlayed = null, GameKind? Kind = null, string? Player = null);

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
        return new(id, info?.Kind ?? GameKind.Hitman, info?.Player ?? "Agent47", info?.Name ?? "Unreadable game",
            info?.Created ?? DateTime.MinValue, info?.LastPlayed, folder, file ?? Path.Combine(folder, "missing.zip"),
            info is not null && file is not null && !damaged.Contains(id));
    }

    /// Fills a hidden folder first, then moves it into place, so a half-made game is never listed.
    public async Task<Game> Create(string name, GameKind kind, Settings settings)
    {
        var draft = Path.Combine(root, $".creating-{Guid.NewGuid():D}");
        Directory.CreateDirectory(draft);
        try
        {
            var made = await helper.Generate(settings, kind, draft);
            File.WriteAllBytes(Path.Combine(draft, "settings.json"), JsonSerializer.SerializeToUtf8Bytes(settings));
            Write(new(Clean(name), DateTime.UtcNow, null, kind, made.Player), draft);
            var folder = Path.Combine(root, Guid.NewGuid().ToString("D").ToUpperInvariant());
            await SafeFile.Retry(() => { Directory.Move(draft, folder); return true; });
            if (Read(folder) is not { IsReadable: true } game) throw new SoloException("The new game couldn't be saved.");
            Remember(settings, kind);
            return game;
        }
        catch
        {
            try { if (Directory.Exists(draft)) Directory.Delete(draft, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            throw;
        }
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
        await ProgressOf(g);
        if (await ReadyFiles(g) is { } save) SafeFile.Replace(Path.Combine(g.Folder, "Progress backup.apsave"), save);
    }

    public void Rename(Game g, string name) => Update(g, i => i with { Name = Clean(name) });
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
