"""The randomizer half: what exists, where it can be placed, and when the player has won."""
from BaseClasses import Item, ItemClassification, Location, Region, Tutorial
from worlds.AutoWorld import WebWorld, World

from .data import (FILLER, FORMULA_ACCESSORIES, FORMULA_GEAR, GAME_NAME, ITEMS, KARON_ITEM, NEEDS_GEAR,
                   PROGRESSION, READY, SOUL_BALANCE, SOUL_BALANCE_NEEDS, SUPER_BOSS_REWARDS, item_name_to_id,
                   location_name_to_id)
from .options import AstLibraOptions

# Items the player needs that aren't the normal reward of any check in use.
EXTRA_ITEMS = (KARON_ITEM["Air Ride"], KARON_ITEM["Sub-Weapon"], *SUPER_BOSS_REWARDS, *FORMULA_GEAR,
               *FORMULA_ACCESSORIES)
STARTING_CRYSTALS = 5  # on top of the two the game gives, so that any one Karon skill can be used right away
VANILLA_ITEMS = {data.vanilla for data in READY.values() if data.vanilla}
RANDOMIZED_KARON = sorted({*VANILLA_ITEMS, *EXTRA_ITEMS} & set(KARON_ITEM.values()))
# These only ask for things that are in the pool. Anything else is still found where the game puts it.
SOUL_BALANCE_RULE = {name: count for name, count in SOUL_BALANCE_NEEDS.items()
                     if name in VANILLA_ITEMS or name in EXTRA_ITEMS}
REQUIRED_GEAR = {check: gear for check, gear in NEEDS_GEAR.items() if gear in VANILLA_ITEMS or gear in EXTRA_ITEMS}

EXTRA_JUMP = (KARON_ITEM["Air Ride"], "Dragon Leather Boots")
RANGED = ("Wooden Bow", "Spirit Bow Ushas", "Crossbow", "Double Crossbow", "Shotgun", "Laser Gun")
# Chests that need something, as found by playing. Any one item of the list is enough.
CHEST_NEEDS = {
    "Frontier 2: Behind the Large Hill": EXTRA_JUMP,
    "Frontier 3: Arrow Target": RANGED,
}


class AstLibraItem(Item):
    game = GAME_NAME


class AstLibraLocation(Location):
    game = GAME_NAME


class AstLibraWebWorld(WebWorld):
    theme = "stone"
    tutorials = [Tutorial(
        "Multiworld Setup Guide",
        "How to set up AstLibra Revision for Archipelago.",
        "English", "setup_en.md", "setup/en", ["TODO: developer name"],
    )]


class AstLibraWorld(World):
    """
    ASTLIBRA Revision is a side-scrolling action RPG about a young man, a talking crow named Karon,
    and a pair of scales that can change the past.
    """
    game = GAME_NAME
    web = AstLibraWebWorld()
    options_dataclass = AstLibraOptions
    options: AstLibraOptions
    item_name_to_id = item_name_to_id
    location_name_to_id = location_name_to_id
    starting_crystals: int

    def create_item(self, name: str) -> AstLibraItem:
        if name in PROGRESSION or name in REQUIRED_GEAR.values():
            kind = ItemClassification.progression
        elif name in FILLER:
            kind = ItemClassification.filler
        else:
            kind = ItemClassification.useful
        return AstLibraItem(name, kind, self.item_name_to_id[name], self.player)

    def create_regions(self) -> None:
        # Only checks the client can already see are used. Chapters become their own regions with the logic.
        menu = Region("Menu", self.player, self.multiworld)
        menu.add_locations({name: data.code for name, data in READY.items()}, AstLibraLocation)
        goal = AstLibraLocation(self.player, "All Checks Collected", None, menu)
        goal.place_locked_item(AstLibraItem("Victory", ItemClassification.progression, None, self.player))
        menu.locations.append(goal)
        self.multiworld.regions.append(menu)

    def create_items(self) -> None:
        # Everything the checks normally give, with filler making room for what the player gets elsewhere.
        pool = [data.vanilla or self.get_filler_item_name() for data in READY.values()]
        filler = [index for index, name in enumerate(pool) if name in FILLER]
        crystals = [index for index, name in enumerate(pool) if name == "Magical Crystal"]
        self.random.shuffle(filler)
        self.random.shuffle(crystals)
        # When the filler runs out, Magical Crystals make room, and the player starts with those instead.
        self.starting_crystals = STARTING_CRYSTALS + max(0, len(EXTRA_ITEMS) - len(filler))
        for index, name in zip(filler + crystals, EXTRA_ITEMS):
            pool[index] = name
        self.multiworld.itempool += [self.create_item(name) for name in pool]

    def set_rules(self) -> None:
        for name, data in READY.items():
            if data.group == "Gacha":
                self.get_location(name).access_rule = lambda state, metals=data.at_least: state.has(
                    "Small Metal", self.player, metals)
            elif name in CHEST_NEEDS:
                self.get_location(name).access_rule = lambda state, items=CHEST_NEEDS[name]: state.has_any(
                    items, self.player)
            elif name in REQUIRED_GEAR:
                self.get_location(name).access_rule = lambda state, gear=REQUIRED_GEAR[name]: state.has(
                    gear, self.player)
            elif name == SOUL_BALANCE:
                self.get_location(name).access_rule = lambda state: state.has_all_counts(
                    SOUL_BALANCE_RULE, self.player)
        # "Victory" only exists during generation; the client reports the real goal.
        self.get_location("All Checks Collected").access_rule = lambda state: all(
            state.can_reach_location(name, self.player) for name in READY)
        self.multiworld.completion_condition[self.player] = lambda state: state.has("Victory", self.player)

    def fill_slot_data(self) -> dict:
        return {"starting_crystals": self.starting_crystals,
                "randomized_karon": [ITEMS[name].game_id for name in RANDOMIZED_KARON],
                "multipliers": self.options.as_dict("exp_multiplier", "drop_multiplier", "coin_multiplier",
                                                    "force_multiplier")}

    def get_filler_item_name(self) -> str:
        return self.random.choice(sorted(FILLER))
