# Improved Aquascan & Spectrometer

A **Probably Stolen** mod that adds overnight composition forecasts, readable
composition bars, and better scan targets to the water scanners.

## Features

- **Overnight composition forecast** - the aquascan and composition
  spectrometer show how each substance will change overnight. Improvements are
  green; harmful changes are red.
- **Composition bars** - each liquid gets a continuous bar for its current
  share, its projected change, and the remaining space. Bars group liquids by
  type: water, alcohol, chlorine, mineral, ingredients, contaminants, and a
  shared fallback colour. Small values and small changes keep a visible
  minimum so they are not lost to rounding; a substance removed completely is
  drawn as red only, with no remaining part left over.
- **Better scanner targets** - use the aquascan or composition spectrometer on
  a machine to scan the liquid inside, or on a tap to sample today's tap water.
  The water scanners also work on wine bottles.
- **Tap sample UI** - temporary tap samples hide the confront/match actions
  because they do not belong to an inventory.

The list scrolls inside the scanner instead of spilling over the bottom.

## Install (players)

No build tools are needed.

1. Go to the [latest release](../../releases/latest).
2. Download `ImprovedAquascanAndSpectrometer-v<version>.zip`.
3. Extract the `ImprovedAquascanAndSpectrometer` folder from the zip into:

   ```text
   <Steam library>\steamapps\common\Probably Stolen\Mods\
   ```

   The result should look like:

   ```text
   Probably Stolen\Mods\ImprovedAquascanAndSpectrometer\manifest.xml
   Probably Stolen\Mods\ImprovedAquascanAndSpectrometer\ImprovedAquascanAndSpectrometer.dll
   ```

4. Start the game, open **Mods**, trust/enable
   **Improved Aquascan & Spectrometer**, and restart.

The mod targets **Probably Stolen 1.0.1.5**.

## Usage

Use the aquascan or composition spectrometer on a liquid container as usual.
When the liquid is inside a supported machine, the readout adds the projected
overnight change for each substance. The aquascan can also scan the liquid
inside a machine directly, sample a tap, or scan a wine bottle.

## Settings

The game's **Mods** screen shows:

- **Scanner overnight forecast** - show the projected overnight change for each
  substance.
- **Composition bars** - draw the composition as bars with current, predicted,
  and remaining portions.
- **Better scanner targets** - allow scanning machines, taps, and wine bottles.

## Build from source

Requirements:

- Probably Stolen installed locally.
- .NET 8 SDK.

From this folder:

```powershell
.\build.ps1 -GameDir "E:\SteamLibrary\steamapps\common\Probably Stolen"
```

This produces:

```text
dist\ImprovedAquascanAndSpectrometer\                  unpacked mod folder
dist\ImprovedAquascanAndSpectrometer-v1.0.1.zip       release archive
```

To build, package and install directly into the local game:

```powershell
.\build.ps1 -GameDir "E:\SteamLibrary\steamapps\common\Probably Stolen" -Install
```

Then enable/trust the mod in the game's **Mods** screen and restart. Pass
`-GameDir` if the game is installed elsewhere.

The build uses the game's own `Assembly-CSharp.dll`, so it cannot be compiled
on a machine without the game installed.

## License

[MIT](LICENSE)
