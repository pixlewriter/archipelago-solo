using System.Text.RegularExpressions;
namespace ArchipelagoSolo;

/// Finds games through Steam's own list of libraries, which can be on any drive.
/// Steam is null when Steam isn't installed.
public sealed partial class SteamFolders(string? steam)
{
    public string? Steam => steam;
    public string? ArtCache => steam is null ? null : Path.Combine(steam, "appcache", "librarycache");
    /// Steam's folder for each user, where cloud saves are kept.
    public string? UserData => steam is null ? null : Path.Combine(steam, "userdata");

    /// The game's folder in the first library that has it, or that has the named file in it.
    public string? Game(string folder, string? file = null) => First(Path.Combine("common", folder), file);
    public string? Workshop(int id) => First(Path.Combine("workshop", "content", $"{id}"), null);

    private string? First(string inside, string? file) => Libraries().Select(l => Path.Combine(l, "steamapps", inside))
        .FirstOrDefault(f => file is null ? Directory.Exists(f) : File.Exists(Path.Combine(f, file)));

    private IEnumerable<string> Libraries()
    {
        if (steam is null) return [];
        string[] listed = [];
        try { listed = LibraryPaths(File.ReadAllText(Path.Combine(steam, "steamapps", "libraryfolders.vdf"))); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return listed.Prepend(steam);
    }

    internal static string[] LibraryPaths(string vdf) =>
        PathLine().Matches(vdf).Select(m => m.Groups[1].Value.Replace(@"\\", @"\")).ToArray();

    [GeneratedRegex("^\\s*\"path\"\\s+\"(.+)\"\\s*$", RegexOptions.Multiline)]
    private static partial Regex PathLine();
}

/// Finds the wide picture Steam keeps on this PC for each game. Nothing is copied or downloaded.
public static class GameArt
{
    private static string SteamId(GameKind k) => k switch
    {
        GameKind.Hitman => "1659040", GameKind.Balatro => "2379780", GameKind.Stardew => "413150",
        GameKind.Terraria => "105600", GameKind.Shapez => "1318690",
        _ => throw new ArgumentOutOfRangeException(nameof(k), "This game has no Steam number."),
    };

    /// Steam keeps the picture beside the game's other artwork, or in a folder of its own after an update.
    public static string? Header(GameKind k, string? cache)
    {
        try
        {
            return cache is null ? null : Directory.EnumerateFiles(Path.Combine(cache, SteamId(k)), "*header.jpg", SearchOption.AllDirectories)
                .Where(f => Path.GetFileName(f) is "header.jpg" or "library_header.jpg").Min(StringComparer.Ordinal);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}
