namespace ArchipelagoSolo;

/// The parts of each settings screen that depend on other settings. Keep these the same as Sources/SoloCore/Layouts.
internal static class LayoutRules
{
    private static Func<Settings, bool> On(params string[] keys) => s => keys.Any(s.Bool);
    private static Func<Settings, bool> Is(string key, params string[] values) => s => values.Contains(s.Text(key));

    internal static Dictionary<string, Func<Settings, bool>> Visible(GameKind k)
    {
        switch (k)
        {
            case GameKind.Hitman:
                var pieces = Is("goal_mode", "contract_collection", "contract_collection_level_completion");
                var final = Is("goal_mode", "level_completion", "contract_collection_level_completion");
                var hunting = On("enable_itemsanity", "enable_disguisesanity");
                return new()
                {
                    ["min_number_of_targets"] = On("random_targets"), ["max_number_of_targets"] = On("random_targets"),
                    ["goal_amount"] = Is("goal_mode", "number_of_completions"),
                    ["goal_required_contract_pieces"] = pieces, ["goal_additional_contract_pieces"] = pieces,
                    ["goal_level"] = final, ["remove_goal_level_locations"] = final,
                    ["goal_rating"] = Is("goal_mode", "level_completion", "contract_collection_level_completion", "number_of_completions"),
                    ["split_itemsanity"] = On("enable_itemsanity"),
                    ["max_sanity_checks_per_level"] = hunting, ["disable_annoying_locations"] = hunting,
                    ["min_number_of_complications"] = On("random_complications"),
                    ["max_number_of_complications"] = On("random_complications"),
                    ["complications_weights"] = On("random_complications"),
                };
            case GameKind.Balatro:
                return new()
                {
                    ["decks_win_goal"] = Is("goal", "beat_decks", "beat_decks_on_stake"),
                    ["jokers_unlock_goal"] = Is("goal", "unlock_jokers", "win_with_jokers_on_stake"),
                    ["ante_win_goal"] = Is("goal", "beat_ante"),
                    ["unique_deck_win_goal"] = Is("goal", "beat_unique_decks"),
                    ["required_stake_for_goal"] = Is("goal", "beat_decks_on_stake", "win_with_jokers_on_stake"),
                    ["include_deckNumber"] = Is("include_decksMode", "number"),
                    ["include_deckChoice"] = Is("include_decksMode", "choose"),
                    ["include_stakesNumber"] = Is("include_stakesMode", "number"),
                    ["include_stakesList"] = Is("include_stakesMode", "choose"),
                    ["joker_bundle_size"] = On("joker_bundles"),
                };
            case GameKind.Shapez:
                return new()
                {
                    ["goal_amount"] = Is("goal", "mam", "even_fasterer"),
                    ["randomize_level_logic"] = On("randomize_level_requirements"),
                    ["randomize_upgrade_logic"] = On("randomize_upgrade_requirements"),
                };
            default: return [];
        }
    }

    internal static Func<IEnumerable<string>, IEnumerable<string>> PickableItems(GameKind k) =>
        k == GameKind.Hitman ? all => all.Where(i => !i.StartsWith("Level - ", StringComparison.Ordinal) && i != "Contract Piece") : all => all;

    internal static Func<string, Description.Option, Settings, Description, Control?> Control(GameKind k) =>
        k == GameKind.Hitman ? HitmanControl : (_, _, _, _) => null;

    private static Control? HitmanControl(string id, Description.Option option, Settings settings, Description d)
    {
        switch (id)
        {
            case "missions": return new Control.Missions();
            case "starting_location":
                var included = settings.List("missions").ToHashSet();
                if (settings.TryGetValue(id, out var now) && now.Text != "random") included.Add(now.Text);
                return new Control.Picker([new("random", "Surprise me"),
                    .. d.Levels.Where(l => included.Contains(l.Key)).Select(l => new Choice(l.Key, l.Name))]);
            case "goal_level":
                return new Control.Picker(d.Levels.Select(l => new Choice(l.Key, l.Name + (l.Group == "s2_dlc" ? " (needs DLC)" : ""))).ToList());
            case "complications_weights":
                return new Control.Frequency(option.Choices.Select(c => new Choice(c, ComplicationName(c))).ToList());
            case "disable_annoying_locations":
                var layout = GameDefinition.Of(GameKind.Hitman).Layout;
                return new Control.Switches(option.Choices.Select(c => new Choice(c, layout.Label(c))).ToList());
            default: return null;
        }
    }

    private static string ComplicationName(string key) => key switch
    {
        "Do Not get Spotted" => "Do Not Get Spotted",
        "No Balistic Kills" => "No Ballistic Kills",
        "5 min Timer" => "5-Minute Timer",
        "3 min Timer" => "3-Minute Timer",
        "If Recorded by Camera, finish in 2 min" => "If Recorded by a Camera, Finish in 2 Minutes",
        _ => key,
    };

    internal static Func<Settings, Description, string> Summary(GameKind k)
    {
        string Label(string v) => GameDefinition.Of(k).Layout.Label(v);
        return k switch
        {
            GameKind.Hitman => (s, d) =>
            {
                var missions = s.List("missions").Count;
                var final = d.Levels.FirstOrDefault(l => l.Key == s.Text("goal_level"))?.Name ?? "the final mission";
                var pieces = s.Int("goal_required_contract_pieces");
                var collect = $"collect {pieces} Contract {(pieces == 1 ? "Piece" : "Pieces")}";
                var goal = s.Text("goal_mode") switch
                {
                    "level_completion" => $"finish {final}",
                    "contract_collection" => collect,
                    "contract_collection_level_completion" => $"{collect}, then finish {final}",
                    _ => $"complete {s.Int("goal_amount")}",
                };
                return $"{Label(s.Text("game_difficulty"))} · {missions} mission{(missions == 1 ? "" : "s")} · {goal} to win";
            },
            GameKind.Balatro => (s, _) =>
            {
                string N(string key, string thing) { var v = s.Int(key); return $"{v} {thing}{(v == 1 ? "" : "s")}"; }
                var stake = s.Text("required_stake_for_goal");
                return s.Text("goal") switch
                {
                    "unlock_jokers" => $"Unlock {N("jokers_unlock_goal", "joker")} to win",
                    "beat_ante" => $"Beat ante {s.Int("ante_win_goal")} to win",
                    "beat_decks_on_stake" => $"Win with {N("decks_win_goal", "deck")} on {stake}",
                    "win_with_jokers_on_stake" => $"Win with {N("jokers_unlock_goal", "joker")} on {stake}",
                    "beat_unique_decks" => $"Win with {N("unique_deck_win_goal", "deck and stake combination")}",
                    _ => $"Win with {N("decks_win_goal", "deck")}",
                };
            },
            GameKind.Stardew => (s, _) => $"Goal: {Label(s.Text("goal"))}",
            GameKind.Terraria => (s, _) => s.Text("goal") switch
            {
                "zenith" => "Craft the Zenith to win",
                "mechanical_bosses" => "Beat the mechanical bosses to win",
                var goal => $"Beat {Label(goal)} to win",
            },
            GameKind.Shapez => (s, _) => s.Text("goal") switch
            {
                "mam" => $"Finish level {s.Int("goal_amount")} to win",
                "even_fasterer" => $"Upgrade everything to tier {s.Int("goal_amount")} to win",
                "efficiency_iii" => "Deliver 256 blueprints per second to win",
                _ => "Finish level 26 to win",
            },
            _ => throw new ArgumentOutOfRangeException(nameof(k), "This game has no summary."),
        };
    }
}
