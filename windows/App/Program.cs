using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
namespace ArchipelagoSolo.App;

public sealed class SoloApplication : Application
{
    public override void Initialize()
    {
        Name = "Archipelago";
        RequestedThemeVariant = ThemeVariant.Dark;
        var theme = new FluentTheme();
        theme.Palettes[ThemeVariant.Dark] = new ColorPaletteResources { Accent = Color.FromRgb(204, 33, 41), RegionColor = Color.FromRgb(20, 20, 23) };
        Styles.Add(theme);
        foreach (var s in Ui.Styles()) Styles.Add(s);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // Away from Windows there is nothing real to start.
            var model = !Demo.IsOn && OperatingSystem.IsWindows() ? AppModel.Real() : Demo.Model();
            var window = new MainWindow(model);
            desktop.MainWindow = window;
            if (Demo.IsOn) window.Opened += (_, _) => _ = Demo.AddSamples(model);
            // A mistake in one button shouldn't close the app in the middle of a game.
            Dispatcher.UIThread.UnhandledException += (_, e) => { e.Handled = true; model.Message = e.Exception.Message; };
            Program.WhenOpenedAgain(() => Dispatcher.UIThread.Post(() =>
            {
                if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
                window.Activate();
            }));
            desktop.Exit += (_, _) => model.Dispose();
        }
        base.OnFrameworkInitializationCompleted();
    }
}

public static class Program
{
    private const string Mark = @"Local\ArchipelagoSolo.Show";
    private static EventWaitHandle? show;

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<SoloApplication>().UsePlatformDetect();

    [System.Runtime.InteropServices.DllImport("kernel32")] private static extern bool SetProcessShutdownParameters(uint level, uint flags);

    [STAThread] public static void Main(string[] args)
    {
        // Steam starts a new copy each time. If one is already open, show that one instead.
        if (OperatingSystem.IsWindows() && !Demo.IsOn)
        {
            show = new(false, EventResetMode.AutoReset, Mark, out var first);
            if (!first) { show.Set(); return; }
        }
        // Asked before other programs when Windows shuts down, while the game server is still there to save.
        if (OperatingSystem.IsWindows()) SetProcessShutdownParameters(0x3FF, 0);
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    internal static void WhenOpenedAgain(Action act)
    {
        if (show is not null) ThreadPool.RegisterWaitForSingleObject(show, (_, _) => act(), null, Timeout.Infinite, executeOnlyOnce: false);
    }
}
