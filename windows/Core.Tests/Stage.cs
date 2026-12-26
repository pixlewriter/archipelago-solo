using System.Diagnostics;
using ArchipelagoSolo.Windows;
namespace ArchipelagoSolo.Tests;

/// Starts and stops programs on the Mac, so the services can be tested there too.
internal sealed class UnixPrograms : IPrograms
{
    private sealed class Started(Process p) : IProgram
    {
        public int Pid => p.Id;
        public bool IsRunning => !p.HasExited;
        public void Send(string line) { try { p.StandardInput.Write(line + "\n"); p.StandardInput.Flush(); } catch (Exception e) when (e is IOException or InvalidOperationException) { } }
    }
    public IProgram Start(Launch l)
    {
        if (l.Program.StartsWith('/') && !File.Exists(l.Program)) throw new FileNotFoundException();
        var s = new ProcessStartInfo("/bin/sh") { WorkingDirectory = l.Folder, RedirectStandardInput = true };
        foreach (var a in new[] { "-c", "log=$0; exec \"$@\" > \"$log\" 2>&1", l.Log, l.Program }.Concat(l.Arguments)) s.ArgumentList.Add(a);
        s.Environment.Clear();
        foreach (var (k, v) in l.Environment) s.Environment[k] = v;
        return new Started(Process.Start(s)!);
    }
    public bool StartAsAdministrator(Launch l) => throw new NotSupportedException();
    private static string Ps(params string[] a)
    {
        var s = new ProcessStartInfo("/bin/ps") { RedirectStandardOutput = true };
        s.Environment["LC_ALL"] = "en_US.UTF-8";  // or it spells out every accent
        foreach (var x in a) s.ArgumentList.Add(x);
        using var p = Process.Start(s)!;
        var text = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return text;
    }
    public IReadOnlyList<ProgramInfo>? All() => Ps("-axww", "-o", "pid=,ppid=,comm=").Split('\n').Select(l => l.Trim().Split(' ', 3, StringSplitOptions.RemoveEmptyEntries))
        .Where(f => f.Length == 3).Select(f => { var pid = int.Parse(f[0]); return new ProgramInfo(pid, int.Parse(f[1]), f[2].Trim(), () => Ps("-ww", "-o", "command=", "-p", $"{pid}").TrimEnd()); }).ToList();
    private static void Kill(string signal, int pid) { using var p = Process.Start(new ProcessStartInfo("/bin/kill", $"{signal} {pid}") { RedirectStandardError = true }); p!.WaitForExit(); }
    public void Interrupt(int pid) => Kill("-INT", pid);
    public bool End(int pid) { foreach (var c in All()!.Where(p => p.Parent == pid)) End(c.Pid); Kill("-KILL", pid); return true; }
    public bool CanEnd(int pid) => true;
}

/// The real programs, except where a test changes one answer.
internal sealed class TestPrograms : IPrograms
{
    private readonly IPrograms real = OperatingSystem.IsWindows() ? new WindowsPrograms(T.Python) : new UnixPrograms();
    public bool ListFails, NeedsPermission, Refused;
    public readonly List<IProgram> Started = [];
    public IProgram Start(Launch l)
    {
        if (NeedsPermission) throw new NeedsPermissionException();
        var p = real.Start(l);
        Started.Add(p);
        return p;
    }
    public bool StartAsAdministrator(Launch l) { if (Refused) return false; Started.Add(real.Start(l)); return true; }
    public IReadOnlyList<ProgramInfo>? All() => ListFails ? null : real.All();
    public void Interrupt(int pid) => real.Interrupt(pid);
    public bool End(int pid) => real.End(pid);
    public bool CanEnd(int pid) => real.CanEnd(pid);
}

/// Stand-ins for the real programs, in a folder with a space and an accent in its name.
internal sealed class Stage : IDisposable
{
    public readonly TempFolder Dir = new();
    public readonly TestPrograms Programs = new();
    public readonly int Port = FreePort();
    public ServicesConfig Config;

    public Stage()
    {
        Directory.CreateDirectory(Dir["logs"]);
        Config = new()
        {
            Logs = Dir["app logs"], Python = OperatingSystem.IsWindows() ? T.Python : "Python", ArchipelagoFolder = Dir.Path,
            ServerCommand = [], RelayCommand = [], ClientCommand = [], HintCommand = [T.Python, "-c", "import sys; [0 for l in sys.stdin if l.strip() == '/exit' and sys.exit()]"], PeacockCommand = [], PeacockFolder = Dir.Path, PeacockUrl = new($"http://127.0.0.1:{Port}/"),
            PatcherCommand = [], Port = Port, Setups = new Dictionary<GameKind, IGameSetup>(), OpenSteam = () => Py("steam.py", ""), SteamIsOpen = _ => true,
            SteamLimit = 10, SteamSettle = 0, DataSettle = 0.1, CheckSettle = 0.1, PeacockLimit = 15, ClientLimit = 15, ServerLimit = 15, ExitLimit = 2, StopLimit = 8,
        };
    }

    private static int FreePort()
    {
        using var l = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        l.Start();
        return ((System.Net.IPEndPoint)l.LocalEndpoint).Port;
    }

    /// The name alone, as the real programs are started from their own folder.
    public string[] Py(string name, string body) { Dir.Put(name, body); return [T.Python, name]; }
    public LiveServices Services() => new(Config, Programs);
    public string Text(string name) => File.Exists(Dir[name]) ? System.Text.Encoding.UTF8.GetString(SafeFile.ReadOnce(Dir[name])).ReplaceLineEndings("\n") : "";
    public string Events => Text("server events");

    public string[] Server(bool ignoresExit = false) => [.. Py("MultiServer.py", $$"""
        import os, signal, socket, sys, threading, time
        out = open("server events", "a", buffering=1, encoding="utf-8")
        def stop(*a): out.write("SAVED\n"); os._exit(0)
        signal.signal(signal.SIGINT, stop)
        s = socket.create_server(("127.0.0.1", {{Port}}))
        def accept():
            while True: s.accept()
        def read():
            for line in sys.stdin:
                out.write(line)
                if line.strip() == "/exit" and not {{(ignoresExit ? "True" : "False")}}: os._exit(0)
        out.write("args " + " ".join(sys.argv[1:]) + "\n")
        for t in accept, read: threading.Thread(target=t, daemon=True).start()
        while True: time.sleep(0.05)
        """), "--port", $"{Port}"];

    public void Dispose()
    {
        foreach (var p in Programs.Started.Where(p => p.IsRunning)) Programs.End(p.Pid);
        Dir.Dispose();
    }
}
