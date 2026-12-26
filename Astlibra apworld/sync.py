"""Keeps the running game and the Archipelago server in step.

The server knows every item this player has been sent, in order. The save itself stores how many of those
it has been given (SLOT_RECEIVED). Because that number rolls back together with the player's items after a
death or after loading an older save, comparing the two is all it takes to know what still has to be given.

Randomized Karon skills work differently: the save should have exactly the ones it has been given, so any other
(the game teaches most of them for mastering a piece of equipment) is removed again. When the gear is mastered but the
skill is simply missing, the game teaches it again after every kill, so in that case it is marked HIDDEN instead.

The Growth Tree is only visible in the game's copy of its last save. By then the player may have had the treasure for a
while, so the save itself remembers which ones were taken back (SLOT_GROWTH), and that rolls back with it too.
"""
import time
from collections.abc import Callable, Sequence
from typing import NamedTuple

from .data import GROWTH, ITEMS, LIVE, MATERIALS, TAUGHT_BY, ItemData, Kind, item_id_to_name
from .memory import PROFICIENCY, SLOT_GROWTH, SLOT_RECEIVED, SLOT_SEED, GameMemory, SaveCopy, Snapshot

GAIN_BEFORE_FLAG = 0.4   # seconds an item may show up before its chest's flag does
GAIN_AFTER_FLAG = 1.5    # ... and after it
CRYSTAL = 109  # the game's number for Magical Crystals
WATCHED = (Kind.ITEM, Kind.WEAPON, Kind.SHIELD, Kind.ARMOR, Kind.ACCESSORY)  # lists a vanilla item can land in
MOST_MATERIALS, MOST_COINS, MOST_FORCE = 999, 9_999_999, 99_999  # stop adding extra ones here
HIDDEN = -1  # not one of the values the game itself uses for a skill (0, 1 and 2)
SETTLE = 1.0             # wait this long before giving items, in case the game is in the middle of loading


class Gain(NamedTuple):
    when: float
    kind: Kind
    item: int
    amount: int
    discovered: bool  # had the player already found one before


def more(amount: int, gain: int, multiplier: int, most: int) -> int:
    """What the player should have after gaining this much, multiplied."""
    return max(amount, min(most, amount + gain * (multiplier - 1)))


class GameSync:
    def __init__(self, memory: GameMemory, log: Callable[[str], None], randomized_karon: Sequence[int] = (),
                 clock: Callable[[], float] = time.monotonic):
        self.memory = memory
        self.log = log
        self.randomized_karon = frozenset(randomized_karon)  # the game's numbers for them
        self.starting_crystals = 5  # on top of the two every new game gives
        self.exp_multiplier = 1
        self.drop_multiplier = 1
        self.coin_multiplier = 1
        self.force_multiplier = 1
        self.boost_warned = False
        self.clock = clock
        self.previous: Snapshot | None = None
        self.gains: list[Gain] = []  # items that just went up
        self.owed: list[tuple[float, ItemData]] = []  # vanilla items still to take back, and until when to wait
        self.behind_since: float | None = None
        self.highest_given = 0
        self.save_problem = ""
        self.last_copy: SaveCopy | None = None

    def step(self, seed: int, received: Sequence[int], connected: bool) -> set[int]:
        """Look at the game once. Returns the locations that are collected in the current save.

        seed: non-zero number identifying this player's slot in this multiworld
        received: Archipelago item IDs sent to this player so far, in order
        """
        now = self.memory.snapshot()
        before, self.previous = self.previous or now, now
        if not now.in_game or not self._save_is_ours(now, seed):
            self.gains.clear()
            self.owed.clear()
            self.behind_since = None
            return set()

        self._remove_vanilla_items(before, now)
        treasures = self._check_growth_tree(now, seed)
        if connected and not self.owed:
            self._give_items(received)
        self._enforce_karon(received)
        if self._still_playing(before, now):
            self._boost_drops(before, now)
            self._boost_mastery(before, now)
        return treasures | {data.code for data in LIVE if data.collected(now.byte(data.offset))}

    def _save_is_ours(self, now: Snapshot, seed: int) -> bool:
        tag = now.item(SLOT_SEED)
        if tag == seed:
            self.save_problem = ""
            return True
        copy = self.memory.save_copy()
        grown = copy.save_count == now.save_count and any(data.collected(copy.byte(data.offset)) for data in GROWTH)
        if tag == 0 and not grown and not any(data.collected(now.byte(data.offset)) for data in LIVE):
            # A save no seed has used yet, with nothing collected: start this seed on it.
            self.memory.set_item(SLOT_RECEIVED, 0)
            self.memory.set_item(SLOT_GROWTH, 0)
            self.memory.set_item(SLOT_SEED, seed)
            self.memory.give(ItemData(Kind.ITEM, CRYSTAL, self.starting_crystals))
            self.previous = self.memory.snapshot()
            self.highest_given = 0
            self.save_problem = ""
            self.log("Started this seed on the save you have loaded. Save the game to keep it.")
            return False
        problem = ("This save belongs to a different seed." if tag else
                   "This save already has checks collected, so this seed can't start on it.")
        if problem != self.save_problem:
            self.save_problem = problem
            self.log(problem + " Nothing will be sent or received until you load another save.")
        return False

    def _remove_vanilla_items(self, before: Snapshot, now: Snapshot) -> None:
        """When a check is collected, take back the item the game itself gave for it."""
        time_now = self.clock()
        if now.save_count != before.save_count:  # the player saved, or loaded another save
            self.gains.clear()
            self.owed.clear()
            return
        for kind in WATCHED:
            for item, (old, new) in enumerate(zip(before.all_owned(kind), now.all_owned(kind))):
                if new > old:
                    known = kind != Kind.ITEM or before.discovered(item)
                    self.gains.append(Gain(time_now, kind, item, new - old, known))
        for data in LIVE:
            # Skills aren't taken back here: _enforce_karon does that.
            if data.vanilla and ITEMS[data.vanilla].kind in WATCHED and data.collected(now.byte(data.offset)) and \
                    not data.collected(before.byte(data.offset)):
                self.owed.append((time_now + GAIN_AFTER_FLAG, ITEMS[data.vanilla]))
        self.gains = [gain for gain in self.gains if time_now - gain.when <= GAIN_BEFORE_FLAG]

        still_owed = []
        for deadline, vanilla in self.owed:
            index = next((i for i, gain in enumerate(self.gains)
                          if (gain.kind, gain.item) == (vanilla.kind, vanilla.game_id)), None)
            if index is not None:
                gain = self.gains[index]
                taken = min(gain.amount, vanilla.amount)
                if gain.amount > taken:  # two checks at once can give the same item
                    self.gains[index] = gain._replace(amount=gain.amount - taken)
                else:
                    del self.gains[index]
                count = self.memory.snapshot().owned(gain.kind, gain.item)
                self.memory.set_owned(gain.kind, gain.item, max(0, count - taken))
                if not gain.discovered:
                    self.memory.set_discovered(gain.item, False)
                self.previous = self.memory.snapshot()
            elif time_now <= deadline:
                still_owed.append((deadline, vanilla))
        self.owed = still_owed

    def _check_growth_tree(self, now: Snapshot, seed: int) -> set[int]:
        """Returns the treasures bought as of the last save, and takes back what the game gave for them."""
        copy, previous = self.memory.save_copy(), self.last_copy
        self.last_copy = copy
        # Skip it while it is being written, or when it belongs to another save. The count may go up just after saving.
        if copy != previous or copy.seed != seed or now.save_count - copy.save_count not in (0, 1):
            return set()
        done = now.item(SLOT_GROWTH)
        bought = [(1 << index, data) for index, data in enumerate(GROWTH) if data.collected(copy.byte(data.offset))]
        for bit, data in bought:
            item = ITEMS[data.vanilla]
            count = self.memory.snapshot().owned(item.kind, item.game_id)
            if done & bit or count < item.amount:  # already used up: it is taken once the player has another
                continue
            self.memory.set_owned(item.kind, item.game_id, count - item.amount)
            done |= bit
            self.memory.set_item(SLOT_GROWTH, done)
            self.previous = self.memory.snapshot()
        return {data.code for _, data in bought}

    def _give_items(self, received: Sequence[int]) -> None:
        now = self.previous
        have = now.item(SLOT_RECEIVED)
        if have >= len(received):
            self.behind_since = None
            return
        time_now = self.clock()
        if self.behind_since is None:
            self.behind_since = time_now
        if time_now - self.behind_since < SETTLE:
            return
        for index in range(have, len(received)):
            name = item_id_to_name[received[index]]
            self.memory.give(ITEMS[name])
            self.memory.set_item(SLOT_RECEIVED, index + 1)
            self.log(f"{'Gave back' if index < self.highest_given else 'Got'} {name}.")
        self.highest_given = max(self.highest_given, len(received))
        self.behind_since = None
        self.previous = self.memory.snapshot()

    def _enforce_karon(self, received: Sequence[int]) -> None:
        now = self.previous
        have = now.item(SLOT_RECEIVED)
        if not self.randomized_karon or have > len(received):  # the server hasn't sent the full list yet
            return
        given = {ITEMS[item_id_to_name[code]] for code in received[:have]}
        allowed = {item.game_id for item in given if item.kind == Kind.KARON}
        for skill, state in enumerate(now.all_owned(Kind.KARON)):
            if skill not in self.randomized_karon or skill in allowed:
                continue
            mastered = skill in TAUGHT_BY and now.proficiency(TAUGHT_BY[skill]) < 0
            wanted = HIDDEN if mastered else 0
            if state != wanted:
                self.memory.set_owned(Kind.KARON, skill, wanted)
                self.previous = self.memory.snapshot()

    @staticmethod
    def _still_playing(before: Snapshot, now: Snapshot) -> bool:
        """False if a save was made or loaded in between, which includes dying."""
        return now.save_count == before.save_count and all(
            new >= old for old, new in zip(before.records(), now.records()))

    def _boost_drops(self, before: Snapshot, now: Snapshot) -> None:
        """Multiply the crafting materials, coins and Force the player just picked up."""
        for kind, (old, new) in enumerate(zip(before.force, now.force)):
            if new > old and self.force_multiplier > 1:
                self.memory.set_force(kind, more(new, new - old, self.force_multiplier, MOST_FORCE))
                self.previous = self.memory.snapshot()
        # When something else is used up at the same moment, it is a trade: buying, selling or crafting.
        if now.coins < before.coins or any(
                new < old for kind in WATCHED for old, new in zip(before.all_owned(kind), now.all_owned(kind))):
            return
        if now.coins > before.coins and self.coin_multiplier > 1:
            self.memory.set_coins(more(now.coins, now.coins - before.coins, self.coin_multiplier, MOST_COINS))
        if self.drop_multiplier > 1:
            for item in MATERIALS:
                gain = now.item(item) - before.item(item)
                if gain > 0:
                    self.memory.set_item(item, more(now.item(item), gain, self.drop_multiplier, MOST_MATERIALS))
        self.previous = self.memory.snapshot()

    def _boost_mastery(self, before: Snapshot, now: Snapshot) -> None:
        """Multiply the proficiency the player just earned."""
        if self.exp_multiplier <= 1:
            return
        changes = [(offset, before.proficiency(offset), now.proficiency(offset)) for offset in PROFICIENCY]
        gains = [(offset, old, new) for offset, old, new in changes if 0 <= old < new]
        # Only a weapon, a shield and an armor can be worn at once. Anything else means a save was loaded.
        if not gains or len(gains) > 3 or any(0 <= new < old for _, old, new in changes):
            return
        if not self.memory.has_backups():
            if not self.boost_warned:
                self.boost_warned = True
                self.log("The EXP multiplier couldn't be applied to that last kill. If you keep mastering gear at the "
                         "normal speed, it may not work with this version of the game.")
            return
        for offset, old, new in gains:
            self.memory.set_proficiency(offset, old + (new - old) * self.exp_multiplier)
        self.previous = self.memory.snapshot()
