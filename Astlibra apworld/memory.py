"""Reads and writes AstLibra's live data from outside the game.

The game keeps its live data in one block inside ASTLIBRA.exe, in the same order as the save file,
with a few padding bytes added in places. Offsets here are save file offsets, and `_live` adds the padding.

Only what the player owns is ever written: items, equipment and its proficiency, Karon skills, coins, Force, the
"item discovered" list and three unused item slots.
"""
import ctypes
import os
import struct
from typing import NamedTuple

from .data import GROWTH_MAP, KARON_SKILLS, ItemData, Kind

ITEM_COUNTS = 0x12CC
# Where each of the game's lists starts. Every entry is a 4-byte number: how many the player owns.
# For Karon skills it is 0 = not learned, 1 = learned, 2 = learned and switched on.
LISTS = {Kind.KARON: 0x608, Kind.WEAPON: 0x96C, Kind.SHIELD: 0xAFC, Kind.ARMOR: 0xBC4, Kind.ACCESSORY: 0xC64,
         Kind.ITEM: ITEM_COUNTS}
LIST_SIZES = {Kind.KARON: len(KARON_SKILLS), Kind.WEAPON: 100, Kind.SHIELD: 50, Kind.ARMOR: 40, Kind.ACCESSORY: 80,
              Kind.ITEM: 0x142}
ITEM_SLOTS = 400           # room the game sets aside for items
ITEM_DISCOVERED = 0x220C
EVENT_FLAGS = 0x1F50
SAVE_COUNT = 0x27D8

SLOT_GROWTH = 397          # unused item slot: which Growth Tree treasures were taken back, one bit each
SLOT_SEED = 398            # unused item slot: which seed this save belongs to
SLOT_RECEIVED = 399        # unused item slot: how many Archipelago items this save has received

# Size of ASTLIBRA.exe -> where the live data starts inside it. A different size means a different version.
KNOWN_VERSIONS = {13041152: 0x1BD2944}

# How proficient the player is with every piece of gear, a 4-byte number each. It turns negative once mastered.
PROFICIENCY = range(0x28B4, 0x2BA4, 4)
# The game keeps four more copies of its battle records and proficiency, this far away, and undoes a change to just one.
BACKUPS = (4000, 8000, 12000, 16000)

# Coins and the six kinds of Force are kept outside that block. Measured from its start like everything else here.
COINS = 0xAF08E0 - 0x1BD2944
FORCE = 0x1BD2938 - 0x1BD2944
FORCE_KINDS = 6

# The game's copy of the save it last made or loaded, without any padding. The Growth Tree is read from here.
SAVE_COPY = 0x1BED740 - 0x1BD2944
GROWTH_BYTES = 40 * 25     # the rows of the tree that have treasures

BLOCK_START = LISTS[Kind.KARON]
BLOCK_END = 0x2BA4 + 24    # the end of the mastery lists


def _live(offset: int) -> int:
    if offset >= 0x2728:
        return offset + 24
    if offset >= EVENT_FLAGS:
        return offset + 12
    return offset


class GameError(Exception):
    """Something the player should be told about."""


class Snapshot:
    """One read of the live data."""
    def __init__(self, block: bytes, coins: bytes, force: bytes) -> None:
        self.block = block
        self.coins: int = struct.unpack("<i", coins)[0]
        self.force: tuple[int, ...] = struct.unpack(f"<{FORCE_KINDS}i", force)

    def owned(self, kind: Kind, game_id: int) -> int:
        return struct.unpack_from("<i", self.block, LISTS[kind] + game_id * 4 - BLOCK_START)[0]

    def item(self, game_id: int) -> int:
        return self.owned(Kind.ITEM, game_id)

    def all_owned(self, kind: Kind) -> tuple[int, ...]:
        return struct.unpack_from(f"<{LIST_SIZES[kind]}i", self.block, LISTS[kind] - BLOCK_START)

    def discovered(self, game_id: int) -> bool:
        return self.block[_live(ITEM_DISCOVERED + game_id) - BLOCK_START] != 0

    def byte(self, offset: int) -> int:
        return self.block[_live(offset) - BLOCK_START]

    def proficiency(self, offset: int) -> int:
        return struct.unpack_from("<i", self.block, _live(offset) - BLOCK_START)[0]

    def records(self) -> tuple[int, ...]:
        """Counters that only ever go up while playing, such as enemies defeated."""
        start = _live(0x2730) - BLOCK_START
        return struct.unpack_from(f"<{(PROFICIENCY.start - 0x2730) // 4}i", self.block, start)

    @property
    def save_count(self) -> int:
        return struct.unpack_from("<i", self.block, _live(SAVE_COUNT) - BLOCK_START)[0]

    @property
    def in_game(self) -> bool:
        """False on the title screen after starting the game, when nothing has been loaded yet."""
        return any(self.all_owned(Kind.ITEM))


class SaveCopy(NamedTuple):
    """The parts of the last save that matter for the Growth Tree."""
    seed: int
    save_count: int
    tree: bytes

    def byte(self, offset: int) -> int:
        return self.tree[offset - GROWTH_MAP]


class GameMemory:
    """Access to the live data. Subclasses say how the bytes are read and written."""
    def read(self, offset: int, size: int) -> bytes:
        raise NotImplementedError

    def write(self, offset: int, data: bytes) -> None:
        raise NotImplementedError

    def close(self) -> None:
        pass

    def snapshot(self) -> Snapshot:
        return Snapshot(self.read(BLOCK_START, BLOCK_END - BLOCK_START), self.read(COINS, 4),
                        self.read(FORCE, FORCE_KINDS * 4))

    def save_copy(self) -> SaveCopy:
        def number(offset: int) -> int:
            return struct.unpack("<i", self.read(SAVE_COPY + offset, 4))[0]
        return SaveCopy(number(ITEM_COUNTS + SLOT_SEED * 4), number(SAVE_COUNT),
                        self.read(SAVE_COPY + GROWTH_MAP, GROWTH_BYTES))

    def set_owned(self, kind: Kind, game_id: int, count: int) -> None:
        self.write(LISTS[kind] + game_id * 4, struct.pack("<i", count))

    def set_item(self, game_id: int, count: int) -> None:
        self.set_owned(Kind.ITEM, game_id, count)

    def set_coins(self, amount: int) -> None:
        self.write(COINS, struct.pack("<i", amount))

    def set_force(self, kind: int, amount: int) -> None:
        self.write(FORCE + kind * 4, struct.pack("<i", amount))

    def has_backups(self) -> bool:
        """Whether the backup copies are where they are expected, so proficiency can be changed."""
        start, size = _live(PROFICIENCY.start), len(PROFICIENCY) * 4
        # The game may be in the middle of updating them, so look more than once.
        return any(all(self.read(start + distance, size) == self.read(start, size) for distance in BACKUPS)
                   for _ in range(5))

    def set_proficiency(self, offset: int, value: int) -> None:
        for distance in (0, *BACKUPS):
            self.write(_live(offset) + distance, struct.pack("<i", value))

    def give(self, item: ItemData) -> None:
        count = self.snapshot().owned(item.kind, item.game_id)
        if item.kind == Kind.KARON:
            count = max(count, 1)  # these can't stack, and one that is switched on stays on
        else:
            count += item.amount
        self.set_owned(item.kind, item.game_id, count)
        if item.kind == Kind.ITEM:
            self.set_discovered(item.game_id, True)

    def set_discovered(self, game_id: int, discovered: bool) -> None:
        self.write(_live(ITEM_DISCOVERED + game_id), bytes([discovered]))


class WindowsGameMemory(GameMemory):
    """The real game, through the Windows API."""
    ACCESS = 0x0400 | 0x0010 | 0x0020 | 0x0008  # query, read, write

    def __init__(self, process_name: str = "ASTLIBRA.exe", versions: dict[int, int] = KNOWN_VERSIONS) -> None:
        from ctypes import wintypes as w
        self.kernel32 = k = ctypes.WinDLL("kernel32", use_last_error=True)
        self.psapi = p = ctypes.WinDLL("psapi", use_last_error=True)
        k.OpenProcess.argtypes, k.OpenProcess.restype = (w.DWORD, w.BOOL, w.DWORD), w.HANDLE
        k.CloseHandle.argtypes = (w.HANDLE,)
        for call in (k.ReadProcessMemory, k.WriteProcessMemory):
            call.argtypes = (w.HANDLE, ctypes.c_void_p, ctypes.c_char_p, ctypes.c_size_t, ctypes.POINTER(ctypes.c_size_t))
            call.restype = w.BOOL
        k.QueryFullProcessImageNameW.argtypes = (w.HANDLE, w.DWORD, w.LPWSTR, ctypes.POINTER(w.DWORD))
        p.EnumProcesses.argtypes = (ctypes.POINTER(w.DWORD), w.DWORD, ctypes.POINTER(w.DWORD))
        p.EnumProcessModules.argtypes = (w.HANDLE, ctypes.POINTER(w.HMODULE), w.DWORD, ctypes.POINTER(w.DWORD))

        self.handle, path = self._find(process_name.lower())
        size = os.path.getsize(path)
        if size not in versions:
            self.close()
            raise GameError(f"This version of AstLibra isn't supported yet (ASTLIBRA.exe is {size} bytes).")
        module, needed = w.HMODULE(), w.DWORD()  # the first module is always the program itself
        if not p.EnumProcessModules(self.handle, ctypes.byref(module), ctypes.sizeof(module), ctypes.byref(needed)):
            self.close()
            raise GameError("AstLibra is still starting up.")
        self.base = module.value + versions[size]

    def _find(self, process_name: str):
        from ctypes import wintypes as w
        pids, used = (w.DWORD * 8192)(), w.DWORD()
        self.psapi.EnumProcesses(pids, ctypes.sizeof(pids), ctypes.byref(used))
        for pid in pids[:used.value // ctypes.sizeof(w.DWORD)]:
            look = self.kernel32.OpenProcess(0x1000, False, pid)  # just enough to ask for its name
            if not look:
                continue
            name, length = ctypes.create_unicode_buffer(1024), w.DWORD(1024)
            found = self.kernel32.QueryFullProcessImageNameW(look, 0, name, ctypes.byref(length))
            self.kernel32.CloseHandle(look)
            if found and os.path.basename(name.value.replace("\\", "/")).lower() == process_name:
                handle = self.kernel32.OpenProcess(self.ACCESS, False, pid)
                if not handle:
                    raise GameError("Windows refused access to AstLibra. If the game runs as administrator, "
                                    "the Archipelago Launcher has to as well.")
                return handle, name.value
        raise GameError("AstLibra isn't running.")

    def read(self, offset: int, size: int) -> bytes:
        buffer, done = ctypes.create_string_buffer(size), ctypes.c_size_t()
        if not self.kernel32.ReadProcessMemory(self.handle, self.base + offset, buffer, size, ctypes.byref(done)):
            raise GameError("Lost the connection to AstLibra.")
        return buffer.raw

    def write(self, offset: int, data: bytes) -> None:
        done = ctypes.c_size_t()
        if not self.kernel32.WriteProcessMemory(self.handle, self.base + offset, data, len(data), ctypes.byref(done)):
            raise GameError("Lost the connection to AstLibra.")

    def close(self) -> None:
        if self.handle:
            self.kernel32.CloseHandle(self.handle)
            self.handle = None
