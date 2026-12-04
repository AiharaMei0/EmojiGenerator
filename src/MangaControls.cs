using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace EmojiGenerator
{
    internal static class MotionCurves
    {
        internal static float MoveTowards(float current, float target, float maxDelta)
        {
            if (Math.Abs(target - current) <= maxDelta) return target;
            return current + Math.Sign(target - current) * maxDelta;
        }

        // Exponential damping keeps position continuous when hover or press reverses.
        internal static float Damp(float current, float target, float lambda, float dtSeconds, float snapEpsilon)
        {
            float diff = target - current;
            if (Math.Abs(diff) <= snapEpsilon) return target;
            float factor = 1f - (float)Math.Exp(-lambda * dtSeconds);
            float next = current + diff * factor;
            if (Math.Abs(target - next) <= snapEpsilon) return target;
            return next;
        }

        // Natural one-breath ink pen arc-length progression on u in [0, 1]:
        // Immediate visible entry touch-down (entryFraction) -> fluid sweep (peak ~1.21x) ->
        // confident follow-through into lift-off flick (no end-of-stroke stall!).
        internal static float InkStrokeProgress(float u, float entryFraction)
        {
            if (u <= 0f) return entryFraction;
            if (u >= 1f) return 1f;
            // Cubic Hermite with E(0)=0, E(1)=1, E'(0)=0.72, E'(1)=0.48:
            // Strictly monotonic, gentle touch-in, smooth mid-sweep, zero tail flatline.
            float u2 = u * u;
            float u3 = u2 * u;
            float eased = -0.80f * u3 + 1.08f * u2 + 0.72f * u;
            return entryFraction + (1f - entryFraction) * eased;
        }

        internal static Color BlendColor(Color a, Color b, float t)
        {
            if (t <= 0f) return a;
            if (t >= 1f) return b;
            return Color.FromArgb(
                (int)Math.Round(a.A + (b.A - a.A) * t),
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }
    }

    internal enum InkChoiceGlyph
    {
        None,
        Move,
        Text
    }

    internal sealed class InkChoiceItem
    {
        internal string Key;
        internal string Label;
        internal string ShortcutTag;
        internal InkChoiceGlyph Glyph;
        internal Font CustomFont;
        internal float TiltDeg;
        internal int VariantSeed;
    }

    /// <summary>
    /// Mutually-exclusive monochrome editorial selector using a per-item fixed hand-drawn ink-brush circle.
    /// Guarantees strict atomic switch timing: old circle disappears on the exact switch frame (zero slide/fade/overlap),
    /// new circle begins with an immediately visible ink nib touch-down and sweeps smoothly by true aspect-aware arc length
    /// into a tapered brush lift-off flick (~410ms, zero end-of-stroke stall).
    /// Hover shows a subtle lift + crisp bottom ink sweep, distinct from the selected hand-drawn ring.
    /// </summary>
    internal sealed class InkChoiceGroup : AccessibleChoiceControl, IMotionControl
    {
        protected override int ChoiceCount { get { return items.Count; } }
        protected override int CurrentChoice { get { return selectedIndex; } }
        protected override string ChoiceName(int index) { return items[index].Label; }
        protected override Rectangle ChoiceBounds(int index) { return GetItemBounds(index); }
        protected override void Choose(int index) { SelectIndex(index, true, true); }

        private const int RingDrawDurationMs = 410;
        private const float EntryTouchFraction = 0.075f;
        private const int SpineSamples = 128;
        private const float HoverLambda = 20f;
        private const float PressDownLambda = 30f;
        private const float PressUpLambda = 22f;

        // C1-continuous, subtly asymmetric hand-drawn ink loops in normalized [0..116] x [0..54] space.
        // Vertical extremes stay inside [5.5 .. 48.5] so tilted strokes never clip against control bounds.
        private static readonly PointF[][] RingCurveSets =
        {
            new[]
            {
                new PointF(76.0f, 48.0f),
                new PointF(94.0f, 44.2f), new PointF(108.0f, 31.8f), new PointF(102.8f, 19.2f),
                new PointF(97.6f, 6.6f),  new PointF(67.2f, 3.8f),   new PointF(37.6f, 7.6f),
                new PointF(12.4f, 10.8f), new PointF(4.4f, 22.8f),   new PointF(10.6f, 34.4f),
                new PointF(17.1f, 46.6f), new PointF(50.2f, 47.0f),  new PointF(80.6f, 40.4f),
                new PointF(92.8f, 37.8f), new PointF(103.2f, 34.9f), new PointF(111.6f, 31.0f)
            },
            new[]
            {
                new PointF(74.8f, 48.2f),
                new PointF(93.4f, 44.6f), new PointF(107.6f, 32.4f), new PointF(103.2f, 19.8f),
                new PointF(98.6f, 6.8f),  new PointF(69.0f, 4.2f),   new PointF(38.6f, 7.4f),
                new PointF(13.2f, 10.1f), new PointF(4.8f, 22.4f),   new PointF(10.8f, 34.0f),
                new PointF(17.2f, 46.4f), new PointF(49.4f, 47.2f),  new PointF(80.0f, 40.8f),
                new PointF(92.2f, 38.2f), new PointF(102.8f, 35.1f), new PointF(112.0f, 30.8f)
            },
            new[]
            {
                new PointF(77.2f, 47.8f),
                new PointF(95.0f, 43.8f), new PointF(108.4f, 31.2f), new PointF(102.4f, 18.8f),
                new PointF(96.6f, 6.8f),  new PointF(65.8f, 4.0f),   new PointF(36.8f, 8.0f),
                new PointF(12.2f, 11.4f), new PointF(4.2f, 23.2f),   new PointF(10.8f, 34.8f),
                new PointF(17.6f, 46.8f), new PointF(51.4f, 46.6f),  new PointF(81.2f, 40.2f),
                new PointF(93.2f, 37.6f), new PointF(103.4f, 34.6f), new PointF(111.4f, 31.4f)
            }
        };

        // Cached pixel-space, aspect-aware uniform arc-length ink brush ribbon for one item slot.
        private sealed class CachedRingGeometry
        {
            internal float Width;
            internal float Height;
            internal float TiltDeg;
            internal int VariantSeed;
            internal float ScaleFactor;
            internal PointF[] Spine;
            internal PointF[] Normal;
            internal float[] HalfWidth;
            internal PointF[] CompletedPoly;
            internal PointF[][] LivePolyPool;

            internal bool Matches(float w, float h, float tilt, int seed, float scale)
            {
                return Math.Abs(Width - w) < 0.25f &&
                    Math.Abs(Height - h) < 0.25f &&
                    Math.Abs(TiltDeg - tilt) < 0.05f &&
                    VariantSeed == seed &&
                    Math.Abs(ScaleFactor - scale) < 0.01f;
            }
        }

        private readonly MotionEngine motion;
        private readonly List<InkChoiceItem> items = new List<InkChoiceItem>();
        private readonly SolidBrush inkBrush = new SolidBrush(Theme.Ink);
        private Rectangle[] itemRects = new Rectangle[0];
        private Size[] cachedLabelSizes = new Size[0];
        private Size[] cachedKbdSizes = new Size[0];
        private CachedRingGeometry[] cachedRings = new CachedRingGeometry[0];
        private float[] hoverT = new float[0];
        private float[] pressT = new float[0];

        private int selectedIndex = -1;
        private int hoveredIndex = -1;
        private int pressedIndex = -1;
        private long ringStartMs;
        private float ringProgress = 1f;
        private bool ringAnimating;
        private float scaleFactor = 1f;
        private Font shortcutFont;
        private int itemGapDip = 16;

        internal event EventHandler SelectedIndexChanged;

        internal float ScaleFactor
        {
            get { return scaleFactor; }
            set { scaleFactor = Math.Max(0.75f, value); RecalculateRects(); Invalidate(); }
        }

        internal Font ShortcutFont
        {
            get { return shortcutFont; }
            set { shortcutFont = value; RecalculateRects(); Invalidate(); }
        }

        internal int ItemGapDip
        {
            get { return itemGapDip; }
            set { itemGapDip = Math.Max(6, value); RecalculateRects(); Invalidate(); }
        }

        internal int SelectedIndex { get { return selectedIndex; } }

        internal string SelectedKey
        {
            get { return selectedIndex >= 0 && selectedIndex < items.Count ? items[selectedIndex].Key : null; }
        }

        internal float CurrentRingProgress { get { return ringProgress; } }
        internal bool IsRingAnimating { get { return ringAnimating; } }

        internal InkChoiceGroup(MotionEngine motionEngine)
        {
            motion = motionEngine;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            BackColor = Theme.Surface;
            ForeColor = Theme.Ink;
            Cursor = Cursors.Hand;

            if (motion != null)
            {
                motion.RegisterOverlayTarget(this);
                motion.RegisterAnimated(this);
            }
        }

        internal void SetItems(IList<InkChoiceItem> nextItems, string selectedKey, bool animateSelection)
        {
            items.Clear();
            for (int i = 0; i < nextItems.Count; i++) items.Add(nextItems[i]);
            itemRects = new Rectangle[items.Count];
            cachedLabelSizes = new Size[items.Count];
            cachedKbdSizes = new Size[items.Count];
            cachedRings = new CachedRingGeometry[items.Count];
            hoverT = new float[items.Count];
            pressT = new float[items.Count];
            hoveredIndex = -1;
            pressedIndex = -1;

            int nextIdx = -1;
            if (!String.IsNullOrEmpty(selectedKey))
            {
                for (int i = 0; i < items.Count; i++)
                {
                    if (String.Equals(items[i].Key, selectedKey, StringComparison.OrdinalIgnoreCase))
                    {
                        nextIdx = i;
                        break;
                    }
                }
            }
            if (nextIdx < 0 && items.Count > 0) nextIdx = 0;
            selectedIndex = nextIdx;
            ringAnimating = false;
            ringProgress = selectedIndex >= 0 ? 1f : 0f;
            RecalculateRects();
            Invalidate();
            NotifyChoicesReloaded();
        }

        internal void SelectKey(string key, bool animate)
        {
            int idx = -1;
            for (int i = 0; i < items.Count; i++)
            {
                if (String.Equals(items[i].Key, key, StringComparison.OrdinalIgnoreCase))
                {
                    idx = i;
                    break;
                }
            }
            SelectIndex(idx, animate, false);
        }

        internal void SelectIndex(int index, bool animate, bool raiseEvent)
        {
            if (index < -1 || index >= items.Count) return;
            // Re-clicking already selected item: NEVER redraw the ring!
            if (index == selectedIndex) return;

            // Atomic switch: old item immediately stops drawing (only selectedIndex ever paints a ring)
            int previous = selectedIndex;
            selectedIndex = index;
            if (selectedIndex < 0)
            {
                ringAnimating = false;
                ringProgress = 0f;
            }
            else if (animate && !MotionSettings.ReducedMotion && motion != null)
            {
                ringStartMs = motion.NowMs;
                // Start immediately with visible brush touch-down on frame 0 (zero blank-frame delay!)
                ringProgress = EntryTouchFraction;
                ringAnimating = true;
                motion.RequestAnimationFrame();
            }
            else
            {
                ringAnimating = false;
                ringProgress = 1f;
            }

            InvalidateItem(previous);
            InvalidateItem(selectedIndex);
            NotifyChoiceChanged(previous);
            if (raiseEvent && SelectedIndexChanged != null)
                SelectedIndexChanged(this, EventArgs.Empty);
        }

        internal Rectangle GetItemBounds(int index)
        {
            if (index < 0 || index >= itemRects.Length) return Rectangle.Empty;
            return itemRects[index];
        }

        private Rectangle GetItemDirtyBounds(int index)
        {
            if (index < 0 || index >= itemRects.Length) return Rectangle.Empty;
            Rectangle r = itemRects[index];
            int padX = Math.Max(14, (int)Math.Ceiling(16f * scaleFactor));
            int padY = Math.Max(10, (int)Math.Ceiling(11f * scaleFactor));
            Rectangle dirty = Rectangle.Inflate(r, padX, padY);
            dirty.Intersect(ClientRectangle);
            return dirty;
        }

        private void InvalidateItem(int index)
        {
            if (!IsHandleCreated) return;
            Rectangle dirty = GetItemDirtyBounds(index);
            if (!dirty.IsEmpty) Invalidate(dirty);
        }

        internal int MeasurePreferredWidth(UiScale ui)
        {
            int padEdge = ui.Px(14);
            int gap = ui.Px(itemGapDip);
            int total = padEdge * 2;
            for (int i = 0; i < items.Count; i++)
            {
                if (i > 0) total += gap;
                total += MeasureItemWidth(items[i]);
            }
            return Math.Max(ui.Px(40), total);
        }

        private int MeasureItemWidth(InkChoiceItem item)
        {
            Font labelFont = item.CustomFont ?? Font;
            Size labelSize = TextRenderer.MeasureText(item.Label, labelFont, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            int padX = Math.Max(8, (int)Math.Round(10f * scaleFactor));
            int iconW = item.Glyph != InkChoiceGlyph.None ? (int)Math.Round(18f * scaleFactor) : 0;
            int kbdW = 0;
            if (!String.IsNullOrEmpty(item.ShortcutTag))
            {
                Font kf = shortcutFont ?? Font;
                Size ks = TextRenderer.MeasureText(item.ShortcutTag, kf, new Size(int.MaxValue, int.MaxValue),
                    TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                kbdW = ks.Width + Math.Max(4, (int)Math.Round(6f * scaleFactor));
            }
            return padX * 2 + iconW + labelSize.Width + kbdW;
        }

        private void RecalculateRects()
        {
            if (items.Count == 0) return;
            int gap = Math.Max(6, (int)Math.Round(itemGapDip * scaleFactor));
            int padEdge = Math.Max(10, (int)Math.Round(12f * scaleFactor));
            int[] widths = new int[items.Count];
            int totalW = 0;
            Font kf = shortcutFont ?? Font;

            for (int i = 0; i < items.Count; i++)
            {
                InkChoiceItem item = items[i];
                Font labelFont = item.CustomFont ?? Font;
                cachedLabelSizes[i] = TextRenderer.MeasureText(item.Label, labelFont, new Size(int.MaxValue, int.MaxValue),
                    TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                cachedKbdSizes[i] = !String.IsNullOrEmpty(item.ShortcutTag)
                    ? TextRenderer.MeasureText(item.ShortcutTag, kf, new Size(int.MaxValue, int.MaxValue),
                        TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding)
                    : Size.Empty;

                int padX = Math.Max(8, (int)Math.Round(10f * scaleFactor));
                int iconW = item.Glyph != InkChoiceGlyph.None ? (int)Math.Round(18f * scaleFactor) : 0;
                int kbdW = !String.IsNullOrEmpty(item.ShortcutTag)
                    ? cachedKbdSizes[i].Width + Math.Max(4, (int)Math.Round(6f * scaleFactor))
                    : 0;
                widths[i] = padX * 2 + iconW + cachedLabelSizes[i].Width + kbdW;

                totalW += widths[i];
                if (i > 0) totalW += gap;
            }

            int availW = Math.Max(10, Width - padEdge * 2);
            if (totalW > availW && items.Count > 0)
            {
                gap = Math.Max(4, gap / 2);
                int maxEach = Math.Max(28, (availW - gap * (items.Count - 1)) / items.Count);
                totalW = 0;
                for (int i = 0; i < items.Count; i++)
                {
                    widths[i] = Math.Min(widths[i], maxEach);
                    totalW += widths[i];
                    if (i > 0) totalW += gap;
                }
            }

            int vertMargin = Math.Max(10, (int)Math.Round(12f * scaleFactor));
            int itemH = Math.Max(22, Math.Min(Height - vertMargin, (int)Math.Round(28f * scaleFactor)));
            int y = (Height - itemH) / 2;
            int x = Math.Max(padEdge, (Width - totalW) / 2);
            for (int i = 0; i < items.Count; i++)
            {
                itemRects[i] = new Rectangle(x, y, widths[i], itemH);
                cachedRings[i] = null;
                x += widths[i] + gap;
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            RecalculateRects();
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            RecalculateRects();
        }

        public bool AdvanceMotion(float dtSeconds, long nowMs)
        {
            bool anyDirty = false;
            bool reduced = MotionSettings.ReducedMotion;

            if (ringAnimating)
            {
                if (reduced)
                {
                    ringProgress = 1f;
                    ringAnimating = false;
                    InvalidateItem(selectedIndex);
                    anyDirty = true;
                }
                else
                {
                    float raw = (nowMs - ringStartMs) / (float)RingDrawDurationMs;
                    if (raw >= 1f)
                    {
                        ringProgress = 1f;
                        ringAnimating = false;
                    }
                    else
                    {
                        ringProgress = MotionCurves.InkStrokeProgress(Math.Max(0f, raw), EntryTouchFraction);
                    }
                    InvalidateItem(selectedIndex);
                    anyDirty = true;
                }
            }

            for (int i = 0; i < items.Count; i++)
            {
                float targetH = (i == hoveredIndex && Enabled) ? 1f : 0f;
                float targetP = (i == pressedIndex && Enabled) ? 1f : 0f;
                float nextH = reduced ? targetH : MotionCurves.Damp(hoverT[i], targetH, HoverLambda, dtSeconds, 0.004f);
                float nextP = reduced
                    ? targetP
                    : MotionCurves.Damp(pressT[i], targetP, targetP > pressT[i] ? PressDownLambda : PressUpLambda, dtSeconds, 0.004f);
                if (Math.Abs(nextH - hoverT[i]) > 1e-4f || Math.Abs(nextP - pressT[i]) > 1e-4f)
                {
                    hoverT[i] = nextH;
                    pressT[i] = nextP;
                    InvalidateItem(i);
                    anyDirty = true;
                }
            }

            return anyDirty || ringAnimating;
        }

        private int HitTestItem(Point pt)
        {
            for (int i = 0; i < itemRects.Length; i++)
            {
                Rectangle hit = Rectangle.Inflate(itemRects[i], 4, 4);
                if (hit.Contains(pt)) return i;
            }
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = HitTestItem(e.Location);
            if (idx != hoveredIndex)
            {
                int prevHover = hoveredIndex;
                hoveredIndex = idx;
                Cursor = idx >= 0 && Enabled ? Cursors.Hand : Cursors.Default;
                if (motion != null) motion.RequestAnimationFrame();
                InvalidateItem(prevHover);
                InvalidateItem(hoveredIndex);
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hoveredIndex != -1 || pressedIndex != -1)
            {
                int prevH = hoveredIndex;
                int prevP = pressedIndex;
                hoveredIndex = -1;
                pressedIndex = -1;
                if (motion != null) motion.RequestAnimationFrame();
                InvalidateItem(prevH);
                InvalidateItem(prevP);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Enabled || e.Button != MouseButtons.Left) return;
            Focus();
            int idx = HitTestItem(e.Location);
            int prevP = pressedIndex;
            pressedIndex = idx;
            if (motion != null) motion.RequestAnimationFrame();
            InvalidateItem(prevP);
            InvalidateItem(pressedIndex);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            int idx = HitTestItem(e.Location);
            int wasPressed = pressedIndex;
            pressedIndex = -1;
            if (motion != null) motion.RequestAnimationFrame();
            if (Enabled && idx >= 0 && idx == wasPressed)
            {
                SelectIndex(idx, true, true);
            }
            InvalidateItem(wasPressed);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture && pressedIndex != -1)
            {
                int prevP = pressedIndex;
                pressedIndex = -1;
                if (motion != null) motion.RequestAnimationFrame();
                InvalidateItem(prevP);
            }
        }

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Left || keyData == Keys.Right) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!Enabled || items.Count == 0) return;
            if (e.KeyCode == Keys.Left)
            {
                int next = selectedIndex <= 0 ? items.Count - 1 : selectedIndex - 1;
                SelectIndex(next, true, true);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Right)
            {
                int next = selectedIndex < 0 || selectedIndex >= items.Count - 1 ? 0 : selectedIndex + 1;
                SelectIndex(next, true, true);
                e.Handled = true;
            }
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); InvalidateItem(selectedIndex); }
        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            int prevP = pressedIndex;
            pressedIndex = -1;
            if (motion != null) motion.RequestAnimationFrame();
            InvalidateItem(prevP);
            InvalidateItem(selectedIndex);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            using (var bg = new SolidBrush(BackColor))
                g.FillRectangle(bg, e.ClipRectangle);

            for (int i = 0; i < items.Count; i++)
            {
                Rectangle dirty = GetItemDirtyBounds(i);
                if (!dirty.IsEmpty && !dirty.IntersectsWith(e.ClipRectangle)) continue;

                InkChoiceItem item = items[i];
                Rectangle r = itemRects[i];
                bool isSelected = i == selectedIndex;
                float ht = hoverT[i];
                float pt = pressT[i];

                // Hover lift -1.5px, press tap +1.0px (minimal tap in reduced motion)
                float dy = MotionSettings.ReducedMotion
                    ? (pt > 0.5f ? 0.8f * scaleFactor : 0f)
                    : (-1.5f * ht + 2.3f * pt) * scaleFactor;

                // 1. Hand-drawn variable-width ink-brush circle ONLY on the currently active item
                if (isSelected && ringProgress > 0.002f)
                {
                    float ringPadX = 9.5f * scaleFactor;
                    float ringPadY = 6.0f * scaleFactor;
                    RectangleF ringBox = new RectangleF(
                        r.X - ringPadX,
                        r.Y - ringPadY + dy,
                        r.Width + ringPadX * 2f + 1.5f * scaleFactor,
                        r.Height + ringPadY * 2f);
                    DrawProgressiveBrushRing(g, i, ringBox, item.VariantSeed, item.TiltDeg, ringProgress);
                }

                // 2. Distinct Hover feedback on unselected items: crisp left-to-right ink underline sweep
                if (!isSelected && ht > 0.01f)
                {
                    float lineY = r.Bottom - 1.5f * scaleFactor + dy;
                    float inset = Math.Max(6f, 8f * scaleFactor);
                    float fullW = Math.Max(4f, r.Width - inset * 2f);
                    float sweepW = fullW * ht;
                    int alpha = Math.Max(20, (int)Math.Round(195f * ht));
                    using (var pen = new Pen(Color.FromArgb(alpha, Theme.Ink), Math.Max(1.4f, 1.6f * scaleFactor)))
                    {
                        g.DrawLine(pen, r.Left + inset, lineY, r.Left + inset + sweepW, lineY);
                    }
                }

                // 3. Draw glyph + label + shortcut key using cached measurements
                Color ink = isSelected || ht > 0.22f ? Theme.Ink : Theme.InkSecondary;
                Font labelFont = item.CustomFont ?? Font;
                int contentY = (int)Math.Round(r.Y + dy);

                Size labelSz = i < cachedLabelSizes.Length ? cachedLabelSizes[i] : Size.Empty;
                int iconSize = item.Glyph != InkChoiceGlyph.None ? (int)Math.Round(13f * scaleFactor) : 0;
                int iconGap = item.Glyph != InkChoiceGlyph.None ? Math.Max(4, (int)Math.Round(5f * scaleFactor)) : 0;
                Font kf = shortcutFont ?? Font;
                Size kbdSz = i < cachedKbdSizes.Length ? cachedKbdSizes[i] : Size.Empty;
                int kbdGap = !String.IsNullOrEmpty(item.ShortcutTag) ? Math.Max(4, (int)Math.Round(5f * scaleFactor)) : 0;

                int totalContentW = iconSize + iconGap + labelSz.Width + kbdGap + kbdSz.Width;
                int cx = r.X + Math.Max(2, (r.Width - totalContentW) / 2);

                if (item.Glyph != InkChoiceGlyph.None)
                {
                    float gy = contentY + (r.Height - iconSize) / 2f;
                    DrawToolGlyph(g, item.Glyph, new RectangleF(cx, gy, iconSize, iconSize), ink);
                    cx += iconSize + iconGap;
                }

                var labelRect = new Rectangle(cx, contentY, Math.Min(labelSz.Width + 4, Math.Max(1, r.Right - cx)), r.Height);
                TextRenderer.DrawText(g, item.Label, labelFont, labelRect, ink,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                cx += labelSz.Width + kbdGap;

                if (!String.IsNullOrEmpty(item.ShortcutTag))
                {
                    Color kbdColor = isSelected ? Theme.Ink : Theme.Muted;
                    var kbdRect = new Rectangle(cx, contentY + (int)Math.Round(1f * scaleFactor), kbdSz.Width + 4, r.Height);
                    TextRenderer.DrawText(g, item.ShortcutTag, kf, kbdRect, kbdColor,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                }

                if (Focused && ShowFocusCues && isSelected)
                {
                    var focusRect = new RectangleF(r.X - 3f, r.Y - 2f, r.Width + 6f, r.Height + 4f);
                    PaintHelper.DrawFocusRing(g, focusRect, 2f * scaleFactor, scaleFactor);
                }
            }

            if (motion != null)
                motion.PaintLiquidOverlay(g, this);
        }

        private CachedRingGeometry EnsureRingGeometry(int slotIndex, float boxW, float boxH, int variantSeed, float tiltDeg)
        {
            if (slotIndex >= 0 && slotIndex < cachedRings.Length)
            {
                CachedRingGeometry existing = cachedRings[slotIndex];
                if (existing != null && existing.Matches(boxW, boxH, tiltDeg, variantSeed, scaleFactor))
                    return existing;
            }

            int idx = Math.Abs(variantSeed) % RingCurveSets.Length;
            PointF[] ctrl = RingCurveSets[idx];
            int segs = (ctrl.Length - 1) / 3;
            const int oversamplePerSeg = 48;

            // 1. Oversample in actual aspect-scaled, tilted pixel coordinates
            float sx = boxW / 116f;
            float sy = boxH / 54f;
            float rad = tiltDeg * (float)(Math.PI / 180.0);
            float cosT = (float)Math.Cos(rad);
            float sinT = (float)Math.Sin(rad);

            int rawCount = segs * oversamplePerSeg + 1;
            var rawPts = new PointF[rawCount];
            var rawLens = new float[rawCount];
            int pIdx = 0;

            for (int s = 0; s < segs; s++)
            {
                PointF p0 = ctrl[s * 3];
                PointF p1 = ctrl[s * 3 + 1];
                PointF p2 = ctrl[s * 3 + 2];
                PointF p3 = ctrl[s * 3 + 3];
                int kStart = s == 0 ? 0 : 1;
                for (int k = kStart; k <= oversamplePerSeg; k++)
                {
                    float t = k / (float)oversamplePerSeg;
                    float inv = 1f - t;
                    float nx = inv * inv * inv * p0.X + 3f * inv * inv * t * p1.X + 3f * inv * t * t * p2.X + t * t * t * p3.X;
                    float ny = inv * inv * inv * p0.Y + 3f * inv * inv * t * p1.Y + 3f * inv * t * t * p2.Y + t * t * t * p3.Y;
                    float lx = (nx - 58f) * sx;
                    float ly = (ny - 27f) * sy;
                    float rx = lx * cosT - ly * sinT;
                    float ry = lx * sinT + ly * cosT;
                    rawPts[pIdx] = new PointF(rx, ry);
                    if (pIdx > 0)
                    {
                        float ddx = rawPts[pIdx].X - rawPts[pIdx - 1].X;
                        float ddy = rawPts[pIdx].Y - rawPts[pIdx - 1].Y;
                        rawLens[pIdx] = rawLens[pIdx - 1] + (float)Math.Sqrt(ddx * ddx + ddy * ddy);
                    }
                    pIdx++;
                }
            }

            float totalLen = Math.Max(1f, rawLens[rawCount - 1]);

            // 2. Resample into SpineSamples+1 strictly uniform pixel arc-length points
            var spine = new PointF[SpineSamples + 1];
            int cursor = 1;
            spine[0] = rawPts[0];
            for (int i = 1; i < SpineSamples; i++)
            {
                float target = totalLen * (i / (float)SpineSamples);
                while (cursor < rawCount - 1 && rawLens[cursor] < target) cursor++;
                float segLen = rawLens[cursor] - rawLens[cursor - 1];
                float f = segLen > 1e-4f ? (target - rawLens[cursor - 1]) / segLen : 0f;
                spine[i] = new PointF(
                    rawPts[cursor - 1].X + (rawPts[cursor].X - rawPts[cursor - 1].X) * f,
                    rawPts[cursor - 1].Y + (rawPts[cursor].Y - rawPts[cursor - 1].Y) * f);
            }
            spine[SpineSamples] = rawPts[rawCount - 1];

            // 3. Smooth normals & organic ink-brush half-width profile (confident touch-down ->
            //    subtle natural hand pressure -> crisp tapered lift-off flick)
            var normal = new PointF[SpineSamples + 1];
            var halfW = new float[SpineSamples + 1];
            float baseHalfW = Math.Max(0.95f, 1.16f * scaleFactor);

            for (int i = 0; i <= SpineSamples; i++)
            {
                int iPrev = Math.Max(0, i - 1);
                int iNext = Math.Min(SpineSamples, i + 1);
                float tx = spine[iNext].X - spine[iPrev].X;
                float ty = spine[iNext].Y - spine[iPrev].Y;
                float tl = (float)Math.Sqrt(tx * tx + ty * ty);
                if (tl < 1e-4f) { tx = 1f; ty = 0f; }
                else { tx /= tl; ty /= tl; }
                normal[i] = new PointF(-ty, tx);

                float u = i / (float)SpineSamples;
                float widthFactor;
                if (u < 0.08f)
                {
                    // Natural ink nib touch-down: crisp entry swelling smoothly to full weight
                    float et = u / 0.08f;
                    widthFactor = 0.62f + 0.42f * (et * (2f - et));
                }
                else if (u <= 0.85f)
                {
                    // Subtle organic calligraphic pressure through the main loop & crossover
                    float phase = (u - 0.08f) / 0.77f;
                    widthFactor = 1.00f
                        + 0.13f * (float)Math.Sin(phase * Math.PI * 2.0 + 0.55)
                        - 0.06f * (float)Math.Cos(phase * Math.PI * 4.0);
                }
                else
                {
                    // Graceful lift-off flick ("提笔收锋"): smooth continuous taper to a crisp visible ink point
                    float ft = (u - 0.85f) / 0.15f;
                    float rem = 1f - ft;
                    widthFactor = 0.24f + 0.76f * (rem * (float)Math.Sqrt(rem));
                }
                halfW[i] = Math.Max(0.12f, baseHalfW * widthFactor);
            }

            var geom = new CachedRingGeometry
            {
                Width = boxW,
                Height = boxH,
                TiltDeg = tiltDeg,
                VariantSeed = variantSeed,
                ScaleFactor = scaleFactor,
                Spine = spine,
                Normal = normal,
                HalfWidth = halfW,
                LivePolyPool = new PointF[SpineSamples + 2][]
            };
            geom.CompletedPoly = BuildRibbonPolygon(geom, SpineSamples, 0f, false);

            if (slotIndex >= 0 && slotIndex < cachedRings.Length)
                cachedRings[slotIndex] = geom;
            return geom;
        }

        private static PointF[] BuildRibbonPolygon(CachedRingGeometry geom, int lastFullIdx, float frac, bool liveTipTaper)
        {
            int count = lastFullIdx + 1;
            bool hasFrac = frac > 0.01f && lastFullIdx < SpineSamples;
            int totalPts = count + (hasFrac ? 1 : 0);
            if (totalPts < 2) return null;

            // Polygon layout: left edge forward (totalPts) + rounded start cap (2 pts) + right edge backward (totalPts)
            int polyLen = totalPts * 2 + 2;
            PointF[] poly = null;
            if (liveTipTaper && geom.LivePolyPool != null && totalPts < geom.LivePolyPool.Length)
            {
                poly = geom.LivePolyPool[totalPts];
                if (poly == null || poly.Length != polyLen)
                {
                    poly = new PointF[polyLen];
                    geom.LivePolyPool[totalPts] = poly;
                }
            }
            else
            {
                poly = new PointF[polyLen];
            }

            PointF[] spine = geom.Spine;
            PointF[] normal = geom.Normal;
            float[] halfW = geom.HalfWidth;
            int tipSpan = Math.Min(6, totalPts - 1);

            for (int i = 0; i < count; i++)
            {
                float hw = halfW[i];
                if (liveTipTaper)
                {
                    int fromTip = (totalPts - 1) - i;
                    if (fromTip < tipSpan)
                    {
                        float tf = (fromTip + 0.5f) / (float)tipSpan;
                        hw *= 0.34f + 0.66f * (float)Math.Sin(tf * Math.PI * 0.5);
                    }
                }
                float ox = normal[i].X * hw;
                float oy = normal[i].Y * hw;
                poly[i] = new PointF(spine[i].X + ox, spine[i].Y + oy);
                poly[polyLen - 3 - i] = new PointF(spine[i].X - ox, spine[i].Y - oy);
            }

            if (hasFrac)
            {
                int a = lastFullIdx;
                int b = lastFullIdx + 1;
                float px = spine[a].X + (spine[b].X - spine[a].X) * frac;
                float py = spine[a].Y + (spine[b].Y - spine[a].Y) * frac;
                float nx = normal[a].X + (normal[b].X - normal[a].X) * frac;
                float ny = normal[a].Y + (normal[b].Y - normal[a].Y) * frac;
                float hw = (halfW[a] + (halfW[b] - halfW[a]) * frac) * (liveTipTaper ? 0.24f : 1f);
                poly[count] = new PointF(px + nx * hw, py + ny * hw);
                poly[count + 1] = new PointF(px - nx * hw, py - ny * hw);
            }

            // Soft rounded nib touch-down cap at start point (spine[0])
            float t0x = spine[1].X - spine[0].X;
            float t0y = spine[1].Y - spine[0].Y;
            float t0l = (float)Math.Sqrt(t0x * t0x + t0y * t0y);
            if (t0l < 1e-4f) { t0x = 1f; t0y = 0f; }
            else { t0x /= t0l; t0y /= t0l; }
            float capR = halfW[0] * 0.85f;
            poly[polyLen - 2] = new PointF(spine[0].X - t0x * capR - normal[0].X * capR * 0.45f, spine[0].Y - t0y * capR - normal[0].Y * capR * 0.45f);
            poly[polyLen - 1] = new PointF(spine[0].X - t0x * capR + normal[0].X * capR * 0.45f, spine[0].Y - t0y * capR + normal[0].Y * capR * 0.45f);

            return poly;
        }

        private void DrawProgressiveBrushRing(Graphics g, int slotIndex, RectangleF box, int variantSeed, float tiltDeg, float progress)
        {
            CachedRingGeometry geom = EnsureRingGeometry(slotIndex, box.Width, box.Height, variantSeed, tiltDeg);
            float clamped = Math.Max(0f, Math.Min(1f, progress));
            PointF[] poly;
            if (clamped >= 0.998f)
            {
                poly = geom.CompletedPoly;
            }
            else
            {
                float fIdx = clamped * SpineSamples;
                int k = Math.Max(1, Math.Min(SpineSamples, (int)fIdx));
                float frac = k < SpineSamples ? (fIdx - k) : 0f;
                poly = BuildRibbonPolygon(geom, k, frac, true);
            }
            if (poly == null || poly.Length < 4) return;

            GraphicsState saved = g.Save();
            try
            {
                g.TranslateTransform(box.X + box.Width * 0.5f, box.Y + box.Height * 0.5f);
                g.FillPolygon(inkBrush, poly);
            }
            finally
            {
                g.Restore(saved);
            }
        }

        private void DrawToolGlyph(Graphics g, InkChoiceGlyph glyph, RectangleF rect, Color color)
        {
            float pw = Math.Max(1.3f, 1.5f * scaleFactor);
            using (var pen = new Pen(color, pw) { StartCap = LineCap.Square, EndCap = LineCap.Square })
            {
                if (glyph == InkChoiceGlyph.Move)
                {
                    float mx = rect.X + rect.Width / 2f;
                    float my = rect.Y + rect.Height / 2f;
                    float arm = rect.Width * 0.44f;
                    float tip = rect.Width * 0.19f;
                    g.DrawLine(pen, mx, my - arm, mx, my + arm);
                    g.DrawLine(pen, mx - arm, my, mx + arm, my);
                    g.DrawLine(pen, mx, my - arm, mx - tip, my - arm + tip);
                    g.DrawLine(pen, mx, my - arm, mx + tip, my - arm + tip);
                    g.DrawLine(pen, mx, my + arm, mx - tip, my + arm - tip);
                    g.DrawLine(pen, mx, my + arm, mx + tip, my + arm - tip);
                    g.DrawLine(pen, mx - arm, my, mx - arm + tip, my - tip);
                    g.DrawLine(pen, mx - arm, my, mx - arm + tip, my + tip);
                    g.DrawLine(pen, mx + arm, my, mx + arm - tip, my - tip);
                    g.DrawLine(pen, mx + arm, my, mx + arm - tip, my + tip);
                }
                else if (glyph == InkChoiceGlyph.Text)
                {
                    float top = rect.Y + rect.Height * 0.14f;
                    float bot = rect.Bottom - rect.Height * 0.14f;
                    float mx = rect.X + rect.Width / 2f;
                    g.DrawLine(pen, rect.X + rect.Width * 0.14f, top, rect.Right - rect.Width * 0.14f, top);
                    g.DrawLine(pen, mx, top, mx, bot);
                    g.DrawLine(pen, mx - rect.Width * 0.2f, bot, mx + rect.Width * 0.2f, bot);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inkBrush.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// V2 tactile paper-press primary Copy button:
    /// Hand-inked slightly bowed cardstock rectangle floating over a neutral paper recess.
    /// Smoothly damped C1-continuous hover lift, tactile press sink, shadow compression, and clean rebound.
    /// </summary>
    internal sealed class PaperCopyButton : Control, IMotionControl
    {
        private const float HoverLambda = 20f;
        private const float PressDownLambda = 32f;
        private const float PressUpLambda = 22f;

        private readonly MotionEngine motion;
        private float scaleFactor = 1f;
        private bool hovered;
        private bool pressed;
        private bool keyPressed;
        private long visualPressUntilMs;
        private float hoverT;
        private float pressT;
        private Font keycapFont;
        private string shortcutLabel = "Ctrl+Enter";
        private Size cachedTextSize;
        private Size cachedKbdSize;
        private bool metricsDirty = true;

        internal float ScaleFactor
        {
            get { return scaleFactor; }
            set { scaleFactor = Math.Max(0.75f, value); metricsDirty = true; Invalidate(); }
        }

        internal Font KeycapFont
        {
            get { return keycapFont; }
            set { keycapFont = value; metricsDirty = true; Invalidate(); }
        }

        internal string ShortcutLabel
        {
            get { return shortcutLabel; }
            set { shortcutLabel = value ?? ""; metricsDirty = true; Invalidate(); }
        }

        internal PaperCopyButton(MotionEngine motionEngine, string text)
        {
            motion = motionEngine;
            Text = text;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            SetStyle(ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, false);
            TabStop = true;
            Cursor = Cursors.Hand;
            BackColor = Theme.StageRecess;
            ForeColor = Theme.Ink;

            if (motion != null)
            {
                motion.RegisterOverlayTarget(this);
                motion.RegisterAnimated(this);
            }
        }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); metricsDirty = true; Invalidate(); }
        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); metricsDirty = true; Invalidate(); }

        private void EnsureMetrics()
        {
            if (!metricsDirty) return;
            metricsDirty = false;
            cachedTextSize = TextRenderer.MeasureText(Text, Font, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            Font kf = keycapFont ?? Font;
            cachedKbdSize = !String.IsNullOrEmpty(shortcutLabel)
                ? TextRenderer.MeasureText(shortcutLabel, kf, new Size(int.MaxValue, int.MaxValue),
                    TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding)
                : Size.Empty;
        }

        internal void TriggerVisualPress()
        {
            if (motion == null) return;
            visualPressUntilMs = motion.NowMs + 140;
            motion.RequestAnimationFrame();
            Invalidate();
        }

        public bool AdvanceMotion(float dtSeconds, long nowMs)
        {
            bool visualHeld = visualPressUntilMs > 0 && nowMs < visualPressUntilMs;
            if (visualPressUntilMs > 0 && !visualHeld) visualPressUntilMs = 0;

            bool isDown = Enabled && (pressed || keyPressed || visualHeld);
            bool isHover = Enabled && hovered;
            bool reduced = MotionSettings.ReducedMotion;

            float targetH = isHover ? 1f : 0f;
            float targetP = isDown ? 1f : 0f;
            float nextH = reduced ? targetH : MotionCurves.Damp(hoverT, targetH, HoverLambda, dtSeconds, 0.004f);
            float nextP = reduced
                ? targetP
                : MotionCurves.Damp(pressT, targetP, targetP > pressT ? PressDownLambda : PressUpLambda, dtSeconds, 0.004f);

            if (Math.Abs(nextH - hoverT) > 1e-4f || Math.Abs(nextP - pressT) > 1e-4f || visualHeld)
            {
                hoverT = nextH;
                pressT = nextP;
                Invalidate();
                return true;
            }
            return false;
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            if (!Enabled)
            {
                hovered = false;
                pressed = false;
                keyPressed = false;
            }
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            if (motion != null) motion.RequestAnimationFrame();
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            if (!Enabled) return;
            hovered = true;
            if (motion != null) motion.RequestAnimationFrame();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hovered = false;
            pressed = false;
            if (motion != null) motion.RequestAnimationFrame();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Enabled || e.Button != MouseButtons.Left) return;
            Focus();
            pressed = true;
            if (motion != null) motion.RequestAnimationFrame();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            bool wasDown = pressed;
            pressed = false;
            if (motion != null) motion.RequestAnimationFrame();
            if (Enabled && wasDown && ClientRectangle.Contains(e.Location))
            {
                OnClick(EventArgs.Empty);
            }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture && pressed)
            {
                pressed = false;
                if (motion != null) motion.RequestAnimationFrame();
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!Enabled) return;
            if (e.KeyCode == Keys.Space)
            {
                keyPressed = true;
                if (motion != null) motion.RequestAnimationFrame();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Enter)
            {
                TriggerVisualPress();
                OnClick(EventArgs.Empty);
                e.Handled = true;
            }
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            if (e.KeyCode == Keys.Space && keyPressed)
            {
                keyPressed = false;
                if (motion != null) motion.RequestAnimationFrame();
                if (Enabled) OnClick(EventArgs.Empty);
                e.Handled = true;
            }
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            keyPressed = false;
            pressed = false;
            if (motion != null) motion.RequestAnimationFrame();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            EnsureMetrics();

            // Paper recess backdrop
            using (var stageBg = new SolidBrush(Theme.StageRecess))
            using (var stageBorder = new Pen(Theme.Border, 1f))
            {
                g.FillRectangle(stageBg, ClientRectangle);
                g.DrawRectangle(stageBorder, 0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            }

            float ht = hoverT;
            float pt = pressT;
            bool reduced = MotionSettings.ReducedMotion;

            float padX = Math.Max(8f, 10f * scaleFactor);
            float topBase = Math.Max(6f, 8f * scaleFactor);
            float bottomReserve = Math.Max(13f, 16f * scaleFactor);
            float cardW = Math.Max(40f, Width - padX * 2f);
            float cardH = Math.Max(28f, Height - topBase - bottomReserve);

            // Physical cardstock Y offset: hover lifts -2.4px, press sinks +5.5px
            float offsetY = reduced
                ? (pt * 2f * scaleFactor)
                : ((-2.4f * ht) * (1f - pt) + 5.5f * pt) * scaleFactor;

            var cardRect = new RectangleF(padX, topBase + offsetY, cardW, cardH);

            // Continuous 4-layer soft shadow underneath cardstock (zero layer-count pop during press/release!)
            if (Enabled)
            {
                float shadowDrop = ((10f + 2.5f * ht) * (1f - pt) + 1.8f * pt) * scaleFactor;
                float shadowH = ((12f + 1.5f * ht) * (1f - pt) + 4.8f * pt) * scaleFactor;
                float baseAlpha = (56f + 18f * ht) * (1f - pt) + 52f * pt;
                float shrinkX = (5f - 2f * ht - 1.5f * pt) * scaleFactor;

                const int layers = 4;
                for (int i = layers; i >= 1; i--)
                {
                    float spread = (i - 1) * (1.35f * (1f - pt * 0.72f)) * scaleFactor;
                    var sr = new RectangleF(
                        cardRect.X + shrinkX - spread,
                        cardRect.Bottom - shadowH * 0.45f + shadowDrop * (0.42f + 0.58f * i / layers) - spread * 0.25f,
                        Math.Max(8f, cardRect.Width - shrinkX * 2f + spread * 2f),
                        Math.Max(3f, shadowH * 0.55f + spread * 1.1f));
                    int a = Math.Max(5, (int)Math.Round(baseAlpha / (i + 0.85f)));
                    using (GraphicsPath sp = PaintHelper.RoundedRect(sr, 3f * scaleFactor + spread))
                    using (var sb = new SolidBrush(Color.FromArgb(a, Theme.Ink)))
                    {
                        g.FillPath(sb, sp);
                    }
                }
            }

            // Hand-inked slightly bowed cardstock outline
            using (GraphicsPath paperPath = CreatePaperCardPath(cardRect, scaleFactor))
            {
                Color fill = !Enabled
                    ? Theme.DisabledSurface
                    : MotionCurves.BlendColor(Theme.Surface, Color.FromArgb(250, 250, 247), pt);
                Color stroke = !Enabled
                    ? Theme.DisabledBorder
                    : MotionCurves.BlendColor(Theme.Ink, Color.FromArgb(118, 118, 112), pt * 0.85f);

                using (var fb = new SolidBrush(fill))
                using (var sp = new Pen(stroke, Math.Max(1.8f, 2.1f * scaleFactor)) { LineJoin = LineJoin.Round })
                {
                    g.FillPath(fb, paperPath);
                    g.DrawPath(sp, paperPath);
                }
            }

            // Card content: crisp monochrome copy glyph + title + Ctrl+Enter keycap
            Color textColor = !Enabled ? Theme.DisabledText : MotionCurves.BlendColor(Theme.Ink, Color.FromArgb(52, 52, 48), pt);
            Size textSz = cachedTextSize;
            int iconSize = Math.Max(12, (int)Math.Round(14f * scaleFactor));
            int gap = Math.Max(6, (int)Math.Round(8f * scaleFactor));
            Font kf = keycapFont ?? Font;
            bool showKeycap = !String.IsNullOrEmpty(shortcutLabel) && cardRect.Width > textSz.Width + iconSize + 90f * scaleFactor;
            Size kbdSz = showKeycap ? cachedKbdSize : Size.Empty;
            int kbdPadX = Math.Max(5, (int)Math.Round(6f * scaleFactor));
            int kbdBoxW = showKeycap ? kbdSz.Width + kbdPadX * 2 : 0;
            int kbdBoxH = showKeycap ? Math.Max(18, kbdSz.Height + Math.Max(4, (int)Math.Round(4f * scaleFactor))) : 0;

            int totalW = iconSize + gap + textSz.Width + (showKeycap ? gap + kbdBoxW : 0);
            float cx = cardRect.X + Math.Max(6f, (cardRect.Width - totalW) / 2f);

            // Copy icon
            float iy = cardRect.Y + (cardRect.Height - iconSize) / 2f;
            float ipw = Math.Max(1.3f, 1.5f * scaleFactor);
            using (var ipen = new Pen(textColor, ipw))
            {
                float backW = iconSize * 0.62f;
                float frontOff = iconSize * 0.28f;
                g.DrawRectangle(ipen, cx + frontOff, iy + frontOff, backW, backW);
                g.DrawLines(ipen, new[]
                {
                    new PointF(cx + frontOff, iy + backW + 0.5f),
                    new PointF(cx + 0.5f, iy + backW + 0.5f),
                    new PointF(cx + 0.5f, iy + 0.5f),
                    new PointF(cx + backW + 0.5f, iy + 0.5f),
                    new PointF(cx + backW + 0.5f, iy + frontOff)
                });
            }
            cx += iconSize + gap;

            var labelRect = new Rectangle((int)Math.Round(cx), (int)Math.Round(cardRect.Y), textSz.Width + 4, (int)Math.Round(cardRect.Height));
            TextRenderer.DrawText(g, Text, Font, labelRect, textColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            cx += textSz.Width + gap;

            if (showKeycap)
            {
                var kbdRect = new Rectangle(
                    (int)Math.Round(cx),
                    (int)Math.Round(cardRect.Y + (cardRect.Height - kbdBoxH) / 2f),
                    kbdBoxW,
                    kbdBoxH);
                using (var kb = new SolidBrush(Theme.Surface))
                using (var kp = new Pen(Enabled ? Theme.Ink : Theme.DisabledBorder, Math.Max(1.2f, 1.4f * scaleFactor)))
                {
                    g.FillRectangle(kb, kbdRect);
                    g.DrawRectangle(kp, kbdRect);
                }
                TextRenderer.DrawText(g, shortcutLabel, kf, kbdRect, textColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            }

            if (Focused && ShowFocusCues)
            {
                RectangleF fr = RectangleF.Inflate(cardRect, 2.5f * scaleFactor, 2.5f * scaleFactor);
                PaintHelper.DrawFocusRing(g, fr, 2f * scaleFactor, scaleFactor);
            }

            if (motion != null)
                motion.PaintLiquidOverlay(g, this);
        }

        private static GraphicsPath CreatePaperCardPath(RectangleF r, float scale)
        {
            float bowY = Math.Min(1.6f * scale, r.Height * 0.04f);
            float bowX = Math.Min(1.5f * scale, r.Width * 0.012f);
            var path = new GraphicsPath();
            PointF tl = new PointF(r.Left + bowX * 0.4f, r.Top + bowY * 0.5f);
            PointF tr = new PointF(r.Right - bowX * 0.4f, r.Top + bowY * 0.45f);
            PointF br = new PointF(r.Right - bowX * 0.35f, r.Bottom - bowY * 0.45f);
            PointF bl = new PointF(r.Left + bowX * 0.45f, r.Bottom - bowY * 0.55f);

            path.AddBezier(tl,
                new PointF(r.Left + r.Width * 0.33f, r.Top - bowY * 0.4f),
                new PointF(r.Left + r.Width * 0.67f, r.Top - bowY * 0.35f), tr);
            path.AddBezier(tr,
                new PointF(r.Right + bowX * 0.6f, r.Top + r.Height * 0.33f),
                new PointF(r.Right + bowX * 0.65f, r.Top + r.Height * 0.67f), br);
            path.AddBezier(br,
                new PointF(r.Left + r.Width * 0.67f, r.Bottom + bowY * 0.4f),
                new PointF(r.Left + r.Width * 0.33f, r.Bottom + bowY * 0.35f), bl);
            path.AddBezier(bl,
                new PointF(r.Left - bowX * 0.65f, r.Top + r.Height * 0.67f),
                new PointF(r.Left - bowX * 0.6f, r.Top + r.Height * 0.33f), tl);
            path.CloseFigure();
            return path;
        }
    }

    internal enum MangaButtonKind
    {
        Outline,
        DashedImport,
        Link
    }

    /// <summary>
    /// Crisp monochrome interactive button with C1-continuous damped hover lift + growing hard ink shadow
    /// (or ink underline sweep for Link style), continuous press collapse, clean release recovery, and visible keyboard focus.
    /// </summary>
    internal sealed class MangaButton : Control, IMotionControl
    {
        private const float HoverLambda = 20f;
        private const float PressDownLambda = 32f;
        private const float PressUpLambda = 22f;

        private readonly MotionEngine motion;
        private readonly MangaButtonKind kind;
        private float scaleFactor = 1f;
        private bool hovered;
        private bool pressed;
        private bool keyPressed;
        private float hoverT;
        private float pressT;
        private Size cachedLinkSize;
        private bool linkSizeDirty = true;

        internal float ScaleFactor
        {
            get { return scaleFactor; }
            set { scaleFactor = Math.Max(0.75f, value); linkSizeDirty = true; Invalidate(); }
        }

        internal MangaButton(MotionEngine motionEngine, string text, MangaButtonKind buttonKind)
        {
            motion = motionEngine;
            kind = buttonKind;
            Text = text;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            SetStyle(ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, false);
            TabStop = true;
            Cursor = Cursors.Hand;
            BackColor = Theme.Surface;
            ForeColor = Theme.Ink;

            if (motion != null)
            {
                motion.RegisterOverlayTarget(this);
                motion.RegisterAnimated(this);
            }
        }

        internal int MeasurePreferredWidth(UiScale ui, int padXDip, int minWidthDip)
        {
            Size sz = ui.Measure(Text, Font);
            int shadowRoom = kind == MangaButtonKind.Link ? ui.Px(4) : ui.Px(8);
            return Math.Max(ui.Px(minWidthDip), sz.Width + ui.Px(padXDip * 2) + shadowRoom);
        }

        public bool AdvanceMotion(float dtSeconds, long nowMs)
        {
            bool isDown = Enabled && (pressed || keyPressed);
            bool isHover = Enabled && hovered;
            bool reduced = MotionSettings.ReducedMotion;

            float targetH = isHover ? 1f : 0f;
            float targetP = isDown ? 1f : 0f;
            float nextH = reduced ? targetH : MotionCurves.Damp(hoverT, targetH, HoverLambda, dtSeconds, 0.004f);
            float nextP = reduced
                ? targetP
                : MotionCurves.Damp(pressT, targetP, targetP > pressT ? PressDownLambda : PressUpLambda, dtSeconds, 0.004f);
            if (Math.Abs(nextH - hoverT) > 1e-4f || Math.Abs(nextP - pressT) > 1e-4f)
            {
                hoverT = nextH;
                pressT = nextP;
                Invalidate();
                return true;
            }
            return false;
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            if (!Enabled) { hovered = false; pressed = false; keyPressed = false; }
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            if (motion != null) motion.RequestAnimationFrame();
            Invalidate();
        }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); linkSizeDirty = true; Invalidate(); }
        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); linkSizeDirty = true; Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); if (Enabled) { hovered = true; if (motion != null) motion.RequestAnimationFrame(); } }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = false; pressed = false; if (motion != null) motion.RequestAnimationFrame(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Enabled || e.Button != MouseButtons.Left) return;
            Focus();
            pressed = true;
            if (motion != null) motion.RequestAnimationFrame();
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            bool wasDown = pressed;
            pressed = false;
            if (motion != null) motion.RequestAnimationFrame();
            if (Enabled && wasDown && ClientRectangle.Contains(e.Location))
                OnClick(EventArgs.Empty);
        }
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture && pressed)
            {
                pressed = false;
                if (motion != null) motion.RequestAnimationFrame();
            }
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!Enabled) return;
            if (e.KeyCode == Keys.Space) { keyPressed = true; if (motion != null) motion.RequestAnimationFrame(); e.Handled = true; }
            else if (e.KeyCode == Keys.Enter) { OnClick(EventArgs.Empty); e.Handled = true; }
        }
        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            if (e.KeyCode == Keys.Space && keyPressed)
            {
                keyPressed = false;
                if (motion != null) motion.RequestAnimationFrame();
                if (Enabled) OnClick(EventArgs.Empty);
                e.Handled = true;
            }
        }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); keyPressed = false; pressed = false; if (motion != null) motion.RequestAnimationFrame(); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            Color outer = Parent != null ? Parent.BackColor : Theme.Surface;
            using (var clear = new SolidBrush(outer))
                g.FillRectangle(clear, ClientRectangle);

            float ht = hoverT;
            float pt = pressT;
            bool reduced = MotionSettings.ReducedMotion;

            if (kind == MangaButtonKind.Link)
            {
                float dy = reduced ? 0f : (-1.1f * ht + 1.8f * pt) * scaleFactor;
                Color ink = !Enabled ? Theme.DisabledText : MotionCurves.BlendColor(Theme.InkSecondary, Theme.Ink, ht);
                var tr = new Rectangle(2, (int)Math.Round(dy), Math.Max(1, Width - 4), Height);
                TextRenderer.DrawText(g, Text, Font, tr, ink,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

                if (Enabled)
                {
                    if (linkSizeDirty)
                    {
                        cachedLinkSize = TextRenderer.MeasureText(Text, Font, new Size(int.MaxValue, int.MaxValue),
                            TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                        linkSizeDirty = false;
                    }
                    float left = (Width - cachedLinkSize.Width) / 2f;
                    float lineW = cachedLinkSize.Width * (0.35f + 0.65f * ht);
                    float y = Math.Min(Height - 2f, (Height + cachedLinkSize.Height) / 2f + 1f + dy);
                    int alpha = (int)Math.Round(110f + 145f * ht);
                    using (var pen = new Pen(Color.FromArgb(alpha, Theme.Ink), Math.Max(1.2f, 1.4f * scaleFactor)))
                        g.DrawLine(pen, left, y, left + lineW, y);
                }

                if (Focused && ShowFocusCues)
                    PaintHelper.DrawFocusRing(g, new RectangleF(2f, 2f, Math.Max(4f, Width - 4f), Math.Max(4f, Height - 4f)), 1f, scaleFactor);
            }
            else
            {
                int reserve = Math.Max(4, (int)Math.Round(4.5f * scaleFactor));
                float baseLeft = reserve * 0.5f;
                float baseTop = reserve * 0.65f;
                float bodyW = Math.Max(8f, Width - reserve * 1.45f);
                float bodyH = Math.Max(8f, Height - reserve * 1.55f);

                float liftX = reduced ? 0f : ((-1.6f * ht) * (1f - pt) + 1.0f * pt) * scaleFactor;
                float liftY = reduced ? 0f : ((-2.3f * ht) * (1f - pt) + 1.0f * pt) * scaleFactor;
                var body = new RectangleF(baseLeft + liftX, baseTop + liftY, bodyW, bodyH);

                // Hard ink shadow grows smoothly on hover and collapses cleanly on press
                if (Enabled && (ht > 0.02f || pt > 0.02f))
                {
                    float shX = ((3.5f * ht) * (1f - pt) + 0.8f * pt) * scaleFactor;
                    float shY = ((4.2f * ht) * (1f - pt) + 0.8f * pt) * scaleFactor;
                    if (shX > 0.4f || shY > 0.4f)
                    {
                        using (var sb = new SolidBrush(Theme.Ink))
                            g.FillRectangle(sb, body.X + shX, body.Y + shY, body.Width, body.Height);
                    }
                }

                // Continuous monochrome press fill/ink transition (eliminates abrupt pt > 0.45 binary pop)
                Color bg = !Enabled ? Theme.DisabledSurface : MotionCurves.BlendColor(Theme.Surface, Theme.Ink, pt);
                Color fg = !Enabled ? Theme.DisabledText : MotionCurves.BlendColor(Theme.Ink, Theme.Surface, pt);
                Color border = !Enabled ? Theme.DisabledBorder : Theme.Ink;

                using (var fb = new SolidBrush(bg))
                using (var bp = new Pen(border, Math.Max(1.4f, 1.5f * scaleFactor)))
                {
                    if (kind == MangaButtonKind.DashedImport && ht < 0.35f && pt < 0.25f)
                    {
                        bp.DashStyle = DashStyle.Custom;
                        bp.DashPattern = new[] { 3.5f, 2.5f };
                    }
                    g.FillRectangle(fb, body);
                    g.DrawRectangle(bp, body.X, body.Y, body.Width, body.Height);
                }

                if (kind == MangaButtonKind.DashedImport)
                {
                    float plusSize = Math.Max(10f, 12f * scaleFactor);
                    float cx = body.X + body.Width / 2f;
                    float cy = body.Y + body.Height * 0.36f;
                    using (var pp = new Pen(fg, Math.Max(1.5f, 1.7f * scaleFactor)))
                    {
                        g.DrawLine(pp, cx - plusSize / 2f, cy, cx + plusSize / 2f, cy);
                        g.DrawLine(pp, cx, cy - plusSize / 2f, cx, cy + plusSize / 2f);
                    }
                    var tr = new Rectangle((int)Math.Round(body.X + 2), (int)Math.Round(body.Y + body.Height * 0.54f),
                        Math.Max(1, (int)Math.Round(body.Width - 4)), Math.Max(1, (int)Math.Round(body.Height * 0.42f)));
                    TextRenderer.DrawText(g, Text, Font, tr, fg,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                }
                else
                {
                    var tr = Rectangle.Round(body);
                    tr.Inflate(-Math.Max(3, (int)Math.Round(4f * scaleFactor)), 0);
                    TextRenderer.DrawText(g, Text, Font, tr, fg,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                }

                if (Focused && ShowFocusCues)
                    PaintHelper.DrawFocusRing(g, RectangleF.Inflate(body, 2f * scaleFactor, 2f * scaleFactor), 1f, scaleFactor);
            }

            if (motion != null)
                motion.PaintLiquidOverlay(g, this);
        }
    }

    /// <summary>
    /// Crisp 4-color ink swatches for quick text fill selection (plus full RGB dialog entry beside it).
    /// Supports keyboard Left/Right/Up/Down focus navigation + Enter/Space apply, with smooth damped hover & press.
    /// </summary>
    internal sealed class MangaSwatchStrip : Control, IMotionControl
    {
        private const float HoverLambda = 20f;
        private const float PressLambda = 28f;

        private readonly MotionEngine motion;
        private readonly Color[] swatches =
        {
            Color.FromArgb(23, 23, 21),    // 墨黑
            Color.FromArgb(201, 42, 42),   // 朱红
            Color.FromArgb(29, 78, 216),   // 靛蓝
            Color.FromArgb(255, 255, 255)  // 纸白
        };
        private readonly float[] hoverT = new float[4];
        private readonly float[] pressT = new float[4];
        private Rectangle[] rects = new Rectangle[4];
        private Color activeColor = Color.Black;
        private int focusedIdx;
        private int hoveredIdx = -1;
        private int pressedIdx = -1;
        private float scaleFactor = 1f;

        internal event Action<Color> SwatchPicked;

        internal float ScaleFactor
        {
            get { return scaleFactor; }
            set { scaleFactor = Math.Max(0.75f, value); Recalc(); Invalidate(); }
        }

        internal Color ActiveColor
        {
            get { return activeColor; }
            set
            {
                activeColor = value;
                for (int i = 0; i < swatches.Length; i++)
                {
                    if (SameRgb(swatches[i], activeColor))
                    {
                        focusedIdx = i;
                        break;
                    }
                }
                Invalidate();
            }
        }

        internal int FocusedIndex { get { return focusedIdx; } }

        internal MangaSwatchStrip(MotionEngine motionEngine)
        {
            motion = motionEngine;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            BackColor = Theme.Surface;
            Cursor = Cursors.Hand;
            if (motion != null)
            {
                motion.RegisterOverlayTarget(this);
                motion.RegisterAnimated(this);
            }
        }

        internal int PreferredWidth(UiScale ui)
        {
            int sz = ui.Px(21);
            int gap = ui.Px(9);
            return sz * swatches.Length + gap * (swatches.Length - 1) + ui.Px(10);
        }

        private void Recalc()
        {
            int sz = Math.Max(16, (int)Math.Round(21f * scaleFactor));
            int gap = Math.Max(6, (int)Math.Round(9f * scaleFactor));
            int total = sz * swatches.Length + gap * (swatches.Length - 1);
            int x = Math.Max(4, Width - total - 4);
            int y = (Height - sz) / 2;
            for (int i = 0; i < swatches.Length; i++)
            {
                rects[i] = new Rectangle(x + i * (sz + gap), y, sz, sz);
            }
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Recalc(); }

        public bool AdvanceMotion(float dtSeconds, long nowMs)
        {
            bool dirty = false;
            bool reduced = MotionSettings.ReducedMotion;
            for (int i = 0; i < swatches.Length; i++)
            {
                float targetH = i == hoveredIdx ? 1f : 0f;
                float targetP = i == pressedIdx ? 1f : 0f;
                float nextH = reduced ? targetH : MotionCurves.Damp(hoverT[i], targetH, HoverLambda, dtSeconds, 0.004f);
                float nextP = reduced ? targetP : MotionCurves.Damp(pressT[i], targetP, PressLambda, dtSeconds, 0.004f);
                if (Math.Abs(nextH - hoverT[i]) > 1e-4f || Math.Abs(nextP - pressT[i]) > 1e-4f)
                {
                    hoverT[i] = nextH;
                    pressT[i] = nextP;
                    dirty = true;
                }
            }
            if (dirty) Invalidate();
            return dirty;
        }

        private int Hit(Point pt)
        {
            for (int i = 0; i < rects.Length; i++)
            {
                if (Rectangle.Inflate(rects[i], 3, 3).Contains(pt)) return i;
            }
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = Hit(e.Location);
            if (idx != hoveredIdx)
            {
                hoveredIdx = idx;
                Cursor = idx >= 0 ? Cursors.Hand : Cursors.Default;
                if (motion != null) motion.RequestAnimationFrame();
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hoveredIdx = -1;
            pressedIdx = -1;
            if (motion != null) motion.RequestAnimationFrame();
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            pressedIdx = Hit(e.Location);
            if (pressedIdx >= 0) focusedIdx = pressedIdx;
            if (motion != null) motion.RequestAnimationFrame();
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            int idx = Hit(e.Location);
            int was = pressedIdx;
            pressedIdx = -1;
            if (motion != null) motion.RequestAnimationFrame();
            if (idx >= 0 && idx == was)
            {
                focusedIdx = idx;
                if (SwatchPicked != null) SwatchPicked(swatches[idx]);
            }
            Invalidate();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture && pressedIdx != -1)
            {
                pressedIdx = -1;
                if (motion != null) motion.RequestAnimationFrame();
            }
        }

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Left || keyData == Keys.Right || keyData == Keys.Up || keyData == Keys.Down)
                return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!Enabled || swatches.Length == 0) return;
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Up)
            {
                focusedIdx = (focusedIdx - 1 + swatches.Length) % swatches.Length;
                Invalidate();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Down)
            {
                focusedIdx = (focusedIdx + 1) % swatches.Length;
                Invalidate();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                if (focusedIdx >= 0 && focusedIdx < swatches.Length)
                {
                    if (SwatchPicked != null) SwatchPicked(swatches[focusedIdx]);
                    if (motion != null)
                    {
                        Rectangle sr = rects[focusedIdx];
                        Point sp = PointToScreen(new Point(sr.Left + sr.Width / 2, sr.Top + sr.Height / 2));
                        Form form = FindForm();
                        if (form != null)
                        {
                            Point fp = form.PointToClient(sp);
                            motion.TriggerRippleAtFormPoint(fp.X, fp.Y, 0.72f);
                        }
                    }
                }
                Invalidate();
                e.Handled = true;
            }
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            pressedIdx = -1;
            if (motion != null) motion.RequestAnimationFrame();
            Invalidate();
        }

        private static bool SameRgb(Color a, Color b)
        {
            if (a.R == b.R && a.G == b.G && a.B == b.B) return true;
            bool aBlack = a.R <= 26 && a.G <= 26 && a.B <= 26;
            bool bBlack = b.R <= 26 && b.G <= 26 && b.B <= 26;
            return aBlack && bBlack;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var bg = new SolidBrush(BackColor)) g.FillRectangle(bg, ClientRectangle);

            bool reduced = MotionSettings.ReducedMotion;
            for (int i = 0; i < swatches.Length; i++)
            {
                Rectangle r = rects[i];
                bool selected = SameRgb(swatches[i], activeColor);
                float ht = hoverT[i];
                float pt = pressT[i];
                float dx = reduced ? 0f : ((-1.0f * ht) * (1f - pt) + 0.5f * pt) * scaleFactor;
                float dy = reduced ? 0f : ((-2.0f * ht) * (1f - pt) + 1.0f * pt) * scaleFactor;
                var box = new RectangleF(r.X + dx, r.Y + dy, r.Width, r.Height);

                float shFactor = ht * (1f - pt);
                if (shFactor > 0.04f)
                {
                    using (var sh = new SolidBrush(Theme.Ink))
                        g.FillRectangle(sh, box.X + 2.5f * shFactor * scaleFactor, box.Y + 3f * shFactor * scaleFactor, box.Width, box.Height);
                }
                if (selected)
                {
                    RectangleF outer = RectangleF.Inflate(box, 2.5f * scaleFactor, 2.5f * scaleFactor);
                    using (var wb = new SolidBrush(Theme.Surface))
                    using (var op = new Pen(Theme.Ink, Math.Max(1.4f, 1.6f * scaleFactor)))
                    {
                        g.FillRectangle(wb, outer);
                        g.DrawRectangle(op, outer.X, outer.Y, outer.Width, outer.Height);
                    }
                }
                using (var fb = new SolidBrush(swatches[i]))
                using (var bp = new Pen(Theme.Ink, Math.Max(1.3f, 1.5f * scaleFactor)))
                {
                    g.FillRectangle(fb, box);
                    g.DrawRectangle(bp, box.X, box.Y, box.Width, box.Height);
                }
            }

            if (Focused && ShowFocusCues && focusedIdx >= 0 && focusedIdx < rects.Length)
            {
                Rectangle fr = rects[focusedIdx];
                PaintHelper.DrawFocusRing(g, RectangleF.Inflate(fr, 4f * scaleFactor, 4f * scaleFactor), 1f, scaleFactor);
            }

            if (motion != null)
                motion.PaintLiquidOverlay(g, this);
        }
    }

    /// <summary>
    /// Compact monochrome segmented toggle strip (e.g. 描边: 关 / 白边 / 墨边) with smooth damped hover sweep.
    /// </summary>
    internal sealed class MangaSegStrip : Control, IMotionControl
    {
        private const float HoverLambda = 20f;

        private readonly MotionEngine motion;
        private readonly string[] labels;
        private readonly float[] hoverT;
        private int selectedIndex;
        private int hoveredIndex = -1;
        private float scaleFactor = 1f;

        internal event EventHandler SelectedIndexChanged;

        internal int SelectedIndex
        {
            get { return selectedIndex; }
            set
            {
                if (value < -1 || value >= labels.Length || selectedIndex == value) return;
                selectedIndex = value;
                Invalidate();
            }
        }

        internal float ScaleFactor
        {
            get { return scaleFactor; }
            set { scaleFactor = Math.Max(0.75f, value); Invalidate(); }
        }

        internal MangaSegStrip(MotionEngine motionEngine, string[] segmentLabels)
        {
            motion = motionEngine;
            labels = segmentLabels;
            hoverT = new float[labels.Length];
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            BackColor = Theme.Surface;
            Cursor = Cursors.Hand;
            if (motion != null)
            {
                motion.RegisterOverlayTarget(this);
                motion.RegisterAnimated(this);
            }
        }

        internal int PreferredWidth(UiScale ui)
        {
            int pad = ui.Px(11);
            int w = 4;
            for (int i = 0; i < labels.Length; i++)
                w += ui.Measure(labels[i], Font).Width + pad * 2;
            return Math.Max(ui.Px(96), w);
        }

        public bool AdvanceMotion(float dtSeconds, long nowMs)
        {
            bool dirty = false;
            bool reduced = MotionSettings.ReducedMotion;
            for (int i = 0; i < labels.Length; i++)
            {
                float target = i == hoveredIndex ? 1f : 0f;
                float next = reduced ? target : MotionCurves.Damp(hoverT[i], target, HoverLambda, dtSeconds, 0.004f);
                if (Math.Abs(next - hoverT[i]) > 1e-4f)
                {
                    hoverT[i] = next;
                    dirty = true;
                }
            }
            if (dirty) Invalidate();
            return dirty;
        }

        private Rectangle CellRect(int index)
        {
            int innerW = Math.Max(1, Width - 4);
            int x0 = 2 + innerW * index / labels.Length;
            int x1 = 2 + innerW * (index + 1) / labels.Length;
            return new Rectangle(x0, 2, Math.Max(1, x1 - x0), Math.Max(1, Height - 4));
        }

        private int Hit(Point pt)
        {
            for (int i = 0; i < labels.Length; i++)
            {
                if (CellRect(i).Contains(pt)) return i;
            }
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = Hit(e.Location);
            if (idx != hoveredIndex)
            {
                hoveredIndex = idx;
                if (motion != null) motion.RequestAnimationFrame();
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hoveredIndex = -1;
            if (motion != null) motion.RequestAnimationFrame();
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            int idx = Hit(e.Location);
            if (idx >= 0 && idx != selectedIndex)
            {
                selectedIndex = idx;
                Invalidate();
                if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
            }
        }

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Left || keyData == Keys.Right) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Left)
            {
                selectedIndex = selectedIndex <= 0 ? labels.Length - 1 : selectedIndex - 1;
                Invalidate();
                if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Right)
            {
                selectedIndex = selectedIndex >= labels.Length - 1 ? 0 : selectedIndex + 1;
                Invalidate();
                if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
                e.Handled = true;
            }
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var bg = new SolidBrush(Theme.Surface)) g.FillRectangle(bg, ClientRectangle);

            for (int i = 0; i < labels.Length; i++)
            {
                Rectangle r = CellRect(i);
                bool active = i == selectedIndex;
                float ht = hoverT[i];

                if (active)
                {
                    using (var ab = new SolidBrush(Theme.Ink)) g.FillRectangle(ab, r);
                }
                else if (ht > 0.02f)
                {
                    using (var hb = new SolidBrush(Color.FromArgb((int)Math.Round(ht * 255f), Theme.SurfaceHover)))
                        g.FillRectangle(hb, r);
                    float pad = Math.Max(3f, 4f * scaleFactor);
                    float sw = Math.Max(2f, (r.Width - pad * 2f) * ht);
                    using (var sp = new Pen(Theme.Ink, Math.Max(1.3f, 1.5f * scaleFactor)))
                        g.DrawLine(sp, r.Left + pad, r.Bottom - 2f, r.Left + pad + sw, r.Bottom - 2f);
                }

                if (i > 0)
                {
                    using (var dp = new Pen(Theme.Divider, 1f))
                        g.DrawLine(dp, r.Left, r.Top, r.Left, r.Bottom);
                }

                TextRenderer.DrawText(g, labels[i], Font, r, active ? Theme.Surface : Theme.Ink,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            }

            using (var bp = new Pen(Theme.Ink, Math.Max(1.4f, 1.5f * scaleFactor)))
                g.DrawRectangle(bp, 1.5f, 1.5f, Math.Max(2f, Width - 3f), Math.Max(2f, Height - 3f));

            if (Focused && ShowFocusCues)
                PaintHelper.DrawFocusRing(g, new RectangleF(1f, 1f, Math.Max(4f, Width - 2f), Math.Max(4f, Height - 2f)), 1f, scaleFactor);

            if (motion != null)
                motion.PaintLiquidOverlay(g, this);
        }
    }

    /// <summary>
    /// Crisp white manga sheet container with 2px near-black ink border and liquid overlay participation.
    /// </summary>
    internal sealed class MangaSheetPanel : Panel
    {
        private readonly MotionEngine motion;
        private float scaleFactor = 1f;
        private int headerDividerY = -1;
        private int footerDividerY = -1;
        private int[] innerRuleYs = new int[0];

        internal float ScaleFactor
        {
            get { return scaleFactor; }
            set { scaleFactor = Math.Max(0.75f, value); Invalidate(); }
        }

        internal int HeaderDividerY
        {
            get { return headerDividerY; }
            set { if (headerDividerY != value) { headerDividerY = value; Invalidate(); } }
        }

        internal int FooterDividerY
        {
            get { return footerDividerY; }
            set { if (footerDividerY != value) { footerDividerY = value; Invalidate(); } }
        }

        internal void SetInnerRuleYs(params int[] ys)
        {
            innerRuleYs = ys ?? new int[0];
            Invalidate();
        }

        internal MangaSheetPanel(MotionEngine motionEngine)
        {
            motion = motionEngine;
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Theme.Surface;
            Margin = Padding.Empty;
            Padding = Padding.Empty;
            if (motion != null)
                motion.RegisterOverlayTarget(this);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;

            if (headerDividerY > 0)
            {
                using (var hp = new Pen(Theme.Ink, Math.Max(1.4f, 1.5f * scaleFactor)))
                    g.DrawLine(hp, 2, headerDividerY, Math.Max(2, Width - 3), headerDividerY);
            }
            if (footerDividerY > 0)
            {
                using (var fp = new Pen(Theme.Divider, 1f))
                    g.DrawLine(fp, 2, footerDividerY, Math.Max(2, Width - 3), footerDividerY);
            }
            if (innerRuleYs.Length > 0)
            {
                using (var rp = new Pen(Theme.Divider, 1f))
                {
                    for (int i = 0; i < innerRuleYs.Length; i++)
                    {
                        int y = innerRuleYs[i];
                        if (y > 2 && y < Height - 2)
                            g.DrawLine(rp, 2, y, Math.Max(2, Width - 3), y);
                    }
                }
            }

            float bw = Math.Max(1.8f, 2f * scaleFactor);
            float half = bw / 2f;
            using (var bp = new Pen(Theme.Ink, bw))
                g.DrawRectangle(bp, half, half, Math.Max(1f, Width - bw), Math.Max(1f, Height - bw));

            if (motion != null)
                motion.PaintLiquidOverlay(g, this);
        }
    }

    /// <summary>
    /// Quiet breathing monochrome paper/halftone spacer band inside the right sheet (never covers readable text).
    /// </summary>
    internal sealed class SheetBreatheStrip : Control
    {
        private readonly MotionEngine motion;

        internal SheetBreatheStrip(MotionEngine motionEngine)
        {
            motion = motionEngine;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = false;
            BackColor = Theme.MountBg;
            if (motion != null)
                motion.RegisterFieldTarget(this);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (motion != null)
            {
                motion.PaintBreathingField(e.Graphics, this, e.ClipRectangle, Theme.MountBg, 14f, 40, 0.88f, false, 0);
                motion.PaintLiquidOverlay(e.Graphics, this);
            }
            else
            {
                using (var bg = new SolidBrush(Theme.MountBg))
                    e.Graphics.FillRectangle(bg, e.ClipRectangle);
            }
            using (var pen = new Pen(Theme.Divider, 1f))
            {
                e.Graphics.DrawLine(pen, 0, 0, Width, 0);
                e.Graphics.DrawLine(pen, 0, Math.Max(0, Height - 1), Width, Math.Max(0, Height - 1));
            }
        }
    }
}
