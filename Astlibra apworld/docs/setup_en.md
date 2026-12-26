# AstLibra Revision Setup Guide

## Required Software

- ASTLIBRA Revision on Steam for Windows (the main game, not Gaiden)
- [Archipelago](https://github.com/ArchipelagoMW/Archipelago/releases) 0.6.7 or newer
- `astlibra.apworld`

## Before you start

The client changes items in the running game, and saving keeps those changes. Use a save you don't mind losing, and
copy any saves you care about somewhere safe first. The game keeps two copies of every save:

- `%LOCALAPPDATA%\ASTLIBRA\SAVE`
- `Steam\userdata\<your account number>\1718570\remote`

## Setting up

1. Double-click `astlibra.apworld` to install it, then restart the Archipelago Launcher.
2. Put your YAML in Archipelago's `Players` folder and choose **Generate** in the Launcher.
3. Host the generated file from the `output` folder with **Host**, or upload it to the Archipelago website.

## Playing

1. Start a new game in AstLibra. A save that already has checks collected can't be used.
2. Open **AstLibra Client** from the Launcher and connect to the server with your slot name.
3. Wait for "Started this seed on the save you have loaded", then save the game.
4. Keep the client open while you play. A chest opened while it is closed keeps its normal item.

Type `/game` in the client to see whether it has found the game.
