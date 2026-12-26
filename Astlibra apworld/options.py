"""The settings a player can change in their YAML."""
from dataclasses import dataclass

from Options import PerGameCommonOptions, Range


class Multiplier(Range):
    range_start = 1
    range_end = 20
    default = 5


class ExpMultiplier(Multiplier):
    """How much faster weapons, shields and armor are mastered. 1 is the normal speed, 20 is twenty times as fast.
    This doesn't change how fast your character levels up."""
    display_name = "EXP Multiplier"


class DropMultiplier(Multiplier):
    """How many ores, monster parts and recipe ingredients you get each time you pick some up.
    1 is the normal amount, 20 is twenty times as many."""
    display_name = "Drop Multiplier"


class CoinMultiplier(Multiplier):
    """How many coins you get each time you pick some up. 1 is the normal amount, 20 is twenty times as many.
    Selling things to a shop always pays the normal price."""
    display_name = "Coin Multiplier"


class ForceMultiplier(Multiplier):
    """How much Force you get for the Growth Tree. 1 is the normal amount, 20 is twenty times as much."""
    display_name = "Force Multiplier"


@dataclass
class AstLibraOptions(PerGameCommonOptions):
    exp_multiplier: ExpMultiplier
    drop_multiplier: DropMultiplier
    coin_multiplier: CoinMultiplier
    force_multiplier: ForceMultiplier
