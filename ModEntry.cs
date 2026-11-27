using System;

namespace ImprovedAquascanAndSpectrometer;

/// <summary>
/// Improved Aquascan &amp; Spectrometer: overnight composition forecasts, bars,
/// machine/tap targeting and temporary tap samples for the water scanners.
/// </summary>
public sealed class ModEntry : IMod
{
    internal const string ModId = "improved_aquascan_and_spectrometer";

    internal static bool Enabled { get; private set; }

    internal static ModLog Log { get; private set; }

    public void Init(ModManifest manifest)
    {
        Log = new ModLog(manifest);
        try
        {
            Settings.Initialize();
        }
        catch (Exception ex)
        {
            Log.Error("Could not initialize settings: " + ex);
        }
    }

    public void OnEnable()
    {
        if (Enabled)
        {
            return;
        }

        Enabled = true;
        ModHook.OnGameLoadedNormal += ClearSamples;
        ModHook.OnWakingUpLate += ClearSamples;
        Log.Log("Improved Aquascan & Spectrometer enabled.");
    }

    public void OnDisable()
    {
        Enabled = false;
        ModHook.OnGameLoadedNormal -= ClearSamples;
        ModHook.OnWakingUpLate -= ClearSamples;
        Log.Log("Improved Aquascan & Spectrometer disabled.");
    }

    private static void ClearSamples()
    {
        try
        {
            ScannerTargets.ClearSamples();
        }
        catch (Exception ex)
        {
            Log.Warning("Could not clear tap samples: " + ex);
        }
    }
}
