<img align="right" src="chest.svg" width="124" alt="An oak chest with a glowing turquoise lock">

# Oathforge Better Chest

More loot, fewer chests. Your wooden chest jumps from 10 to 27 slots, and each upgrade adds nine more, all the way to 54. Works on new and existing Valheim chests. No rebuilding required.

**Valheim · Version 1.0.0** &nbsp; [Build from source](BUILD.md) · [Changelog](CHANGELOG.md) · [Report an issue](https://github.com/valoathbrothers/Oathforge-Better-Chest/issues)

## One more row with every upgrade

![Chest grids with original slots in gold and added slots in teal. Personal chests grow from 6 to 18 slots, wooden from 10 to 27, reinforced from 24 to 36, black metal from 32 to 45 and grausten from 40 to 54.](chest-grids.svg)

## What happens to my existing chests?

Open a chest you already own. The extra slots appear automatically and your items keep their positions. The grid scales to fit the chest window. You can keep the same shelves, signs and storage room.

Personal chests stay private. Recipes and stack limits stay the same. Player inventories, boats, carts, backpacks, gravestones and world loot containers keep their original sizes.

## Installation

Close Valheim and back up your world. Choose one installation method so only one copy of the plugin loads.

- **Mod manager** · Install **Oathforge Better Chest** with your mod manager. It uses [BepInExPack Valheim](https://thunderstore.io/c/valheim/p/denikson/BepInExPack_Valheim/). No configuration or other Oathforge mods are required.
- **Manual install** · Put `OathforgeBetterChest.dll` in `BepInEx/plugins` with BepInEx already installed.

GitHub’s **Download ZIP** contains the source. To make an installable package from this repository, follow the [build guide](BUILD.md).

**Playing with friends?** Install the same version on the host or dedicated server and every player's client before loading the world. The mod doesn't enforce matching versions. Avoid running two mods that resize the same chests.

## Before disabling or uninstalling

**Empty the expanded chests while the mod is still active.** Items in extra columns or rows can become inaccessible when the original grid returns. Move them to unaffected storage, save, exit and back up the world before removing the mod.

## Testing and feedback

The [offline tests](BUILD.md#verification) cover all five chest grids, saving and reloading items, moving stacks, controller navigation and selected interactions with other mods. Multiplayer synchronization still needs separate testing.

If a slot behaves unexpectedly, [open an issue](https://github.com/valoathbrothers/Oathforge-Better-Chest/issues) with the chest type, game version, UI scale and any inventory mods you use.

Free, unofficial Valheim mod by OathBrothers. Developed with AI assistance.
