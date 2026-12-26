using Microsoft.Win32;
namespace ArchipelagoSolo.Windows;

/// Where everything is on a real PC.
public static class Live
{
    private const string SteamKey = @"HKEY_CURRENT_USER\Software\Valve\Steam";
    /// Looked up each time, because Steam may be installed while the app is open.
    public static SteamFolders Steam => new(FindSteam());

    private static string? FindSteam()
    {
        if (!OperatingSystem.IsWindows()) return null;
        var found = new[] { Registry.GetValue(SteamKey, "SteamPath", null), Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) }
            .OfType<string>().Where(Path.IsPathRooted).Select(Path.GetFullPath);
        return found.FirstOrDefault(f => File.Exists(Path.Combine(f, "steam.exe")));
    }

    /// Steam notes who is signed in while it is open.
    private static bool SteamIsOpen(IReadOnlyList<ProgramInfo> all) => OperatingSystem.IsWindows()
        && all.Any(p => p.Name.Equals("steam.exe", StringComparison.OrdinalIgnoreCase))
        && Registry.GetValue(SteamKey + @"\ActiveProcess", "ActiveUser", 0) is int and not 0;

    public static ServicesConfig Config(string home, string logs, Func<SteamFolders> steam)
    {
        string archipelago = Path.Combine(home, "Archipelago"), solo = Path.Combine(home, AppStorage.Folder), peacock = Path.Combine(home, "Peacock-AP");
        string python = Path.Combine(archipelago, "venv", "Scripts", "python.exe"), worlds = Path.Combine(archipelago, "custom_worlds");
        string? Opener() => steam().Steam is { } s ? Path.Combine(s, "steam.exe") : null;
        return new()
        {
            Logs = logs, Python = python, ArchipelagoFolder = archipelago, Port = 38281,
            ServerCommand = [python, "MultiServer.py", "--host", "localhost", "--port", "38281"],
            ClientCommand = [python, "Launcher.py", "HITMAN World of Assassination Client", "--", "--connect", "localhost:38281"],
            RelayCommand = [python, "-B", Path.Combine(AppContext.BaseDirectory, "helper", "relay.py"), "--port", "38281"],
            HintCommand = [python, "-B", Path.Combine(AppContext.BaseDirectory, "helper", "hints.py"), "--port", "38281"],
            PeacockCommand = [Path.Combine(peacock, "nodedist", "node.exe"), "--enable-source-maps", "--harmony", "chunk0.js", "--hmr"],
            PeacockFolder = peacock, PeacockUrl = new("http://127.0.0.1/_wf/archipelago"),
            PatcherCommand = [Path.Combine(peacock, "PeacockPatcher.exe"), "--headless"],
            OpenSteam = () => [Opener() ?? "steam.exe"], SteamIsOpen = SteamIsOpen,
            Setups = new Dictionary<GameKind, IGameSetup>
            {
                [GameKind.Hitman] = new FreshSetup(() => new HitmanSetup(Opener(), [
                    (Path.Combine(peacock, "chunk0.js"), "Peacock isn't installed."),
                    (Path.Combine(peacock, "PeacockPatcher.exe"), "Peacock isn't installed."),
                    (Path.Combine(worlds, "hitman_woa.apworld"), "The HITMAN Archipelago mod isn't installed.")])),
                [GameKind.Stardew] = new FreshSetup(() => new StardewSetup(steam().Game("Stardew Valley", "Stardew Valley.dll"), Path.Combine(solo, "Mods", "Stardew Valley"),
                    Path.Combine(AppContext.BaseDirectory, "StardewSaveFolder.dll"))),
                [GameKind.Balatro] = new FreshSetup(() => new BalatroSetup(steam().Game("Balatro", "Balatro.exe"), Path.Combine(solo, "Mods", "Balatro"), Path.Combine(worlds, "balatro.apworld"))),
                [GameKind.Shapez] = new FreshSetup(() => new ShapezSetup(steam().Game("shapez.io", "shapezio.exe"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "shapez.io"))),
                [GameKind.Terraria] = new FreshSetup(() => new TerrariaSetup(steam().Game("tModLoader", "start-tModLoader.bat"), steam().Workshop(1281930), steam().UserData,
                    Path.Combine(solo, "Save backups", "terraria cloud"))),
            },
        };
    }
}
