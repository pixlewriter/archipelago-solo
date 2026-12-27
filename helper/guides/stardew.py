from guides.lines import table

# What each copy gives, in order.
STEPS = {
    "Progressive House": ["Kitchen", "Nursery and extra rooms", "Cellar"],
    "Progressive Coop": ["Coop", "Big Coop", "Deluxe Coop"],
    "Progressive Barn": ["Barn", "Big Barn", "Deluxe Barn"],
    "Progressive Shed": ["Shed", "Big Shed"],
    "Progressive Season": ["Summer", "Fall", "Winter"],
    "Progressive Movie Theater": ["JojaMart closes for good", "The movie theater opens in its place"],
    "Progressive Fishing Rod": ["Training Rod", "Bamboo Pole", "Fiberglass Rod", "Iridium Rod", "Advanced Iridium Rod"],
    "Progressive Scythe": ["Golden Scythe", "Iridium Scythe"],
    "Progressive Slingshot": ["Slingshot", "Master Slingshot"],
    "Progressive Pan": ["Copper Pan", "Steel Pan", "Gold Pan", "Iridium Pan"],
    "Progressive Trash Can": ["Copper Trash Can", "Steel Trash Can", "Gold Trash Can", "Iridium Trash Can"],
    "JotPK: Progressive Boots": ["Boots", "Faster boots"],
    "JotPK: Progressive Gun": ["Faster shots", "Even faster shots", "The fastest shots", "Super gun"],
    "JotPK: Progressive Ammo": ["More damage", "Even more damage", "The most damage"],
    "Bookseller Stock: Progressive Rare Books": ["Half of the rare books, picked at random each visit", "All of the rare books, every visit"],
    "Bookseller Stock: Progressive Experience Books": ["Experience books for 10,000g each", "Experience books for 8,000g each", "Experience books for 5,000g each"],
}
for tool in ("Axe", "Hoe", "Pickaxe", "Watering Can"):
    STEPS[f"Progressive {tool}"] = [f"{metal} {tool}" for metal in ("Copper", "Steel", "Gold", "Iridium")]

ITEMS = table("""
Progressive House | Upgrades your farmhouse one step each time you get one.
Progressive Coop | A bigger coop each time, with room for more kinds of animals. Robin builds it for free once you have it.
Progressive Barn | A bigger barn each time, with room for more kinds of animals. Robin builds it for free once you have it.
Progressive Shed | An empty building to fill with machines or decorations. Robin builds it for free once you have it.
Progressive Season | Opens the next season. At the end of each month you pick any season you have, and you start with spring.
Progressive Movie Theater | You need both before you can watch movies.
Progressive Axe | Upgrades your axe. It chops with less effort, and gets through large stumps and logs.
Progressive Hoe | Upgrades your hoe, so you can till more ground at once.
Progressive Pickaxe | Upgrades your pickaxe. It breaks rocks in fewer hits, and breaks bigger ones.
Progressive Watering Can | Upgrades your watering can. It holds more and waters more ground at once.
Progressive Trash Can | Gives you back more of an item's price when you throw it away.
Progressive Fishing Rod | Gives you a better fishing rod each time. Fiberglass can use bait, and iridium can use tackle too. The advanced one needs masteries to be part of the run.
Progressive Pan | A pan for finding ore in rivers, better each time.
Progressive Scythe | A better scythe each time, for cutting grass and crops. The iridium one needs masteries to be part of the run.
Progressive Slingshot | A slingshot for shooting things at monsters, then a stronger one.
Progressive Weapon | Gives you a weapon of the next level, and the Adventurer's Guild starts selling weapons of that level.
Progressive Sword | Gives you a sword of the next level, and the Adventurer's Guild starts selling swords of that level.
Progressive Club | Gives you a club of the next level, and the Adventurer's Guild starts selling clubs of that level.
Progressive Dagger | Gives you a dagger of the next level, and the Adventurer's Guild starts selling daggers of that level.
Progressive Footwear | Gives you boots of the next level, and the Adventurer's Guild starts selling boots of that level.
Progressive Mine Elevator | Takes the mine elevator 5 floors deeper. You need 24 to reach the bottom.
Progressive Raccoon | Brings the raccoons to the forest: first their tree falls, then they move in and ask for more bundles.
Progressive Lost Book | Adds the next lost book to the museum's library.
Progressive Bookseller Days | The bookseller comes to town one more day each season.
Bookseller Stock: Progressive Rare Books | Lets the bookseller sell more of the rare power books.
Bookseller Stock: Progressive Experience Books | Lets the bookseller sell books that give skill experience, cheaper each time.
Bookseller Stock: Permanent Books | Lets the bookseller sell the books that are always in stock in the usual game.
JotPK: Progressive Boots | You walk faster in the Journey of the Prairie King arcade game.
JotPK: Progressive Gun | A better gun in the Journey of the Prairie King arcade game.
JotPK: Progressive Ammo | Your shots do more damage in the Journey of the Prairie King arcade game.
JotPK: Extra Life | You start the Journey of the Prairie King arcade game with one more life.
JotPK: Increased Drop Rate | Enemies in the Journey of the Prairie King arcade game drop things about twice as often.
Junimo Kart: Extra Life | You start the Junimo Kart arcade game with one more life.
Rusty Key | Opens the sewers, where Krobus has a shop.
Skull Key | Opens the Skull Cavern in the desert, and the Junimo Kart machine in the saloon.
Club Card | Lets you into Mr. Qi's casino in the desert.
Magnifying Glass | Lets you find secret notes.
Dwarvish Translation Guide | Lets you understand the Dwarf, so you can use his shop in the mines.
Special Charm | Raises your luck a little every day, for good.
Bear's Knowledge | Makes salmonberries and blackberries sell for 3 times as much.
Dark Talisman | Opens the way to the Witch's Swamp.
Magic Ink | Lets you buy the wizard's magic buildings.
Key To The Town | Lets you into every building in town at any hour.
Iridium Snake Milk | Raises your maximum health by 25.
Stardrop | Raises your maximum energy by 34.
Return Scepter | Takes you home whenever you like, as often as you like.
Men's Locker Key | Opens the men's locker room at the spa.
Women's Locker Key | Opens the women's locker room at the spa.
Mastery Of The Five Ways | Opens the Mastery Cave.
Farming Mastery | Gives the farming mastery rewards, such as recipes for the Statue of Blessings, and lets you find Golden Animal Crackers.
Fishing Mastery | Gives the fishing mastery rewards, such as the recipe for Challenge Bait, and lets you find Golden Fishing Treasure Chests.
Foraging Mastery | Gives the foraging mastery rewards, such as the recipe for Mystic Tree seeds, and lets you find Golden Mystery Boxes.
Mining Mastery | Gives the mining mastery rewards, such as recipes for the Statue of the Dwarf King and the Heavy Furnace, and doubles gems from gem rocks.
Combat Mastery | Gives the combat mastery rewards, such as recipes for the Anvil and Mini-Forge, and lets you wear trinkets.
Community Center Key | Opens the Community Center.
Wizard Invitation | The wizard's letter, which gets you into his tower.
Forest Magic | Lets you read the Junimos' notes, so you can fill the bundles in the Community Center.
Bridge Repair | Repairs the bridge to the quarry.
Greenhouse | Repairs the greenhouse, where crops grow in every season.
Glittering Boulder Removed | Removes the boulder by the mines, so you can find ore in water with a pan.
Minecarts Repair | Repairs the minecarts, a quick way around the valley.
Bus Repair | Repairs the bus to the desert.
Landslide Removed | Clears the path to the mines.
Railroad Boulder Removed | Clears the path to the railroad and the spa.
Beach Bridge | Repairs the bridge to the tide pools on the beach.
Fruit Bats | Brings fruit bats to your farm cave, which leave fruit there.
Mushroom Boxes | Puts mushroom boxes in your farm cave.
Trash Bear Arrival | Brings the Trash Bear to the forest. It asks for certain items.
Trash Bear Cleanup | The Trash Bear cleans up the town.
Mr Qi's Plane Ride | Makes Mystery Boxes start turning up.
Pam House | Turns Pam and Penny's trailer into a proper house.
Forest To Beach Shortcut | Opens a shortcut between the forest and the beach.
Mountain Shortcuts | Opens shortcuts around the mountain.
Town To Tide Pools Shortcut | Opens a shortcut between town and the tide pools.
Tunnel To Backwoods Shortcut | Opens a shortcut between the bus tunnel and the backwoods.
Boat Repair | Repairs Willy's boat, so you can go to Ginger Island.
Open Professor Snail Cave | Opens the blocked cave on Ginger Island where Professor Snail is stuck.
Island North Turtle | Moves the turtle that blocks the way to the north of Ginger Island.
Island West Turtle | Moves the turtle that blocks the way to the west of Ginger Island.
Island Farmhouse | Repairs the farmhouse on Ginger Island, so you can sleep there.
Island Mailbox | Puts a mailbox at the Ginger Island farm.
Farm Obelisk | Puts an obelisk on Ginger Island that takes you to your farm.
Dig Site Bridge | Repairs the bridge to the dig site on Ginger Island.
Island Trader | Opens the trader's shop on Ginger Island.
Volcano Bridge | Builds a bridge inside the volcano on Ginger Island.
Volcano Exit Shortcut | Opens a shortcut out of the volcano on Ginger Island.
Island Resort | Repairs the beach resort on Ginger Island, so people from town visit.
Parrot Express | Lets the parrots fly you around Ginger Island.
Qi Walnut Room | Opens Mr. Qi's room on Ginger Island, with his shop and special orders.
Treehouse | Builds Leo a treehouse in the valley.
Earth Obelisk | Takes you to the mountains. The wizard builds it for free once you have it.
Water Obelisk | Takes you to the beach. The wizard builds it for free once you have it.
Desert Obelisk | Takes you to the desert. The wizard builds it for free once you have it.
Island Obelisk | Takes you to Ginger Island. The wizard builds it for free once you have it.
Junimo Hut | Junimos harvest the crops around it. The wizard builds it for free once you have it.
Gold Clock | Stops weeds and debris on your farm, and stops fences from wearing out. The wizard builds it for free once you have it.
Well | A place to fill your watering can. Robin builds it for free once you have it.
Silo | Stores hay for your animals when you cut grass. Robin builds it for free once you have it.
Mill | Makes flour, sugar and rice. Robin builds it for free once you have it.
Fish Pond | Raises fish that give roe and other things. Robin builds it for free once you have it.
Stable | Gives you a horse. Robin builds it for free once you have it.
Slime Hutch | Raises slimes. Robin builds it for free once you have it.
Shipping Bin | Sells what you put in it overnight. Robin builds it for free once you have it.
Pet Bowl | A bowl for a pet. Robin builds it for free once you have it.
Spring | Lets you pick spring at the end of a month.
Summer | Lets you pick summer at the end of a month.
Fall | Lets you pick fall at the end of a month.
Winter | Lets you pick winter at the end of a month.
Movement Speed Bonus | You move faster for good. Each is worth 5%, times the bonus size set in the mod.
Luck Bonus | Raises your daily luck for good. Up to 24 count.
Damage Bonus | You do 10% more damage for good.
Defense Bonus | Gives you 1 more defense for good.
Immunity Bonus | Gives you 1 more immunity for good, so monsters' effects hit you less often.
Health Bonus | Raises your maximum health by 10, for good.
Energy Bonus | Raises your maximum energy by 12, for good.
Bite Rate Bonus | Fish bite 1 second sooner, for good.
Fish Trap Bonus | Fish get away 20% more slowly while you're catching them, for good.
Fishing Bar Size Bonus | Makes your fishing bar a little bigger, for good.
Quality Bonus | Does nothing in the current version of the mod.
Glow Bonus | Does nothing in the current version of the mod.
Deflation Bonus | What this does isn't confirmed here. By its name it lowers prices.
Friendship Bonus (2 <3) | Gives you 2 hearts with everyone you've met.
Traveling Merchant Stock Size | The traveling merchant has more to sell.
Traveling Merchant Metal Detector | The traveling merchant sells more artifacts and minerals, mostly ones the museum still needs.
Special Order Board | Opens the special orders board in town.
Sewing Machine | A sewing machine for your house, for making clothes.
Weather Report | A TV channel with tomorrow's weather.
Fortune Teller | A TV channel with your luck for the day.
Livin' Off The Land | A TV channel with farming tips.
The Queen of Sauce | A TV channel that teaches recipes.
Fishing Information Broadcasting Service | A TV channel about where and when to catch fish.
The Gateway Gazette | A TV channel that tells you where one shuffled entrance leads.
Sinister Signal | A strange TV channel. The "Free The Forsaken Souls" secret needs it.
Cute Baby | You have a baby. It doesn't need a marriage.
Ugly Baby | You have a baby. It doesn't need a marriage.
Movie Salty Snacks | The movie theater sells salty snacks.
Movie Sweet Snacks | The movie theater sells sweet snacks.
Movie Drinks | The movie theater sells drinks.
Movie Meals | The movie theater sells meals.
Stamina Enzyme | Food gives you energy again, more with each one. With none, eating gives no energy.
Health Enzyme | Food gives you health again, more with each one. With none, eating gives no health.
Magnetism Enzyme | Food can make items come to you from further away again, further with each one.
Max Stamina Enzyme | Food can raise your maximum energy again, more with each one.
Squid Ink Enzyme | Squid Ink Ravioli's effect works again when you eat it.
Monster Musk Enzyme | Monster Musk works again when you drink it.
Oil Of Garlic Enzyme | Oil of Garlic works again when you drink it.
Tipsy Enzyme | Drinks can make you tipsy again.
Power: Price Catalogue | You see what your items are worth.
Power: Mapping Cave Systems | Marlon finds the items you lost for half the price.
Power: Way Of The Wind pt. 1 | You run a little faster.
Power: Way Of The Wind pt. 2 | You run a little faster, on top of part 1.
Power: Monster Compendium | Monsters sometimes drop twice as much.
Power: Friendship 101 | You make friends a little faster.
Power: Jack Be Nimble, Jack Be Thick | Gives you 1 more defense.
Power: Woody's Secret | Trees have a 5% chance to give twice the wood.
Power: Raccoon Journal | Weeds give mixed seeds more often.
Power: Jewels Of The Sea | Fishing treasure chests can hold roe.
Power: Dwarvish Safety Manual | Bombs hurt you 25% less.
Power: The Art O' Crabbing | Crab pots have a 25% chance to give twice as much.
Power: The Alleyway Buffet | You find things in trash cans more often.
Power: The Diamond Hunter | Any stone can drop a diamond when you mine it by hand.
Power: Book of Mysteries | You find Mystery Boxes a little more often.
Power: Horse: The Book | Your horse is a little faster.
Power: Treasure Appraisal Guide | Artifacts sell for more.
Power: Ol' Slitherlegs | You run much faster through grass and crops.
Power: Animal Catalogue | You can use Marnie's shop when she's away.
Book: The Art O' Crabbing | A book. Read it, and crab pots have a 25% chance to give twice as much.
Burnt Trap | Gives you the Burnt effect, which hurts you over time.
Darkness Trap | Everything goes dark for a while.
Frozen Trap | You can't move for a while.
Jinxed Trap | Gives you the Jinxed effect, which lowers your defense.
Nauseated Trap | You can't eat or drink for a while.
Slimed Trap | Gives you the Slimed effect, which slows you down.
Weakness Trap | Gives you the Weakness effect, which lowers your attack.
Taxes Trap | Takes part of the money you're carrying.
Random Teleport Trap | Sends you to a random place. Harder trap settings send you further.
The Crows Trap | Crows eat some of your growing crops. Scarecrows help.
Monsters Trap | Monsters appear where you are.
Debris Trap | Scatters stones, twigs and weeds.
Shuffle Trap | Mixes up the items in your inventory. Harder trap settings mix in your chests too.
Pariah Trap | Everyone you know gets a gift they dislike from you, so friendships drop.
Drought Trap | Dries out your watered soil.
Time Flies Trap | The clock jumps ahead. Harder trap settings skip more time.
Babies Trap | Fills the place with babies for a while.
Meow Trap | You hear meowing for a while.
Bark Trap | You hear barking for a while.
Benjamin Budton Trap | Your crops and fruit trees lose a few days of growth.
Inflation Trap | Wood, stone, coal and ore cost more to buy, for good.
Bomb Trap | A bomb goes off next to you.
Nudge Trap | Chests, buildings and other things move a little from where you put them.
Coffee Maker | Makes a cup of coffee every day.
Mini-Shipping Bin | A small shipping bin you can put anywhere.
Solar Panel | Makes battery packs when it's sunny.
Geode Crusher | Opens geodes with coal, so you don't need Clint.
Farm Computer | Shows a summary of your farm.
Bone Mill | Turns bones into fertilizer.
Furnace | Turns ore and coal into bars.
Charcoal Kiln | Turns wood into coal.
Lightning Rod | Turns lightning into battery packs.
Hopper | Fills the machine next to it from what you put inside.
Deconstructor | Breaks a crafted item back into its most valuable part.
Seed Maker | Turns crops into seeds.
Keg | Makes drinks such as wine, juice and beer.
Cask | Ages wine and cheese in your cellar, so they're worth more.
Preserves Jar | Makes jelly and pickles.
Bee House | Makes honey outdoors.
Cheese Press | Turns milk into cheese.
Mayonnaise Machine | Turns eggs into mayonnaise.
Loom | Turns wool into cloth.
Oil Maker | Makes oil and truffle oil.
Recycling Machine | Turns trash into useful things.
Worm Bin | Makes bait for fishing every day.
Tapper | Collects syrup and sap from a tree.
Heavy Tapper | Works like a tapper, twice as fast.
Slime Incubator | Hatches slime eggs.
Slime Egg-Press | Turns 100 slime into a slime egg.
Crystalarium | Copies the gem you put in, again and again.
Ostrich Incubator | Hatches an ostrich egg.
Workbench | Crafts using items from the chests next to it.
Dehydrator | Dries fruit and mushrooms, so they're worth more.
Fish Smoker | Smokes fish, so they're worth more.
Heavy Furnace | A bigger furnace that smelts many bars at once.
Mini-Fridge | A small extra fridge for your kitchen.
Chest | Stores items.
Stone Chest | Stores items. It holds as much as a normal chest.
Big Chest | Stores more items than a normal chest.
Big Stone Chest | Stores more items than a normal chest.
Junimo Chest | A chest that shares its contents with every other Junimo Chest.
Mini-Obelisk | Place two on your farm to jump between them.
Sprinkler | Waters the 4 tiles beside it every morning.
Quality Sprinkler | Waters the 8 tiles around it every morning.
Iridium Sprinkler | Waters the 24 tiles around it every morning.
Enricher | Goes on a sprinkler and spreads fertilizer for you.
Pressure Nozzle | Goes on a sprinkler so it waters a bigger area.
Scarecrow | Keeps crows away from crops near it.
Deluxe Scarecrow | Keeps crows away from crops in a bigger area.
Garden Pot | Grows one crop indoors, in any season.
Pierre's Missing Stocklist | Give it to Pierre, and he sells seeds from every season all year.
Mushroom Tree Seed | Grows into a mushroom tree.
Horse Flute | Calls your horse to you.
Auto-Petter | Pets the animals in its building every day.
Auto-Grabber | Collects milk, wool and eggs from the animals in its building.
Tent Kit | Lets you sleep outdoors for one night.
Quality Bobber | Tackle that raises the quality of the fish you catch.
Trap Bobber | Tackle that makes fish get away more slowly.
Barbed Hook | Tackle that makes your bar stick to the fish.
Dressed Spinner | Tackle that makes fish bite sooner.
Magnet | Bait that finds more treasure, but fish bite it less.
Monster Musk | Drink it, and more monsters appear for a while.
Fairy Dust | Finishes a machine's work straight away.
Prize Ticket | Trade it at the prize machine in the mayor's house.
Stardrop Tea | A gift that anyone loves.
Galaxy Soul | Used in the forge to turn a galaxy weapon into an infinity weapon.
Prismatic Shard | A rare gem, used for galaxy weapons and other special things.
Treasure Chest | Something valuable to sell.
Golden Walnut | Currency on Ginger Island, where the parrots take it for upgrades.
Golden Egg | Hatches into a chicken that lays golden eggs.
Golden Pumpkin | A gift that everyone loves, and it sells well.
Pearl | A rare find that sells well.
Magic Rock Candy | A rare snack that raises your mining, luck, speed, attack and defense for a while.
Dish O' The Sea | A meal that raises your fishing for a while.
Seafoam Pudding | A meal that raises your fishing a lot for a while.
Basilisk Paw | A trinket that makes you immune to harmful effects.
Fairy Box | A trinket with a fairy that heals you in fights.
Frog Egg | A trinket with a frog that eats monsters. They drop nothing and don't count as your kills.
Golden Spur | A trinket that makes you faster after a critical hit.
Ice Rod | A trinket that shoots ice, freezing monsters in its path.
Magic Hair Gel | A trinket that makes your hair change color. It's only for looks.
Magic Quiver | A trinket that shoots arrows at nearby monsters.
Parrot Egg | A trinket with a parrot, which gives you a chance to find gold coins on monsters.
Small Glow Ring | Gives off a little light.
Glow Ring | Gives off light.
Small Magnet Ring | Pulls items in from a little further away.
Magnet Ring | Pulls items in from further away.
Slime Charmer Ring | Slimes can't hurt you.
Warrior Ring | Sometimes gives you a burst of attack after you kill a monster.
Vampire Ring | Gives you 2 health for each monster you kill.
Savage Ring | Makes you faster for a moment after you kill a monster.
Ring of Yoba | Sometimes protects you for a moment after you're hit.
Sturdy Ring | Halves how long harmful effects last.
Burglar's Ring | Monsters drop items more often.
Iridium Band | Gives off light, pulls in items, and raises your attack by 10%.
Jukebox Ring | Can't be found in the usual game, and what it does isn't confirmed here.
Amethyst Ring | Knocks monsters back 10% further.
Topaz Ring | Gives you 1 more defense.
Aquamarine Ring | Raises your chance of a critical hit by 10%.
Jade Ring | Makes critical hits 10% stronger.
Emerald Ring | Makes your weapon 10% faster.
Ruby Ring | Raises your attack by 10%.
Wedding Ring | For proposing to another player. It does nothing when you wear it.
Crabshell Ring | Gives you 5 more defense.
Napalm Ring | Monsters explode when you kill them. The blast doesn't hurt you.
Thorns Ring | Monsters that hurt you take the same damage.
Lucky Ring | Raises your luck by 1.
Hot Java Ring | Monsters drop coffee more often.
Protection Ring | Keeps you safe for a little longer after you're hit.
Soul Sapper Ring | Gives you 4 energy for each monster you kill.
Phoenix Ring | Brings you back with some health once a day after you're knocked out.
Immunity Band | Raises your immunity by 4.
Glowstone Ring | Gives off light and pulls items in.
Rare Seed | Unlocks rare seeds, which grow into Sweet Gem Berries.
Catalogue | Opens a free catalogue of wallpaper and flooring.
Furniture Catalogue | Opens a free catalogue of furniture.
Joja Furniture Catalogue | Opens a free catalogue of Joja furniture.
Junimo Catalogue | Opens a free catalogue of Junimo furniture.
Retro Catalogue | Opens a free catalogue of retro furniture.
Trash Catalogue | Opens a free catalogue of trash furniture.
Wizard Catalogue | Opens a free catalogue of wizard furniture.
Statue Of Endless Fortune | A statue that gives you something valuable every day.
Exotic Double Bed | A bed for your house.
Deluxe Fish Tank | A big fish tank for your house. It's only for looks.
Aquatic Sanctuary | A big fish tank for your house. It's only for looks.
Joja Cola | A can of cola. Drinking it gives a little energy.
""")

PLAIN = {"Hat": "A hat to wear. It's only for looks.", "Decoration": "A decoration for your farm or house. It's only for looks."}
ENZYMES = ("Speed", "Luck", "Farming", "Foraging", "Fishing", "Mining", "Defense", "Attack")


def describe(name, groups, slot=None):
    steps = STEPS.get(name, [])
    if slot and "Tools" in slot.get("start_without", ()):
        basic = {"Progressive Scythe": "Scythe", "Progressive Trash Can": "Trash Can"} | {f"Progressive {t}": t for t in ("Axe", "Hoe", "Pickaxe", "Watering Can")}
        steps = [basic[name], *steps] if name in basic else steps
    return text_of(name, groups, slot), list(steps)


def text_of(name, groups, slot):
    if name in ITEMS:
        return ITEMS[name]
    if name == "Progressive Backpack":
        size = slot.get("backpack_size") if slot else None
        return f"Gives you {size} inventory slots each time." if size else "Gives you more inventory slots each time. How many depends on the run's backpack size."
    if name.startswith("Resource Pack: "):
        amount, _, what = name.removeprefix("Resource Pack: ").partition(" ")
        return f"Adds {int(amount):,}g to your money, once." if what == "Money" else f"{int(amount):,} × {what}, sent to your mailbox once."
    if name.endswith((" Qi Gems", " Golden Walnuts")):
        return f"Gives you {name}, which " + ("Mr. Qi takes in his shop on Ginger Island." if "Qi" in name else "the parrots on Ginger Island take for upgrades.")
    if name.endswith(" <3"):
        who = name.removesuffix(" <3")
        return "Gives you hearts with your pet." if who == "Pet" else f"Gives you hearts with {who}. In this run hearts come from these items, and making friends earns checks instead."
    if name.endswith(" Recipe"):
        kind = "crafting" if any(g.startswith("Craftsanity") for g in groups) else "cooking" if any(g.startswith("Chefsanity") for g in groups) else ""
        return f"Teaches you the {kind + ' ' if kind else ''}recipe for {name.removesuffix(' Recipe')}."
    if name.endswith(" Level"):
        return f"Raises your {name.removesuffix(' Level').lower()} skill by one level."
    if name.startswith("Traveling Merchant: "):
        return f"The traveling merchant also comes on {name.partition(': ')[2]}s."
    if name.endswith(" Enzyme"):
        what = name.removesuffix(" Enzyme")
        assert what in ENZYMES, name
        return f"Food and drink can raise your {what.lower()} again, by up to 1 more with each one."
    if name.startswith("Rarecrow"):
        return "A special scarecrow. It keeps crows away, and collecting all 8 gets you the Deluxe Scarecrow recipe."
    if name.endswith(" Portrait"):
        return f"A picture of {name.removesuffix(' Portrait')} for your wall. It's only for looks."
    if "Cropsanity" in groups:
        return f"Lets you buy {name}. Shops don't sell it until you have this."
    if name.endswith("Seeds"):
        return f"{name} to plant."
    if "Filler Hat" in groups:
        return PLAIN["Hat"]
    if groups & {"Filler Decoration", "Festival", "Easy Secret", "Secret Notes Secret"}:
        return PLAIN["Decoration"]
    raise KeyError(name)


# Ginger Island is part of the game itself. Every other pack is a mod.
OWN_PACKS = {"Ginger Island (Vanilla)"}


def left_out(world):
    """What needs other Stardew Valley mods, and what Archipelago no longer uses."""
    from worlds.stardew_valley.items import item_table
    return [n for n, i in item_table.items() if set(i.content_packs) - OWN_PACKS or any(g.name == "DEPRECATED" for g in i.groups)]
