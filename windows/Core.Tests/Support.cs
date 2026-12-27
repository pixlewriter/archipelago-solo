using System.Runtime.InteropServices;
namespace ArchipelagoSolo.Tests;

/// A folder that is removed after the test. Its name has a space and an accent, as a person's can.
public sealed class TempFolder : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("Zoë Q's ").FullName;
    public string this[string name] => System.IO.Path.Combine(Path, name.Replace('/', System.IO.Path.DirectorySeparatorChar));
    public string Put(string name, string text = "")
    {
        var f = this[name];
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(f)!);
        File.WriteAllText(f, text);
        return f;
    }
    public void Dispose()
    {
        for (var i = 0; i < 20; i++)
            try { Directory.Delete(Path, true); return; } catch (DirectoryNotFoundException) { return; } catch (Exception) { Thread.Sleep(100); }
    }
}

public static class T
{
    public static string[] Contents(string folder) => !Directory.Exists(folder) ? [] :
        Directory.GetFileSystemEntries(folder).Select(p => Path.GetFileName(p)!).Where(n => n != ".DS_Store").Order(StringComparer.Ordinal).ToArray();

    public static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public static readonly string Python = Path.Combine(Home, "Archipelago", "venv",
        OperatingSystem.IsWindows() ? @"Scripts\python.exe" : "bin/python");
    public static readonly string Project = FindProject();
    private static string FindProject()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(d.FullName, "helper"))) d = d.Parent!;
        return d.FullName;
    }
    public static HelperClient RealHelper() => new(Python, Path.Combine(Project, "helper", "solo_helper.py"));
    /// One helper for tests that only ask about settings, so they don't each load Archipelago.
    public static readonly HelperClient SettingsHelper = RealHelper();

    /// A log another program is still writing to. Windows refuses the usual way of reading it.
    public static string LiveText(string file) => System.Text.Encoding.UTF8.GetString(SafeFile.ReadOnce(file));

    /// A solo run, for tests that only start its server.
    public static Game Solo(string file) => new(Guid.NewGuid(), GameKind.Shapez, "x", "x", default, null, Path.GetDirectoryName(file)!, file, true);

    public static async Task<bool> Eventually(Func<Task<bool>> test, double seconds = 8)
    {
        var end = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < end) { if (await test()) return true; await Task.Delay(50); }
        return await test();
    }
    public static Task<bool> Eventually(Func<bool> test, double seconds = 8) => Eventually(() => Task.FromResult(test()), seconds);
}

/// Archipelago's website, as far as the app uses it, with one room.
internal sealed class StandInSite : IDisposable
{
    public string Url { get; }
    public string Room { get; }
    private readonly System.Diagnostics.Process p;
    public StandInSite()
    {
        p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(T.Python, ["-W", "ignore", Path.Combine(T.Project, "Tests", "stand_in_room.py")])
            { RedirectStandardInput = true, RedirectStandardOutput = true })!;
        var words = p.StandardOutput.ReadLine()!.Split(' ');
        (Url, Room) = (words[0], words[1]);
    }
    public HelperClient Helper() => new(T.Python, Path.Combine(T.Project, "helper", "solo_helper.py"), null, "--site", Url);
    public string[] Relay(int port) => [T.Python, "-B", Path.Combine(T.Project, "helper", "relay.py"), "--site", Url, "--port", $"{port}"];
    public void Dispose() { p.StandardInput.Close(); if (!p.WaitForExit(5000)) p.Kill(true); p.Dispose(); }
}

/// Tests that only make sense on Windows are skipped elsewhere.
public sealed class WindowsFact : FactAttribute { public WindowsFact() { if (!OperatingSystem.IsWindows()) Skip = "Windows only"; } }
public sealed class WindowsTheory : TheoryAttribute { public WindowsTheory() { if (!OperatingSystem.IsWindows()) Skip = "Windows only"; } }

public sealed class FakeHelper : IHelper
{
    public bool Fails, Damaged, Stopped;
    public int Generated;
    public MissingChecks? Missing;
    public Task<MissingChecks> MissingIn(string gameFile, GameKind k) => Missing is { } m ? Task.FromResult(m) : throw new SoloException("No");
    public MissingChecks? MissingShared;
    public Task<MissingChecks> MissingInRoom(string run, GameKind k) => MissingShared is { } m ? Task.FromResult(m) : throw new SoloException("No");
    public Task<Description> Describe(GameKind k) => Task.FromResult(new Description([], [], [], []));
    public Task<List<Problem>> Validate(Settings s, GameKind k) => Task.FromResult(new List<Problem>());
    public async Task<MadeGame> Generate(Settings s, GameKind k, string into)
    {
        await Task.Yield();
        if (Fails) throw new SoloException("Not enough levels");
        var file = Path.Combine(into, $"AP_{++Generated}.zip");
        File.WriteAllText(file, $"game {Generated}");
        return new(file, k == GameKind.Hitman ? "Agent47" : $"{k.Id()}-1");
    }
    public Task<SpoilerLog> SpoilerIn(string gameFile, GameKind k) => throw new NotSupportedException();
    public Task<Received> ReceivedIn(string gameFile, GameKind k) => Task.FromResult(new Received([], []));
    public Task<Progress> ProgressOf(string gameFile, GameKind k)
    {
        if (Damaged) throw new DamagedGameException();
        if (Stopped) throw new SoloException("The settings helper stopped. Try again.");
        return Task.FromResult(new Progress("number_of_completions", 0, 10, false, "professional", 0));
    }
}

/// Keeps a file from being read, as antivirus does for a moment.
internal sealed class Hold : IDisposable
{
    private readonly FileStream? file;
    private readonly string path;
    public Hold(string path)
    {
        this.path = path;
        if (OperatingSystem.IsWindows()) file = new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        else File.SetUnixFileMode(path, UnixFileMode.None);
    }
    public static void For(string path, int milliseconds) { var h = new Hold(path); _ = Task.Run(async () => { await Task.Delay(milliseconds); h.Dispose(); }); }
    public void Dispose() { file?.Dispose(); if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite); }
}
