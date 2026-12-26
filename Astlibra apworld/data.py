"""The item and location tables. Both the randomizer and the client read from here.

What each check gives in the normal game comes from KH/TWRoxas's Steam guides (see CREDITS.md), checked
against real save files where possible. The numbers are the game's own.
"""
from enum import IntEnum
from typing import NamedTuple

GAME_NAME = "AstLibra Revision"


class Kind(IntEnum):
    """The separate lists the game keeps. The value is where that list starts in Archipelago's item IDs."""
    ITEM = 1000
    WEAPON = 2000
    SHIELD = 3000
    ARMOR = 4000
    ACCESSORY = 5000
    KARON = 6000


class ItemData(NamedTuple):
    kind: Kind
    game_id: int  # the number inside the game's list
    amount: int = 1


class LocationData(NamedTuple):
    code: int  # Archipelago's ID for it
    group: str
    vanilla: str | None  # what the game itself gives here, which the client takes back; None if it can't be
    offset: int | None = None  # save file offset of the byte that shows it was collected; None if not found yet
    bit: int | None = None  # for bytes that hold several checks at once
    at_least: int = 1  # for bytes that count upwards

    def collected(self, value: int) -> bool:
        return bool(value >> self.bit & 1) if self.bit is not None else value >= self.at_least


# ---------------------------------------------------------------- items

KARON_SKILLS = (
    "Magical Vision", "Evil Vision", "Dash", "Coin Magnet", "Force Magnet", "Gumption", "Auto Rapid Fire", "Sub-Weapon",
    "Grand Slash", "Magician", "Dragon Spear", "Third Eye", "Snorkel", "Dig, Doggy, Dig", "The Art of Thievery", "LED",
    "Karon's Nose", "Digging Master's Focus", "Master Skinner", "Digging Master's Finesse", "Sturdy", "Icarus Wings",
    "Jump Boots", "Air Ride", "Critical Hit", "Gladiator", "Shelling", "Wrestler", "Herculean Power", "Fatal Blow",
    "Gun Hammer", "Ranged Master", "Stinger", "Berserk", "Sword Energy", "Devil's Right Hand", "Extra Guard",
    "Auto-Guard", "Super Armor", "Cicada Shell", "Redirection", "Rapid Repair", "Burst Armor", "Tank", "Item Magnet",
    "Recovery Guard", "Aegis", "God's Left Hand", "Breather", "Lion Heart", "Chicken Heart", "Great Magic", "Flawless",
    "Darkness", "Eliminate", "Demon Rage", "Energy Drain", "Bushido", "Full Burst", "Artisan", "Drunken Fist",
    "Strong Constitution", "Ultimate Medicine", "Efreet", "Undine", "Gnome", "Sylph", "Luna", "Shadow", "Origin",
    "Maxwell", "Spirit's Blessings", "Hassoride", "Air Tackle", "Shuriken Sword", "Bash Tornado", "Kirihide",
    "Ice Crash", "Double Reflect", "Shuriken Dagger", "Mach Spike", "Gravity Daze", "Gale", "Thunderclap",
    "Second Wind", "Seize", "King of Destruction", "Katon Arts", "Thrifty", "Fine Tuning", "Swordsmith", "Item Master",
    "Spirit World Notification", "Mind's Eye", "Magical Power Conversion", "The Art of Summoning",
)
# Dash is needed to leave the first area. The player also starts with the other two.
KARON_VANILLA = frozenset({"Dash", "Magical Vision", "Third Eye"})
ITEMS: dict[str, ItemData] = {
    "Synthesis Recipes": ItemData(Kind.ITEM, 1),
    "Advanced Synthesis Recipes": ItemData(Kind.ITEM, 2),
    "Baker's Recipes": ItemData(Kind.ITEM, 3),
    "Alchemy Recipes": ItemData(Kind.ITEM, 4),
    "Scale Pan": ItemData(Kind.ITEM, 7),
    "5 Copper Chests Keys": ItemData(Kind.ITEM, 12, 5),
    "Decorative Box": ItemData(Kind.ITEM, 42),
    "3 Antitoxins": ItemData(Kind.ITEM, 73, 3),
    "Vijaya": ItemData(Kind.ITEM, 85),
    "Golden Ticket": ItemData(Kind.ITEM, 98),
    "Physical Fitness Card": ItemData(Kind.ITEM, 101),
    "Stamina Card": ItemData(Kind.ITEM, 102),
    "Attack Power Card": ItemData(Kind.ITEM, 103),
    "Defense Power Card": ItemData(Kind.ITEM, 104),
    "Adaption Card": ItemData(Kind.ITEM, 108),
    "2 Physical Fitness Cards": ItemData(Kind.ITEM, 101, 2),
    "2 Stamina Cards": ItemData(Kind.ITEM, 102, 2),
    "2 Attack Power Cards": ItemData(Kind.ITEM, 103, 2),
    "3 Attack Power Cards": ItemData(Kind.ITEM, 103, 3),
    "10 Attack Power Cards": ItemData(Kind.ITEM, 103, 10),
    "2 Defense Power Cards": ItemData(Kind.ITEM, 104, 2),
    "3 Defense Power Cards": ItemData(Kind.ITEM, 104, 3),
    "2 Adaption Cards": ItemData(Kind.ITEM, 108, 2),
    "Magical Crystal": ItemData(Kind.ITEM, 109),
    "Technique Scroll - Counter Bash": ItemData(Kind.ITEM, 111),
    "Technique Scroll - Backstep": ItemData(Kind.ITEM, 112),
    "2 Gunpowder": ItemData(Kind.ITEM, 133, 2),
    "Pure White Garment": ItemData(Kind.ITEM, 136),
    "Technique Scroll - Shield Charge": ItemData(Kind.ITEM, 144),
    "Apples from the King's Castle": ItemData(Kind.ITEM, 155),
    "Technique Scroll - Air Blade": ItemData(Kind.ITEM, 174),
    "Small Metal": ItemData(Kind.ITEM, 181),
    "Red Stone": ItemData(Kind.ITEM, 182),
    "Blue Stone": ItemData(Kind.ITEM, 183),
    "Green Stone": ItemData(Kind.ITEM, 184),
    "Yellow Stone": ItemData(Kind.ITEM, 185),
    "White Gem": ItemData(Kind.ITEM, 189),
    "Technique Scroll - Air Surf": ItemData(Kind.ITEM, 194),
    "Technique Scroll - Tornado Slash": ItemData(Kind.ITEM, 195),
    "Technique Scroll - Zero Gravity": ItemData(Kind.ITEM, 196),
    "Book of Battle Records": ItemData(Kind.ITEM, 197),
    "Wooden Bow": ItemData(Kind.ITEM, 249),
    "Crossbow": ItemData(Kind.ITEM, 251),
    "Double Crossbow": ItemData(Kind.ITEM, 252),
    "Shotgun": ItemData(Kind.ITEM, 254),
    "Laser Gun": ItemData(Kind.ITEM, 255),
    "Trinkets Slot +1": ItemData(Kind.ITEM, 275),
    "Treasure Encyclopaedia": ItemData(Kind.ITEM, 284),
    "Spirit Bow Ushas": ItemData(Kind.ITEM, 285),
    "Mokyun Doll": ItemData(Kind.ITEM, 287),
    "Technique Scroll - Sky Sword": ItemData(Kind.ITEM, 288),
    "Technique Scroll - Jump Slash": ItemData(Kind.ITEM, 294),
    "World Tree Blossom": ItemData(Kind.ITEM, 320),
    "Magical Staff": ItemData(Kind.WEAPON, 6),
    "Broadsword": ItemData(Kind.WEAPON, 15),
    "Great Stone Sword": ItemData(Kind.WEAPON, 16),
    "Battle Axe": ItemData(Kind.WEAPON, 21),
    "Ice Sword": ItemData(Kind.WEAPON, 25),
    "Wind Hatchet Ildrakh": ItemData(Kind.WEAPON, 32),
    "Icicle Spear": ItemData(Kind.WEAPON, 34),
    "Masamune": ItemData(Kind.WEAPON, 43),
    "Storm Bringer": ItemData(Kind.WEAPON, 50),
    "Espada Ropera": ItemData(Kind.WEAPON, 52),
    "Lance of Longinus": ItemData(Kind.WEAPON, 57),
    "Dark Sword": ItemData(Kind.WEAPON, 61),
    "Nagelring": ItemData(Kind.WEAPON, 68),
    "Dragon Spear Gae Bulg": ItemData(Kind.WEAPON, 70),
    "Sword of Light Claiomh Solais": ItemData(Kind.WEAPON, 77),
    "Divine Shield Atrocious Fate": ItemData(Kind.SHIELD, 35),
    "Emelas": ItemData(Kind.ARMOR, 17),
    "The Earth": ItemData(Kind.ARMOR, 22),
    "Fang Amulet": ItemData(Kind.ACCESSORY, 4),
    "Indio Decoration": ItemData(Kind.ACCESSORY, 9),
    "Power Ring": ItemData(Kind.ACCESSORY, 14),
    "Emerald Earring": ItemData(Kind.ACCESSORY, 20),
    "Phoenix Feather": ItemData(Kind.ACCESSORY, 23),
    "Ancient Ring": ItemData(Kind.ACCESSORY, 30),
    "Elemental Cloth": ItemData(Kind.ACCESSORY, 35),
    "Gold Pocket Watch": ItemData(Kind.ACCESSORY, 40),
    "Hero's Hair Ornament": ItemData(Kind.ACCESSORY, 43),
    "Dark Matter": ItemData(Kind.ACCESSORY, 44),
    "Glorious": ItemData(Kind.ACCESSORY, 45),
    "Music Box of Courage": ItemData(Kind.ACCESSORY, 60),
    "Eternal Gallia Shin": ItemData(Kind.ACCESSORY, 65),
    "Coin Emblem": ItemData(Kind.ACCESSORY, 67),
}
# One accessory in each chapter is made from a formula too.
FORMULA_ACCESSORIES = {
    "Dragon Cup": 5, "Dragon Harp": 10, "Dragon Ring": 15, "Dragon Staff": 17, "Dragon Leather Boots": 24,
    "Flower Ring": 32, "Dragoness Ring": 37, "Magic Scale": 42,
}
ITEMS |= {name: ItemData(Kind.ACCESSORY, number) for name, number in FORMULA_ACCESSORIES.items()}
# Karon skills share a few names with other things, so they all say what they are.
KARON_ITEM = {skill: f"Karon Skill - {skill}" for skill in KARON_SKILLS if skill not in KARON_VANILLA}
ITEMS |= {item: ItemData(Kind.KARON, KARON_SKILLS.index(skill)) for skill, item in KARON_ITEM.items()}

# Ores, monster parts and ingredients for the recipe books: what the drop multiplier applies to.
MATERIALS = frozenset({
    *range(43, 49),  # ores
    56, 57, 59, 60, *range(113, 120), *range(121, 125), 134, *range(145, 150), *range(156, 165), 219, 222, 224, 225,
    *range(227, 246), 247, 248,
    10, 16, 18, *range(29, 36), *range(38, 41), 125, 130, 135, 172, 193, 223, 319,  # food
    100, *range(175, 179),  # Refining Kit, and what chest keys are made of
})
PROGRESSION = frozenset({  # gear needed for its own mastery check is added by the randomizer
    "Small Metal", "Wooden Bow", "Spirit Bow Ushas", "Crossbow", "Double Crossbow", "Shotgun", "Laser Gun",
    "Dragon Leather Boots", "Technique Scroll - Air Blade", "Technique Scroll - Air Surf", "Technique Scroll - Zero Gravity",
    "Technique Scroll - Jump Slash", "Alchemy Recipes", "Red Stone", "Blue Stone", "Green Stone", "Yellow Stone",
    "White Gem", *(KARON_ITEM[skill] for skill in ("Air Ride", "Jump Boots", "Snorkel", "Sturdy")),
})
FILLER = frozenset({
    "5 Copper Chests Keys", "Decorative Box", "3 Antitoxins", "Vijaya", "Golden Ticket", "2 Gunpowder",
    "Apples from the King's Castle", "Mokyun Doll", "World Tree Blossom", *(name for name in ITEMS if "Card" in name),
})

# ---------------------------------------------------------------- locations

M, S = "Magical Crystal", "Small Metal"
# Chapter, then every fixed chest in it. A number after the item is the save file offset, once it has been found.
CHESTS: dict[str, tuple[tuple, ...]] = {
    "Chapter 1": (
        ("Frontier 2: Arrow Target", "Technique Scroll - Sky Sword", 0x2104),
        ("Frontier 2: Behind the Large Hill", "Wooden Bow", 0x1F51),
        ("Frontier 3: Arrow Target", M, 0x1F58),
        ("Frontier's Fountain: Across the Lake", M, 0x1F52),
        ("Pekkochira Item Shop: Upstairs", "5 Copper Chests Keys", 0x1F54),
        ("Cave of Libra: Entrance", M, 0x1F53),
        ("Cave of Libra: Path to Lower Level", S, 0x2102),
        ("Cave of Libra: Suspended Ceiling Exit", S, 0x1F55),
        ("Deep Inside the Cave of Libra: Save Point Room", "Technique Scroll - Backstep", 0x1F56),
        ("Rispadar Weapon Shop: Arrow Target", S),
        ("Rispadar Item Shop: Green Arrow", "Music Box of Courage"),
        ("Rispadar: Behind the Three Little Pigs Bar", "World Tree Blossom"),
        ("Rispadar Mansion", M),
        ("Rispadar: Hero's Backyard", "Coin Emblem"),
    ),
    "Chapter 2": (
        ("Bridion Swamp: Before the Lake", "Adaption Card"),
        ("Bridion Swamp Backcountry: Splintered Lake", M),
        ("Bridion Swamp Cave: Ceiling", "Technique Scroll - Jump Slash"),
        ("Bridion Swamp Cave: Under the Big Hill", M),
        ("Bridion Swamp Cave: Arrow Target", S),
        ("Goblin's Lair 1", "Scale Pan"),
        ("Goblin's Lair 2", M),
    ),
    "Chapter 3": (
        ("Belkade Volcano: Inner Upper Level 1", M),
        ("Belkade Volcano: Inner Upper Level 2", M),
        ("Belkade Volcano: Magma Corridor Alcove", "Technique Scroll - Counter Bash"),
        ("Belkade Volcano: Magma Corridor Arrow Target", M),
        ("Belkade Volcano: God of War's Domain", M),
        ("Belkade Volcano: Path to the Jewel", "Defense Power Card"),
        ("Belkade Volcano: Inner Middle Level 2", S),
        ("Belkade Volcano: Inner Lower Middle Level 2", "Scale Pan"),
        ("Belkade Volcano: Middle to Lower Corridor 2", M),
        ("Belkade Volcano: Before the Core", S),
    ),
    "Chapter 4": (
        ("Outside Elizas: West Coast", "3 Antitoxins"),
        ("Outside Elizas: Heading to Town 2", M),
        ("Outside Elizas: Toward the East Coast 2", M),
        ("Outside Elizas: Before the Cliff of White Flowers", "Technique Scroll - Shield Charge"),
        ("Church of Elizas: Shortcut to the Door Prohibiting Men", S),
        ("Sea Serpent's Cave 2", M),
        ("Sea Serpent's Cave 4", S),
        ("Sea Serpent's Cave: Path of Trials 3", M),
        ("Sea Serpent's Cave: Path of Trials 7", "Emelas"),
        ("Depths of the Cave of the Sea Serpent", "Scale Pan"),
    ),
    "Chapter 5": (
        ("Demon King's Continent: Outskirts", M),
        ("Path to the Underworld: Above the Water", "Technique Scroll - Air Blade"),
        ("Path to the Underworld: In the Water", "2 Gunpowder"),
        ("Path to the Underworld: Before the Save Point", "2 Gunpowder"),
        ("Demon King's Continent: The Hut", S),
        ("Demon King's Continent: Above the Sluice Gate", S),
        ("Ruined Town: Green Arrow", "Adaption Card"),
        ("Ruined Town: Above the Door", "2 Gunpowder"),
        ("Ruined Town: Inside the Small Room", M),
        ("Ruined Town: Top of the Ruined Building", M),
        ("Ruined Town Well", "2 Attack Power Cards"),
        ("Demon King's Castle: Stairway to the 2nd Floor", "Stamina Card"),
        ("Demon King's Castle: Rear Courtyard", None),  # 2000 coins, which the player keeps
        ("Demon King's Castle: Orb Puzzle Room", "The Earth"),
        ("Demon King's Castle: Stairwell Between 2nd and 3rd Floor", "Physical Fitness Card"),
        ("Demon King's Castle: 4th Floor Elevator Room", M),
        ("Demon King's Castle: 5th Floor Heading to the Top", "Scale Pan"),
    ),
    "Chapter 6": (
        ("Snowy Mountains of Urugut: Toward the Summit 2", "Adaption Card"),
        ("Snowy Mountains of Urugut: Mountain Side", S),
        ("Snowy Mountains of Urugut: Near the Summit", M),
        ("Elysium: Outdoors 3", M),
        ("Elysium: Outdoors 4, Before the Ruins", "Technique Scroll - Air Surf"),
        ("Elysium: Outdoors 5, Under the Ruins", M),
        ("Elysium: Left Door in the Antechamber", "2 Defense Power Cards"),
        ("Elysium: Right Door in the Antechamber", "2 Physical Fitness Cards"),
        ("Elysium: Before the Innermost Sanctum", S),
        ("Elysium: Innermost Sanctum", "Scale Pan"),
        ("Elysium: Beneath the Sanctum", "Eternal Gallia Shin"),
    ),
    "Chapter 7": (
        ("Road to Anesta Town 2", "2 Adaption Cards"),
        ("Road to Anesta Town 4", "Scale Pan"),
        ("Road to Anesta Town 6", S),
        ("Anesta Inn", M),
        ("Anesta Forest 1", "2 Attack Power Cards"),
        ("Anesta Forest 3", M),
        ("Anesta Forest 5", "Technique Scroll - Tornado Slash"),
        ("Road to Belkade Cave 1", "2 Defense Power Cards"),
        ("Road to Belkade Cave 3", "Spirit Bow Ushas"),
        ("Road to Belkade Cave 4", M),
        ("Toward Belkade Mining Town", "2 Physical Fitness Cards"),
        ("Belkade Mining Town", M),
        ("Top of the Great Sage's Tower", S),
    ),
    "Chapter 8": (
        ("Toward the Facility 1", "2 Attack Power Cards"),
        ("Toward the Facility 2", "2 Defense Power Cards"),
        ("Toward the Facility 6", M),
        ("Toward the Facility 8", "Scale Pan"),
        ("The Research Lab", S),
        ("Research Lab 1st Floor: Flooded Chamber", S),
        ("Research Lab 3rd Floor: Left Corridor 2", "3 Attack Power Cards"),
        ("Research Lab 4th Floor: Data Console Room", "3 Defense Power Cards"),
        ("Research Lab 4th Floor: Gravity Access", "Technique Scroll - Zero Gravity"),
        ("Research Lab 3rd Floor: Right Corridor 2", M),
        ("Research Lab 2nd Floor: Magma Chamber", "2 Stamina Cards"),
    ),
    "Final Chapter": (
        ("Iron Maiden: Entrance", "10 Attack Power Cards"),
        ("Iron Maiden: Doorway to the 2nd Floor", S),
        ("Iron Maiden: The Final Battle", S),
    ),
}
GACHA = (
    "Mokyun Doll", "Vijaya", "Golden Ticket", "Defense Power Card", "Great Stone Sword", "Mokyun Doll", "Power Ring",
    "Adaption Card", "Trinkets Slot +1", "Book of Battle Records", "Icicle Spear", "Mokyun Doll", "Golden Ticket",
    "Phoenix Feather", "Pure White Garment", "Double Crossbow", "Espada Ropera", "Apples from the King's Castle",
    "Golden Ticket", "Mokyun Doll", "Shotgun", "Trinkets Slot +1", "Scale Pan", "Laser Gun", "Alchemy Recipes",
    "Golden Ticket", "Divine Shield Atrocious Fate",
)
GACHA_COUNTER = 0x20FF
ARENA: dict[str, tuple[tuple[str, str], ...]] = {
    "Pekkochira Cup": (("Trial", M), ("A Jelly-Like Quest", "Adaption Card"), ("Freedive", "Fang Amulet"),
                       ("The Principle of Geo", "Decorative Box"), ("Precipice", S)),
    "Bridion Cup": (("Creepy-Crawly Road", S), ("Frog Tank", M), ("For a Pretty Flower", "Defense Power Card"),
                    ("Goblin Army", "Indio Decoration"), ("Double King", "Trinkets Slot +1")),
    "Belkade Cup": (("Carefully and Quickly", "Crossbow"), ("Aim with the Crossbow", M),
                    ("First to Knock Down Wins", S), ("Twin Beasts", "Ice Sword"),
                    ("Petrification Alert", "Golden Ticket")),
    "Elizas Cup": (("Lord of the Sky", M), ("Crabs Galore", "Adaption Card"),
                   ("Soft-shelled Turtle", "Emerald Earring"),
                   ("Aesthetics of Destruction", "Advanced Synthesis Recipes"), ("Big Face", S)),
    "Akrasinon Cup": (("Bull Fight", S), ("Hand Power", "Attack Power Card"), ("Lizard's Lair", M),
                      ("Poison Rain", "Masamune"), ("Increased Production System", "Trinkets Slot +1")),
    "Urugut Cup": (("Bean Bags", M), ("Peek-A-Boo", "Physical Fitness Card"), ("Instant Firepower", "Ancient Ring"),
                   ("One Punch", S), ("Snipe", "Treasure Encyclopaedia")),
    "Anesta Cup": (("Hopping", M), ("Stinger", "Elemental Cloth"), ("Liese's Mischief", "Dark Sword"),
                   ("Block the Way", "Baker's Recipes"), ("Lightning Alert", S)),
    "Tokyo Cup": (("Sea Hare", M), ("Obstacle Race", "Adaption Card"), ("Take Out the Obstacle", S),
                  ("Harem", "Gold Pocket Watch"), ("Burrs Go Burrrrr", "Dragon Spear Gae Bulg")),
    "Maiden Cup": (("The Trio Is Here", "Hero's Hair Ornament"), ("Great Monster War", "Dark Matter"),
                   ("The Colonel Strikes Back", S), ("Barrier", "Glorious"), ("i f", "Sword of Light Claiomh Solais")),
}
ARENA_CUPS = 0x203F
# Where each treasure is on the Growth Tree, counted from the top left of the game's own map. Matched from the pictures in
# KH/TWRoxas's guide to the shape of the tree in real saves.
GROWTH_TREE: dict[str, tuple[tuple[str, str, int, int], ...]] = {
    "Chapter 1": (("End of the Bottom Branch", M, 7, 39), ("Right Side", "Magical Staff", 18, 39)),
    "Chapter 2": (("Right Prong", M, 14, 11), ("Left Branch", "Broadsword", 2, 4)),
    "Chapter 3": (("Behind a Door on the Left", M, 20, 7), ("Center of the Swirl", "Battle Axe", 30, 11)),
    "Chapter 4": (("Bottom of the Diamond", M, 24, 36), ("Top of the Diamond", "Wind Hatchet Ildrakh", 25, 28)),
    "Chapter 5": (("Second Row From the Bottom", M, 43, 34),),
    "Chapter 6": (("Inside the Maze", "Storm Bringer", 46, 14), ("Right of the Maze", M, 57, 15)),
    "Chapter 7": (("Top Right Cluster", M, 78, 3), ("Bottom Left Cluster", "Lance of Longinus", 62, 17)),
    "Chapter 8": (("Behind Two Doors, Upper", M, 84, 2), ("Behind Two Doors, Lower", "Nagelring", 84, 6)),
    "Final Chapter": (("Next to the O", M, 80, 24), ("Below the Bottom Line", M, 80, 39)),
}
GROWTH_MAP = 0x36CC  # one bit per spot, 200 to a row

# Every piece of gear that can be mastered, in the game's own order, with what mastering it gives.
# Chapter is where it first shows up; 0 is for gear that isn't tied to one. How the player gets the gear:
#   shop, found   always available in that chapter
#   formula       crafted from a formula, which only random silver and gold chests give, so the gear is in the pool
#   check         the gear is itself what a check normally gives, so it can be anywhere in the multiworld
#   boss, all     from a super boss, or for owning everything else; for the Super Bosses option
#   postscript    can't be had before the after-story mode
K = "Karon Skill - "
MASTERY: dict[Kind, tuple[tuple[str, int, str, str], ...]] = {
    Kind.WEAPON: (
        ("Tree Branch", 1, "found", K+"Swordsmith"),
        ("Club", 1, "shop", M),
        ("Stone Dagger", 1, "shop", K+"Sylph"),
        ("Bone Sword", 1, "shop", K+"Evil Vision"),
        ("Rock Hammer", 1, "shop", K+"Wrestler"),
        ("Magical Staff", 1, "check", K+"Force Magnet"),
        ("Red Stone Sword", 1, "formula", M),
        ("Airgetlam", 1, "formula", K+"Mind's Eye"),
        ("Hammer", 2, "shop", M),
        ("Bronze Broadsword", 2, "shop", K+"Auto Rapid Fire"),
        ("Spear", 2, "shop", M),
        ("Gladius", 2, "shop", K+"Kirihide"),
        ("Iron Axe", 2, "shop", K+"Critical Hit"),
        ("Goblin's Silver Hammer", 2, "formula", K+"Seize"),
        ("Broadsword", 2, "check", M),
        ("Great Stone Sword", 0, "check", K+"Herculean Power"),
        ("Caduceus", 2, "formula", M),
        ("Baselard", 3, "shop", M),
        ("Iron Hammer", 3, "shop", M),
        ("Rapier", 3, "shop", M),
        ("Battle Axe", 3, "check", K+"Gumption"),
        ("Nail Hammer", 3, "shop", K+"Dig, Doggy, Dig"),
        ("Partisan", 3, "shop", M),
        ("Mage's Staff", 3, "formula", K+"LED"),
        ("Ice Sword", 0, "check", K+"Undine"),
        ("Ascalon", 3, "formula", K+"Berserk"),
        ("Azure Dragon Blade", 4, "shop", K+"Snorkel"),
        ("Ancient Hammer", 4, "shop", M),
        ("Spirit Staff", 4, "shop", K+"Sturdy"),
        ("Iron Block Hammer", 4, "shop", M),
        ("Falchion", 4, "shop", M),
        ("Wind Hatchet Ildrakh", 4, "check", K+"Eliminate"),
        ("Fire Dagger", 4, "formula", K+"Efreet"),
        ("Icicle Spear", 0, "check", M),
        ("Magic Sword Gram", 4, "formula", K+"Digging Master's Finesse"),
        ("Halberd", 5, "shop", M),
        ("Fire Hammer", 5, "shop", K+"King of Destruction"),
        ("Katar", 5, "shop", M),
        ("Dark Axe", 5, "shop", M),
        ("The Breaker", 5, "shop", K+"Shelling"),
        ("Magical Lightning Staff", 0, "shop", M),
        ("Colichemarde", 5, "formula", K+"Stinger"),
        ("Masamune", 0, "check", M),
        ("Mistilteine", 5, "formula", M),
        ("Great Sorcerer's Staff", 6, "shop", K+"Great Magic"),
        ("Shark Fang", 6, "shop", M),
        ("Thin Ice Dagger", 6, "shop", M),
        ("Morning Star", 6, "shop", K+"Shuriken Dagger"),
        ("Ogre Hammer", 6, "shop", K+"Hassoride"),
        ("Storm Bringer", 6, "check", K+"Magician"),
        ("Knight's Lance", 6, "formula", M),
        ("Espada Ropera", 0, "check", K+"Fine Tuning"),
        ("Mjollnir", 6, "formula", K+"Thunderclap"),
        ("Levaeteinn", 7, "shop", M),
        ("Cursed Sword Tyrfing", 7, "shop", M),
        ("Seraphim", 7, "shop", M),
        ("Lance of Longinus", 7, "check", M),
        ("Earth Dragon Hammer Blutgang", 7, "shop", M),
        ("Sacred Staff Celestial", 7, "shop", K+"Sword Energy"),
        ("Dragon's Jaw", 7, "formula", K+"Master Skinner"),
        ("Dark Sword", 0, "check", K+"Shadow"),
        ("Hauteclaire", 7, "formula", K+"Grand Slash"),
        ("Durandal", 8, "shop", M),
        ("Wind Staff Gridarvol", 8, "shop", M),
        ("Beast Claws", 8, "shop", K+"Fatal Blow"),
        ("Labrys", 8, "shop", K+"Shuriken Sword"),
        ("Earth Sword Galatine", 8, "shop", M),
        ("Nagelring", 8, "check", K+"Thrifty"),
        ("Great Spirit's Staff", 8, "formula", K+"Katon Arts"),
        ("Dragon Spear Gae Bulg", 0, "check", K+"Dragon Spear"),
        ("Mighty Blade Balmung", 8, "formula", K+"Devil's Right Hand"),
        ("Ridill", 0, "boss", "Yellow Stone"),
        ("Magical Staff Verethragna", 0, "boss", "Red Stone"),
        ("Sacred Sword Excalibur", 0, "boss", "Yellow Stone"),
        ("Destructive Hammer Ragnarok", 0, "boss", "Green Stone"),
        ("Divine Spear Gungnir", 0, "boss", "Blue Stone"),
        ("Sword of Light Claiomh Solais", 0, "check", "White Gem"),
        ("Magic Sword Aroundight", 0, "boss", "Red Stone"),
        ("God Slaying Sword Anes Zesia", 0, "all", K+"The Art of Summoning"),
        ("Super Ultimate Laser Blade Muramasa", 0, "postscript", None),
    ),
    Kind.SHIELD: (
        ("Wooden Buckler", 1, "found", K+"Aegis"),
        ("Leather Shield", 1, "shop", M),
        ("Buckler", 1, "shop", K+"Spirit World Notification"),
        ("Line Shield", 1, "formula", K+"Gladiator"),
        ("Scutum", 2, "shop", K+"Super Armor"),
        ("Stone Buckler", 2, "shop", K+"Gnome"),
        ("Kite Shield", 2, "shop", M),
        ("Tribal Shield", 2, "formula", K+"Ranged Master"),
        ("Copper Shield", 3, "shop", M),
        ("Woodsman's Shield", 3, "shop", K+"Ice Crash"),
        ("Battle Shield", 3, "shop", K+"Auto-Guard"),
        ("Phoenix Shield", 3, "formula", K+"Recovery Guard"),
        ("Iron Buckler", 4, "shop", M),
        ("Iron Tower", 4, "shop", K+"Double Reflect"),
        ("Jeweled Shield", 4, "shop", K+"Redirection"),
        ("Blue Silver Shield", 4, "formula", K+"Gun Hammer"),
        ("Gold Buckler", 5, "shop", M),
        ("Knight's Shield", 5, "shop", K+"Luna"),
        ("Necromancer", 5, "shop", K+"Item Magnet"),
        ("Shield of Darkness", 5, "formula", K+"Item Master"),
        ("Stone Statue's Shield", 6, "found", K+"Digging Master's Focus"),
        ("Snowfield Shield", 6, "shop", M),
        ("Mithril Shield", 6, "shop", M),
        ("Ancient Shield", 6, "shop", K+"Extra Guard"),
        ("Radamantus", 6, "formula", K+"Artisan"),
        ("Lion Shield", 7, "shop", K+"Flawless"),
        ("Gold Tower", 7, "shop", K+"Rapid Repair"),
        ("Griffon", 7, "shop", K+"Bash Tornado"),
        ("Dragon God's Shield", 7, "formula", K+"Full Burst"),
        ("Machine Shield", 8, "shop", M),
        ("Riot Shield", 8, "shop", M),
        ("Diabolos", 8, "shop", K+"Demon Rage"),
        ("Anastasis", 8, "formula", K+"Maxwell"),
        ("Dewprism", 0, "boss", K+"God's Left Hand"),
        ("Divine Shield Atrocious Fate", 0, "check", M),
    ),
    Kind.ARMOR: (
        ("Leather Garment", 1, "shop", K+"Coin Magnet"),
        ("Leather Armor", 1, "shop", M),
        ("Oboro", 1, "shop", K+"Second Wind"),
        ("Champion's Armor", 1, "formula", K+"Burst Armor"),
        ("Hunter's Clothes", 2, "shop", K+"Breather"),
        ("Ivory Armor", 2, "shop", K+"Karon's Nose"),
        ("Ceremonial Armor", 2, "shop", K+"Drunken Fist"),
        ("Elven Armor", 2, "formula", K+"Icarus Wings"),
        ("Scale Mail", 3, "shop", K+"Tank"),
        ("Reinforced Leather Armor", 3, "shop", M),
        ("Samurai Armor", 3, "shop", K+"Bushido"),
        ("Dark Witch's Dress", 4, "found", M),
        ("Dark Mail", 3, "formula", K+"The Art of Thievery"),
        ("Iron Armor", 4, "shop", M),
        ("Warlord's Armor", 4, "shop", K+"Lion Heart"),
        ("Kingsguard's Armor", 4, "shop", M),
        ("Emelas", 4, "check", K+"Strong Constitution"),
        ("Nexagram", 4, "formula", K+"Energy Drain"),
        ("Elemental Garb", 5, "shop", K+"Spirit's Blessings"),
        ("Red Dragon Armor", 5, "shop", M),
        ("Shinobi's Attire", 5, "shop", K+"Cicada Shell"),
        ("The Earth", 5, "check", K+"Mach Spike"),
        ("Armor of the Righteous King", 5, "formula", K+"Jump Boots"),
        ("Damascus Armor", 6, "shop", M),
        ("White Silver Armor", 6, "shop", M),
        ("Post Apocalypse Mail", 6, "shop", K+"Chicken Heart"),
        ("Thanatos", 6, "formula", K+"Ultimate Medicine"),
        ("Steel Armor", 7, "shop", M),
        ("Gold Ceremonial Habit", 7, "shop", M),
        ("Velvet Dragoon", 7, "shop", K+"Air Tackle"),
        ("Chronos", 7, "formula", K+"Origin"),
        ("Machine Armor", 8, "shop", M),
        ("Armor of Darkness", 8, "shop", K+"Darkness"),
        ("Hero's Armor", 8, "shop", K+"Gale"),
        ("Soul Armor", 8, "formula", K+"Magical Power Conversion"),
        ("Stardust Armor", 0, "boss", K+"Gravity Daze"),
        ("Soul Balance Collibra", 0, "found", M),
    ),
}
FORMULA_GEAR = {name: ItemData(kind, number) for kind, gear in MASTERY.items()
                for number, (name, _, source, _) in enumerate(gear, 1) if source == "formula"}
ITEMS |= FORMULA_GEAR
MASTERY_IN_USE = ("shop", "found", "formula", "check")
MASTERY_VALUES = {Kind.WEAPON: (4000, 0x28B4), Kind.SHIELD: (4100, 0x2A44), Kind.ARMOR: (4200, 0x2B0C)}

LOCATIONS: dict[str, LocationData] = {}
for _c, (_chapter, _chests) in enumerate(CHESTS.items(), 1):
    for _n, (_name, _item, *_offset) in enumerate(_chests, 1):
        LOCATIONS[_name] = LocationData(_c * 100 + _n, _chapter, _item, *_offset)
for _n, _item in enumerate(GACHA, 1):
    LOCATIONS[f"Mokyun Gacha {_n}"] = LocationData(1000 + _n, "Gacha", _item, GACHA_COUNTER, at_least=_n)
for _c, (_cup, _fights) in enumerate(ARENA.items()):
    for _n, (_name, _item) in enumerate(_fights):
        # That each cup is one byte with a bit per fight is certain; that the bits are in menu order still needs a test.
        LOCATIONS[f"{_cup}: {_name}"] = LocationData(2001 + _c * 10 + _n, "Arena", _item, ARENA_CUPS + _c, bit=_n)
GROWTH_SPOTS: dict[str, tuple[int, int]] = {}  # check -> save file offset and bit
for _c, (_chapter, _treasures) in enumerate(GROWTH_TREE.items(), 1):
    for _n, (_name, _item, _x, _y) in enumerate(_treasures, 1):
        _name = f"Growth Tree, {_chapter}: {_name}"
        GROWTH_SPOTS[_name] = GROWTH_MAP + _y * 25 + _x // 8, 7 - _x % 8
        LOCATIONS[_name] = LocationData(3000 + _c * 10 + _n, "Growth Tree", _item,
                                        GROWTH_SPOTS[_name][0], bit=GROWTH_SPOTS[_name][1])

# What mastering super boss gear gives. It is in the pool already, so adding those checks later won't change the pool.
SUPER_BOSS_REWARDS = tuple(item for gear in MASTERY.values() for _, _, source, item in gear
                           if source in ("boss", "all"))
# The bakery sells Soul Balance Collibra once the player has fused all the stones and gems, using the Alchemy Recipes.
SOUL_BALANCE = "Master Soul Balance Collibra"
SOUL_BALANCE_NEEDS = {"Alchemy Recipes": 1, "Red Stone": 2, "Blue Stone": 1, "Green Stone": 1, "Yellow Stone": 2,
                      "White Gem": 1}
NEEDS_GEAR: dict[str, str] = {}  # mastery check -> the item it can't be done without
_gear_items = {(data.kind, data.game_id): name for name, data in ITEMS.items()}
for _kind, _gear in MASTERY.items():
    _code, _offset = MASTERY_VALUES[_kind]
    for _n, (_name, _chapter, _source, _item) in enumerate(_gear, 1):
        if _source not in MASTERY_IN_USE:
            continue
        # Proficiency is a 4-byte number that turns negative once mastered, which fills its last byte.
        LOCATIONS[f"Master {_name}"] = LocationData(_code + _n, "Mastery", _item, _offset + _n * 4 + 3, at_least=0xFF)
        if _source in ("check", "formula"):
            NEEDS_GEAR[f"Master {_name}"] = _gear_items[_kind, _n]

# Karon skill number -> save file offset of the proficiency of the gear that teaches it.
TAUGHT_BY = {ITEMS[_item].game_id: MASTERY_VALUES[_kind][1] + _n * 4
             for _kind, _gear in MASTERY.items() for _n, (_, _, _, _item) in enumerate(_gear, 1)
             if _item in ITEMS and ITEMS[_item].kind == Kind.KARON}

# The checks in use: the ones the client can see, and no more gacha pulls than there are metals to pay for them.
_metals = sum(data.offset is not None and data.vanilla == "Small Metal" for data in LOCATIONS.values())
READY = {name: data for name, data in LOCATIONS.items()
         if data.offset is not None and not (data.group == "Gacha" and data.at_least > _metals)}

# The Growth Tree is only seen when the game saves, everything else right away.
LIVE = [data for data in READY.values() if data.group != "Growth Tree"]
GROWTH = [data for data in READY.values() if data.group == "Growth Tree"]

item_name_to_id = {name: data.kind + data.game_id + 10000 * (data.amount - 1) for name, data in ITEMS.items()}
item_id_to_name = {code: name for name, code in item_name_to_id.items()}
location_name_to_id = {name: data.code for name, data in LOCATIONS.items()}
