# Improved Aquascan & Spectrometer

A **Probably Stolen** mod that moves the scanner improvements out of the Forecast
mod into a standalone mod.

## Features

- **Overnight composition forecast** — the aquascan and composition spectrometer
  show how each substance will change overnight, green when improving and red
  otherwise.
- **Composition bars** — the scanner readout can draw the composition as
  three-part bars: current share in the liquid's colour, overnight change in
  green/red, and the remainder in grey. The list scrolls within the scanner
  screen instead of spilling over the bottom.
- **Better scanner targets** — use the aquascan and composition spectrometer on
  a machine to scan the liquid inside, or on a tap to sample today's tap water.
  The water scanners can also scan wine bottles, and temporary tap samples hide
  the confront/match actions.

## Install

1. Copy the `ImprovedAquascanAndSpectrometer` folder from `dist/` into
   `<Probably Stolen>/Mods/`.
2. Enable and trust **Improved Aquascan & Spectrometer** in the game's Mods
   screen.
3. Restart the game.

## Build

```powershell
.\build.ps1 -GameDir "E:\SteamLibrary\steamapps\common\Probably Stolen" -Install
```

## Notes

- Text is hard-coded in English.
- The forecasts mirror the vanilla machine logic.
