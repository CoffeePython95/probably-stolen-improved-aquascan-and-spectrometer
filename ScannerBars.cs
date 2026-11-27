using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ImprovedAquascanAndSpectrometer;

/// <summary>
/// Renders the scanned liquid composition as text blocks inside the scanner's
/// contaminantTMP: one aligned line with name, amounts and percentages, then a
/// bar that fills the same width. The bar is the current share in the liquid
/// colour, the projected change in green (increase) or red (decrease), and the
/// remainder in grey. Widths are measured from the TMP font so the bar and the
/// right-aligned values share the same right edge.
/// </summary>
internal static class ScannerBars
{
    private const string WaterHex = "75B6B3";
    private const string PollutantHex = "D99079";
    private const string IngredientHex = "AD93C1";
    private const string OtherHex = "C9BF9A";
    private const string GoodHex = "6BE675";
    private const string BadHex = "FF5A5A";
    private const string GreyHex = "45404F";

    private const float TextFontSize = 11f;
    private const float BarFontSize = 15f;
    private const float ExtraWidth = 10f;

    private sealed class ScrollState
    {
        public TextMeshProUGUI Text;
        public float OriginalFontSize;
        public Vector2 OriginalSize;
        public bool OriginalAutoSize;
        public RectTransform Viewport;
        public ScrollRect Scroll;
        public Scrollbar Scrollbar;
        public bool Ready;
    }

    private static readonly Dictionary<TextMeshProUGUI, ScrollState> scrollStates = new Dictionary<TextMeshProUGUI, ScrollState>();
    private static readonly Dictionary<string, float> widthCache = new Dictionary<string, float>();
    private static string lastBuilt;

    private static float MeasureWidth(TextMeshProUGUI contaminantTMP, string content)
    {
        if (widthCache.TryGetValue(content, out float cached))
        {
            return cached;
        }

        if (widthCache.Count > 512)
        {
            widthCache.Clear();
        }

        float width = contaminantTMP.GetPreferredValues(content).x;
        widthCache[content] = width;
        return width;
    }

    internal static void Render(TextMeshProUGUI contaminantTMP, Dictionary<string, long> before, Dictionary<string, long> after, GameItem machine)
    {
        if (contaminantTMP == null)
        {
            return;
        }

        if (!contaminantTMP.enabled)
        {
            contaminantTMP.enabled = true;
        }

        contaminantTMP.alignment = TextAlignmentOptions.TopLeft;

        if (!scrollStates.TryGetValue(contaminantTMP, out ScrollState state))
        {
            state = new ScrollState
            {
                Text = contaminantTMP,
                OriginalFontSize = contaminantTMP.fontSize,
                OriginalSize = contaminantTMP.rectTransform.sizeDelta,
                OriginalAutoSize = contaminantTMP.enableAutoSizing
            };
            scrollStates[contaminantTMP] = state;
        }

        // Keep a fixed readable size; with scrolling enabled the content must not
        // be auto-shrunk to fit the box.
        contaminantTMP.enableAutoSizing = false;
        contaminantTMP.fontSize = TextFontSize;

        RectTransform rectTransform = contaminantTMP.rectTransform;
        if (!state.Ready && rectTransform.sizeDelta.x <= state.OriginalSize.x)
        {
            rectTransform.sizeDelta = new Vector2(state.OriginalSize.x + ExtraWidth, state.OriginalSize.y);
        }

        EnsureScroll(state);

        float lineWidth = ContentWidth(state);
        if (lineWidth <= 1f)
        {
            lineWidth = 260f;
        }

        string built = Build(contaminantTMP, before, after, lineWidth);
        Vector2 scrollPosition = contaminantTMP.rectTransform.anchoredPosition;
        contaminantTMP.text = built;
        SizeContent(state);
        contaminantTMP.rectTransform.anchoredPosition = scrollPosition;

        if (built != lastBuilt)
        {
            lastBuilt = built;
            ModEntry.Log.Log("[scanner-bars]\n" + built);
        }
    }

    internal static void Hide(TextMeshProUGUI contaminantTMP)
    {
        if (contaminantTMP == null || !scrollStates.TryGetValue(contaminantTMP, out ScrollState state))
        {
            return;
        }

        contaminantTMP.fontSize = state.OriginalFontSize;
        contaminantTMP.enableAutoSizing = state.OriginalAutoSize;
        contaminantTMP.rectTransform.sizeDelta = state.OriginalSize;

        if (state.Ready)
        {
            SizeContent(state);
        }
    }

    private static float ContentWidth(ScrollState state)
    {
        if (state.Ready && state.Viewport != null)
        {
            return Mathf.Max(40f, state.Viewport.rect.width - 8f);
        }

        return state.Text.rectTransform.rect.width;
    }

    private static void SizeContent(ScrollState state)
    {
        if (!state.Ready || state.Viewport == null || state.Text == null)
        {
            return;
        }

        float width = ContentWidth(state);
        float height = Mathf.Max(state.Viewport.rect.height, state.Text.preferredHeight + 4f);
        state.Text.rectTransform.sizeDelta = new Vector2(width, height);
    }

    private static void EnsureScroll(ScrollState state)
    {
        if (state.Ready)
        {
            return;
        }

        TextMeshProUGUI contaminantTMP = state.Text;
        RectTransform content = contaminantTMP.rectTransform;
        Transform parent = content.parent;
        int sibling = content.GetSiblingIndex();

        GameObject viewportObject = new GameObject("ForecastScroll", typeof(RectTransform));
        viewportObject.layer = contaminantTMP.gameObject.layer;
        state.Viewport = (RectTransform)viewportObject.transform;
        state.Viewport.SetParent(parent, false);
        state.Viewport.SetSiblingIndex(sibling);
        state.Viewport.anchorMin = content.anchorMin;
        state.Viewport.anchorMax = content.anchorMax;
        state.Viewport.pivot = content.pivot;
        state.Viewport.anchoredPosition = content.anchoredPosition;
        state.Viewport.sizeDelta = content.sizeDelta;
        viewportObject.AddComponent<RectMask2D>();

        content.SetParent(state.Viewport, false);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(0f, 1f);
        content.pivot = new Vector2(0f, 1f);
        content.anchoredPosition = Vector2.zero;

        state.Scroll = viewportObject.AddComponent<ScrollRect>();
        state.Scroll.viewport = state.Viewport;
        state.Scroll.content = content;
        state.Scroll.horizontal = false;
        state.Scroll.vertical = true;
        state.Scroll.movementType = ScrollRect.MovementType.Clamped;
        state.Scroll.scrollSensitivity = 18f;

        CreateScrollbar(state);

        state.Ready = true;
    }

    private static void CreateScrollbar(ScrollState state)
    {
        TextMeshProUGUI contaminantTMP = state.Text;
        GameObject trackObject = new GameObject("ForecastScrollbar", typeof(RectTransform));
        trackObject.layer = contaminantTMP.gameObject.layer;
        RectTransform trackRect = (RectTransform)trackObject.transform;
        trackRect.SetParent(state.Viewport, false);
        trackRect.anchorMin = new Vector2(1f, 0f);
        trackRect.anchorMax = new Vector2(1f, 1f);
        trackRect.pivot = new Vector2(1f, 0.5f);
        trackRect.anchoredPosition = Vector2.zero;
        trackRect.sizeDelta = new Vector2(6f, 0f);

        Image track = trackObject.AddComponent<Image>();
        track.color = new Color32(60, 58, 72, 255);
        track.raycastTarget = true;

        GameObject handleObject = new GameObject("Handle", typeof(RectTransform));
        handleObject.layer = contaminantTMP.gameObject.layer;
        RectTransform handleRect = (RectTransform)handleObject.transform;
        handleRect.SetParent(trackRect, false);
        handleRect.anchorMin = Vector2.zero;
        handleRect.anchorMax = Vector2.one;
        handleRect.offsetMin = Vector2.zero;
        handleRect.offsetMax = Vector2.zero;

        Image handle = handleObject.AddComponent<Image>();
        handle.color = new Color32(150, 148, 168, 255);
        handle.raycastTarget = true;

        state.Scrollbar = trackObject.AddComponent<Scrollbar>();
        state.Scrollbar.handleRect = handleRect;
        state.Scrollbar.targetGraphic = handle;
        state.Scrollbar.direction = Scrollbar.Direction.BottomToTop;
        state.Scrollbar.size = 0.5f;

        state.Scroll.verticalScrollbar = state.Scrollbar;
        state.Scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        state.Scroll.verticalScrollbarSpacing = 0f;
    }

    private sealed class RowData
    {
        public string Identifier;
        public string Name;
        public string Amount;
        public string Percent;
        public double BeforePct;
        public double AfterPct;
        public bool Changed;
        public bool Increase;
    }

    private static string Build(TextMeshProUGUI contaminantTMP, Dictionary<string, long> before, Dictionary<string, long> after, float lineWidth)
    {
        long beforeTotal = Total(before);
        long afterTotal = Total(after);

        List<RowData> entries = new List<RowData>();
        float percentWidth = 0f;

        foreach (Liquid liquid in Sorted(after))
        {
            long b;
            long a;
            before.TryGetValue(liquid.identifier, out b);
            after.TryGetValue(liquid.identifier, out a);
            if (b <= 0 && a <= 0)
            {
                continue;
            }

            double beforePct = beforeTotal > 0 ? (double)b * 100.0 / beforeTotal : 0.0;
            double afterPct = afterTotal > 0 ? (double)a * 100.0 / afterTotal : 0.0;
            bool changed = b != a || Math.Abs(afterPct - beforePct) > 0.0001;

            string percent = changed
                ? beforePct.ToString("0.00") + " % -> " + afterPct.ToString("0.00") + " %"
                : afterPct.ToString("0.00") + " %";

            // Size the percentage column from the widest possible text (the
            // range) so the bar length is the same whether or not this liquid
            // changes overnight.
            string percentMeasure = beforePct.ToString("0.00") + " % -> " + afterPct.ToString("0.00") + " %";

            entries.Add(new RowData
            {
                Identifier = liquid.identifier,
                Name = liquid.displayName,
                Amount = changed ? AmountText(b, a) : SingleAmount(b),
                Percent = percent,
                BeforePct = beforePct,
                AfterPct = afterPct,
                Changed = changed,
                Increase = afterPct > beforePct
            });

            percentWidth = Mathf.Max(percentWidth, MeasureWidth(contaminantTMP, percentMeasure));
        }

        float blockWidth = MeasureWidth(contaminantTMP, "\u2588") * BarFontSize / Mathf.Max(1f, TextFontSize);
        if (blockWidth <= 0.1f)
        {
            blockWidth = 8f;
        }

        // Leave room for the percentage column on the right of the bar.
        float barWidth = Mathf.Max(20f, lineWidth - percentWidth - 6f);
        int barBlocks = Mathf.Max(4, Mathf.FloorToInt(barWidth / blockWidth));

        StringBuilder text = new StringBuilder();
        foreach (RowData entry in entries)
        {
            float amountPos = PositionPct(contaminantTMP, entry.Amount, lineWidth);
            text.Append(entry.Name)
                .Append("<pos=").Append(amountPos.ToString("0.0")).Append("%>")
                .Append(entry.Amount)
                .Append('\n');

            float percentPos = PositionPct(contaminantTMP, entry.Percent, lineWidth);
            text.Append("<size=").Append(BarFontSize.ToString("0")).Append(">")
                .Append(BuildBar(entry.BeforePct, entry.AfterPct, entry.Changed, entry.Increase, BaseHex(entry.Identifier), barBlocks))
                .Append("</size>")
                .Append("<pos=").Append(percentPos.ToString("0.0")).Append("%>")
                .Append(entry.Percent)
                .Append('\n');
        }

        return text.ToString();
    }

    private static float PositionPct(TextMeshProUGUI contaminantTMP, string content, float lineWidth)
    {
        float width = MeasureWidth(contaminantTMP, content);
        return Mathf.Clamp((lineWidth - width) / Mathf.Max(1f, lineWidth) * 100f, 0f, 100f);
    }

    private static string BuildBar(double beforePct, double afterPct, bool changed, bool increase, string baseHex, int barBlocks)
    {
        double lower = Math.Min(beforePct, afterPct);
        double upper = Math.Max(beforePct, afterPct);

        int normal = (int)Math.Round(lower / 100.0 * barBlocks);
        int end = changed ? (int)Math.Round(upper / 100.0 * barBlocks) : normal;
        int change = Math.Max(0, end - normal);
        if (changed && change < 1)
        {
            change = 1;
        }

        normal = Math.Clamp(normal, lower > 0.0001 ? 1 : 0, barBlocks);
        change = Math.Clamp(change, 0, barBlocks - normal);
        int grey = barBlocks - normal - change;

        string changeHex = increase ? GoodHex : BadHex;
        return Block(baseHex, normal) + Block(changeHex, change) + Block(GreyHex, grey);
    }

    private static string SingleAmount(long ul)
    {
        double value;
        string unit;
        FormatAmount(ul, out value, out unit);
        return value.ToString("0.##") + " " + unit;
    }

    private static string AmountText(long beforeUl, long afterUl)
    {
        double beforeValue;
        string beforeUnit;
        FormatAmount(beforeUl, out beforeValue, out beforeUnit);

        double afterValue;
        string afterUnit;
        FormatAmount(afterUl, out afterValue, out afterUnit);

        return beforeValue.ToString("0.##") + " " + beforeUnit +
               " -> " + afterValue.ToString("0.##") + " " + afterUnit;
    }

    private static IEnumerable<Liquid> Sorted(Dictionary<string, long> amounts)
    {
        List<Liquid> copy = new List<Liquid>(Liquid.Liquids);
        copy.Sort((Liquid left, Liquid right) =>
        {
            long a;
            long b;
            amounts.TryGetValue(left.identifier, out a);
            amounts.TryGetValue(right.identifier, out b);
            return b.CompareTo(a);
        });
        return copy;
    }

    private static void FormatAmount(long ul, out double value, out string unit)
    {
        if (ul >= 1000000L)
        {
            value = ul / 1000000.0;
            unit = "L";
        }
        else if (ul >= 1000L)
        {
            value = ul / 1000.0;
            unit = "mL";
        }
        else
        {
            value = ul;
            unit = "uL";
        }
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

    private static string BaseHex(string id)
    {
        if (id == "water")
        {
            return WaterHex;
        }

        if (IsPollutant(id))
        {
            return PollutantHex;
        }

        return IsIngredient(id) ? IngredientHex : OtherHex;
    }

    private static string Block(string hex, int count)
    {
        return count > 0 ? Colorize(new string('\u2588', count), hex) : "";
    }

    private static string Colorize(string text, string hex)
    {
        return "<color=#" + hex + ">" + text + "</color>";
    }

    private static bool IsPollutant(string id)
    {
        switch (id)
        {
            case "heavy_metal":
            case "organic_waste":
            case "microbe":
            case "chemical_contaminant":
            case "physical_contaminant":
            case "microplastic":
                return true;
            default:
                return false;
        }
    }

    private static bool IsIngredient(string id)
    {
        switch (id)
        {
            case "fanta":
            case "coffee_mush":
            case "contraceptive":
            case "zyanide":
            case "livestock_immunity":
            case "nightmare_cap_mush":
            case "caffeine":
            case "methylol":
            case "dream_cap_extract":
            case "livestock_steroid":
            case "nightmare_extract":
            case "dream_cap_mush":
            case "nomore":
            case "synaprest":
                return true;
            default:
                return false;
        }
    }
}
