# AstLibra Revision for Archipelago

In development, version 0.1.5. The tables cover all 327 planned checks, but the client can only see some of them so far,
and there is no chapter logic yet. Not ready for real multiworlds.

- [Setup guide](docs/setup_en.md)
- [About the randomizer](docs/en_AstLibra%20Revision.md)
- [Credits](CREDITS.md) and [license](LICENSE)

## What it does to the game

The client runs outside the game and changes items, equipment and Karon skills in the running game's memory. It does not change game files
or write save files. It only works with the version of ASTLIBRA.exe it was made for, and stops if it finds another.

## AI disclosure

**TODO: to be written by the developer, in their own words, before this is shared.**

## Where things are

| File | What it does |
| --- | --- |
| `data.py` | The item and location tables |
| `world.py` | The randomizer half: placement and goal |
| `memory.py` | Reading and writing the running game |
| `sync.py` | Decides what to send, take back and give |
| `client.py` | The Archipelago connection |
| `test/` | Automated tests |
