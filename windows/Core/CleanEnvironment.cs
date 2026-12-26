using System.Collections;
namespace ArchipelagoSolo;

/// Steam adds its overlay and settings to everything it starts. The game's helpers shouldn't inherit them.
internal static class CleanEnvironment
{
    private static readonly HashSet<string> Kept = new(StringComparer.OrdinalIgnoreCase)
    {
        "SystemRoot", "SystemDrive", "windir", "ComSpec", "PATHEXT", "PATH", "TEMP", "TMP", "USERPROFILE", "HOMEDRIVE", "HOMEPATH",
        "USERNAME", "APPDATA", "LOCALAPPDATA", "ProgramData", "ProgramFiles", "ProgramFiles(x86)", "ProgramW6432",
        "CommonProgramFiles", "CommonProgramFiles(x86)", "CommonProgramW6432", "PUBLIC", "ALLUSERSPROFILE", "COMPUTERNAME", "OS",
        "NUMBER_OF_PROCESSORS", "PROCESSOR_ARCHITECTURE",
        "HOME", "USER", "LOGNAME", "SHELL", "TMPDIR", "LANG", "LC_ALL",
    };

    internal static Dictionary<string, string> From(IDictionary all)
    {
        var clean = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (DictionaryEntry e in all)
            if (e is { Key: string k, Value: string v } && Kept.Contains(k)) clean[k] = v;
        clean["PYTHONUNBUFFERED"] = "1";
        clean["PYTHONUTF8"] = "1";
        return clean;
    }
    internal static Dictionary<string, string> Now() => From(Environment.GetEnvironmentVariables());
}
