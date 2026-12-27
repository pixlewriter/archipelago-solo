"""What each item does, in plain words, for the app's item guide.

Each game's file has two functions:
  describe(name, groups, slot) -> (text, steps)   steps say what each copy gives, in order; most items have none
  left_out(world) -> names                        items that need mods the app doesn't set up
`slot` holds the run's settings, or nothing when there is no run to look at.
Write only what the game or its mod confirms. When something can't be confirmed, say so in the text.
"""
from guides import balatro, hitman, shapez, stardew, terraria

GUIDES = {"hitman": hitman, "balatro": balatro, "shapez": shapez, "terraria": terraria, "stardew": stardew}
