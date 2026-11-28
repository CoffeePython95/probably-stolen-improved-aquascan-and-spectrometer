using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;

namespace ImprovedAquascanAndSpectrometer;

/// <summary>
/// When the water scanner (aquascan) is used on water inside a hydroponic or a
/// water purifier, the scanner readout is extended in-place: every existing line
/// gets a "-> &lt;new volume&gt; (&lt;new %&gt;)" suffix for the overnight change.
///
/// Volume and percentage are coloured independently. For a hydroponic, green
/// means pollutants decrease or water/mineral increase; for a purifier, only an
/// increase of the water content is marked green.
/// </summary>
internal static class WaterScannerForecast
{
    private const string GreenHex = "6BE675";
    private const string DecreaseHex = "FF5A5A";
    private const double PctEpsilon = 0.000000001;

    private static readonly HashSet<string> PurifierRemovedLast = new HashSet<string> { "mineral", "chemical_contaminant", "heavy_metal" };

    private static string lastDiag;

    internal static void Append(WaterScannerUIManager ui)
    {
        if (ui == null)
        {
            return;
        }

        Append(ui.currentWaterContainer, ui.contaminantTMP);
    }

    /// <summary>
    /// The composition spectrometer (chem scanner) shows the same water readout
    /// as the aquascan when used on a liquid container, so give it the same
    /// overnight forecast.
    /// </summary>
    internal static void Append(ChemScannerUIManager ui)
    {
        if (ui == null)
        {
            return;
        }

        Append(ui.currentScannedItem, ui.contaminantTMP);
    }

    private static void Append(GameItem water, TextMeshProUGUI contaminantTMP)
    {
        if (!Settings.AquascanForecast
            || water == null
            || contaminantTMP == null
            || water.IsTag("CHEM_ITEM_TAG")
            || !water.IsTag("LIQUID_CONTAINER_TAG")
            || WaterHelper.IsEmpty(water))
        {
            ScannerBars.Hide(contaminantTMP);
            return;
        }

        try
        {
            GameItem machine = FindMachine(water);
            Dictionary<string, long> before = ReadParts(water);
            Dictionary<string, long> after = machine != null
                ? Simulate(machine, water, before)
                : new Dictionary<string, long>(before);

            LogDiagnostics(water, machine, before, after);

            if (Settings.ScannerBars)
            {
                ScannerBars.Render(contaminantTMP, before, after, machine);
            }
            else
            {
                ScannerBars.Hide(contaminantTMP);
                RebuildText(contaminantTMP, before, after, machine);
            }
        }
        catch (Exception ex)
        {
            ModEntry.Log.Warning("Aquascan overnight forecast failed: " + ex);
        }
    }

    /// <summary>
    /// Diagnostic: logs the captured composition (and the machine it was found
    /// in) once per distinct scan, so missing liquids can be investigated from
    /// the player log.
    /// </summary>
    private static void LogDiagnostics(GameItem water, GameItem machine, Dictionary<string, long> before, Dictionary<string, long> after)
    {
        try
        {
            List<string> parts = new List<string>();
            foreach (KeyValuePair<string, long> pair in before)
            {
                if (pair.Value > 0)
                {
                    parts.Add(pair.Key + "=" + pair.Value);
                }
            }

            string key = (water != null ? water.identifier : "?") + "|" +
                         (machine != null ? machine.identifier : "-") + "|" +
                         string.Join(",", parts.ToArray());
            if (key == lastDiag)
            {
                return;
            }

            lastDiag = key;
            ModEntry.Log.Log("[scanner] " + key);
        }
        catch
        {
            // Diagnostics must never break the scanner.
        }
    }

    /// <summary>Finds the hydroponic, purifier or aquaculture (RAS) the scanned water sits in, if any.</summary>
    private static GameItem FindMachine(GameItem water)
    {
        GameItem parent = water?.parentInventory?.GetParentItem();
        while (parent != null)
        {
            if (parent.IsTag("HYDROPONIC_MACHINE_TAG")
                || parent.IsTag("RAS_TAG")
                || parent.IsGameItemType("MACHINE")
                || string.Equals(parent.identifier, "water_purifier", StringComparison.Ordinal))
            {
                return parent;
            }

            parent = parent.parentInventory?.GetParentItem();
        }

        return null;
    }

    private static bool IsHydroponic(GameItem machine)
    {
        return machine != null && machine.IsTag("HYDROPONIC_MACHINE_TAG");
    }

    private static bool IsRas(GameItem machine)
    {
        return machine != null && machine.IsTag("RAS_TAG");
    }

    /// <summary>Finds the aquaculture (RAS) machine a water tank sits in, if any.</summary>
    internal static GameItem FindRas(GameItem water)
    {
        GameItem parent = water?.parentInventory?.GetParentItem();
        while (parent != null)
        {
            if (parent.IsTag("RAS_TAG"))
            {
                return parent;
            }

            parent = parent.parentInventory?.GetParentItem();
        }

        return null;
    }

    private static Dictionary<string, long> ReadParts(GameItem water)
    {
        Dictionary<string, long> parts = new Dictionary<string, long>();
        foreach (Liquid liquid in Liquid.Liquids)
        {
            parts[liquid.identifier] = water.GetTagReadonly(liquid.currentPart).GetInt();
        }

        return parts;
    }

    private static long Total(Dictionary<string, long> parts)
    {
        long total = 0;
        foreach (KeyValuePair<string, long> pair in parts)
        {
            total += pair.Value;
        }

        return total;
    }

    private static Dictionary<string, long> Simulate(GameItem machine, GameItem water, Dictionary<string, long> before)
    {
        if (IsHydroponic(machine))
        {
            return SimulateHydroponic(machine, water, before);
        }

        if (IsRas(machine))
        {
            return SimulateRas(machine, water, before);
        }

        if (string.Equals(machine.identifier, "water_purifier", StringComparison.Ordinal))
        {
            return SimulatePurifier(machine, water, before);
        }

        if (string.Equals(machine.identifier, "evaporator", StringComparison.Ordinal))
        {
            return SimulateEvaporator(machine, water, before);
        }

        // Any other machine: no modelled overnight change.
        return new Dictionary<string, long>(before);
    }

    // Mirrors MachineEvaporator.onCycleEndSlotItemFunc: up to 300 mL (scaled by
    // performance) of evaporative liquids are removed proportionally, and a
    // quality-sized share is recovered into the distillate container (only
    // alcohol with the solvent-recovery module).
    private static Dictionary<string, long> SimulateEvaporator(GameItem evaporator, GameItem water, Dictionary<string, long> before)
    {
        Dictionary<string, long> parts = new Dictionary<string, long>(before);
        if (!MachineHelper.CanPower(evaporator))
        {
            return parts;
        }

        GameSlotInventory inputSlot = MachineHelper.GetBodyStorage(evaporator, 2) as GameSlotInventory;
        GameSlotInventory distillateSlot = MachineHelper.GetBodyStorage(evaporator, 3) as GameSlotInventory;
        GameItem input = inputSlot?.childItem;
        if (input == null)
        {
            return parts;
        }

        bool isDistillate = distillateSlot != null && distillateSlot.childItem == water;
        Dictionary<string, long> inputParts = isDistillate ? ReadParts(input) : parts;

        int perf = MachineryHelper.GetCurrentPerformanceBonus(evaporator);
        int quality = Math.Clamp(MachineryHelper.GetCurrentQualityBonus(evaporator), 0, 100);
        bool solventOnly = HasSolventRecoveryModule(evaporator);

        float multiplier = 1f + perf / 100f;
        if (multiplier < 0f)
        {
            multiplier = 0f;
        }

        long amount = (long)Math.Round(300000 * (double)multiplier);

        long evaporativeTotal = 0;
        int remaining = 0;
        foreach (Liquid liquid in Liquid.Liquids)
        {
            if (!liquid.isEvaporative)
            {
                continue;
            }

            long a = inputParts[liquid.identifier];
            evaporativeTotal += a;
            if (a > 0)
            {
                remaining++;
            }
        }

        if (evaporativeTotal <= 0)
        {
            return parts;
        }

        if (amount > evaporativeTotal)
        {
            amount = evaporativeTotal;
        }

        long removedSoFar = 0;
        foreach (Liquid liquid in Liquid.Liquids)
        {
            if (!liquid.isEvaporative)
            {
                continue;
            }

            long a = inputParts[liquid.identifier];
            if (a <= 0)
            {
                continue;
            }

            remaining--;
            long removed = remaining == 0 ? amount - removedSoFar : amount * a / evaporativeTotal;
            removed = Math.Clamp(removed, 0L, a);
            removedSoFar += removed;

            if (isDistillate)
            {
                long recovered = (long)Math.Round(removed * (quality / 100.0));
                if (solventOnly && !liquid.IsLiquid("alcohol"))
                {
                    recovered = 0;
                }

                if (recovered > 0)
                {
                    parts[liquid.identifier] += recovered;
                }
            }
            else
            {
                parts[liquid.identifier] = a - removed;
            }
        }

        return parts;
    }

    private static bool HasSolventRecoveryModule(GameItem evaporator)
    {
        foreach (GameItem module in MachineHelper.GetModules(evaporator))
        {
            if (module != null && string.Equals(module.identifier, "evaporator_module_solvent_recovery", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    // Mirrors HydroponicHelper.ContinueGrowing for a single night: mineral
    // uptake (per processing tick), then water consumption, then the plant's
    // purifying/polluting grow-tick traits.
    private static Dictionary<string, long> SimulateHydroponic(GameItem hydro, GameItem water, Dictionary<string, long> before)
    {
        Dictionary<string, long> parts = new Dictionary<string, long>(before);

        GameItem seed = MachineHydroponic.GetInputSlot(hydro)?.childItem;
        if (seed == null)
        {
            return parts;
        }

        int speed = hydro.GetTagReadonly("CURRENT_PROCESSING_SPEED_TAG").GetInt();
        int mineralUse = HydroponicHelper.GetMineralUseRate(seed);
        int waterUseMl = HydroponicHelper.GetWaterUsePerCycle(seed);

        bool canGrow = MachineHelper.CanPower(hydro) && WaterHelper.GetCurrentCapacityML(water) >= waterUseMl;
        if (!canGrow)
        {
            return parts;
        }

        // 1. Mineral uptake, once per processing tick.
        long mineral = parts["mineral"];
        parts["mineral"] = Math.Max(0L, mineral - (long)mineralUse * speed);

        // 2. Water consumption, removed proportionally from every liquid.
        long total = Total(parts);
        long remove = (long)waterUseMl * 1000L;
        if (total <= remove)
        {
            foreach (string key in new List<string>(parts.Keys))
            {
                parts[key] = 0L;
            }
        }
        else
        {
            foreach (string key in new List<string>(parts.Keys))
            {
                parts[key] = parts[key] * (total - remove) / total;
            }
        }

        // 3/4. Purifying / polluting traits run once per night.
        int purifyRank = PlantGeneticsHelper.GetTraitRank(seed, "purifying");
        int polluteRank = PlantGeneticsHelper.GetTraitRank(seed, "polluting");
        if (purifyRank > 0)
        {
            ApplyPurify(parts, purifyRank);
        }

        if (polluteRank > 0)
        {
            ApplyPollute(parts, polluteRank);
        }

        return parts;
    }

    private static void ApplyPurify(Dictionary<string, long> parts, int rank)
    {
        float share = Mathf.Min(0.95f, 0.1f * PlantGeneticsHelper.RankScale(rank));
        long water = parts["water"];
        long removedTotal = 0;

        foreach (Liquid liquid in Liquid.Liquids)
        {
            if (liquid.identifier == "mineral" || !liquid.canBeRemovedByPurifier || liquid.basePurifierRemoveAmount <= 0)
            {
                continue;
            }

            long amount = parts[liquid.identifier];
            if (amount <= 0)
            {
                continue;
            }

            long toRemove = Math.Max(1000L, (long)Mathf.RoundToInt(amount * share));
            int minPercentage = liquid.baseMaxPurityFromMachine / Math.Max(1, rank);
            long floor = water * minPercentage / 10000L;
            long removed = amount <= floor ? 0L : Math.Min(toRemove, amount - floor);

            if (removed > 0)
            {
                parts[liquid.identifier] = amount - removed;
                removedTotal += removed;
            }
        }

        if (removedTotal > 0)
        {
            parts["water"] = water + removedTotal;
        }
    }

    private static void ApplyPollute(Dictionary<string, long> parts, int rank)
    {
        float share = 0.001f * PlantGeneticsHelper.RankScale(rank);
        long water = parts["water"];
        long num = (long)Mathf.RoundToInt(water * share);
        if (num <= 0)
        {
            return;
        }

        long moved = 0;
        long organic = Math.Min((long)(num * 0.5f), water - moved);
        moved += organic;
        long microbe = Math.Min((long)(num * 0.35f), water - moved);
        moved += microbe;
        long physical = Math.Min((long)(num * 0.15f), water - moved);
        moved += physical;

        if (moved <= 0)
        {
            return;
        }

        parts["water"] = water - moved;
        parts["organic_waste"] += organic;
        parts["microbe"] += microbe;
        parts["physical_contaminant"] += physical;
    }

    // Mirrors MachinePurifier.PurifyContainer / RemoveLargestFirst: contaminants
    // are removed (largest first, with mineral/chemical/heavy-metal last) and the
    // removed volume is converted to water.
    private static Dictionary<string, long> SimulatePurifier(GameItem machine, GameItem water, Dictionary<string, long> before)
    {
        Dictionary<string, long> parts = new Dictionary<string, long>(before);
        long totalVolume = Total(parts);
        long waterAmt = parts["water"];
        if (totalVolume <= 0 || waterAmt <= 0 || !MachineHelper.CanPower(machine))
        {
            return parts;
        }

        int perf = MachineryHelper.GetCurrentPerformanceBonus(machine);
        int quality = MachineryHelper.GetCurrentQualityBonus(machine);
        int purity = WaterHelper.GetWaterPurity(water);

        double dirtBonus = MachinePurifier.GetDirtBonus(purity);
        dirtBonus += (double)perf / 100.0;
        if (dirtBonus < 0.0)
        {
            dirtBonus = 0.0;
        }

        dirtBonus *= 1.25;
        long budget = (long)(((long)Math.Min(totalVolume, 10000000L) * 3L / 1000L + 25000L) * dirtBonus);
        int cap = MachinePurifier.GetMaxPurityCap(quality);

        long targetContaminants = totalVolume * (10000 - cap) / 10000L;
        long budgetLeft = Math.Min(budget, totalVolume - waterAmt - targetContaminants);
        if (budgetLeft <= 0)
        {
            return parts;
        }

        List<Liquid> removable = Liquid.Liquids
            .Where((Liquid l) => l.identifier != "water" && l.canBeRemovedByPurifier && parts[l.identifier] > 0)
            .OrderBy((Liquid l) => (PurifierRemovedLast.Contains(l.identifier) ? 1000000 : 0) - l.particleSize)
            .ToList();

        long removed = 0L;
        foreach (Liquid liquid in removable)
        {
            if (budgetLeft <= 0)
            {
                break;
            }

            long amount = parts[liquid.identifier];
            long toRemove = Math.Min(amount, budgetLeft);
            parts[liquid.identifier] = amount - toRemove;
            removed += toRemove;
            budgetLeft -= toRemove;
        }

        parts["water"] = waterAmt + removed;
        return parts;
    }

    // Mirrors AquacultureHelper.TickTank's water changes: fish convert water to
    // organic waste, remediation fish clean specific contaminants, and installed
    // filters (when powered) strip contaminants back into water.
    private static Dictionary<string, long> SimulateRas(GameItem ras, GameItem water, Dictionary<string, long> before)
    {
        Dictionary<string, long> parts = new Dictionary<string, long>(before);
        GameGridInventory tankGrid = MachineRAS.GetTankGrid(ras);
        if (tankGrid == null)
        {
            return parts;
        }

        bool isPowered = MachineHelper.CanPower(ras);

        // 1. Waste production, always (fish -> organic_waste).
        float wasteMl = 0f;
        foreach (GameItem fish in tankGrid.childItems)
        {
            if (!AquacultureHelper.IsFish(fish) && !AquacultureHelper.IsGroup(fish))
            {
                continue;
            }

            FishSpecies species = AquacultureHelper.GetSpecies(fish);
            if (species != null)
            {
                wasteMl += (float)AquacultureHelper.GetWeightGrams(fish) / 100f * species.wasteMlPer100gPerNight;
            }
        }

        AddRasWaste(parts, wasteMl);

        // 2. Remediation, always (fish -> clean heavy metal / chemical / physical).
        float remediationMl = 0f;
        foreach (GameItem fish in tankGrid.childItems)
        {
            if (!AquacultureHelper.IsFish(fish) || AquacultureHelper.IsDead(fish))
            {
                continue;
            }

            FishSpecies species = AquacultureHelper.GetSpecies(fish);
            if (species != null && species.remediationMlPer100gPerNight > 0f)
            {
                remediationMl += (float)AquacultureHelper.GetWeightGrams(fish) / 100f * species.remediationMlPer100gPerNight;
            }
        }

        if (remediationMl > 0f)
        {
            ApplyRasRemediation(parts, remediationMl);
        }

        // 3. Filters, only when powered.
        if (isPowered)
        {
            foreach (GameItem filter in GetInstalledFilters(ras))
            {
                ApplyRasFilter(parts, filter);
            }
        }

        return parts;
    }

    private static void AddRasWaste(Dictionary<string, long> parts, float wasteMl)
    {
        long num = (long)Mathf.RoundToInt(wasteMl * 1000f);
        if (num <= 0)
        {
            return;
        }

        long water = parts["water"];
        long converted = Math.Min(water, num);
        if (converted > 0)
        {
            parts["water"] = water - converted;
            parts["organic_waste"] += converted;
        }

        long remaining = num - converted;
        if (remaining > 0)
        {
            parts["organic_waste"] += remaining;
        }
    }

    private static void ApplyRasRemediation(Dictionary<string, long> parts, float ml)
    {
        long num = (long)Mathf.RoundToInt(ml * 1000f);
        if (num <= 0)
        {
            return;
        }

        long removedTotal = 0L;
        foreach (string id in AquacultureHelper.REMEDIATED_LIQUIDS)
        {
            Liquid liquid = Liquid.GetLiquidFromId(id);
            if (liquid == null)
            {
                continue;
            }

            long amount = parts[id];
            if (amount <= 0)
            {
                continue;
            }

            long floor = parts["water"] * liquid.GetMaxPurityFromMachine(1.0) / 10000L;
            long removed = amount > floor ? Math.Min(amount - floor, num) : 0L;
            if (removed > 0)
            {
                parts[id] = amount - removed;
                removedTotal += removed;
            }
        }

        if (removedTotal > 0)
        {
            parts["water"] += removedTotal;
        }
    }

    private static void ApplyRasFilter(Dictionary<string, long> parts, GameItem filter)
    {
        foreach (Liquid liquid in Liquid.Liquids)
        {
            if (liquid.identifier == "water")
            {
                continue;
            }

            long amount = parts[liquid.identifier];
            if (amount <= 0)
            {
                continue;
            }

            if (filter.identifier == "uv_filter")
            {
                if (liquid.identifier == "microbe")
                {
                    parts["water"] += amount;
                    parts[liquid.identifier] = 0L;
                }

                continue;
            }

            if (liquid.identifier == "microbe")
            {
                continue;
            }

            int filterSize = filter.GetTagReadonly("FILTER_SIZE_TAG").GetInt();
            if (filterSize > liquid.particleSize)
            {
                continue;
            }

            long floor = (long)(amount * liquid.filterMinimumPurity);
            long removed = amount > floor ? amount - floor : 0L;
            if (removed > 0)
            {
                parts[liquid.identifier] = amount - removed;
                parts["water"] += removed;
            }
        }
    }

    private static List<GameItem> GetInstalledFilters(GameItem ras)
    {
        List<GameItem> filters = new List<GameItem>();
        GridPixelElement grid = MachineRAS.GetFilterGrid(ras);
        if (grid == null || grid.children == null)
        {
            return filters;
        }

        foreach (GraphNodeStorage child in grid.children)
        {
            if (child is GameSlotInventory slot && slot.childItem != null && slot.childItem.IsTag("WATER_FILTER"))
            {
                filters.Add(slot.childItem);
            }
        }

        return filters;
    }

    private const int MaxProjectionNights = 60;

    private sealed class FishProjection
    {
        public FishSpecies Species;
        public int Age;
        public bool ProducesWaste;
        public bool Remediates;
    }

    // Replicates AquacultureHelper.GetWeightAtAge (private) so the forecast can
    // project fish growth from age alone.
    private static int ProjectWeightAtAge(FishSpecies species, int age)
    {
        int stage = (int)species.GetStage(age);
        int[] weights = species.stageWeightGrams;
        int[] startDays = species.stageStartDays;
        if (stage >= weights.Length - 1)
        {
            return weights[stage];
        }

        int span = startDays[stage + 1] - startDays[stage];
        if (span <= 0)
        {
            return weights[stage];
        }

        float t = Mathf.Clamp01((float)(age - startDays[stage]) / span);
        return Mathf.RoundToInt(Mathf.Lerp(weights[stage], weights[stage + 1], t));
    }

    // Projects how many nights until the RAS water reaches the next (better)
    // purity stage, accounting for fish growth and accumulating water changes.
    private static string ProjectNextPurityStage(GameItem ras, Dictionary<string, long> before)
    {
        long total = Total(before);
        int currentPurity = total > 0 ? (int)(before["water"] * 10000L / total) : 0;
        int currentIndex = WaterFeatureHelper.GetPurityArrayIndex(currentPurity);
        if (currentIndex <= 0)
        {
            return null;  // already at the best stage
        }

        int nextThreshold = WaterFeatureHelper.WATER_PURITIES[currentIndex - 1];
        string nextName = WaterFeatureHelper.GetWaterDisplayName(nextThreshold);

        List<FishProjection> fish = new List<FishProjection>();
        GameGridInventory tankGrid = MachineRAS.GetTankGrid(ras);
        if (tankGrid != null)
        {
            foreach (GameItem item in tankGrid.childItems)
            {
                FishSpecies species = AquacultureHelper.GetSpecies(item);
                if (species == null)
                {
                    continue;
                }

                bool waste = AquacultureHelper.IsFish(item) || AquacultureHelper.IsGroup(item);
                bool remediate = AquacultureHelper.IsFish(item) && !AquacultureHelper.IsDead(item) && species.remediationMlPer100gPerNight > 0f;
                if (!waste && !remediate)
                {
                    continue;
                }

                fish.Add(new FishProjection
                {
                    Species = species,
                    Age = item.GetTagReadonly("FISH_AGE_TAG").GetInt(),
                    ProducesWaste = waste,
                    Remediates = remediate
                });
            }
        }

        List<GameItem> filters = GetInstalledFilters(ras);
        bool isPowered = MachineHelper.CanPower(ras);

        Dictionary<string, long> parts = new Dictionary<string, long>(before);
        for (int night = 1; night <= MaxProjectionNights; night++)
        {
            float wasteMl = 0f;
            float remediationMl = 0f;
            foreach (FishProjection f in fish)
            {
                int weight = ProjectWeightAtAge(f.Species, f.Age);
                if (f.ProducesWaste)
                {
                    wasteMl += (float)weight / 100f * f.Species.wasteMlPer100gPerNight;
                }

                if (f.Remediates)
                {
                    remediationMl += (float)weight / 100f * f.Species.remediationMlPer100gPerNight;
                }
            }

            AddRasWaste(parts, wasteMl);
            if (remediationMl > 0f)
            {
                ApplyRasRemediation(parts, remediationMl);
            }

            if (isPowered)
            {
                foreach (GameItem filter in filters)
                {
                    ApplyRasFilter(parts, filter);
                }
            }

            long nightTotal = Total(parts);
            int purity = nightTotal > 0 ? (int)(parts["water"] * 10000L / nightTotal) : 0;
            if (purity >= nextThreshold)
            {
                return "Next purity stage (" + nextName + ") in " + night + " night" + (night == 1 ? "" : "s");
            }

            foreach (FishProjection f in fish)
            {
                f.Age++;
            }
        }

        return "Purity declining (won't reach next stage)";
    }

    private static void RebuildText(TextMeshProUGUI contaminantTMP, Dictionary<string, long> before, Dictionary<string, long> after, GameItem machine)
    {
        long beforeTotal = Total(before);
        long afterTotal = Total(after);

        // If nothing changed overnight, keep the vanilla readout untouched.
        bool anyChange = false;
        foreach (KeyValuePair<string, long> pair in before)
        {
            long a;
            after.TryGetValue(pair.Key, out a);
            if (a != pair.Value)
            {
                anyChange = true;
                break;
            }
        }

        if (!anyChange)
        {
            return;
        }

        long removedUl = 0;
        foreach (KeyValuePair<string, long> pair in before)
        {
            if (pair.Key == "water")
            {
                continue;
            }

            long a;
            after.TryGetValue(pair.Key, out a);
            if (a < pair.Value)
            {
                removedUl += pair.Value - a;
            }
        }

        double beforeWaterPct = beforeTotal > 0 ? (double)before["water"] * 100.0 / beforeTotal : 0.0;
        double afterWaterPct = afterTotal > 0 ? (double)after["water"] * 100.0 / afterTotal : 0.0;
        double waterGrowth = afterWaterPct - beforeWaterPct;

        contaminantTMP.text = "";
        foreach (Liquid liquid in Liquid.Liquids)
        {
            long beforeAmount;
            long afterAmount;
            before.TryGetValue(liquid.identifier, out beforeAmount);
            after.TryGetValue(liquid.identifier, out afterAmount);

            if (beforeAmount <= 0 && afterAmount <= 0)
            {
                continue;
            }

            double beforePct = beforeTotal > 0 ? (double)beforeAmount * 100.0 / beforeTotal : 0.0;
            double afterPct = afterTotal > 0 ? (double)afterAmount * 100.0 / afterTotal : 0.0;

            bool volumeChanged = afterAmount != beforeAmount;
            bool pctChanged = Math.Abs(afterPct - beforePct) > PctEpsilon;

            string beforeVolume = WaterScannerUIManager.FormatAmount((int)beforeAmount);
            contaminantTMP.text += liquid.displayName + ": " + beforeVolume + " (" + FormatPct(beforePct) + "%)\n";

            string indent = new string(' ', liquid.displayName.Length + 2);
            string afterVolume = WaterScannerUIManager.FormatAmount((int)afterAmount);
            string afterVolumeText = volumeChanged
                ? Colorize(afterVolume, DirectionColor(machine, liquid.identifier, beforeAmount, afterAmount))
                : afterVolume;
            string afterPctText = pctChanged
                ? Colorize(FormatPct(afterPct) + "%", DirectionColor(machine, liquid.identifier, beforePct, afterPct))
                : FormatPct(afterPct) + "%";

            contaminantTMP.text += indent + afterVolumeText + " (" + afterPctText + ")\n";
        }

        string removedText = WaterScannerUIManager.FormatAmount((int)removedUl);
        string waterGrowthText = (waterGrowth >= 0 ? "+" : "") + waterGrowth.ToString("F2") + "%";
        contaminantTMP.text += "\nSummary: removes " + removedText + " of contaminants\n";
        contaminantTMP.text += "         water content " + waterGrowthText + "\n";

        if (IsRas(machine))
        {
            string stageText = ProjectNextPurityStage(machine, before);
            if (stageText != null)
            {
                contaminantTMP.text += "\n" + stageText + "\n";
            }
        }
    }

    private static string FormatPct(double pct)
    {
        string text = pct.ToString("F2");
        if (pct > 0.0 && pct.ToString("F2", CultureInfo.InvariantCulture) == "0.00")
        {
            text = "~" + text;
        }

        return text;
    }

    private static string Colorize(string text, string hex)
    {
        if (hex == null)
        {
            return text;
        }

        return "<color=#" + hex + ">" + text + "</color>";
    }

    /// <summary>
    /// Whether an increase of the given liquid is beneficial for the machine.
    /// For a hydroponic, water/mineral increase is good; for a purifier or
    /// aquaculture system, water increase is good and contaminant increase is
    /// bad.
    /// </summary>
    internal static bool IsIncreaseGood(GameItem machine, string id)
    {
        if (IsHydroponic(machine))
        {
            return id == "water" || id == "mineral";
        }

        return id == "water";
    }

    /// <summary>
    /// Returns the colour for a value's change direction (only called when the
    /// value actually changed). For a hydroponic, water/mineral increase and
    /// pollutant decrease are good; for a purifier, water increase and
    /// contaminant (non-water) decrease are good.
    /// </summary>
    private static string DirectionColor(GameItem machine, string id, double before, double after)
    {
        bool good = (after > before) == IsIncreaseGood(machine, id);
        return good ? GreenHex : DecreaseHex;
    }
}
