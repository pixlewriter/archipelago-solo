using System.Text.Json;
namespace ArchipelagoSolo;

/// Balatro finds its save folder through APPDATA. Each run gets one of its own, so the usual profiles are never opened.
/// Its mods are kept apart too, through a setting of its mod loader.
public sealed class BalatroSetup(string? game, string mods, string world) : IGameSetup
{
    public string? Missing()
    {
        if (game is null || !File.Exists(Path.Combine(game, "Balatro.exe"))) return "Balatro isn't installed.";
        // Lovely can be installed under either name.
        if (!new[] { "winmm.dll", "version.dll" }.Any(f => File.Exists(Path.Combine(game, f)))) return $"Lovely isn't installed. Put its version.dll in {game}";
        return MissingMod("Steamodded", "version.lua") ?? MissingMod("BalatroAP", "randomizer.lua")
            ?? (File.Exists(world) ? null : $"balatro.apworld is missing. Put it in {Path.GetDirectoryName(world)}");
    }

    /// Mods are known by a file in them, because the downloads unpack into folders with other names.
    private string? MissingMod(string name, string file)
    {
        var folders = Folders(mods);
        if (folders.Any(f => File.Exists(Path.Combine(f, file)))) return null;
        // Lovely only looks at the folders right inside the mods folder.
        var deep = folders.SelectMany(Folders).FirstOrDefault(f => File.Exists(Path.Combine(f, file)));
        return deep is null ? $"{name} isn't installed. Put its folder in {mods}"
            : $"{name} is one folder too deep. Move {Path.GetFileName(deep)} out of {Path.GetFileName(Path.GetDirectoryName(deep))}, into {mods}";
    }

    private static string[] Folders(string inside)
    {
        try { return Directory.GetDirectories(inside); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    public void Prepare(Run r, int port)
    {
        var folder = Path.Combine(r.Saves, "Balatro");
        Directory.CreateDirectory(folder);
        // Until the tutorial is done, Balatro starts over instead of offering to continue a round.
        var settings = Path.Combine(folder, "settings.jkr");
        if (!File.Exists(settings)) SafeFile.Replace(settings, """return {["tutorial_complete"]=true,}"""u8.ToArray());
        SafeFile.Replace(Path.Combine(folder, "APSettings.json"),
            JsonSerializer.SerializeToUtf8Bytes(new { APAddress = "localhost", APPort = port, APSlot = r.Player, APPassword = "" }));
    }

    public OpenCommand Open(Run r) => new(Path.Combine(game!, "Balatro.exe"), [],
        new Dictionary<string, string> { ["APPDATA"] = r.Saves, ["LOVELY_MOD_DIR"] = mods }, game!);

    public bool Matches(ProgramInfo p) => p.Name.Equals("Balatro.exe", StringComparison.OrdinalIgnoreCase);
}
