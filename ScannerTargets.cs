using System;
using System.Collections.Generic;

namespace ImprovedAquascanAndSpectrometer;

/// <summary>
/// Native equivalents of the Better Scanners conveniences: use the water
/// scanners on a machine (finding the relevant item inside), take a sample from
/// a tap, and allow the water scanners on wine bottles.
/// </summary>
internal static class ScannerTargets
{
    private static readonly Dictionary<string, GameItem> Samples = new Dictionary<string, GameItem>();

    private static bool IsMachine(GameItem item)
    {
        return item != null && item.contentWindow != null && item.IsGameItemType("MACHINE");
    }

    private static bool IsLiquid(GameItem item)
    {
        return item != null && item.IsTag("LIQUID_CONTAINER_TAG");
    }

    private static bool IsChem(GameItem item)
    {
        return item != null
            && (item.IsTag("LIQUID_CONTAINER_TAG") || item.IsTag("CHEM_ITEM_TAG") || item.IsTag("CHEMICAL_PRODUCT_TAG"));
    }

    private static GameItem FindInMachine(GameItem machine, Func<GameItem, bool> accept, Func<GameItem, bool> prefer)
    {
        if (!IsMachine(machine) || accept(machine))
        {
            return null;
        }

        // Do not descend into found items: a container's own contents are not
        // separate scan targets of the machine.
        List<GameItem> items = GraphUtils.FindAllChildrenType<GameItem>(
            machine.contentWindow,
            accept,
            item => false);
        if (prefer != null)
        {
            List<GameItem> preferred = items.FindAll(item => prefer(item));
            if (preferred.Count > 0)
            {
                items = preferred;
            }
        }

        return items.Count == 1 ? items[0] : null;
    }

    private static bool TodayTapPurity(out int purity)
    {
        purity = 0;
        if (PlayerStore.Instance == null || StoreStation.Instance == null)
        {
            return false;
        }

        if (NetworkUpgrade.IsUnlocked("RUSTWATER_TAP"))
        {
            purity = StoreStation.Instance.todayRustwaterPurity;
            return true;
        }

        if (NetworkUpgrade.IsUnlocked("GUTTERFLOW_TAP"))
        {
            purity = StoreStation.Instance.todayGutterflowPurity;
            return true;
        }

        return false;
    }

    private static GameItem TakeSample(GameItem scanner, GameItem faucet)
    {
        if (!WaterHelper.IsFaucet(faucet) || !TodayTapPurity(out int purity))
        {
            return null;
        }

        if (Samples.TryGetValue(scanner.identifier, out GameItem previous))
        {
            previous.Destroy();
        }

        GameItem sample = DirectoryMaster.Item("water_jug", true);
        WaterHelper.AddWater(sample, 1, 9999999, useRange: true, purity, purity);
        sample.name = faucet.name;
        Samples[scanner.identifier] = sample;
        return sample;
    }

    internal static bool IsSample(GameItem item)
    {
        return item != null && Samples.ContainsValue(item);
    }

    /// <summary>
    /// Drops the temporary tap samples; they are not part of any inventory and
    /// must not survive a reload or a new day (the tap purity changes).
    /// </summary>
    internal static void ClearSamples()
    {
        foreach (GameItem sample in Samples.Values)
        {
            if (sample != null)
            {
                sample.Destroy();
            }
        }

        Samples.Clear();
    }

    // --- AquaScan ---

    // Added to the item's existing mayItemTargetItemFunc list. It is OR-reduced
    // with the vanilla check, so returning false here cannot block a target the
    // vanilla scanner already accepts.
    internal static bool AquaScanMayTarget(GameItem scanner, GameItem target)
    {
        if (!Settings.ScannerTargets || !GeneralHelper.IsItemOwned(scanner))
        {
            return false;
        }

        return (WaterHelper.IsFaucet(target) && TodayTapPurity(out _))
            || FindInMachine(target, IsLiquid, null) != null;
    }

    internal static void AquaScanTarget(GameItem scanner, GameItem target)
    {
        if (!Settings.ScannerTargets)
        {
            return;
        }

        if (WaterHelper.IsFaucet(target))
        {
            GameItem sample = TakeSample(scanner, target);
            if (sample != null)
            {
                AudioManager.Instance.Play3("scanner_activate");
                WaterScannerUIManager.Instance.Open(scanner, sample);
            }

            return;
        }

        GameItem container = FindInMachine(target, IsLiquid, null);
        if (container != null)
        {
            AudioManager.Instance.Play3("scanner_activate");
            WaterHelper.SetLastScanResult(container);
            WaterScannerUIManager.Instance.Open(scanner, container);
        }
    }

    internal static void AttachAquaScan(GameItem scanner)
    {
        if (scanner == null)
        {
            return;
        }

        scanner.mayItemTargetItemFunc = (Func<GameItem, GameItem, bool>)Delegate.Combine(
            scanner.mayItemTargetItemFunc,
            new Func<GameItem, GameItem, bool>(AquaScanMayTarget));
        scanner.onItemTargetItemFunc = (Action<GameItem, GameItem>)Delegate.Combine(
            scanner.onItemTargetItemFunc,
            new Action<GameItem, GameItem>(AquaScanTarget));
    }

    // --- Composition spectrometer ---

    internal static bool SpectrometerMayTarget(GameItem scanner, GameItem target)
    {
        if (!Settings.ScannerTargets)
        {
            return false;
        }

        return (WaterHelper.IsFaucet(target) && TodayTapPurity(out _))
            || FindInMachine(target, IsChem, IsLiquid) != null;
    }

    internal static void SpectrometerTarget(GameItem scanner, GameItem target)
    {
        if (!Settings.ScannerTargets)
        {
            return;
        }

        GameItem item;
        if (WaterHelper.IsFaucet(target))
        {
            item = TakeSample(scanner, target);
        }
        else
        {
            item = FindInMachine(target, IsChem, IsLiquid);
        }

        if (item != null)
        {
            ChemScannerUIManager.Instance.Open(scanner, item);
            AudioManager.Instance.Play3("scanner_activate");
        }
    }

    internal static void AttachSpectrometer(GameItem scanner)
    {
        if (scanner == null)
        {
            return;
        }

        scanner.mayThisTargetItemFunc = (Func<GameItem, GameItem, bool>)Delegate.Combine(
            scanner.mayThisTargetItemFunc,
            new Func<GameItem, GameItem, bool>(SpectrometerMayTarget));
        scanner.canThisTargetItemFunc = (Func<GameItem, GameItem, bool>)Delegate.Combine(
            scanner.canThisTargetItemFunc,
            new Func<GameItem, GameItem, bool>(SpectrometerMayTarget));
        scanner.onItemTargetItemFunc = (Action<GameItem, GameItem>)Delegate.Combine(
            scanner.onItemTargetItemFunc,
            new Action<GameItem, GameItem>(SpectrometerTarget));
    }

    // --- Wine bottles ---

    // Wine bottles block item targets they do not accept (their vanilla
    // may/canItemTargetThisFunc returns false for a scanner), so the scanners
    // have to be added to that same OR-reduced list. When the convenience is
    // disabled the vanilla rule stays in place.
    internal static bool AllowScannerOnWineBottle(GameItem source, GameItem bottle)
    {
        if (!Settings.ScannerTargets || source == null || bottle == null)
        {
            return false;
        }

        return string.Equals(source.identifier, "aquascan", StringComparison.Ordinal)
            || string.Equals(source.identifier, "chem_scanner", StringComparison.Ordinal);
    }

    internal static void AttachWineBottle(GameItem bottle)
    {
        if (bottle == null)
        {
            return;
        }

        bottle.mayItemTargetThisFunc = (Func<GameItem, GameItem, bool>)Delegate.Combine(
            bottle.mayItemTargetThisFunc,
            new Func<GameItem, GameItem, bool>(AllowScannerOnWineBottle));
        bottle.canItemTargetThisFunc = (Func<GameItem, GameItem, bool>)Delegate.Combine(
            bottle.canItemTargetThisFunc,
            new Func<GameItem, GameItem, bool>(AllowScannerOnWineBottle));
    }

    // --- Faucet sample UI ---

    // A tap sample is a temporary jug that is not in any inventory, so the
    // confront/match actions must not be offered for it.
    internal static void HideSampleActions(WaterScannerUIManager ui)
    {
        if (ui == null || !IsSample(ui.currentWaterContainer))
        {
            return;
        }

        if (ui.confrontButton != null)
        {
            ui.confrontButton.gameObject.SetActive(false);
        }

        if (ui.matchButton != null)
        {
            ui.matchButton.gameObject.SetActive(false);
        }
    }

    internal static void HideSampleActions(ChemScannerUIManager ui)
    {
        if (ui == null || !IsSample(ui.currentScannedItem))
        {
            return;
        }

        if (ui.confrontButton != null)
        {
            ui.confrontButton.gameObject.SetActive(false);
        }

        if (ui.matchButton != null)
        {
            ui.matchButton.gameObject.SetActive(false);
        }
    }
}
