using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
namespace ArchipelagoSolo.App;

/// Who plays: only this person, or friends too.
internal sealed class PlayersPane : View
{
    private readonly Live_<bool> body;
    private readonly Live_<string> list;
    private readonly SharedSetup setup;
    private readonly MainWindow window;
    private readonly SettingsForm form;

    public PlayersPane(MainWindow window, SettingsForm form)
    {
        (this.window, this.form, setup) = (window, form, form.Setup);
        RadioButton Choice(string label, bool friends)
        {
            var r = new RadioButton { Content = label, GroupName = "Who plays", IsChecked = setup.WithFriends == friends, Margin = new(0, 0, 18, 0) };
            r.IsCheckedChanged += (_, _) => { if (r.IsChecked == true) setup.WithFriends = friends; };
            return r;
        }
        list = new(() => $"{setup.Player.Name}|{setup.Refusal}|{string.Join('|', setup.Friends.Select(f => f.File))}", Players);
        body = new(() => setup.WithFriends, () => setup.WithFriends ? Friends() : Ui.Text("Runs on your own computer.", color: Ui.Soft));
        Content = Ui.Column(16, Ui.Line_(0, Choice("Just me", false), Choice("With friends", true)), body);
        Update();
    }

    public override void Update() { list.Update(); body.Update(); }

    private AControl Friends()
    {
        var name = new TextBox { Width = 240, Text = setup.Name, PlaceholderText = "Shown to your friends", MaxLength = 100 };
        AutomationProperties.SetName(name, "Your player name");
        name.TextChanged += (_, _) => setup.Name = name.Text ?? "";
        AControl? deaths = null;
        if (setup.CanShareDeaths)
        {
            var on = new ToggleSwitch { IsChecked = setup.SharedDeaths };
            AutomationProperties.SetName(on, "Shared deaths");
            on.IsCheckedChanged += (_, _) => setup.SharedDeaths = on.IsChecked == true;
            deaths = Ui.Spread(20, Ui.Column(2, Ui.Text("Shared deaths"), Ui.Text("When you die, so does everyone else who has this on, and the other way around.", 12.5, Ui.Soft)), on);
        }
        (list.Parent as Decorator)?.SetValue(Decorator.ChildProperty, null);  // it is used again when friends are turned back on
        return Ui.Column(16, Ui.Spread(20, Ui.Text("Your player name"), name), deaths, new Decorator { Child = list },
            Ui.Text("Friends can make this file in their own copy of this app, or in Archipelago. Their game's add-on must be installed on your computer too.", 12.5, Ui.Soft),
            Ui.Text("When someone reaches their goal, their remaining items go to everyone else.", 12.5, Ui.Soft));
    }

    private AControl Players()
    {
        var own = setup.Player.Name;
        var all = Ui.Column(8, Ui.Player(form.Game, own == "" ? "You" : $"{own} (you)", GameDefinition.Of(form.Game).Title, null));
        foreach (var f in setup.Friends)
            for (var n = 0; n < f.Players.Length; n++)
                all.Children.Add(Ui.Player(f.Players[n].Kind, f.Players[n].Name, f.Players[n].Game,  // the whole file goes at once
                    n > 0 ? null : Ui.Button("Remove", () => setup.Remove(f), name: $"Remove {AppModel.Names(f.Players.Select(p => p.Name))}")));
        var add = Ui.Button("Add a friend's settings file…", () => _ = window.AddFriends(setup));
        (add.HorizontalAlignment, add.Margin) = (HorizontalAlignment.Left, new(0, 8, 0, 0));
        all.Children.Add(add);
        if (setup.Refusal is { } why) all.Children.Add(Ui.Text(why, color: Ui.Bad));
        return all;
    }
}
