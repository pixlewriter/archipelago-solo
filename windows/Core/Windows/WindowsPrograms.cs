using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32.SafeHandles;
namespace ArchipelagoSolo.Windows;

/// Starts, lists and stops programs. .NET's own Process can only send output to pipes, which break when the app
/// goes away, so programs are started directly. Python is used to press Ctrl+C in another program's hidden console.
[SupportedOSPlatform("windows")]
public sealed unsafe class WindowsPrograms(string python) : IPrograms
{
    private sealed class Started(SafeProcessHandle handle, int pid, AnonymousPipeServerStream? input) : IProgram
    {
        public int Pid => pid;
        public bool IsRunning => WaitForSingleObject(handle, 0) == WaitTimeout;
        public void Send(string line)
        {
            try { input?.Write(Encoding.UTF8.GetBytes(line + "\n")); input?.Flush(); }
            catch (IOException) { }
        }
    }

    public IProgram Start(Launch l)
    {
        using var log = File.OpenHandle(l.Log, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        using var nothing = l.TakesInput ? null : File.OpenHandle("NUL", FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var pipe = l.TakesInput ? new AnonymousPipeServerStream(PipeDirection.Out, HandleInheritability.Inheritable) : null;
        var input = nothing?.DangerousGetHandle() ?? pipe!.ClientSafePipeHandle.DangerousGetHandle();
        // Only these two are passed on, so no program holds on to another one's files.
        nint* handles = stackalloc nint[2] { log.DangerousGetHandle(), input };
        for (var i = 0; i < 2; i++) Check(SetHandleInformation(handles[i], 1, 1));

        nint size = 0;
        InitializeProcThreadAttributeList(0, 1, 0, &size);
        var list = Marshal.AllocHGlobal(size);
        var environment = Marshal.StringToHGlobalUni(string.Concat(l.Environment.OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase)
            .Select(e => $"{e.Key}={e.Value}\0")) + "\0");
        var command = Marshal.StringToHGlobalUni(CommandLine([l.Program, .. l.Arguments]));
        try
        {
            Check(InitializeProcThreadAttributeList(list, 1, 0, &size));
            Check(UpdateProcThreadAttribute(list, 0, 0x20002 /* handles to pass on */, handles, 2 * sizeof(nint), 0, 0));
            var start = new StartupInfo { Size = sizeof(StartupInfo), Flags = 0x100 /* use these handles */, Input = input, Output = handles[0], Error = handles[0], Attributes = list };
            SetConsoleCtrlHandler(0, false);  // or it could inherit "ignore Ctrl+C"
            // No window; own settings; and not closed along with this app, if whatever opened the app allows that.
            const uint flags = 0x08000000 | 0x00000400 | 0x00080000, breakaway = 0x01000000;
            ProcessInformation made;
            if (!CreateProcess(null, command, 0, 0, true, flags | breakaway, environment, l.Folder, &start, &made)
                && (Marshal.GetLastPInvokeError() != 5 || !CreateProcess(null, command, 0, 0, true, flags, environment, l.Folder, &start, &made)))
            {
                var error = Marshal.GetLastPInvokeError();
                pipe?.Dispose();
                throw error == 740 ? new NeedsPermissionException() : new Win32Exception(error);
            }
            CloseHandle(made.Thread);
            return new Started(new SafeProcessHandle(made.Process, true), made.Pid, pipe);
        }
        finally
        {
            DeleteProcThreadAttributeList(list);
            Marshal.FreeHGlobal(list);
            Marshal.FreeHGlobal(environment);
            Marshal.FreeHGlobal(command);
            pipe?.DisposeLocalCopyOfClientHandle();
        }
    }

    public bool StartAsAdministrator(Launch l)
    {
        var start = new ProcessStartInfo(l.Program) { UseShellExecute = true, Verb = "runas", WorkingDirectory = l.Folder, WindowStyle = ProcessWindowStyle.Hidden };
        foreach (var a in l.Arguments) start.ArgumentList.Add(a);
        try { using var p = Process.Start(start); return true; }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223) { return false; }  // the answer was no
    }

    /// Quotes the way Windows programs expect: a backslash only matters before a quote.
    internal static string CommandLine(IEnumerable<string> parts)
    {
        var all = new StringBuilder();
        foreach (var part in parts)
        {
            if (all.Length > 0) all.Append(' ');
            if (part.Length > 0 && !part.Any(c => char.IsWhiteSpace(c) || c == '"')) { all.Append(part); continue; }
            all.Append('"');
            var slashes = 0;
            foreach (var c in part)
            {
                if (c == '\\') { slashes++; continue; }
                all.Append('\\', c == '"' ? slashes * 2 + 1 : slashes).Append(c);
                slashes = 0;
            }
            all.Append('\\', slashes * 2).Append('"');
        }
        return all.ToString();
    }

    public IReadOnlyList<ProgramInfo>? All()
    {
        var snapshot = CreateToolhelp32Snapshot(2, 0);
        if (snapshot == -1) return null;
        try
        {
            var all = new List<ProgramInfo>();
            var e = new ProcessEntry { Size = sizeof(ProcessEntry) };
            for (var more = Process32First(snapshot, &e); more; more = Process32Next(snapshot, &e))
            {
                var (pid, name) = (e.Pid, new string(e.Name));
                all.Add(new(pid, e.Parent, PathOf(pid) ?? name, () => CommandOf(pid)));
            }
            return all.Count == 0 ? null : all;
        }
        finally { CloseHandle(snapshot); }
    }

    private const uint QueryLimited = 0x1000, Terminate = 1;

    private static string? PathOf(int pid)
    {
        using var h = OpenProcess(QueryLimited, false, pid);
        if (h.IsInvalid) return null;
        var text = stackalloc char[1024];
        var size = 1024;
        return QueryFullProcessImageName(h, 0, text, &size) ? new string(text, 0, size) : null;
    }

    private static string CommandOf(int pid)
    {
        using var h = OpenProcess(QueryLimited, false, pid);
        if (h.IsInvalid) return "";
        var needed = 0;
        NtQueryInformationProcess(h, 60, 0, 0, &needed);
        if (needed <= 0) return "";
        var buffer = Marshal.AllocHGlobal(needed);
        try
        {
            if (NtQueryInformationProcess(h, 60, buffer, needed, &needed) != 0) return "";
            var text = (CountedText*)buffer;
            return new string((char*)text->Text, 0, text->Bytes / 2);
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    public bool CanEnd(int pid) { using var h = OpenProcess(Terminate, false, pid); return !h.IsInvalid; }

    public bool End(int pid)
    {
        try { using var p = Process.GetProcessById(pid); p.Kill(entireProcessTree: true); return true; }
        catch (ArgumentException) { return true; }  // already gone
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or AggregateException) { return false; }
    }

    /// A program can only press Ctrl+C in a console it belongs to, and joining one would leave this app's own.
    private const string PressCtrlC = """
        import ctypes, sys, time
        k = ctypes.windll.kernel32
        k.FreeConsole()
        if not k.AttachConsole(int(sys.argv[1])): sys.exit(1)
        k.SetConsoleCtrlHandler(None, True)
        k.GenerateConsoleCtrlEvent(0, 0)
        time.sleep(0.2)
        """;

    public void Interrupt(int pid)
    {
        var start = new ProcessStartInfo(python) { CreateNoWindow = true, UseShellExecute = false };
        foreach (var a in new[] { "-I", "-c", PressCtrlC, $"{pid}" }) start.ArgumentList.Add(a);
        try { using var p = Process.Start(start); p?.WaitForExit(5000); } catch (Win32Exception) { }
    }

    private static void Check(bool ok) { if (!ok) throw new Win32Exception(Marshal.GetLastPInvokeError()); }

    // Windows

    private const uint WaitTimeout = 0x102;

    [StructLayout(LayoutKind.Sequential)] private struct StartupInfo
    {
        public int Size; public nint Reserved, Desktop, Title; public int X, Y, Width, Height, Columns, Rows, Fill, Flags;
        public short Show, Reserved2; public nint Reserved3, Input, Output, Error, Attributes;
    }
    [StructLayout(LayoutKind.Sequential)] private struct ProcessInformation { public nint Process, Thread; public int Pid, ThreadId; }
    [StructLayout(LayoutKind.Sequential)] private struct CountedText { public ushort Bytes, Room; public nint Text; }
    [StructLayout(LayoutKind.Sequential)] private struct ProcessEntry
    {
        public int Size, Usage, Pid; public nint Heap; public int Module, Threads, Parent, Priority, Flags; public fixed char Name[260];
    }

    [DllImport("kernel32", EntryPoint = "CreateProcessW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcess(string? program, nint command, nint a, nint b, bool inherit, uint flags, nint environment, string folder, StartupInfo* start, ProcessInformation* made);
    [DllImport("kernel32", SetLastError = true)] private static extern bool InitializeProcThreadAttributeList(nint list, int count, int flags, nint* size);
    [DllImport("kernel32", SetLastError = true)] private static extern bool UpdateProcThreadAttribute(nint list, uint flags, nint attribute, nint* value, nint size, nint previous, nint returned);
    [DllImport("kernel32")] private static extern void DeleteProcThreadAttributeList(nint list);
    [DllImport("kernel32", SetLastError = true)] private static extern bool SetHandleInformation(nint handle, uint mask, uint flags);
    [DllImport("kernel32")] private static extern bool SetConsoleCtrlHandler(nint handler, bool add);
    [DllImport("kernel32")] private static extern bool CloseHandle(nint handle);
    [DllImport("kernel32")] private static extern uint WaitForSingleObject(SafeProcessHandle handle, uint milliseconds);
    [DllImport("kernel32")] private static extern nint CreateToolhelp32Snapshot(uint what, uint pid);
    [DllImport("kernel32", EntryPoint = "Process32FirstW")] private static extern bool Process32First(nint snapshot, ProcessEntry* e);
    [DllImport("kernel32", EntryPoint = "Process32NextW")] private static extern bool Process32Next(nint snapshot, ProcessEntry* e);
    [DllImport("kernel32")] private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32", EntryPoint = "QueryFullProcessImageNameW")] private static extern bool QueryFullProcessImageName(SafeProcessHandle h, uint flags, char* text, int* size);
    [DllImport("ntdll")] private static extern int NtQueryInformationProcess(SafeProcessHandle h, int what, nint buffer, int size, int* needed);
}
