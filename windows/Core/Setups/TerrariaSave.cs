using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
namespace ArchipelagoSolo;

/// The names Terraria shows for a character and world, read from their files.
internal sealed record TerrariaSave(string Character, string World)
{
    /// The ones played last, or null until both exist.
    internal static TerrariaSave? Last(string saves) =>
        Newest("plr", Path.Combine(saves, "Players")) is { } c && CharacterName(c) is { } character
        && Newest("wld", Path.Combine(saves, "Worlds")) is { } w && WorldName(w) is { } world ? new(character, world) : null;

    /// What tModLoader needs to open this save, or null if it could open another one instead:
    /// it goes by name alone, and also looks through saves in Steam Cloud.
    internal string? OpenArgument(string? cloud)
    {
        if (Character.Contains(':') || Character[0] is '-' or '+') return null;
        foreach (var user in cloud is not null && Directory.Exists(cloud) ? Directory.GetDirectories(cloud) : [])
        {
            var folder = Path.Combine(user, "105600", "remote", "tModLoader");
            // One that can't be read might have the same name.
            if (Files("plr", Path.Combine(folder, "players")).Any(f => (CharacterName(f) ?? Character) == Character)
                || Files("wld", Path.Combine(folder, "worlds")).Any(f => (WorldName(f) ?? World) == World)) return null;
        }
        return $"{Character}:{World}";
    }

    private static string[] Files(string type, string folder) => Directory.Exists(folder)
        ? Directory.GetFiles(folder).Where(f => Path.GetExtension(f) == "." + type).ToArray() : [];
    private static string? Newest(string type, string folder) => Files(type, folder).MaxBy(File.GetLastWriteTimeUtc);

    private static byte[] Start(string file)
    {
        try
        {
            using var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var b = new byte[4096];
            return b[..f.ReadAtLeast(b, b.Length, throwOnEndOfStream: false)];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    /// Both files begin with a version, then this word.
    private static bool IsTerraria(byte[] b) => b.Length > 30 && b.AsSpan(4, 7).SequenceEqual("relogic"u8);

    private static string? CharacterName(string f)
    {
        var b = Start(f);
        var plain = Crypt(b[..(b.Length / 16 * 16)], encrypt: false);
        return IsTerraria(plain) ? Text(plain, 24) : null;
    }

    private static string? WorldName(string f)
    {
        var b = Start(f);
        return IsTerraria(b) ? Text(b, BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(26))) : null;
    }

    private static string? Text(byte[] b, int at)
    {
        int length = 0, shift = 0;
        while (true)
        {
            if (at < 0 || at >= b.Length || shift >= 21) return null;
            var x = b[at++];
            length |= (x & 0x7f) << shift;
            shift += 7;
            if (x < 0x80) break;
        }
        if (length <= 0 || at + length > b.Length) return null;
        try { return new UTF8Encoding(false, true).GetString(b, at, length); } catch (DecoderFallbackException) { return null; }
    }

    /// Terraria scrambles character files with a fixed, publicly known key.
    internal static byte[] Crypt(byte[] d, bool encrypt)
    {
        using var aes = Aes.Create();
        aes.Key = Encoding.Unicode.GetBytes("h3y_gUyZ");
        return encrypt ? aes.EncryptCbc(d, aes.Key, PaddingMode.None) : aes.DecryptCbc(d, aes.Key, PaddingMode.None);
    }
}
