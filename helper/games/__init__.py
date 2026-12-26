"""The games the app knows. Each has WORLD, describe, validate, player and progress."""
from games import balatro, hitman, shapez, stardew, terraria

GAMES = {"hitman": hitman, "balatro": balatro.game, "shapez": shapez.game, "terraria": terraria.game, "stardew": stardew.game}
