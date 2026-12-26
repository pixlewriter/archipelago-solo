namespace ArchipelagoSolo;

/// The mod loader, SMAPI, sits beside the normal game and is only used for these runs.
/// Stardew Valley can't be told where to keep its farms, so AddOn changes the answer Windows gives it.
public sealed class StardewSetup(string? game, string mods, string addOn) : IGameSetup
{
    private const string Loader = "StardewModdingAPI.exe";

    public string? Missing()
    {
        if (game is null || !File.Exists(Path.Combine(game, "Stardew Valley.dll"))) return "Stardew Valley isn't installed.";
        if (!File.Exists(Path.Combine(game, Loader))) return "Stardew Valley's mod loader, SMAPI, isn't installed.";
        if (!File.Exists(Path.Combine(mods, "StardewArchipelago", "manifest.json"))) return "Stardew Valley's Archipelago mod isn't installed.";
        return File.Exists(addOn) ? null : "This copy of the app is missing a file that keeps Stardew Valley's saves apart. Download the app again.";
    }

    public void Prepare(Run r, int port) => Directory.CreateDirectory(r.Saves);

    /// .NET runs the add-on before the game's first line. If it can't, the game doesn't open at all.
    public OpenCommand Open(Run r) => new(Path.Combine(game!, Loader), ["--no-terminal", "--mods-path", mods],
        new Dictionary<string, string> { ["DOTNET_STARTUP_HOOKS"] = addOn, ["DOTNET_TieredCompilation"] = "0", ["SOLO_STARDEW_SAVES"] = r.Saves }, game!);

    public bool Matches(ProgramInfo p) => new[] { Loader, "Stardew Valley.exe" }.Contains(p.Name, StringComparer.OrdinalIgnoreCase);

    internal static bool IsFirstTime(string saves)
    {
        var farms = Path.Combine(saves, "StardewValley", "Saves");
        return !Directory.Exists(farms) || !Directory.EnumerateFileSystemEntries(farms).Any(f => !Path.GetFileName(f).StartsWith('.'));
    }
}
