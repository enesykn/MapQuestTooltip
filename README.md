# Map Quest Tooltip

BepInEx 5 plugin for Tainted Grail: The Fall of Avalon (Mono branch). Hovering a quest marker on the map shows the quest's active objectives next to the mouse.

All of the mod's code is in `Plugin.cs`. It makes no network requests, starts no processes and does not modify game files. The only file it creates is its settings file, through BepInEx: `BepInEx/config/MapQuestTooltip.cfg`.

## Build

Requirements:

- Windows
- .NET SDK (the release was built with 10.0.403)
- The game on its Mono branch (version 1.32.009), with BepInEx 5.4.x (x64, Mono) installed. The build references the game's and BepInEx's DLLs, which are not included here.

In PowerShell, from this folder:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Game "C:\path\to\Tainted Grail FoA"
```

This creates `MapQuestTooltip.dll` in the same folder and prints its SHA-256.

## Release 1.2.0

SHA-256 of `MapQuestTooltip.dll`:

```
F19C5827CF334919C872599E72D60B345258C8DC486984815FF896FFF9259E58
```

The build is deterministic, so the same SDK, game and BepInEx versions should give the same hash.
