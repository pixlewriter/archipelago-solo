global using AControl = Avalonia.Controls.Control;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using ArchipelagoSolo.Windows;
namespace ArchipelagoSolo.App;

/// Colors and small pieces every screen uses, matching the Mac app's.
internal static class Ui
{
    private static IBrush B(byte r, byte g, byte b, double a = 1) => new SolidColorBrush(Color.FromRgb(r, g, b), a).ToImmutable();
    public static readonly IBrush Red = B(204, 33, 41), Page = B(20, 20, 23), Panel = B(33, 33, 37), Line = B(255, 255, 255, 0.1), Good = B(89, 209, 128),
        Soft = B(179, 179, 186), Bad = B(255, 153, 148), Faint = B(255, 255, 255, 0.14), Bar = B(255, 255, 255, 0.16), Gold = B(242, 194, 89), Blue = B(115, 179, 250);

    public static TextBlock Text(string text, double size = 14, IBrush? color = null, bool bold = false, bool wrap = true)
    {
        var t = new TextBlock
        {
            Text = text, FontSize = size, FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal, VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis,
        };
        if (color is not null) t.Foreground = color;
        return t;
    }

    public static TextBlock Heading(string text, double size = 24, IBrush? color = null)
    {
        var t = Text(text, size, color, bold: true);
        AutomationProperties.SetHeadingLevel(t, size > 20 ? 1 : 2);
        return t;
    }

    public static StackPanel Column(double gap, params AControl?[] all) => Stack(Orientation.Vertical, gap, all);
    public static StackPanel Line_(double gap, params AControl?[] all) => Stack(Orientation.Horizontal, gap, all);
    private static StackPanel Stack(Orientation o, double gap, AControl?[] all)
    {
        var s = new StackPanel { Orientation = o, Spacing = gap };
        s.Children.AddRange(all.OfType<AControl>());
        return s;
    }

    /// The first control takes the space the others leave.
    public static Grid Spread(double gap, AControl first, params AControl?[] rest)
    {
        var g = new Grid { ColumnDefinitions = new("*"), ColumnSpacing = gap };
        first.VerticalAlignment = VerticalAlignment.Center;
        g.Children.Add(first);
        foreach (var c in rest.OfType<AControl>())
        {
            g.ColumnDefinitions.Add(new(GridLength.Auto));
            Grid.SetColumn(c, g.ColumnDefinitions.Count - 1);
            c.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(c);
        }
        return g;
    }

    public static Border Card(AControl inside, double padding = 14) => new() { Background = Panel, CornerRadius = new(9), Padding = new(padding), Child = inside };
    public static Border Rule() => new() { Height = 1, Background = Line };

    public static Button Button(string label, Action act, bool main = false, string? name = null)
    {
        var b = new Button { Content = label };
        b.Classes.Add(main ? "main" : "plain");
        if (name is not null) AutomationProperties.SetName(b, name);
        b.Click += (_, _) => act();
        return b;
    }

    /// How key items, useful items and traps are marked everywhere.
    public static IBrush KindColor(string kind) => kind switch { "key" => Gold, "useful" => Blue, "trap" => Bad, _ => Faint };

    public static AControl ItemTitle(LogItem i, GameKind k)
    {
        var word = i.Kind switch { "key" => "Key item", "useful" => "Useful", "trap" => "Trap", _ => "" };
        var title = new WrapPanel();
        var name = Text(i.Title(k), bold: true);
        name.Margin = new(0, 0, 6, 0);
        title.Children.Add(name);
        if (word != "") title.Children.Add(Text(word, 11.5, KindColor(i.Kind)));
        return title;
    }

    public static AControl RedBar(double value, double width) => new Border
    {
        Background = Bar, CornerRadius = new(3), Height = 6, Width = width, HorizontalAlignment = HorizontalAlignment.Left,
        Child = new Border { Background = Red, CornerRadius = new(3), HorizontalAlignment = HorizontalAlignment.Left, Width = width * Math.Clamp(value, 0, 1) },
    };

    private static readonly Dictionary<GameKind, Bitmap?> Pictures = [];
    private static readonly Geometry Controller = Geometry.Parse(
        "F0 M6,5 H18 A6,7 0 0 1 18,19 H6 A6,7 0 0 1 6,5 Z M7,8.5 H8.8 V11.1 H11.4 V12.9 H8.8 V15.5 H7 V12.9 H4.4 V11.1 H7 Z M14,13.6 a1.3,1.3 0 1 0 2.6,0 a1.3,1.3 0 1 0 -2.6,0 Z M16.6,10.2 a1.3,1.3 0 1 0 2.6,0 a1.3,1.3 0 1 0 -2.6,0 Z");

    /// The game's picture from Steam. Games Steam has none for, or that aren't in this app, get a plain symbol.
    public static AControl Picture(GameKind? kind, bool small = false)
    {
        Bitmap? image = null;
        if (kind is { } k && !Pictures.TryGetValue(k, out image))
        {
            try { image = GameArt.Header(k, Environment.GetEnvironmentVariable("SOLO_ART") ?? Live.Steam.ArtCache) is { } f ? new Bitmap(f) : null; } catch (Exception) { }
            Pictures[k] = image;
        }
        var (width, height) = small ? (64, 30) : (128, 60);
        return new Border
        {
            Width = width, Height = height, CornerRadius = new(small ? 4 : 7), ClipToBounds = true, VerticalAlignment = VerticalAlignment.Center, Background = B(255, 255, 255, 0.07),
            Child = image is not null ? new Image { Source = image, Stretch = Stretch.UniformToFill }
                : new PathIcon { Data = Controller, Foreground = Soft, Width = small ? 18 : 28, Height = small ? 14 : 22 },
        };
    }

    /// A player in a list: picture, name and game, then whatever belongs at the end.
    public static AControl Player(GameKind? kind, string name, string game, AControl? end)
    {
        var words = Column(1, Text(name, 15, bold: true, wrap: false), Text(game, 12.5, Soft, wrap: false));
        words.Margin = new(14, 0, 0, 0);
        words.VerticalAlignment = VerticalAlignment.Center;
        var who = new DockPanel();
        who.Children.AddRange([Picture(kind, small: true), words]);
        return Card(Spread(14, who, end), 11);
    }

    public static Button CopyButton(string text, string? label = null)
    {
        label ??= $"Copy {text}";
        Button b = null!;
        b = Button(label, async () =>
        {
            try
            {
                if (TopLevel.GetTopLevel(b)?.Clipboard is { } board) await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(board, text);
                b.Content = "Copied";
                await Task.Delay(2000);
            }
            catch (Exception) { }  // another program can hold the clipboard; the button then still says what it did
            b.Content = label;
        });
        return b;
    }

    /// Runs the action when Enter is pressed in a box.
    public static TextBox LinkBox(Action enter)
    {
        var t = new TextBox { PlaceholderText = "https://archipelago.gg/room/…", MaxLength = 300 };
        AutomationProperties.SetName(t, "Room link");
        t.KeyDown += (_, e) => { if (e.Key == Key.Enter && !string.IsNullOrWhiteSpace(t.Text)) { e.Handled = true; enter(); } };
        return t;
    }

    /// Buttons, chips and focus outlines.
    public static IEnumerable<IStyle> Styles()
    {
        static Style S(Func<Selector?, Selector> on, params (AvaloniaProperty P, object? V)[] set)
        {
            var s = new Style(on);
            foreach (var (p, v) in set) s.Setters.Add(new Setter(p, v));
            return s;
        }
        static Selector Inside(Selector s) => s.Template().OfType<ContentPresenter>().Name("PART_ContentPresenter");
        yield return S(x => x.OfType<Button>(), (TemplatedControl.PaddingProperty, new Thickness(14, 7)), (TemplatedControl.CornerRadiusProperty, new CornerRadius(7)),
            (TemplatedControl.FontWeightProperty, FontWeight.SemiBold), (TemplatedControl.BorderThicknessProperty, new Thickness(0)), (ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Center));
        yield return S(x => x.OfType<Button>().Class("main"), (TemplatedControl.PaddingProperty, new Thickness(20, 7)));
        foreach (var (state, main, plain) in new[] { ("", Red, Faint), (":pointerover", B(222, 46, 54), B(255, 255, 255, 0.22)), (":pressed", B(173, 26, 33), B(255, 255, 255, 0.1)), (":disabled", B(204, 33, 41, 0.35), B(255, 255, 255, 0.06)) })
            foreach (var (name, color) in new[] { ("main", main), ("plain", plain) })
            {
                Selector At(Selector? x) { var s = x.OfType<Button>().Class(name); return Inside(state == "" ? s : s.Class(state)); }
                yield return S(At, (ContentPresenter.BackgroundProperty, color), (ContentPresenter.ForegroundProperty, state == ":disabled" ? B(255, 255, 255, 0.45) : Brushes.White));
            }
        yield return S(x => x.OfType<Button>().Class("tile"), (TemplatedControl.PaddingProperty, new Thickness(16)), (TemplatedControl.CornerRadiusProperty, new CornerRadius(10)),
            (TemplatedControl.FontWeightProperty, FontWeight.Normal), (ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
        yield return S(x => Inside(x.OfType<Button>().Class("tile")), (ContentPresenter.BackgroundProperty, Panel), (ContentPresenter.ForegroundProperty, Brushes.White));
        yield return S(x => Inside(x.OfType<Button>().Class("tile").Class(":pointerover")), (ContentPresenter.BackgroundProperty, B(46, 46, 51)));
        yield return S(x => x.OfType<Button>().Class("section"), (TemplatedControl.PaddingProperty, new Thickness(12, 8)), (TemplatedControl.FontWeightProperty, FontWeight.Normal),
            (ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch), (Layoutable.HorizontalAlignmentProperty, HorizontalAlignment.Stretch));
        yield return S(x => Inside(x.OfType<Button>().Class("section")), (ContentPresenter.BackgroundProperty, Brushes.Transparent), (ContentPresenter.ForegroundProperty, Brushes.White));
        yield return S(x => Inside(x.OfType<Button>().Class("section").Class(":pointerover")), (ContentPresenter.BackgroundProperty, Faint));
        yield return S(x => x.OfType<Button>().Class("section").Class("chosen"), (TemplatedControl.FontWeightProperty, FontWeight.SemiBold));
        yield return S(x => Inside(x.OfType<Button>().Class("section").Class("chosen")), (ContentPresenter.BackgroundProperty, Red));
        yield return S(x => x.OfType<Button>().Class("row"), (TemplatedControl.PaddingProperty, new Thickness(0)), (TemplatedControl.FontWeightProperty, FontWeight.Normal), (TemplatedControl.CornerRadiusProperty, new CornerRadius(0)),
            (ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch), (Layoutable.HorizontalAlignmentProperty, HorizontalAlignment.Stretch));
        yield return S(x => Inside(x.OfType<Button>().Class("row")), (ContentPresenter.BackgroundProperty, Brushes.Transparent), (ContentPresenter.ForegroundProperty, Brushes.White));
        yield return S(x => Inside(x.OfType<Button>().Class("row").Class(":pointerover")), (ContentPresenter.BackgroundProperty, B(255, 255, 255, 0.06)));
        yield return S(x => x.OfType<Button>().Class("link"), (TemplatedControl.PaddingProperty, new Thickness(4)), (TemplatedControl.FontWeightProperty, FontWeight.Normal));
        yield return S(x => Inside(x.OfType<Button>().Class("link")), (ContentPresenter.BackgroundProperty, Brushes.Transparent), (ContentPresenter.ForegroundProperty, Blue));
        yield return S(x => x.OfType<ToggleButton>().Class("chip"), (TemplatedControl.PaddingProperty, new Thickness(10, 5)), (TemplatedControl.CornerRadiusProperty, new CornerRadius(6)), (Layoutable.MarginProperty, new Thickness(0, 0, 7, 7)));
        yield return S(x => x.OfType<Button>().Class("tab"), (TemplatedControl.CornerRadiusProperty, new CornerRadius(16)), (TemplatedControl.PaddingProperty, new Thickness(13, 6)));
        yield return S(x => Inside(x.OfType<Button>().Class("tab").Class("chosen")), (ContentPresenter.BackgroundProperty, Red));
        yield return S(x => x.OfType<ToggleSwitch>(), (ToggleSwitch.OnContentProperty, null), (ToggleSwitch.OffContentProperty, null), (Layoutable.MinWidthProperty, 0d));
        yield return S(x => x.OfType<RadioButton>(), (Layoutable.MinHeightProperty, 26d), (TemplatedControl.PaddingProperty, new Thickness(6, 0, 0, 0)));
        yield return S(x => x.OfType<TextBox>(), (TextBox.VerticalContentAlignmentProperty, VerticalAlignment.Center));
    }
}

/// Part of a screen that is only built again when what it shows has changed, so the keyboard keeps its place.
internal sealed class Live_<T>(Func<T> key, Func<AControl> build) : Decorator
{
    private bool built;
    private T? last;
    public void Update()
    {
        var now = key();
        if (built && EqualityComparer<T>.Default.Equals(now, last)) return;
        (built, last) = (true, now);
        Child = build();
    }
}

internal abstract class View : UserControl { public abstract void Update(); }
