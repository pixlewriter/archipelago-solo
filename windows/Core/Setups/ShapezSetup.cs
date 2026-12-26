using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
namespace ArchipelagoSolo;

/// shapez keeps saves, mods and mod settings together, in a folder it finds through APPDATA.
/// Normal is the usual shapez.io folder. It is only read, to copy the mod.
public sealed class ShapezSetup(string? game, string normal) : IGameSetup
{
    private const string Mod = "shapezipelago@";
    private static readonly StringComparer ByVersion = CultureInfo.InvariantCulture.CompareInfo.GetStringComparer(CompareOptions.NumericOrdering);

    /// The newest installed copy of the mod.
    private string? InstalledMod()
    {
        var folder = Path.Combine(normal, "mods");
        return Directory.Exists(folder) ? Directory.EnumerateFiles(folder, Mod + "*.js").Max(ByVersion) : null;
    }

    public string? Missing()
    {
        if (game is null || !File.Exists(Path.Combine(game, "shapezio.exe"))) return "shapez isn't installed.";
        return InstalledMod() is null ? "shapez's Archipelago mod isn't installed." : null;
    }

    public void Prepare(Run r, int port)
    {
        var mod = InstalledMod() ?? throw new SoloException("shapez's Archipelago mod isn't installed.");
        var (mods, saves) = (Path.Combine(r.Saves, "shapez.io", "mods"), Path.Combine(r.Saves, "shapez.io", "saves"));
        foreach (var f in new[] { mods, saves }) Directory.CreateDirectory(f);
        // Two versions of the mod at once would both load.
        foreach (var old in Directory.GetFiles(mods, Mod + "*")) File.Delete(old);
        File.Copy(mod, Path.Combine(mods, Path.GetFileName(mod)));

        var version = Path.GetFileNameWithoutExtension(mod)[Mod.Length..];
        var file = Path.Combine(saves, $"modsettings_shapezipelago__{version}.json");
        JsonObject? all = null;
        try { all = JsonNode.Parse(SafeFile.Read(file)) as JsonObject; }
        catch (Exception e) when (e is FileNotFoundException or JsonException) { }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new SoloException("Another program is using this run's files. Try again in a moment."); }
        all ??= [];
        (all["player"], all["address"], all["port"], all["password"]) = (r.Player, "localhost", port, "");
        SafeFile.Replace(file, JsonSerializer.SerializeToUtf8Bytes(all));
    }

    public OpenCommand Open(Run r) => new(Path.Combine(game!, "shapezio.exe"), [], new Dictionary<string, string> { ["APPDATA"] = r.Saves }, game!);
    public bool Matches(ProgramInfo p) => p.Name.Equals("shapezio.exe", StringComparison.OrdinalIgnoreCase);

    internal static bool IsFirstTime(string saves)
    {
        var folder = Path.Combine(saves, "shapez.io", "saves");
        return !Directory.Exists(folder) || !Directory.EnumerateFiles(folder, "savegame-*").Any();
    }
}
