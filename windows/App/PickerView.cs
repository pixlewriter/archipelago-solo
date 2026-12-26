using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
namespace ArchipelagoSolo.App;

internal sealed class PickerView : View
{
    private readonly AppModel model;
    private readonly Live_<string> tiles;

    public PickerView(AppModel model)
    {
        this.model = model;
        tiles = new(() => string.Join('\n', model.Unavailable), Build);
        var back = Ui.Button("Back", () => model.Screen = Screen.Start);
        back.IsCancel = true;
        var page = new DockPanel { Margin = new(26) };
        var top = Ui.Spread(16, Ui.Heading("Which game?"), back);
        top.Margin = new(0, 0, 0, 18);
        DockPanel.SetDock(top, Dock.Top);
        page.Children.AddRange([top, tiles]);
        Content = page;
    }

    public override void Update() => tiles.Update();
    private AControl Build()
    {
        var grid = new UniformGrid { Columns = 2, ColumnSpacing = 12, RowSpacing = 12, VerticalAlignment = VerticalAlignment.Top };
        grid.Children.AddRange(GameKinds.All.Select(Tile));
        return new ScrollViewer { Content = grid };
    }

    private AControl Tile(GameKind k)
    {
        var game = GameDefinition.Of(k);
        var missing = model.Unavailable.GetValueOrDefault(k);
        var about = missing ?? (game.IsUntested ? $"{game.Tagline}. Not tested on Windows yet." : game.Tagline);
        var words = Ui.Column(2, Ui.Text(game.Title, 16, bold: true), Ui.Text(about, 12.5, Ui.Soft));
        words.Margin = new(14, 0, 0, 0);
        words.VerticalAlignment = VerticalAlignment.Center;
        var inside = new DockPanel();
        inside.Children.AddRange([Ui.Picture(k), words]);
        var b = Ui.Button("", () => _ = model.OpenNewGame(k), name: $"{game.Title}. {about}");
        b.Classes.Remove("plain");
        b.Classes.Add("tile");
        (b.Content, b.IsEnabled, b.MinHeight, b.Opacity) = (inside, missing is null, 80, missing is null ? 1 : 0.6);
        b.HorizontalAlignment = HorizontalAlignment.Stretch;
        return b;
    }
}
