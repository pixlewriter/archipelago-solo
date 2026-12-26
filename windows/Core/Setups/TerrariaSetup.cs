using System.Globalization;
using System.Text;
using System.Text.Json;
namespace ArchipelagoSolo;

/// tModLoader can keep everything, including which mods are on, in a folder of its own.
/// Cloud is Steam's folder for each user. The person's own cloud saves there, which tModLoader can also open, are copied to backups.
public sealed class TerrariaSetup(string? game, string? workshop, string? cloud, string backups) : IGameSetup
{
    private const string Needed = "SeldomArchipelago";
    private static readonly Dictionary<string, string[]> Optional = new()
    {
        ["mod_recipe_browser"] = ["RecipeBrowser"], ["mod_boss_checklist"] = ["BossChecklist"],
        ["mod_ore_excavator"] = ["OreExcavator"], ["mod_magic_storage"] = ["MagicStorage", "SerousCommonLib"],
    };
    internal static Settings UsualExtras
    {
        get { var s = new Settings(); foreach (var k in Optional.Keys) s[k] = true; return s; }
    }
    /// start-tModLoader.bat only passes everything on to this, but loses some letters and signs on the way.
    private const string Program = "LaunchUtils/busybox64.exe";
    private string DotNet => Path.Combine(game!, "dotnet", "dotnet.exe");
    /// That starter only keeps letters this PC's own language has. Its other work, installing .NET, is done once.
    private bool NeedsDirectStart(Run r) => !Ascii.IsValid(game + r.Saves);
    private static readonly CompareInfo Versions = CultureInfo.InvariantCulture.CompareInfo;

    /// Each Workshop mod has a folder for each game version. 2022.9 is for Terraria before 1.4.4.
    private bool IsInstalled(string mod) => workshop is not null && Directory.Exists(workshop)
        && Directory.EnumerateDirectories(workshop).SelectMany(Directory.EnumerateDirectories).Any(v =>
            Versions.Compare(Path.GetFileName(v), "2022.9", CompareOptions.NumericOrdering) > 0 && File.Exists(Path.Combine(v, mod + ".tmod")));

    public string? Missing()
    {
        if (game is null || !File.Exists(Path.Combine(game, "start-tModLoader.bat")) || !File.Exists(Path.Combine(game, Program))) return "tModLoader isn't installed.";
        return IsInstalled(Needed) ? null : "Terraria's Archipelago mod isn't installed. Subscribe to it in the Steam Workshop.";
    }

    public void Prepare(Run r, int port)
    {
        if (r.Settings is not { } chosen) throw new SoloException("This run's settings can't be read, so Terraria wasn't opened. Without them, mods your world needs could be left out.");
        if (NeedsDirectStart(r) && !File.Exists(DotNet)) throw new SoloException("Open tModLoader from Steam once and close it again, then try again. It has to finish setting itself up.");
        string[] mods = [Needed, .. Optional.Where(o => chosen.TryGetValue(o.Key, out var on) && on.Bool).SelectMany(o => o.Value).Order(StringComparer.Ordinal)];
        if (mods.FirstOrDefault(m => !IsInstalled(m)) is { } gone) throw new SoloException($"{gone} isn't installed. Subscribe to it in the Steam Workshop.");
        try { BackUpCloud(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new SoloException("Your own Terraria saves in Steam Cloud couldn't be backed up, so Terraria wasn't opened.");
        }
        void Write(object value, string folder, string file)
        {
            folder = Path.Combine(r.Saves, folder);
            Directory.CreateDirectory(folder);
            SafeFile.Replace(Path.Combine(folder, file), JsonSerializer.SerializeToUtf8Bytes(value));
        }
        Write(mods, "Mods", "enabled.json");
        Write(new { name = r.Player, address = "localhost", port }, "ModConfigs", "SeldomArchipelago_Config.json");
    }

    /// Keeps a dated copy whenever the cloud saves have changed since the last one.
    private void BackUpCloud()
    {
        if (cloud is null || !Directory.Exists(cloud)) return;
        var users = Directory.GetDirectories(cloud).Select(u => (Name: Path.GetFileName(u), Saves: Path.Combine(u, "105600", "remote")))
            .Where(u => Directory.Exists(u.Saves)).ToList();
        if (users.Count == 0) return;
        Directory.CreateDirectory(backups);
        var last = Directory.GetDirectories(backups).Where(b => !Path.GetFileName(b).StartsWith('.')).Max(StringComparer.Ordinal);
        if (last is not null && users.All(u => Same(u.Saves, Path.Combine(last, u.Name)))) return;
        var name = DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss.fff", CultureInfo.InvariantCulture);
        var draft = Path.Combine(backups, "." + name);
        try
        {
            foreach (var u in users) Copy(u.Saves, Path.Combine(draft, u.Name));
            SafeFile.Patiently(() => { Directory.Move(draft, Path.Combine(backups, name)); return true; });
        }
        catch { try { Directory.Delete(draft, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } throw; }
    }

    private static string[] Tree(string folder) => Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
        .Select(f => Path.GetRelativePath(folder, f)).Order(StringComparer.Ordinal).ToArray();
    private static bool Same(string a, string b) => Directory.Exists(b) && Tree(a) is var files && files.SequenceEqual(Tree(b))
        && files.All(f => SafeFile.Read(Path.Combine(a, f)).AsSpan().SequenceEqual(SafeFile.Read(Path.Combine(b, f))));
    private static void Copy(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var f in Tree(from))
        {
            var target = Path.Combine(to, f);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            SafeFile.Patiently(() => { File.Copy(Path.Combine(from, f), target, overwrite: true); return true; });
        }
    }

    public OpenCommand Open(Run r)
    {
        var last = TerrariaSave.Last(r.Saves)?.OpenArgument(cloud);
        string[] own = ["-tmlsavedirectory", r.Saves, .. last is null ? (string[])[] : ["-skipselect", last]];
        if (NeedsDirectStart(r) || !Ascii.IsValid(last ?? "") && File.Exists(DotNet))
            return new(DotNet, ["tModLoader.dll", .. own], new Dictionary<string, string>
            {
                ["DOTNET_ROLL_FORWARD"] = "Disable",
                ["PATH"] = $"{Path.Combine(game!, "Libraries", "Native", "Windows")};{Environment.GetEnvironmentVariable("PATH")}",
            }, game!);
        // The starter asks which Windows this is through these two. Every Windows this app runs on answers 10.
        return new(Path.GetFullPath(Path.Combine(game!, Program)), ["bash", "./LaunchUtils/ScriptCaller.sh", .. own],
            new Dictionary<string, string> { ["WINDOWS_MAJOR"] = "10", ["WINDOWS_MINOR"] = "0" }, game!);
    }

    public bool Matches(ProgramInfo p) => p.Name.StartsWith("dotnet", StringComparison.OrdinalIgnoreCase)
        && p.Command.Contains("tModLoader.dll") && !p.Command.Contains(" -server");

    internal static string? SaveName(string saves) => TerrariaSave.Last(saves) is { } s ? $"{s.Character} in {s.World}" : null;

    internal static Step[] Steps(Run r, string? cloud)
    {
        if (r.IsFirstTime) return [new("Make a new character and world, then open those. Any already listed are your own, so leave them alone.")];
        if (TerrariaSave.Last(r.Saves) is not { } s) return [new("Open this run's character and world. Any others listed are your own, so leave them alone.")];
        return [new(s.OpenArgument(cloud) is not null
                    ? $"Your character {s.Character} and world {s.World} should open by themselves. If they don't, choose them, and leave any others alone."
                    : $"Open your character {s.Character} and world {s.World} yourself. If you see a name twice, choose the one that isn't in the cloud."),
                new("If tModLoader says mods are missing, press Continue Anyway. This run doesn't need them.")];
    }

    internal static bool IsFirstTime(string saves)
    {
        var worlds = Path.Combine(saves, "Worlds");
        return !Directory.Exists(worlds) || !Directory.EnumerateFiles(worlds, "*.wld").Any();
    }
}
