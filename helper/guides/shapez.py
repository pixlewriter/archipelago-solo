from guides.lines import table

ITEMS = table("""
Belt | Carries shapes and colors from one place to another. One of the two buildings everything else depends on.
Extractor | Takes shapes and colors out of the patches on the map. One of the two buildings everything else depends on.
Balancer | Merges two belts into one, splits one belt in two, or evens out two belts.
Compact Merger | Merges two belts into one, in less space than a balancer.
Compact Splitter | Splits one belt in two, in less space than a balancer.
Tunnel | Lets a belt pass under other buildings.
Tunnel Tier II | A tunnel that reaches further.
Trash | Destroys shapes and colors you don't need.
Chaining Extractor | Links extractors together, so you get more out of a patch without mergers.
Cutter | Cuts a shape into a left half and a right half.
Quad Cutter | Cuts a shape into its four quarters.
Rotator | Turns a shape 90 degrees clockwise.
Rotator (CCW) | Turns a shape 90 degrees counter-clockwise.
Rotator (180°) | Turns a shape upside down.
Stacker | Puts one shape on top of another, or joins two that fit together.
Painter | Paints a whole shape one color.
Double Painter | Paints two shapes at once, using one color.
Quad Painter | Paints each quarter of a shape its own color. It needs a wire signal for each color.
Color Mixer | Mixes two colors into a new one.
Belt Reader | Shows how many items pass by each second. It uses wires.
Storage | Holds up to 5,000 of one shape or color.
Switch | A button you click to send an on or off signal over wires.
Item Filter | Lets only the shape or color you choose through. It uses wires.
Display | Shows a shape or color sent to it over wires.
Wires | Opens the wires layer, where signals travel between buildings.
Constant Signal | Always sends the shape, color, or on/off signal you set, over wires.
Logic Gates | Buildings that compare and combine wire signals.
Virtual Processing | Cuts, rotates, stacks and paints signals on the wires layer instead of real shapes.
Blueprints | Lets you copy and paste whole parts of your factory. Pasting costs blueprint shapes.
Blueprint Shapes Bundle | Delivers 1,000 blueprint shapes to your hub straight away.
Level Shapes Bundle | Delivers some of the shapes your current level needs.
Upgrade Shapes Bundle | Delivers some of the shapes a random upgrade needs.
Big Random Upgrade | Adds 2 to the speed multiplier of one kind of building, picked at random.
Small Random Upgrade | Adds 0.2 to the speed multiplier of one kind of building, picked at random.
Locked Building Trap | You can't place one random building for 15 to 60 seconds.
Throttled Building Trap | One random building runs at half speed for 15 to 60 seconds.
Malfunctioning Trap | One random building gets its work wrong for 15 to 60 seconds.
Inflation Trap | Levels and upgrades need more shapes from now on: an extra 10% of the usual amount.
Belts Clearing Trap | Removes everything that is on your belts and in your buildings. The buildings stay.
Inventory Draining Trap | Halves your blueprint shapes, the shapes for your current level, or the shapes for a random upgrade.
Blueprint Shapes Draining Trap | Halves the blueprint shapes you have stored.
Level Shapes Draining Trap | Halves what you've delivered for the current level.
Upgrade Shapes Draining Trap | Halves what you've stored for a random upgrade.
""")

KINDS = {"Belt": "belts, balancers and tunnels", "Miner": "extractors", "Processors": "cutters, rotators and stackers",
         "Painting": "painters and color mixers"}
SIZES = {
    "Small": "Adds 0.1 to the speed multiplier of {}.",
    "Big": "Adds 1 to the speed multiplier of {}.",
    "Gigantic": "Adds 10 to the speed multiplier of {}.",
    "Rising": "Doubles the speed multiplier of {}, so it's worth more the later you get it.",
    "": "Takes 3 off the speed multiplier of {}. It never drops below half speed.",
    "Demonic": "Halves the speed multiplier of {}. It never drops below half speed."}


def describe(name, groups, slot=None):
    if name in ITEMS:
        return ITEMS[name], []
    words = name.removesuffix(" Trap").removesuffix(" Upgrade").split()
    size, kind = words if len(words) == 2 else ("", words[0])
    return SIZES[size].format(KINDS[kind]), []


def left_out(world):
    return ()
