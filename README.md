# sukesuke Mod

A BepInEx 5 plugin by **ksms** for adjusting clothing opacity in CR EditSystem (KCES2) and applying the saved settings in CRC3D3.

## Install

Download the [v0.9.12 ZIP](https://github.com/ksms2026/sukesuke-mod/releases/download/v0.9.12/sukesuke-Mod-v0.9.12.zip) and extract it. With BepInEx 5 already set up, copy the matching DLL into the game's `BepInEx/plugins` folder.

| Game | Plugin |
| --- | --- |
| CR EditSystem (KCES2) | `sukesuke.KCES2.dll` |
| CRC3D3 | `sukesuke.CRC3D3.dll` |

When updating from v0.9.11 or earlier, remove the previous `MODDEV.ClothingOpacity.CREditSystem.dll` or `MODDEV.ClothingOpacity.CRC3D3.dll` from each game's plugins folder before copying in the new DLL. Settings and preset values carry over. Install both plugins to carry settings from KCES2 to CRC3D3.

## Controls

Open an equipped clothing category in KCES2. The panel follows the current clothing selection. Drag the sliders to adjust opacity from 0% to 100%. A value of 100% uses the original rendering settings.

Press **F7** to show or hide the panel. To change the key, edit `ToggleKey` in the `[Controls]` section of `BepInEx/config/moddev.clothingopacity.cfg`. Use `None` to disable the shortcut. Drag the title bar to move the panel.

If a garment has supported color masks, the panel offers separate opacity controls for the corresponding regions. Check **Hide** to remove triangles that overlap the selected region. Triangles that straddle the mask boundary may also be removed.

Save the character preset in KCES2 and use the game's usual export and import workflow. CRC3D3 applies the saved settings when the corresponding garment is equipped. Garment-specific game rules can still remove swimwear when an outer garment is equipped.

## Build from source

Use the .NET SDK and a local reference snapshot for each target. A snapshot must contain the game's `Managed` DLLs, the BepInEx `core` DLLs, and a `target.txt` file containing `CREditSystem` or `CRC3D3` as appropriate.

```powershell
dotnet build projects/ClothingOpacity/CREditSystem/ClothingOpacity.CREditSystem.csproj -c Release "-p:SnapshotRoot=C:/path/to/KCES2-snapshot"
dotnet build projects/ClothingOpacity/CRC3D3/ClothingOpacity.CRC3D3.csproj -c Release "-p:SnapshotRoot=C:/path/to/CRC3D3-snapshot"
```
