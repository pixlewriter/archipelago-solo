using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
namespace ArchipelagoSolo.App;

/// A guide to show: for a whole game, or for one run with what the player has.
internal sealed record GuidePage(GameKind Kind, Game? Run, ItemGuide Guide, IReadOnlyDictionary<string, int> Have, int? Chosen);

/// What every item in a game does.
internal sealed class GuideView : UserControl
{
    private readonly GuidePage page;
    private readonly TextBox search = new() { PlaceholderText = "Search items" };
    private readonly ListBox list = new() { Background = Brushes.Transparent, ItemsPanel = new FuncTemplate<Panel?>(() => new VirtualizingStackPanel()) };
    private readonly TextBlock none = Ui.Text("No item matches that.", color: Ui.Soft);
    private readonly ScrollViewer about = new();
    private readonly WrapPanel groups = new();
    private readonly List<string?> names;
    private string? group;
    private int? chosen;
    private bool updating;

    public GuideView(GuidePage page, Action done)
    {
        (this.page, chosen) = (page, page.Chosen);
        AutomationProperties.SetName(search, "Search items");
        AutomationProperties.SetName(list, "Items");
        none.HorizontalAlignment = HorizontalAlignment.Center;
        list.ItemTemplate = new FuncDataTemplate<GuideItem>((i, _) => i is null ? null : Ui.Spread(10, Ui.Text(i.Title(page.Kind), wrap: false),
            page.Have.GetValueOrDefault(i.Name) is > 0 and var n ? Ui.Text(n == 1 ? "Have it" : $"Have {n}", 12.5, Ui.Good) : null));
        list.SelectionChanged += (_, _) => { if (updating) return; chosen = (list.SelectedItem as GuideItem)?.Id; Explain(); };
        search.TextChanged += (_, _) => Update();
        names = [null, .. page.Guide.Groups()];
        if (names.Count > 2)
            foreach (var g in names)
            {
                var b = Ui.Button(g ?? "All", () => { group = g; Update(); });
                b.Classes.Add("tab");
                b.Margin = new(0, 0, 7, 7);
                groups.Children.Add(b);
            }
        var close = Ui.Button("Done", done);
        close.IsCancel = true;
        var middle = new Grid { ColumnDefinitions = new("*,270"), ColumnSpacing = 14 };
        var side = new Border { Background = Ui.Faint, CornerRadius = new(9), Padding = new(14), Child = about };
        Grid.SetColumn(side, 1);
        middle.Children.AddRange([new Panel { Children = { list, none } }, side]);
        var grid = new Grid { RowDefinitions = new("Auto,Auto,Auto,*"), RowSpacing = 12, Width = 690, Height = 500 };
        AControl[] all = [Ui.Spread(10, Ui.Column(1, Ui.Heading("Item guide", 20), Ui.Text(page.Run?.Name ?? GameDefinition.Of(page.Kind).Title, 12.5, Ui.Soft, wrap: false)), close), search, groups, middle];
        for (var i = 0; i < all.Length; i++) { Grid.SetRow(all[i], i); grid.Children.Add(all[i]); }
        Content = grid;
        Update();
        AttachedToVisualTree += (_, _) => { search.Focus(); if (list.SelectedItem is { } i) list.ScrollIntoView(i); };
    }

    private void Update()
    {
        for (var i = 0; i < groups.Children.Count; i++) groups.Children[i].Classes.Set("chosen", names[i] == group);
        var shown = page.Guide.Shown(search.Text ?? "", group, page.Kind);
        updating = true;
        list.ItemsSource = shown;
        list.SelectedIndex = shown.FindIndex(i => i.Id == chosen);
        updating = false;
        none.IsVisible = shown.Count == 0;
        Explain();
    }

    private void Explain() => about.Content = list.SelectedItem is GuideItem i
        ? Explanation(i, page.Kind, page.Run is null ? null : page.Have.GetValueOrDefault(i.Name)) : Ui.Text("Choose an item to see what it does.", color: Ui.Soft);

    /// One item in words: what it does, what each copy gives, and how far along the player is.
    internal static AControl Explanation(GuideItem i, GameKind k, int? have)
    {
        var all = Ui.Column(10, Ui.Column(2, Ui.Heading(i.Title(k), 15), Ui.Text(i.Group, 12.5, Ui.Soft)), Ui.Text(i.Text));
        if (i.Steps.Count > 0)
            all.Children.Add(Ui.Column(5, i.Steps.Select((step, n) =>
            {
                var has = i.Total is not null && n < (have ?? 0);
                var number = Ui.Text(has ? "✓" : $"{n + 1}.", color: has ? Ui.Good : Ui.Soft);
                if (has) AutomationProperties.SetName(number, "Have it");
                number.VerticalAlignment = VerticalAlignment.Top;
                var row = new Grid { ColumnDefinitions = new("24,*") };
                var words = Ui.Text(step, color: has ? Ui.Soft : null);
                Grid.SetColumn(words, 1);
                row.Children.AddRange([number, words]);
                return (AControl?)row;
            }).ToArray()));
        if (have is { } h) all.Children.Add(Ui.Text(i.Standing(h), 12.5, Ui.Soft));
        return all;
    }

    /// A row in the run's lists that says what its item does when clicked.
    internal static Button Row(AControl inside, string name, GameKind k, AppModel model, MainWindow window)
    {
        var box = new Border { Width = 270 };
        var flyout = new Flyout { Content = box, Placement = PlacementMode.LeftEdgeAlignedTop };
        void Fill()
        {
            void Open(int? id) { flyout.Hide(); _ = model.Attempt(() => window.ShowGuide(k, model.Sequence.Game, id)); }
            box.Child = model.Guide?.Find(name) is { } i ? Ui.Column(14, Explanation(i, k, model.Have().GetValueOrDefault(name)), Ui.Button("Open item guide", () => Open(i.Id)))
                : Ui.Column(12, Ui.Text(model.GuideFailed ? "The item guide couldn't be loaded." : model.Guide is null ? "Loading the item guide…" : "The item guide doesn't cover this one.", color: Ui.Soft),
                    model.GuideFailed ? Ui.Button("Try again", () => _ = model.Attempt(model.RetryGuide)) : null);
        }
        void Later() => Avalonia.Threading.Dispatcher.UIThread.Post(Fill);
        flyout.Opening += (_, _) => { Fill(); if (model.Guide is null) model.Changed += Later; };
        flyout.Closed += (_, _) => model.Changed -= Later;
        var b = new Button { Content = inside, Flyout = flyout };
        b.Classes.Add("row");
        AutomationProperties.SetName(b, $"What {new LogItem(name, "").Title(k)} does");
        ToolTip.SetTip(b, "What does this do?");
        return b;
    }
}
