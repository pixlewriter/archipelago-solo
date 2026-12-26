"""The games the app knows. Each has WORLD, describe, validate, player and progress."""
from games import hitman, shapez, stardew, terraria

GAMES = {"hitman": hitman, "shapez": shapez.game, "terraria": terraria.game, "stardew": stardew.game}
