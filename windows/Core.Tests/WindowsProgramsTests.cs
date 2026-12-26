using System.Diagnostics;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Text.Json;
using ArchipelagoSolo.Windows;
namespace ArchipelagoSolo.Tests;

[SupportedOSPlatform("windows")]
public sealed class WindowsProgramsTests : IDisposable
{
    private readonly Stage stage = new();
    public void Dispose() => stage.Dispose();

    private async Task<string> Output(string body, string[] arguments, Dictionary<string, string>? extra = null)
    {
        stage.Py("s.py", body);
        var env = CleanEnvironment.Now();
        foreach (var (k, v) in extra ?? []) env[k] = v;
        var p = new WindowsPrograms(T.Python).Start(new(T.Python, ["s.py", .. arguments], stage.Dir.Path, stage.Dir["out.log"], env));
        Assert.True(await T.Eventually(() => !p.IsRunning, 15));
        return stage.Text("out.log");
    }

    [WindowsFact] public async Task PathsWithSpacesAndAccentsArriveWhole()
    {
        string[] sent = [stage.Dir["Ünï é.zip"], "", "a\"b", @"ends with \", @"C:\x y\", @"\\""", "日本", "a&b|c%PATH%^"];
        var said = JsonDocument.Parse(await Output("import json, os, sys; print(json.dumps([sys.argv[1:], os.getcwd(), os.environ['SAVES']]))",
            sent, new() { ["SAVES"] = stage.Dir["Ünï saves"] })).RootElement;
        Assert.Equal(sent, said[0].EnumerateArray().Select(x => x.GetString()));
        Assert.Equal(stage.Dir.Path, said[1].GetString());
        Assert.Equal(stage.Dir["Ünï saves"], said[2].GetString());
    }

    [WindowsFact] public async Task NoConsoleWindowsAppear() =>
        Assert.Equal("0\n", await Output("import ctypes; w = ctypes.windll; print(w.user32.IsWindowVisible(w.kernel32.GetConsoleWindow()))", []));

    [WindowsFact] public void TheListShowsPathsAndCommands()
    {
        var p = new WindowsPrograms(T.Python).Start(new(T.Python, ["-c", "import time; time.sleep(30)", "Zoë"], stage.Dir.Path, stage.Dir["x.log"], CleanEnvironment.Now()));
        stage.Programs.Started.Add(p);
        var found = stage.Programs.All()!.Single(x => x.Pid == p.Pid);
        Assert.Equal(T.Python, found.Path, ignoreCase: true);
        Assert.EndsWith("Zoë", found.Command);
        Assert.Equal(Environment.ProcessId, found.Parent);
        Assert.True(stage.Programs.CanEnd(p.Pid));
    }

    /// The app can be closed or crash while a game is open. The server must keep saving, and be found next time.
    [WindowsFact] public async Task ProgramsOutliveTheApp()
    {
        var file = (await T.SettingsHelper.Generate((await T.SettingsHelper.Describe(GameKind.Shapez)).Defaults, GameKind.Shapez, stage.Dir.Path));
        var app = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "TestStarter.exe")) { RedirectStandardOutput = true, CreateNoWindow = true };
        foreach (var a in new[] { stage.Dir["server.log"], Path.Combine(T.Home, "Archipelago"), T.Python, "MultiServer.py", "--host", "localhost", "--port", $"{stage.Port}", file.File })
            app.ArgumentList.Add(a);
        using var starter = Process.Start(app)!;
        var pid = int.Parse((await starter.StandardOutput.ReadLineAsync())!);
        try
        {
            Assert.True(await T.Eventually(Answers, 60));
            starter.Kill();
            await starter.WaitForExitAsync();
            await Task.Delay(2000);
            await LiveServicesTests.SendOneCheck(stage.Port, file.Player, "shapez");
            stage.Config = stage.Config with { ExitLimit = 20 };
            var s = stage.Services();
            var found = (await s.Leftovers()).Where(l => stage.Programs.All()!.First(p => p.Pid == l.Pid).Command.Contains($"{stage.Port}")).ToList();
            Assert.Contains(found, l => l.Pid == pid);
            await s.Stop(found);
            Assert.False(await Answers());
            Assert.True((await T.SettingsHelper.ProgressOf(file.File, GameKind.Shapez)).Checks >= 1);
        }
        finally { stage.Programs.End(pid); }
    }

    private async Task<bool> Answers()
    {
        using var c = new TcpClient();
        try { await c.ConnectAsync("127.0.0.1", stage.Port); return true; } catch (SocketException) { return false; }
    }
}
