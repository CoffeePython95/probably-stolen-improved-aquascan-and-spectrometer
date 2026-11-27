using System;
using HarmonyLib;

namespace ImprovedAquascanAndSpectrometer;

/// <summary>
/// Harmony patches applied automatically by the game's loader.
/// </summary>

// Extend the scanner readout with the overnight forecast and hide the
// confront/match actions for temporary tap samples.
[HarmonyPatch(typeof(WaterScannerUIManager), "RefreshUI", new Type[] { })]
internal static class WaterScannerRefreshPatch
{
    [HarmonyPostfix]
    internal static void Postfix(WaterScannerUIManager __instance)
    {
        PatchGuard.Safe("aquascan forecast", () => WaterScannerForecast.Append(__instance));
        PatchGuard.Safe("aquascan sample actions", () => ScannerTargets.HideSampleActions(__instance));
    }
}

[HarmonyPatch(typeof(ChemScannerUIManager), "RefreshUI", new Type[] { })]
internal static class ChemScannerRefreshPatch
{
    [HarmonyPostfix]
    internal static void Postfix(ChemScannerUIManager __instance)
    {
        PatchGuard.Safe("chem scanner forecast", () => WaterScannerForecast.Append(__instance));
        PatchGuard.Safe("chem scanner sample actions", () => ScannerTargets.HideSampleActions(__instance));
    }
}

// Better scanner targets: machines, taps and wine bottles.
[HarmonyPatch(typeof(AmenitiesItemDirectory), "AquaScan", new Type[] { })]
internal static class AquaScanCreatedPatch
{
    [HarmonyPostfix]
    internal static void Postfix(GameItem __result)
    {
        PatchGuard.Safe("aquascan targets", () => ScannerTargets.AttachAquaScan(__result));
    }
}

[HarmonyPatch(typeof(MedsItemDirectory), "ChemScanner", new Type[] { })]
internal static class ChemScannerCreatedPatch
{
    [HarmonyPostfix]
    internal static void Postfix(GameItem __result)
    {
        PatchGuard.Safe("chem scanner targets", () => ScannerTargets.AttachSpectrometer(__result));
    }
}

[HarmonyPatch(typeof(WineHelper), "InitWineBottle", new Type[] { typeof(GameItem) })]
internal static class WineBottleCreatedPatch
{
    [HarmonyPostfix]
    internal static void Postfix(GameItem item)
    {
        PatchGuard.Safe("wine bottle scanner target", () => ScannerTargets.AttachWineBottle(item));
    }
}

internal static class PatchGuard
{
    internal static void Safe(string context, Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            try
            {
                ModEntry.Log?.Warning("Patch '" + context + "' failed: " + ex);
            }
            catch
            {
                // Never let logging itself throw.
            }
        }
    }
}
