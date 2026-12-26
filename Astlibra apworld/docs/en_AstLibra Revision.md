# AstLibra Revision

This version is still in development. It covers the main story ("Prescript") and leaves out Postscript and Gaiden.

## What does randomization do to this game?

These send Archipelago checks instead of giving their normal reward:

- mastering any weapon, shield or armor, except super boss gear and gear that needs Postscript
- winning arena fights
- the Mokyun gacha
- the Magical Crystals and weapons on the Growth Tree (**save the game** after buying one: that is when it is sent)
- a few chests, with the rest to follow

Everything those checks normally give goes into the item pool, and so do the rewards for mastering super boss gear and
every Karon skill except Dash, Magical Vision and Third Eye. Mastering gear no
longer teaches its skill, but the gear's own stats still improve. You start without Air Ride and with at least five
extra Magical Crystals.

The message in the game still names the original reward. The AstLibra Client shows what was really sent and received.

While you wear mastered gear, its own skill can still be switched on for free in the Equip menu, even if you haven't
received that skill yet.

## Can the grind be shorter?

Yes, with four settings in your YAML, each from 1 (normal) to 20: `exp_multiplier` for how fast gear is mastered,
`drop_multiplier` for crafting materials, `coin_multiplier` for coins and `force_multiplier` for Force.

## What is the goal?

For now, collecting every check. The finished version will end with the main story's final boss.

## What happens when I die or load an older save?

The game goes back to the save, and the client gives back any Archipelago items that save hasn't received yet. Checks
you already sent stay sent.
