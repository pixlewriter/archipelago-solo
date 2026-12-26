using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
namespace ArchipelagoSolo.App;

/// Item popups at the top of the screen, and the list of items left in the top right corner.
/// They sit above other windows and never take focus, clicks or keys. A game in exclusive
/// full screen covers them, so HITMAN has to run in a window or borderless.
internal sealed class Overlays : IOverlays, IDisposable
{
    private readonly Queue<(string, string)> waiting = new();
    private readonly DispatcherTimer timer = new();
    private Overlay? popup, list;
    private (string Title, IReadOnlyList<string> Items) content = ("", []);
    private bool hidden, closed;
    private HotKey? key;

    internal IEnumerable<Window> Shown => new Window?[] { popup, list }.OfType<Window>().Where(w => w.IsVisible);
    public Overlays() => timer.Tick += (_, _) => Next();

    public void Popup(string title, string detail)
    {
        if (closed) return;
        waiting.Enqueue((title, detail));
        if (popup is null) Next();
    }

    private void Next()
    {
        timer.Stop();
        popup?.Close();
        popup = null;
        if (closed || !waiting.TryDequeue(out var p)) return;
        var words = Ui.Column(3, Ui.Text(p.Item1, 18, Brushes.White, bold: true, wrap: false), Ui.Text(p.Item2, 13, Ui.Soft, wrap: false));
        (words.VerticalAlignment, words.Margin) = (VerticalAlignment.Center, new(22, 0, 16, 0));
        popup = new(new Border { Width = 420, Height = 74, Child = words, BorderBrush = Ui.Red, BorderThickness = new(6, 0, 0, 0) }, 0.94);
        popup.ShowAt((screen, size) => new(screen.X + (screen.Width - size.Width) / 2, screen.Y + 60));
        // Shorter when several are waiting, so bursts don't lag behind.
        timer.Interval = TimeSpan.FromSeconds(waiting.Count > 2 ? 1.5 : 4);
        timer.Start();
    }

    public void List(string title, IReadOnlyList<string> items) { content = (title, items); Draw(); }
    internal void Toggle() { hidden = !hidden; Draw(); }

    private void Draw()
    {
        list?.Close();
        list = null;
        if (closed) return;
        // The keys are only taken from other programs while there is a list.
        if (content.Items.Count == 0) { key?.Dispose(); key = null; return; }
        key ??= new(Toggle);
        if (hidden) return;
        var columns = Ui.Line_(14);
        foreach (var some in content.Items.Chunk(28))
            columns.Children.Add(Ui.Column(1, [.. some.Select(i => { var t = Ui.Text(i, 12, Brushes.White, wrap: false); t.MaxWidth = 210; return t; })]));
        var all = Ui.Column(6, Ui.Text($"{content.Title}: {content.Items.Count} left", 13, Brushes.White, bold: true), columns, Ui.Text("Ctrl+Alt+L to hide", 10, Ui.Soft));
        list = new(new Border { Child = all, Padding = new(12, 9, 12, 6), BorderBrush = Ui.Red, BorderThickness = new(0, 3, 0, 0) }, 0.62);
        list.ShowAt((screen, size) => new(screen.Right - size.Width - 16, screen.Y + 44));
    }

    public void Dispose()
    {
        closed = true;
        timer.Stop();
        waiting.Clear();
        popup?.Close();
        list?.Close();
        key?.Dispose();
    }

    private sealed class Overlay : Window
    {
        public Overlay(Border inside, double strength)
        {
            (WindowDecorations, ShowInTaskbar, ShowActivated, Topmost, Focusable, CanResize) = (WindowDecorations.None, false, false, true, false, false);
            (SizeToContent, IsHitTestVisible) = (SizeToContent.WidthAndHeight, false);
            (Background, TransparencyLevelHint) = (Brushes.Transparent, [WindowTransparencyLevel.Transparent]);
            inside.Background = new SolidColorBrush(Color.FromRgb(14, 14, 16), strength);
            inside.CornerRadius = new(6);
            Content = inside;
        }

        /// Place is worked out in the screen's own units, then in pixels.
        public void ShowAt(Func<Rect, Size, Point> place)
        {
            if (TryGetPlatformHandle() is { HandleDescriptor: "HWND" } h) Native.LetEverythingThrough(h.Handle);
            Show();
            if (Screens.Primary is not { } s) return;
            var at = place(new(s.Bounds.X / s.Scaling, s.Bounds.Y / s.Scaling, s.Bounds.Width / s.Scaling, s.Bounds.Height / s.Scaling), ClientSize);
            Position = new((int)(at.X * s.Scaling), (int)(at.Y * s.Scaling));
        }
    }

    /// Ctrl+Alt+L, also while the game has the keyboard. Its own thread waits for it.
    private sealed class HotKey : IDisposable
    {
        private uint thread;
        public HotKey(Action pressed)
        {
            if (!OperatingSystem.IsWindows()) return;
            var ready = new ManualResetEventSlim();
            new Thread(() =>
            {
                thread = Native.GetCurrentThreadId();
                Native.PeekMessage(out _, 0, 0, 0, 0);  // makes this thread able to receive the message that ends it
                var ours = Native.RegisterHotKey(0, 1, 0x4003 /* Ctrl, Alt, once per press */, 'L');
                ready.Set();
                while (Native.GetMessage(out var m, 0, 0, 0) > 0)
                    if (m.Kind == 0x312) Dispatcher.UIThread.Post(pressed);
                if (ours) Native.UnregisterHotKey(0, 1);
            }) { IsBackground = true }.Start();
            ready.Wait();
        }
        public void Dispose() { if (thread != 0) Native.PostThreadMessage(thread, 0x12 /* quit */, 0, 0); }
    }

    private static class Native
    {
        [StructLayout(LayoutKind.Sequential)] internal struct Message { public nint Window; public uint Kind; public nint W, L; public uint Time; public int X, Y; }
        [DllImport("kernel32")] internal static extern uint GetCurrentThreadId();
        [DllImport("user32", EntryPoint = "PeekMessageW")] internal static extern bool PeekMessage(out Message m, nint w, uint from, uint to, uint remove);
        [DllImport("user32", EntryPoint = "GetMessageW")] internal static extern int GetMessage(out Message m, nint w, uint from, uint to);
        [DllImport("user32", EntryPoint = "PostThreadMessageW")] internal static extern bool PostThreadMessage(uint thread, uint kind, nint w, nint l);
        [DllImport("user32")] internal static extern bool RegisterHotKey(nint w, int id, uint modifiers, uint key);
        [DllImport("user32")] internal static extern bool UnregisterHotKey(nint w, int id);
        [DllImport("user32", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetWindowLongPtr(nint w, int what);
        [DllImport("user32", EntryPoint = "SetWindowLongPtrW")] private static extern nint SetWindowLongPtr(nint w, int what, nint value);

        [DllImport("user32")] private static extern bool SetLayeredWindowAttributes(nint w, uint color, byte opacity, uint what);

        /// Clicks go to whatever is below, and the window can't be switched to.
        internal static void LetEverythingThrough(nint w)
        {
            SetWindowLongPtr(w, -20, GetWindowLongPtr(w, -20) | 0x80000 /* layered */ | 0x20 /* transparent */ | 0x80 /* tool window */ | 0x8000000 /* no activate */);
            SetLayeredWindowAttributes(w, 0, 255, 2 /* opacity */);  // some PCs show a layered window only after this
        }
    }
}
