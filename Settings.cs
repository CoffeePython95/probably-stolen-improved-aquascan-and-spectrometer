namespace ImprovedAquascanAndSpectrometer;

/// <summary>
/// Mod settings exposed through the game's ModConfig system.
/// </summary>
internal static class Settings
{
    private const string ScannerSection = "Scanners";

    private static ConfigEntry<bool> aquascanForecast;
    private static ConfigEntry<bool> scannerBars;
    private static ConfigEntry<bool> scannerTargets;

    internal static void Initialize()
    {
        ModConfig config = ModHelper.GetConfig(ModEntry.ModId);

        aquascanForecast = config.Define(
            "aquascan_forecast",
            true,
            ScannerSection,
            () => "Scanner overnight forecast",
            () => "When the aquascan or the composition spectrometer is used on water inside a machine, show the projected overnight change of each substance. Green when pollutants decrease or water/mineral increase, red otherwise.");

        scannerBars = config.Define(
            "scanner_bars",
            true,
            ScannerSection,
            () => "Composition bars",
            () => "Show the scanned liquid composition as bars. The part of the bar that changes overnight is coloured green (good) or red (bad), with a length proportional to the projected change. Colours group liquids by type: water, alcohol, chlorine, mineral, ingredients and contaminants.");

        scannerTargets = config.Define(
            "scanner_targets",
            true,
            ScannerSection,
            () => "Better scanner targets",
            () => "Use the aquascan and composition spectrometer on a machine to scan the liquid inside, or on a tap to sample today's tap water. The water scanners can also scan wine bottles.");
    }

    internal static bool AquascanForecast => aquascanForecast == null || aquascanForecast.Value;

    internal static bool ScannerBars => scannerBars == null || scannerBars.Value;

    internal static bool ScannerTargets => scannerTargets == null || scannerTargets.Value;
}
