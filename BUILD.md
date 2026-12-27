# Building Oathforge Better Chest

## Requirements

Use 64-bit Windows, PowerShell, the Roslyn C# compiler from Visual Studio 2022 Build Tools, and local copies of Valheim and BepInExPack Valheim. Tests and packaging also use 64-bit Python 3.12 with the standard library.

The release used Valheim 1.0.32, BepInExPack Valheim 5.4.2360 and Roslyn 4.14. The game, loader and third-party mods are separate dependencies.

## Build and package

Run these commands from the repository root.

```powershell
.\build.ps1
.\build.ps1 -Test
.\build.ps1 -Package
```

The first command builds `build/OathforgeBetterChest.dll`. The second runs the standalone tests. The third rebuilds and tests before writing `dist/OathforgeBetterChest-1.0.0.zip`. The package uses [THUNDERSTORE.md](THUNDERSTORE.md) as its README. No commands install files into the game or start Valheim.

Override `-Game` with the Valheim installation folder and `-Core` with a BepInEx core directory if the Steam and Thunderstore defaults differ on your machine. Use `-Csc` and `-Python` to specify executable paths.

## Verification

The standalone suite passed **3,360 checks**. It uses synthetic items, simulated Unity objects and Valheim's managed inventory methods in a standalone Mono process. Tests include full original grids, every expanded slot, save and reload, partial stacks, overflow, grid scaling and controller movement. The test host checks the expected Mono runtime hash before use.

The optional combined run passed **4,796 checks**, including the standalone cases. Run `.\build.ps1 -CheckMods -Core 'D:\ModFixture\BepInEx\core'` with the corresponding mod DLLs under the sibling `plugins` directory. [ProfileChecks.cs](tests/ProfileChecks.cs) lists the exact paths and file hashes. The reference versions were MultiUserChest 0.6.2, Quick Stack Store Sort Trash Restock 1.4.16, Adventure Backpacks 2.4.12, Equipment and Quick Slots 3.2.3 and Better Archery 2.0.5.

These checks exercise selected methods and Harmony patches in isolation. They cannot establish rendering, synchronization between players or compatibility with every version and configuration.

The release DLL has SHA-256 `7B988BF9EB94CBF1F048652E8365B6A9432F85034A503858756FCD261379FB5C`. A different compiler or reference assembly can change the hash.
