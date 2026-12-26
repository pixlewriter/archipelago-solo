from generic import World


def amount(s):
    if s["goal"] == "mam" and s["goal_amount"] < 27:
        yield "Goal", "With this goal, the amount must be at least 27."


def locks(s):
    if s["lock_belt_and_extractor"] and not s["include_achievements"]:
        yield "Extras", "Locking belts and extractors needs achievements turned on."


game = World("shapez", "Z", rules=(amount, locks))
