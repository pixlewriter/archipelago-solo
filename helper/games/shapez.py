from generic import World


def conflicts(s):
    if s["goal"] == "mam" and s["goal_amount"] < 27:
        yield "Goal", "With this goal, the amount must be at least 27."
    if s["lock_belt_and_extractor"] and not s["include_achievements"]:
        yield "Extras", "Locking belts and extractors needs achievements turned on."


game = World("shapez", "Z", conflicts=conflicts)
