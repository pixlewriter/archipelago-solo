namespace ArchipelagoSolo;

/// Needs are files that must exist, and what to say when one doesn't.
public sealed class HitmanSetup(string? steam, (string File, string Message)[] needs) : IGameSetup
{
    public string? Missing() => steam is null ? "Steam isn't installed." : needs.FirstOrDefault(n => !File.Exists(n.File)).Message;
    public OpenCommand Open(Run r) => new(steam!, ["steam://rungameid/1659040"], new Dictionary<string, string>(), Path.GetDirectoryName(steam)!, HandsOver: true);
    public bool Matches(ProgramInfo p) => p.Name.Equals("HITMAN3.exe", StringComparison.OrdinalIgnoreCase);
}
