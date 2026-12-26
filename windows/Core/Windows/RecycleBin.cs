using System.Runtime.InteropServices;
namespace ArchipelagoSolo.Windows;

public static class RecycleBin
{
    /// Moves a folder there. Windows asks first if it would have to delete it for good.
    public static void Move(string folder)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        var o = new Operation { What = 3, From = Path.GetFullPath(folder) + "\0\0", Flags = 0x40 /* can be undone */ | 0x10 | 0x4 | 0x400 | 0x4000 /* warn */ };
        if (SHFileOperation(ref o) != 0 || o.Stopped) throw new SoloException("It couldn't be moved to the Recycle Bin. Is something still using it?");
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] private struct Operation
    {
        public nint Window; public uint What; public string From; public string? To; public ushort Flags;
        [MarshalAs(UnmanagedType.Bool)] public bool Stopped; public nint Names; public string? Title;
    }
    [DllImport("shell32", EntryPoint = "SHFileOperationW", CharSet = CharSet.Unicode)] private static extern int SHFileOperation(ref Operation o);
}
