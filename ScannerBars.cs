using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ImprovedAquascanAndSpectrometer;

/// <summary>
/// Renders the scanned liquid composition inside the scanner's contaminantTMP:
/// one aligned line with name, amounts and percentages, then a bar that fills
/// the same width. The bar is drawn as continuous quads (the block glyphs are
/// only layout placeholders): the current share in the liquid colour, the
/// projected change in green (increase) or red (decrease), and the remainder
/// in grey. Widths are measured from the TMP font so the bar and the right-aligned
/// values share the same right edge.
/// </summary>
internal static class ScannerBars
{
    private const string WaterHex = "75B6B3";
    private const string AlcoholHex = "D9A441";
    private const string ChlorineHex = "9BD16B";
    private const string MineralHex = "E8E8E8";
    private const string IngredientHex = "AD93C1";
    private const string ContaminantHex = "A85F3F";
    private const string OtherHex = "C9BF9A";
    private const string GoodHex = "6BE675";
    private const string BadHex = "FF5A5A";
    private const string GreyHex = "45404F";

    private const char BarBlock = '\u2588';

    private static readonly Color32 GoodColor = new Color32(0x6B, 0xE6, 0x75, 0xFF);
    private static readonly Color32 BadColor = new Color32(0xFF, 0x5A, 0x5A, 0xFF);
    private static readonly Color32 GreyColor = new Color32(0x45, 0x40, 0x4F, 0xFF);

    private const double PctEpsilon = 0.000000001;

    private const float TextFontSize = 11f;
    private const float BarFontSize = 15f;
    private const float MinBaseBlockFraction = 0.5f;
    private const float MinChangeBlockFraction = 0.5f;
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
        public bool PixelBarsHooked;
        public List<BarRender> Bars;

        public void ApplyPixelBars(TMP_TextInfo textInfo)
        {
            ScannerBars.ApplyPixelBars(textInfo, Text, Bars);
        }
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

        if (!state.PixelBarsHooked)
        {
            state.PixelBarsHooked = true;
            contaminantTMP.OnPreRenderText += state.ApplyPixelBars;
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

        List<BarRender> bars = new List<BarRender>();
        string built = Build(contaminantTMP, before, after, lineWidth, bars);
        state.Bars = bars;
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
        public string AmountDisplay;
        public string Percent;
        public string PercentDisplay;
        public double BeforePct;
        public double AfterPct;
        public bool Changed;
        public bool PctChanged;
        public bool Increase;
    }

    private sealed class BarRender
    {
        public double BeforePct;
        public double AfterPct;
        public bool Changed;
        public bool Increase;
        public Color32 BaseColor;
    }

    private static string Build(TextMeshProUGUI contaminantTMP, Dictionary<string, long> before, Dictionary<string, long> after, float lineWidth, List<BarRender> bars)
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
            // Any real percentage change should colour the value, even when it
            // is too small to change the rounded text or show an arrow.
            bool pctChanged = Math.Abs(afterPct - beforePct) > PctEpsilon;
            bool changed = b != a || pctChanged;

            string beforePctText = FormatPct(beforePct);
            string afterPctText = FormatPct(afterPct);
            bool pctTextChanged = beforePctText != afterPctText;

            // If the rounded percentages are identical, show one value and
            // colour it to indicate the hidden change instead of printing
            // "~0.00 % -> ~0.00 %".
            string percent = pctChanged && pctTextChanged
                ? beforePctText + " % -> " + afterPctText + " %"
                : afterPctText + " %";

            // Size the percentage column from the widest possible text (the
            // range) so the bar length is the same whether or not this liquid
            // changes overnight.
            string percentMeasure = beforePctText + " % -> " + afterPctText + " %";

            string amount = changed ? AmountText(b, a) : SingleAmount(b);
            string amountDisplay = b != a
                ? Colorize(amount, a > b ? GoodHex : BadHex)
                : amount;

            // If the percentage itself did not change, use the volume direction
            // so a real amount change still colours the displayed percentage.
            bool percentIncreased = pctChanged ? afterPct > beforePct : a > b;
            string percentDisplay = changed
                ? Colorize(percent, percentIncreased ? GoodHex : BadHex)
                : percent;

            entries.Add(new RowData
            {
                Identifier = liquid.identifier,
                Name = liquid.displayName,
                Amount = amount,
                AmountDisplay = amountDisplay,
                Percent = percent,
                PercentDisplay = percentDisplay,
                BeforePct = beforePct,
                AfterPct = afterPct,
                Changed = changed,
                PctChanged = pctChanged,
                Increase = afterPct > beforePct
            });

            percentWidth = Mathf.Max(percentWidth, MeasureWidth(contaminantTMP, percentMeasure));
        }

        float blockWidth = MeasureWidth(contaminantTMP, BarBlock.ToString()) * BarFontSize / Mathf.Max(1f, TextFontSize);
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
                .Append(entry.AmountDisplay)
                .Append('\n');

            string baseHex = BaseHex(entry.Identifier);
            bars.Add(new BarRender
            {
                BeforePct = entry.BeforePct,
                AfterPct = entry.AfterPct,
                Changed = entry.PctChanged,
                Increase = entry.Increase,
                BaseColor = ParseColor(baseHex)
            });

            float percentPos = PositionPct(contaminantTMP, entry.Percent, lineWidth);
            text.Append("<size=").Append(BarFontSize.ToString("0")).Append(">")
                .Append(BuildBar(entry.BeforePct, entry.AfterPct, entry.PctChanged, entry.Increase, baseHex, barBlocks))
                .Append("</size>")
                .Append("<pos=").Append(percentPos.ToString("0.0")).Append("%>")
                .Append(entry.PercentDisplay)
                .Append('\n');
        }

        return text.ToString();
    }

    private static float PositionPct(TextMeshProUGUI contaminantTMP, string content, float lineWidth)
    {
        float width = MeasureWidth(contaminantTMP, content);
        return Mathf.Clamp((lineWidth - width) / Mathf.Max(1f, lineWidth) * 100f, 0f, 100f);
    }

    // The block string only reserves the exact old bar geometry and acts as a
    // fallback; ApplyPixelBars replaces its glyph quads with continuous bars.
    private static string BuildBar(double beforePct, double afterPct, bool pctChanged, bool increase, string baseHex, int barBlocks)
    {
        double lower = Math.Min(beforePct, afterPct);
        double upper = Math.Max(beforePct, afterPct);

        int normal = (int)Math.Round(lower / 100.0 * barBlocks);
        int end = pctChanged ? (int)Math.Round(upper / 100.0 * barBlocks) : normal;
        int change = Math.Max(0, end - normal);
        if (pctChanged && change < 1)
        {
            change = 1;
        }

        normal = Math.Clamp(normal, lower > 0.0001 ? 1 : 0, barBlocks);
        change = Math.Clamp(change, 0, barBlocks - normal);
        int grey = barBlocks - normal - change;

        string changeHex = increase ? GoodHex : BadHex;
        return Block(baseHex, normal) + Block(changeHex, change) + Block(GreyHex, grey);
    }

    /// <summary>
    /// Replaces the placeholder block glyphs with continuous bar quads. TMP has
    /// already laid the blocks out, so their vertices give the exact bar extents;
    /// the quads reuse those vertices (and the block glyph's solid texel), which
    /// keeps the old maximum width and scroll/clipping behaviour.
    /// </summary>
    private static void ApplyPixelBars(TMP_TextInfo info, TextMeshProUGUI text, List<BarRender> bars)
    {
        if (info == null || text == null || bars == null || bars.Count == 0 || info.characterCount <= 0)
        {
            return;
        }

        float pixel = PixelWidth(text);
        int barIndex = 0;
        int i = 0;
        while (i < info.characterCount && barIndex < bars.Count)
        {
            TMP_CharacterInfo character = info.characterInfo[i];
            if (!character.isVisible || character.character != BarBlock)
            {
                i++;
                continue;
            }

            int start = i;
            while (i < info.characterCount
                   && info.characterInfo[i].isVisible
                   && info.characterInfo[i].character == BarBlock)
            {
                i++;
            }

            ApplyBar(info, start, i, bars[barIndex], pixel);
            barIndex++;
        }
    }

    private static void ApplyBar(TMP_TextInfo info, int start, int end, BarRender bar, float pixel)
    {
        int blockCount = end - start;
        if (blockCount <= 0)
        {
            return;
        }

        TMP_CharacterInfo first = info.characterInfo[start];
        TMP_CharacterInfo last = info.characterInfo[end - 1];
        float left = first.vertex_BL.position.x;
        float right = last.vertex_TR.position.x;
        float bottom = first.vertex_BL.position.y;
        float top = first.vertex_TL.position.y;

        if (right < left)
        {
            float swap = left;
            left = right;
            right = swap;
        }

        if (top < bottom)
        {
            float swap = bottom;
            bottom = top;
            top = swap;
        }

        float width = right - left;
        if (width <= 0.0001f || top <= bottom)
        {
            return;
        }

        double lower = Math.Clamp(Math.Min(bar.BeforePct, bar.AfterPct) / 100.0, 0.0, 1.0);
        double upper = Math.Clamp(Math.Max(bar.BeforePct, bar.AfterPct) / 100.0, 0.0, 1.0);

        // One screen pixel expressed in the text mesh's local units, capped so
        // three minimum segments can never exceed the bar itself.
        float minPixel = Mathf.Min(pixel, width / 3f);

        // Any component that is still present gets at least half a placeholder
        // block, so even minuscule amounts are visible. This also keeps a trace
        // of the existing part next to a decrease prediction. A component that
        // was removed completely has no remaining part, so its whole before
        // share becomes the red decrease instead.
        float blockAdvance = width / Mathf.Max(1, blockCount);
        float baseMinPixel = Mathf.Max(minPixel, blockAdvance * MinBaseBlockFraction);
        bool fullyRemoved = bar.AfterPct <= 0.0;
        float baseMin = bar.BeforePct > 0.0 && !fullyRemoved ? Mathf.Min(baseMinPixel, width / 3f) : 0f;

        // Very small predictions get a half-block minimum so the change is
        // comfortably visible without inflating larger changes.
        float changeMin = bar.Changed
            ? Mathf.Max(minPixel, blockAdvance * MinChangeBlockFraction)
            : 0f;

        // Never paint a not-quite-full bar as completely full: anything below
        // 100% keeps a visible trace of the unfilled remainder.
        float greyMin = upper < 1.0 ? minPixel : 0f;

        float baseWidth = Mathf.Max((float)(lower * width), baseMin);
        float changeWidth = Mathf.Max((float)((upper - lower) * width), changeMin);
        float greyWidth = Mathf.Max((float)((1.0 - upper) * width), greyMin);

        // The minimums can add a pixel or two to the exact proportional layout.
        // Trim the surplus from the large segments first so the prediction and
        // the base trace stay visible without growing the bar.
        float excess = baseWidth + changeWidth + greyWidth - width;
        if (excess > 0f)
        {
            float cut = Mathf.Min(excess, Mathf.Max(0f, baseWidth - baseMin));
            baseWidth -= cut;
            excess -= cut;

            cut = Mathf.Min(excess, Mathf.Max(0f, greyWidth - greyMin));
            greyWidth -= cut;
            excess -= cut;

            cut = Mathf.Min(excess, Mathf.Max(0f, changeWidth - changeMin));
            changeWidth -= cut;
            excess -= cut;
        }

        float total = baseWidth + changeWidth + greyWidth;
        if (total < width)
        {
            greyWidth += width - total;
        }
        else if (total > width && total > 0f)
        {
            float scale = width / total;
            baseWidth *= scale;
            changeWidth *= scale;
            greyWidth *= scale;
        }

        float x0 = left;
        float x1 = x0 + Mathf.Max(0f, baseWidth);
        float x2 = x1 + Mathf.Max(0f, changeWidth);

        if (blockCount >= 1)
        {
            if (baseWidth > 0.0001f)
            {
                SetBarQuad(info, start, x0, x1, bottom, top, bar.BaseColor);
            }
            else
            {
                CollapseCharacter(info, info.characterInfo[start]);
            }
        }

        if (blockCount >= 2)
        {
            if (bar.Changed)
            {
                SetBarQuad(info, start + 1, x1, x2, bottom, top, bar.Increase ? GoodColor : BadColor);
            }
            else
            {
                CollapseCharacter(info, info.characterInfo[start + 1]);
            }
        }

        if (blockCount >= 3)
        {
            SetBarQuad(info, start + 2, x2, right, bottom, top, GreyColor);
        }

        for (int i = start + 3; i < end; i++)
        {
            CollapseCharacter(info, info.characterInfo[i]);
        }
    }

    private static void SetBarQuad(TMP_TextInfo info, int characterIndex, float left, float right, float bottom, float top, Color32 color)
    {
        if (characterIndex < 0 || characterIndex >= info.characterCount)
        {
            return;
        }

        TMP_CharacterInfo character = info.characterInfo[characterIndex];
        if (!character.isVisible)
        {
            return;
        }

        int materialIndex = character.materialReferenceIndex;
        if (materialIndex < 0 || materialIndex >= info.meshInfo.Length)
        {
            return;
        }

        TMP_MeshInfo mesh = info.meshInfo[materialIndex];
        int vertexIndex = character.vertexIndex;
        if (vertexIndex < 0 || vertexIndex + 3 >= mesh.vertices.Length)
        {
            return;
        }

        mesh.vertices[vertexIndex] = new Vector3(left, bottom, 0f);
        mesh.vertices[vertexIndex + 1] = new Vector3(left, top, 0f);
        mesh.vertices[vertexIndex + 2] = new Vector3(right, top, 0f);
        mesh.vertices[vertexIndex + 3] = new Vector3(right, bottom, 0f);

        // Sample the middle of the block glyph: it is solid there, so stretching
        // the quad never pulls in the glyph's transparent border.
        Vector2 uv = (character.vertex_BL.uv + character.vertex_TR.uv) * 0.5f;
        mesh.uvs0[vertexIndex] = uv;
        mesh.uvs0[vertexIndex + 1] = uv;
        mesh.uvs0[vertexIndex + 2] = uv;
        mesh.uvs0[vertexIndex + 3] = uv;

        mesh.colors32[vertexIndex] = color;
        mesh.colors32[vertexIndex + 1] = color;
        mesh.colors32[vertexIndex + 2] = color;
        mesh.colors32[vertexIndex + 3] = color;
    }

    private static void CollapseCharacter(TMP_TextInfo info, TMP_CharacterInfo character)
    {
        int materialIndex = character.materialReferenceIndex;
        if (materialIndex < 0 || materialIndex >= info.meshInfo.Length)
        {
            return;
        }

        TMP_MeshInfo mesh = info.meshInfo[materialIndex];
        int vertexIndex = character.vertexIndex;
        if (vertexIndex < 0 || vertexIndex + 3 >= mesh.vertices.Length)
        {
            return;
        }

        Vector3 position = character.vertex_BL.position;
        Color32 transparent = new Color32(0, 0, 0, 0);
        for (int i = 0; i < 4; i++)
        {
            mesh.vertices[vertexIndex + i] = position;
            mesh.colors32[vertexIndex + i] = transparent;
        }
    }

    private static float PixelWidth(TextMeshProUGUI text)
    {
        float scale = 1f;
        if (text.canvas != null && text.canvas.scaleFactor > 0f)
        {
            scale *= text.canvas.scaleFactor;
        }

        Vector3 lossyScale = text.rectTransform.lossyScale;
        if (Mathf.Abs(lossyScale.x) > 0.0001f)
        {
            scale *= Mathf.Abs(lossyScale.x);
        }

        return 1f / Mathf.Max(0.01f, scale);
    }

    private static Color32 ParseColor(string hex)
    {
        Color color;
        if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString("#" + hex, out color))
        {
            return color;
        }

        return new Color32(255, 255, 255, 255);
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

    private static string FormatPct(double pct)
    {
        string text = pct.ToString("0.00");
        if (pct > 0.0 && pct.ToString("0.00", CultureInfo.InvariantCulture) == "0.00")
        {
            text = "~" + text;
        }

        return text;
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

    // Better Liquid Scanner's four groups, with alcohol, chlorine and mineral
    // pulled out into their own colours.
    private static string BaseHex(string id)
    {
        switch (id)
        {
            case "water":
                return WaterHex;

            case "alcohol":
                return AlcoholHex;

            case "chlorine":
                return ChlorineHex;

            case "mineral":
                return MineralHex;

            case "heavy_metal":
            case "organic_waste":
            case "microbe":
            case "chemical_contaminant":
            case "physical_contaminant":
            case "microplastic":
                return ContaminantHex;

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
                return IngredientHex;

            default:
                return OtherHex;
        }
    }

    private static string Block(string hex, int count)
    {
        return count > 0 ? Colorize(new string(BarBlock, count), hex) : "";
    }

    private static string Colorize(string text, string hex)
    {
        return "<color=#" + hex + ">" + text + "</color>";
    }
}
