using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace EmojiGenerator
{
    /// <summary>
    /// Horizontal full-color template shelf ("① 挑表情") backed by real Library.Templates.
    /// Supports C1-continuous damped hover/press, pointer-distance + dt driven edge auto-scroll,
    /// live horizontal animated make-way drag-reorder with monochrome halftone drop-target,
    /// smooth drop settle, cached exact-size thumbnails, and immediate persistence via MoveRequested.
    /// </summary>
    internal sealed class AssetStripControl : AccessibleChoiceControl, IMotionControl
    {
        private const float HoverLambda = 20f;
        private const float PressDownLambda = 30f;
        private const float PressUpLambda = 22f;
        private const float MakeWayLambda = 20f;
        private const float SettleLambda = 24f;
        private const float DragLiftLambda = 22f;
        private const float ScrollLambda = 18f;

        private sealed class TileSlot
        {
            internal Template Template;
            internal Bitmap Thumb;
            internal Bitmap ScaledThumb;
            internal int ScaledThumbSize;
            internal float VisualX;
            internal float SettleY;
            internal float HoverT;
            internal float PressT;
        }

        private struct SavedTileMotion
        {
            internal float VisualX;
            internal float SettleY;
            internal float HoverT;
            internal float PressT;
        }

        private readonly MotionEngine motion;
        private readonly List<TileSlot> slots = new List<TileSlot>();
        private float scaleFactor = 1f;
        private bool compactMode;
        private Font indexFont;
        private Font tagFont;

        private int selectedIndex = -1;
        private int hoveredIndex = -1;
        private int pressedIndex = -1;
        private int scrollX;
        private float scrollXf;
        private float scrollTargetX;

        // Drag-to-reorder state (live animated make-way + pointer-distance dt auto-scroll + monochrome halftone drop slot)
        private int dragOrigIndex = -1;
        private int dragTargetIndex = -1;
        private bool leftDown;
        private bool dragging;
        private bool handlingMouseUp;
        private Point dragStartClient;
        private Point dragPointerClient;
        private float dragOffsetX;
        private float dragOffsetY;
        private PointF dragGhostPos;
        private float dragLiftT;
        private TileSlot draggedSlot;

        internal event EventHandler SelectedTemplateChanged;
        internal event Action<Template, int> MoveRequested;

        protected override int ChoiceCount { get { return slots.Count; } }
        protected override int CurrentChoice { get { return selectedIndex; } }
        protected override string ChoiceName(int index) { return slots[index].Template.Name; }
        protected override Rectangle ChoiceBounds(int index)
        {
            return Rectangle.Round(VisibleCardBounds(index, MotionSettings.ReducedMotion));
        }
        protected override void Choose(int index) { SelectIndex(index, true); }

        internal Template SelectedTemplate
        {
            get { return selectedIndex >= 0 && selectedIndex < slots.Count ? slots[selectedIndex].Template : null; }
        }

        internal float ScaleFactor
        {
            get { return scaleFactor; }
            set { scaleFactor = Math.Max(0.75f, value); InvalidateScaledThumbs(); SnapPositions(); Invalidate(); }
        }

        internal bool CompactMode
        {
            get { return compactMode; }
            set { if (compactMode != value) { compactMode = value; InvalidateScaledThumbs(); SnapPositions(); Invalidate(); } }
        }

        internal Font IndexFont { get { return indexFont; } set { indexFont = value; Invalidate(); } }
        internal Font TagFont { get { return tagFont; } set { tagFont = value; Invalidate(); } }

        internal AssetStripControl(MotionEngine motionEngine)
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

        internal void Reload(IReadOnlyList<Template> templates, Template selected)
        {
            bool hadExisting = slots.Count > 0;
            var existingThumbs = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
            var existingMotion = new Dictionary<string, SavedTileMotion>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < slots.Count; i++)
            {
                TileSlot s = slots[i];
                if (!existingMotion.ContainsKey(s.Template.Key))
                {
                    existingMotion[s.Template.Key] = new SavedTileMotion
                    {
                        VisualX = s.VisualX,
                        SettleY = s.SettleY,
                        HoverT = s.HoverT,
                        PressT = s.PressT
                    };
                }
                if (s.ScaledThumb != null)
                {
                    s.ScaledThumb.Dispose();
                    s.ScaledThumb = null;
                }
                if (s.Thumb != null && !existingThumbs.ContainsKey(s.Template.ImagePath))
                    existingThumbs[s.Template.ImagePath] = s.Thumb;
                else if (s.Thumb != null)
                    s.Thumb.Dispose();
            }
            slots.Clear();

            int maxScroll = Math.Max(0, PadX * 2 + templates.Count * TileWidth + Math.Max(0, templates.Count - 1) * TileGap - Width);
            scrollXf = Math.Max(0f, Math.Min(maxScroll, scrollXf));
            scrollTargetX = Math.Max(0f, Math.Min(maxScroll, scrollTargetX));
            scrollX = (int)Math.Round(scrollXf);

            var usedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool needsMotion = false;
            bool reduced = MotionSettings.ReducedMotion;

            for (int i = 0; i < templates.Count; i++)
            {
                Template t = templates[i];
                Bitmap thumb;
                if (existingThumbs.TryGetValue(t.ImagePath, out thumb))
                {
                    usedPaths.Add(t.ImagePath);
                }
                else
                {
                    thumb = CreateThumbnail(t.ImagePath);
                }

                float targetX = PadX + i * StepX - scrollXf;
                var slot = new TileSlot { Template = t, Thumb = thumb, VisualX = targetX };
                SavedTileMotion prev;
                if (hadExisting && !reduced && existingMotion.TryGetValue(t.Key, out prev))
                {
                    slot.VisualX = prev.VisualX;
                    slot.SettleY = prev.SettleY;
                    slot.HoverT = prev.HoverT;
                    slot.PressT = prev.PressT;
                    if (Math.Abs(slot.VisualX - targetX) > 0.35f || Math.Abs(slot.SettleY) > 0.25f ||
                        slot.HoverT > 0.005f || slot.PressT > 0.005f)
                    {
                        needsMotion = true;
                    }
                }
                slots.Add(slot);
            }

            foreach (KeyValuePair<string, Bitmap> kv in existingThumbs)
            {
                if (!usedPaths.Contains(kv.Key) && kv.Value != null)
                    kv.Value.Dispose();
            }

            selectedIndex = -1;
            if (selected != null)
            {
                for (int i = 0; i < slots.Count; i++)
                {
                    if (slots[i].Template == selected || String.Equals(slots[i].Template.Key, selected.Key, StringComparison.OrdinalIgnoreCase))
                    {
                        selectedIndex = i;
                        break;
                    }
                }
            }
            if (selectedIndex < 0 && slots.Count > 0) selectedIndex = 0;
            hoveredIndex = -1;
            pressedIndex = -1;
            CancelDrag();

            if (!hadExisting || reduced)
            {
                SnapPositions();
                EnsureSelectedVisible(true);
            }
            else if (needsMotion && motion != null)
            {
                motion.RequestAnimationFrame();
            }

            Invalidate();
            NotifyChoicesReloaded();
        }

        private void InvalidateScaledThumbs()
        {
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i].ScaledThumb != null)
                {
                    slots[i].ScaledThumb.Dispose();
                    slots[i].ScaledThumb = null;
                    slots[i].ScaledThumbSize = 0;
                }
            }
        }

        private static Bitmap CreateThumbnail(string imagePath)
        {
            try
            {
                using (Bitmap src = Library.OpenImage(imagePath))
                {
                    const int maxSide = 128;
                    float scale = Math.Min((float)maxSide / src.Width, (float)maxSide / src.Height);
                    int w = Math.Max(1, (int)Math.Round(src.Width * scale));
                    int h = Math.Max(1, (int)Math.Round(src.Height * scale));
                    var thumb = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                    using (Graphics g = Graphics.FromImage(thumb))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.SmoothingMode = SmoothingMode.HighQuality;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.DrawImage(src, 0, 0, w, h);
                    }
                    return thumb;
                }
            }
            catch
            {
                return null;
            }
        }

        private static Bitmap EnsureScaledThumb(TileSlot slot, int boxInnerSize)
        {
            if (slot.Thumb == null || boxInnerSize <= 1) return null;
            if (slot.ScaledThumb != null && slot.ScaledThumbSize == boxInnerSize)
                return slot.ScaledThumb;

            if (slot.ScaledThumb != null)
            {
                slot.ScaledThumb.Dispose();
                slot.ScaledThumb = null;
            }

            float sc = Math.Min((float)boxInnerSize / slot.Thumb.Width, (float)boxInnerSize / slot.Thumb.Height);
            int tw = Math.Max(1, (int)Math.Round(slot.Thumb.Width * sc));
            int th = Math.Max(1, (int)Math.Round(slot.Thumb.Height * sc));
            var scaled = new Bitmap(tw, th, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(scaled))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(slot.Thumb, 0, 0, tw, th);
            }
            slot.ScaledThumb = scaled;
            slot.ScaledThumbSize = boxInnerSize;
            return scaled;
        }

        private int TileWidth { get { return Math.Max(136, (int)Math.Round((compactMode ? 164f : 188f) * scaleFactor)); } }
        private int TileHeight { get { return Math.Max(46, Math.Min(Height - PadY * 2, (int)Math.Round((compactMode ? 60f : 74f) * scaleFactor))); } }
        private int TileGap { get { return Math.Max(7, (int)Math.Round((compactMode ? 8f : 11f) * scaleFactor)); } }
        private int PadX { get { return Math.Max(8, (int)Math.Round((compactMode ? 9f : 13f) * scaleFactor)); } }
        private int PadY { get { return Math.Max(6, (int)Math.Round((compactMode ? 7f : 10f) * scaleFactor)); } }

        private int StepX { get { return TileWidth + TileGap; } }
        private int TileTop { get { return Math.Max(PadY, (Height - TileHeight) / 2); } }

        private int MaxScrollX()
        {
            int contentW = PadX * 2 + slots.Count * TileWidth + Math.Max(0, slots.Count - 1) * TileGap;
            return Math.Max(0, contentW - Width);
        }

        private float TargetXForVisualIndex(int visualIdx)
        {
            return PadX + visualIdx * StepX - scrollXf;
        }

        private int VisualIndexForSlot(int slotIndex)
        {
            if (!dragging || dragOrigIndex < 0 || dragTargetIndex < 0) return slotIndex;
            if (slotIndex == dragOrigIndex) return dragTargetIndex;
            if (dragOrigIndex < dragTargetIndex)
            {
                if (slotIndex > dragOrigIndex && slotIndex <= dragTargetIndex) return slotIndex - 1;
            }
            else if (dragOrigIndex > dragTargetIndex)
            {
                if (slotIndex >= dragTargetIndex && slotIndex < dragOrigIndex) return slotIndex + 1;
            }
            return slotIndex;
        }

        private void SnapPositions()
        {
            int max = MaxScrollX();
            scrollXf = Math.Max(0f, Math.Min(max, scrollXf));
            scrollTargetX = scrollXf;
            scrollX = (int)Math.Round(scrollXf);
            for (int i = 0; i < slots.Count; i++)
            {
                slots[i].VisualX = TargetXForVisualIndex(VisualIndexForSlot(i));
                slots[i].SettleY = 0f;
            }
        }

        private void EnsureSelectedVisible(bool immediate)
        {
            if (selectedIndex < 0 || selectedIndex >= slots.Count) return;
            int itemLeft = PadX + selectedIndex * StepX;
            int itemRight = itemLeft + TileWidth;
            float nextTarget = scrollTargetX;
            if (itemLeft - nextTarget < PadX)
                nextTarget = Math.Max(0f, itemLeft - PadX);
            else if (itemRight - nextTarget > Width - PadX)
                nextTarget = Math.Min(MaxScrollX(), itemRight - (Width - PadX));
            scrollTargetX = nextTarget;

            if (immediate || MotionSettings.ReducedMotion)
            {
                scrollXf = scrollTargetX;
                scrollX = (int)Math.Round(scrollXf);
                SnapPositions();
            }
            else if (Math.Abs(scrollXf - scrollTargetX) > 0.4f && motion != null)
            {
                motion.RequestAnimationFrame();
            }
        }

        private void UpdateDragTargetFromGhost()
        {
            if (!dragging || slots.Count == 0) return;
            float centerX = dragGhostPos.X + TileWidth * 0.5f + scrollXf - PadX;
            int nextTarget = (int)Math.Floor((centerX + TileGap * 0.5f) / StepX);
            nextTarget = Math.Max(0, Math.Min(slots.Count - 1, nextTarget));
            if (nextTarget != dragTargetIndex)
            {
                dragTargetIndex = nextTarget;
                if (motion != null) motion.RequestAnimationFrame();
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            SnapPositions();
        }

        public bool AdvanceMotion(float dtSeconds, long nowMs)
        {
            bool dirty = false;
            bool keepTicking = false;
            bool reduced = MotionSettings.ReducedMotion;

            // 1. Continuous pointer-distance + clock dt edge auto-scroll during drag
            //    (keeps scrolling smoothly even when pointer is held stationary inside the edge zone!)
            int maxScroll = MaxScrollX();
            if (dragging && maxScroll > 0)
            {
                float edgeZone = Math.Max(36f, 48f * scaleFactor);
                float dir = 0f;
                float depth = 0f;
                if (dragPointerClient.X < edgeZone && scrollXf > 0.1f)
                {
                    dir = -1f;
                    depth = Math.Max(0f, Math.Min(1f, (edgeZone - dragPointerClient.X) / edgeZone));
                }
                else if (dragPointerClient.X > Width - edgeZone && scrollXf < maxScroll - 0.1f)
                {
                    dir = 1f;
                    depth = Math.Max(0f, Math.Min(1f, (dragPointerClient.X - (Width - edgeZone)) / edgeZone));
                }

                if (dir != 0f)
                {
                    float speedPxPerSec = (140f + 500f * depth * depth) * scaleFactor;
                    float nextScroll = Math.Max(0f, Math.Min(maxScroll, scrollXf + dir * speedPxPerSec * dtSeconds));
                    if (Math.Abs(nextScroll - scrollXf) > 1e-3f)
                    {
                        float scrollDelta = nextScroll - scrollXf;
                        scrollXf = nextScroll;
                        scrollTargetX = nextScroll;
                        scrollX = (int)Math.Round(scrollXf);
                        // Keep non-dragged tiles anchored smoothly against scrolling viewport
                        for (int i = 0; i < slots.Count; i++)
                            slots[i].VisualX -= scrollDelta;
                        UpdateDragTargetFromGhost();
                        dirty = true;
                    }
                    if ((dir < 0f && scrollXf > 0.1f) || (dir > 0f && scrollXf < maxScroll - 0.1f))
                        keepTicking = true;
                }
            }
            else if (!dragging && Math.Abs(scrollXf - scrollTargetX) > 0.35f)
            {
                float prev = scrollXf;
                scrollXf = reduced
                    ? scrollTargetX
                    : MotionCurves.Damp(scrollXf, scrollTargetX, ScrollLambda, dtSeconds, 0.35f);
                scrollX = (int)Math.Round(scrollXf);
                float delta = scrollXf - prev;
                for (int i = 0; i < slots.Count; i++)
                    slots[i].VisualX -= delta;
                dirty = true;
            }

            // 2. Smooth pickup lift/tilt on dragged ghost card
            float targetLift = dragging ? 1f : 0f;
            float nextLift = reduced ? targetLift : MotionCurves.Damp(dragLiftT, targetLift, DragLiftLambda, dtSeconds, 0.004f);
            if (Math.Abs(nextLift - dragLiftT) > 1e-4f)
            {
                dragLiftT = nextLift;
                dirty = true;
            }

            // 3. Smooth make-way X interpolation, drop Y settle, and C1-continuous hover/press
            for (int i = 0; i < slots.Count; i++)
            {
                TileSlot slot = slots[i];
                float targetX = TargetXForVisualIndex(VisualIndexForSlot(i));
                if (Math.Abs(slot.VisualX - targetX) > 0.35f)
                {
                    slot.VisualX = reduced
                        ? targetX
                        : MotionCurves.Damp(slot.VisualX, targetX, MakeWayLambda, dtSeconds, 0.35f);
                    dirty = true;
                }
                else
                {
                    slot.VisualX = targetX;
                }

                if (Math.Abs(slot.SettleY) > 0.25f)
                {
                    slot.SettleY = reduced
                        ? 0f
                        : MotionCurves.Damp(slot.SettleY, 0f, SettleLambda, dtSeconds, 0.25f);
                    dirty = true;
                }
                else
                {
                    slot.SettleY = 0f;
                }

                float targetH = (!dragging && i == hoveredIndex && Enabled) ? 1f : 0f;
                float targetP = (!dragging && i == pressedIndex && Enabled) ? 1f : 0f;
                float nextH = reduced ? targetH : MotionCurves.Damp(slot.HoverT, targetH, HoverLambda, dtSeconds, 0.004f);
                float nextP = reduced
                    ? targetP
                    : MotionCurves.Damp(slot.PressT, targetP, targetP > slot.PressT ? PressDownLambda : PressUpLambda, dtSeconds, 0.004f);
                if (Math.Abs(nextH - slot.HoverT) > 1e-4f || Math.Abs(nextP - slot.PressT) > 1e-4f)
                {
                    slot.HoverT = nextH;
                    slot.PressT = nextP;
                    dirty = true;
                }
            }

            if (dirty) Invalidate();
            return dirty || keepTicking;
        }

        private PointF CardOffset(float hover, float press, bool reduced)
        {
            if (reduced) return PointF.Empty;
            float lift = hover * (1f - press);
            return new PointF((press - 2f * lift) * scaleFactor, (press - 3f * lift) * scaleFactor);
        }

        private RectangleF VisibleCardBounds(int index, bool reduced)
        {
            if (dragging && index == dragOrigIndex)
            {
                float cx = dragGhostPos.X + TileWidth / 2f;
                float cy = Math.Max(TileTop - 6f, Math.Min(TileTop + 6f, dragGhostPos.Y)) + TileHeight / 2f - 2f * dragLiftT * scaleFactor;
                double angle = reduced ? 0 : 1.5 * dragLiftT * Math.PI / 180;
                float w = (float)(TileWidth * Math.Cos(angle) + TileHeight * Math.Sin(angle));
                float h = (float)(TileHeight * Math.Cos(angle) + TileWidth * Math.Sin(angle));
                return new RectangleF(cx - w / 2f, cy - h / 2f, w, h);
            }
            TileSlot slot = slots[index];
            PointF offset = CardOffset(slot.HoverT, slot.PressT, reduced);
            return new RectangleF(slot.VisualX + offset.X, TileTop + slot.SettleY + offset.Y, TileWidth, TileHeight);
        }

        private int HitTestSlot(Point pt)
        {
            if (!ClientRectangle.Contains(pt)) return -1;
            bool reduced = MotionSettings.ReducedMotion;
            if (dragging && VisibleCardBounds(dragOrigIndex, reduced).Contains(pt)) return dragOrigIndex;
            // 后画的卡片盖在上方，动画中点到重叠区域时选择最上面的一张。
            for (int i = slots.Count - 1; i >= 0; i--)
            {
                if (VisibleCardBounds(i, reduced).Contains(pt)) return i;
            }
            return -1;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            int max = MaxScrollX();
            if (max <= 0) return;
            scrollTargetX = Math.Max(0f, Math.Min(max, scrollTargetX - e.Delta * 0.55f));
            if (MotionSettings.ReducedMotion)
            {
                scrollXf = scrollTargetX;
                scrollX = (int)Math.Round(scrollXf);
                SnapPositions();
                Invalidate();
            }
            else if (motion != null)
            {
                motion.RequestAnimationFrame();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Enabled || e.Button != MouseButtons.Left) return;
            Focus();
            int idx = HitTestSlot(e.Location);
            if (idx < 0) return;

            pressedIndex = idx;
            leftDown = true;
            dragOrigIndex = idx;
            dragTargetIndex = idx;
            dragStartClient = e.Location;
            dragPointerClient = e.Location;
            dragOffsetX = e.X - slots[idx].VisualX;
            dragOffsetY = e.Y - TileTop;
            Capture = true;
            if (motion != null) motion.RequestAnimationFrame();
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!Enabled) return;

            dragPointerClient = e.Location;

            if (dragOrigIndex >= 0 && (leftDown || (e.Button & MouseButtons.Left) != 0))
            {
                if (!dragging)
                {
                    float dist = (float)Math.Sqrt(
                        (e.X - dragStartClient.X) * (e.X - dragStartClient.X) +
                        (e.Y - dragStartClient.Y) * (e.Y - dragStartClient.Y));
                    if (dist >= Math.Max(5f, 5f * scaleFactor) && slots.Count > 1)
                    {
                        dragging = true;
                        draggedSlot = slots[dragOrigIndex];
                        pressedIndex = -1;
                        dragLiftT = MotionSettings.ReducedMotion ? 1f : 0.15f;
                        Cursor = Cursors.SizeAll;
                        if (motion != null) motion.RequestAnimationFrame();
                    }
                }

                if (dragging)
                {
                    dragGhostPos = new PointF(e.X - dragOffsetX, e.Y - dragOffsetY);
                    UpdateDragTargetFromGhost();
                    // Keep active frame pacing whenever pointer is inside an edge auto-scroll zone
                    float edgeZone = Math.Max(36f, 48f * scaleFactor);
                    if (MaxScrollX() > 0 && (e.X < edgeZone || e.X > Width - edgeZone))
                    {
                        if (motion != null) motion.RequestAnimationFrame();
                    }
                    Invalidate();
                    return;
                }
            }

            int idx = HitTestSlot(e.Location);
            if (idx != hoveredIndex)
            {
                hoveredIndex = idx;
                Cursor = idx >= 0 ? Cursors.Hand : Cursors.Default;
                if (motion != null) motion.RequestAnimationFrame();
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;

            // Snapshot drag/click state BEFORE releasing Capture, since Capture = false
            // synchronously fires OnMouseCaptureChanged!
            bool wasDragging = dragging;
            Template movedTemplate = draggedSlot != null ? draggedSlot.Template : null;
            int fromIdx = dragOrigIndex;
            int toIdx = dragTargetIndex;
            float releaseGhostX = dragGhostPos.X;
            float releaseGhostY = Math.Max(TileTop - 6f, Math.Min(TileTop + 6f, dragGhostPos.Y));
            int clicked = HitTestSlot(e.Location);
            int wasPressed = pressedIndex;

            handlingMouseUp = true;
            try
            {
                CancelDrag();
                if (Capture) Capture = false;
            }
            finally
            {
                handlingMouseUp = false;
            }

            if (wasDragging)
            {
                if (movedTemplate != null && fromIdx >= 0 && toIdx >= 0 && fromIdx != toIdx)
                {
                    TileSlot item = slots[fromIdx];
                    slots.RemoveAt(fromIdx);
                    slots.Insert(toIdx, item);
                    if (selectedIndex == fromIdx) selectedIndex = toIdx;
                    else if (fromIdx < selectedIndex && selectedIndex <= toIdx) selectedIndex--;
                    else if (toIdx <= selectedIndex && selectedIndex < fromIdx) selectedIndex++;

                    if (MotionSettings.ReducedMotion)
                    {
                        SnapPositions();
                    }
                    else
                    {
                        // Start smooth drop-settle from exact release position into final persisted slot
                        item.VisualX = releaseGhostX;
                        item.SettleY = releaseGhostY - TileTop;
                        if (motion != null) motion.RequestAnimationFrame();
                    }
                    Invalidate();
                    NotifyChoicesReloaded();

                    if (MoveRequested != null) MoveRequested(movedTemplate, toIdx);
                }
                else
                {
                    if (MotionSettings.ReducedMotion)
                    {
                        SnapPositions();
                    }
                    else if (fromIdx >= 0 && fromIdx < slots.Count)
                    {
                        slots[fromIdx].VisualX = releaseGhostX;
                        slots[fromIdx].SettleY = releaseGhostY - TileTop;
                        if (motion != null) motion.RequestAnimationFrame();
                    }
                    Invalidate();
                }
                return;
            }

            if (motion != null) motion.RequestAnimationFrame();

            if (Enabled && wasPressed >= 0 && (clicked == wasPressed ||
                (e.Location == dragStartClient && ClientRectangle.Contains(e.Location))))
            {
                SelectIndex(wasPressed, true);
            }
            Invalidate();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!handlingMouseUp && !Capture && (dragging || dragOrigIndex >= 0 || pressedIndex >= 0))
            {
                CancelDrag();
                if (MotionSettings.ReducedMotion) SnapPositions();
                else if (motion != null) motion.RequestAnimationFrame();
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (!dragging)
            {
                hoveredIndex = -1;
                pressedIndex = -1;
                if (motion != null) motion.RequestAnimationFrame();
                Invalidate();
            }
        }

        private void CancelDrag()
        {
            leftDown = false;
            dragging = false;
            dragOrigIndex = -1;
            dragTargetIndex = -1;
            draggedSlot = null;
            dragLiftT = 0f;
            pressedIndex = -1;
            Cursor = Cursors.Hand;
        }

        internal void SelectIndex(int index, bool raiseEvent)
        {
            if (index < 0 || index >= slots.Count) return;
            if (selectedIndex == index) return;
            int previous = selectedIndex;
            selectedIndex = index;
            EnsureSelectedVisible(false);
            Invalidate();
            NotifyChoiceChanged(previous);
            if (raiseEvent && SelectedTemplateChanged != null)
                SelectedTemplateChanged(this, EventArgs.Empty);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Left || keyData == Keys.Right) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (slots.Count == 0) return;
            if (e.KeyCode == Keys.Left)
            {
                SelectIndex(selectedIndex <= 0 ? slots.Count - 1 : selectedIndex - 1, true);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Right)
            {
                SelectIndex(selectedIndex >= slots.Count - 1 ? 0 : selectedIndex + 1, true);
                e.Handled = true;
            }
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.None;
            g.PixelOffsetMode = PixelOffsetMode.Default;

            using (var bg = new SolidBrush(BackColor))
                g.FillRectangle(bg, e.ClipRectangle);

            if (slots.Count == 0)
            {
                TextRenderer.DrawText(g, "暂无图片素材，请点右侧「导入图片」添加", Font, ClientRectangle, Theme.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                if (motion != null) motion.PaintLiquidOverlay(g, this);
                return;
            }

            int tileW = TileWidth;
            int tileH = TileHeight;
            int top = TileTop;
            int clipLeft = e.ClipRectangle.Left - 14;
            int clipRight = e.ClipRectangle.Right + 14;

            // 1. If dragging, paint monochrome B&W halftone drop-target slot at dragTargetIndex first
            if (dragging && dragTargetIndex >= 0)
            {
                float dropX = TargetXForVisualIndex(dragTargetIndex);
                if (dropX + tileW >= clipLeft && dropX <= clipRight)
                {
                    var dropRect = new Rectangle((int)Math.Round(dropX), top, tileW, tileH);
                    PaintDropSlot(g, dropRect);
                }
            }

            // 2. Paint all visible stationary / smoothly making-way / settling asset tiles
            for (int i = 0; i < slots.Count; i++)
            {
                if (dragging && i == dragOrigIndex) continue;
                float vx = slots[i].VisualX;
                if (vx + tileW < clipLeft || vx > clipRight) continue;
                int displayOrder = VisualIndexForSlot(i) + 1;
                PaintTile(g, slots[i], vx, top + slots[i].SettleY, tileW, tileH, displayOrder, i == selectedIndex, false);
            }

            // 3. Paint floating full-color dragged card smoothly lifted & tilted on top
            if (dragging && draggedSlot != null)
            {
                GraphicsState saved = g.Save();
                try
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    float lift = dragLiftT;
                    float cx = dragGhostPos.X + tileW / 2f;
                    float cy = Math.Max(top - 6f, Math.Min(top + 6f, dragGhostPos.Y)) + tileH / 2f - 2f * lift * scaleFactor;
                    g.TranslateTransform(cx, cy);
                    if (!MotionSettings.ReducedMotion) g.RotateTransform(-1.5f * lift);
                    PaintTile(g, draggedSlot, -tileW / 2f, -tileH / 2f, tileW, tileH, dragTargetIndex + 1, dragOrigIndex == selectedIndex, true);
                }
                finally
                {
                    g.Restore(saved);
                }
            }

            if (motion != null)
                motion.PaintLiquidOverlay(g, this);
        }

        private void PaintDropSlot(Graphics g, Rectangle rect)
        {
            PaintHelper.FillHalftonePattern(g, rect, scaleFactor, true);
            using (var pen = new Pen(Theme.Ink, Math.Max(1.8f, 2f * scaleFactor)))
            {
                pen.DashStyle = DashStyle.Custom;
                pen.DashPattern = new[] { 3.5f, 2.5f };
                g.DrawRectangle(pen, rect.X + 1, rect.Y + 1, Math.Max(1, rect.Width - 2), Math.Max(1, rect.Height - 2));
            }

            Font pf = tagFont ?? Font;
            const string pillText = "落点 · 松手确认";
            Size sz = TextRenderer.MeasureText(pillText, pf, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            int pw = Math.Min(rect.Width - 10, sz.Width + Math.Max(12, (int)Math.Round(16f * scaleFactor)));
            int ph = Math.Max(18, sz.Height + Math.Max(5, (int)Math.Round(6f * scaleFactor)));
            var pill = new Rectangle(rect.X + (rect.Width - pw) / 2, rect.Y + (rect.Height - ph) / 2, pw, ph);

            using (var sh = new SolidBrush(Theme.Ink))
            using (var wb = new SolidBrush(Theme.Surface))
            using (var bp = new Pen(Theme.Ink, Math.Max(1.3f, 1.5f * scaleFactor)))
            {
                g.FillRectangle(sh, pill.X + 2, pill.Y + 2, pill.Width, pill.Height);
                g.FillRectangle(wb, pill);
                g.DrawRectangle(bp, pill);
            }
            TextRenderer.DrawText(g, pillText, pf, pill, Theme.Ink,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        private void PaintTile(Graphics g, TileSlot slot, float x, float y, int w, int h, int orderNumber, bool isSelected, bool isGhost)
        {
            bool reduced = MotionSettings.ReducedMotion;
            float ht = isGhost ? 0f : slot.HoverT;
            float pt = isGhost ? 0f : slot.PressT;

            PointF offset = CardOffset(ht, pt, reduced || isGhost);
            var card = new RectangleF(x + offset.X, y + offset.Y, w, h);

            // Hard ink shadow (grows smoothly on hover, collapses cleanly on press, deeper on floating ghost)
            if (isGhost)
            {
                float lift = Math.Max(0.25f, dragLiftT);
                using (var gs = new SolidBrush(Color.FromArgb((int)Math.Round(52f * lift), Theme.Ink)))
                    g.FillRectangle(gs, card.X + 6f * lift * scaleFactor, card.Y + 8f * lift * scaleFactor, card.Width, card.Height);
            }
            else
            {
                float baseShX = isSelected ? 3f : 0f;
                float baseShY = isSelected ? 3f : 0f;
                float shX = ((baseShX + (isSelected ? 3f : 5f) * ht) * (1f - pt) + 1f * pt) * scaleFactor;
                float shY = ((baseShY + (isSelected ? 4f : 6f) * ht) * (1f - pt) + 1f * pt) * scaleFactor;
                if (shX > 0.4f || shY > 0.4f)
                {
                    using (var sb = new SolidBrush(Theme.Ink))
                        g.FillRectangle(sb, card.X + shX, card.Y + shY, card.Width, card.Height);
                }
            }

            // Pure white card + crisp near-black ink frame
            float bw = (isSelected || isGhost) ? Math.Max(1.8f, 2f * scaleFactor) : Math.Max(1.3f, 1.5f * scaleFactor);
            using (var wb = new SolidBrush(Theme.Surface))
            using (var bp = new Pen(Theme.Ink, bw))
            {
                g.FillRectangle(wb, card);
                g.DrawRectangle(bp, card.X, card.Y, card.Width, card.Height);
            }

            if (isSelected)
            {
                float barW = Math.Max(4f, 5f * scaleFactor);
                using (var bar = new SolidBrush(Theme.Ink))
                    g.FillRectangle(bar, card.X, card.Y, barW, card.Height);
            }

            // Cached exact-size full-color thumbnail (zero per-frame HighQualityBicubic resampling!)
            int pad = Math.Max(5, (int)Math.Round((compactMode ? 6f : 7f) * scaleFactor));
            int maxThumb = (int)Math.Round((compactMode ? 44f : 54f) * scaleFactor);
            int thumbSize = Math.Max(26, Math.Min(maxThumb, h - pad * 2));
            var thumbBox = new Rectangle((int)Math.Round(card.X) + pad + (isSelected ? 3 : 0), (int)Math.Round(card.Y) + (h - thumbSize) / 2, thumbSize, thumbSize);
            using (var tb = new SolidBrush(Theme.Surface))
            using (var tp = new Pen(Theme.Ink, Math.Max(1.2f, 1.4f * scaleFactor)))
            {
                g.FillRectangle(tb, thumbBox);
                Bitmap scaled = EnsureScaledThumb(slot, thumbBox.Width - 2);
                if (scaled != null)
                {
                    int tx = thumbBox.X + (thumbBox.Width - scaled.Width) / 2;
                    int ty = thumbBox.Y + (thumbBox.Height - scaled.Height) / 2;
                    g.DrawImageUnscaled(scaled, tx, ty);
                }
                g.DrawRectangle(tp, thumbBox);
            }

            // Right 2x3 grip dots
            float dotSz = Math.Max(2.2f, 2.6f * scaleFactor);
            float dotGap = Math.Max(3f, 3.2f * scaleFactor);
            float gripW = dotSz * 2f + dotGap;
            float gripH = dotSz * 3f + dotGap * 2f;
            float gripX = card.Right - pad - gripW + 1f;
            float gripY = card.Y + (card.Height - gripH) / 2f;
            int gripAlpha = (int)Math.Round(86f + 145f * ht + (isGhost ? 130f * dragLiftT : 0f));
            if (gripAlpha > 240) gripAlpha = 240;
            using (var gb = new SolidBrush(Color.FromArgb(gripAlpha, Theme.Ink)))
            {
                for (int r = 0; r < 3; r++)
                    for (int c = 0; c < 2; c++)
                        g.FillRectangle(gb, gripX + c * (dotSz + dotGap), gripY + r * (dotSz + dotGap), dotSz, dotSz);
            }

            // Title + order index badge + "编辑中"
            int infoLeft = thumbBox.Right + Math.Max(7, (int)Math.Round(8f * scaleFactor));
            int infoRight = (int)Math.Floor(gripX) - Math.Max(4, (int)Math.Round(5f * scaleFactor));
            int infoW = Math.Max(10, infoRight - infoLeft);
            int nameH = Math.Max(16, (int)Math.Round(h * 0.44f));
            var nameRect = new Rectangle(infoLeft, (int)Math.Round(card.Y + h * 0.12f), infoW, nameH);
            TextRenderer.DrawText(g, slot.Template.Name, Font, nameRect, Theme.Ink,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

            Font idxF = indexFont ?? Font;
            string idxText = orderNumber.ToString("00");
            Size idxSz = TextRenderer.MeasureText(idxText, idxF, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            int badgeW = idxSz.Width + Math.Max(7, (int)Math.Round(8f * scaleFactor));
            int badgeH = Math.Max(15, idxSz.Height + Math.Max(3, (int)Math.Round(3f * scaleFactor)));
            var badgeRect = new Rectangle(infoLeft, (int)Math.Round(card.Y + h * 0.56f), badgeW, badgeH);
            using (var bb = new SolidBrush(isSelected ? Theme.Ink : Theme.Paper))
            using (var bp = new Pen(isSelected ? Theme.Ink : Theme.Border, 1f))
            {
                g.FillRectangle(bb, badgeRect);
                g.DrawRectangle(bp, badgeRect);
            }
            TextRenderer.DrawText(g, idxText, idxF, badgeRect, isSelected ? Theme.Surface : Theme.InkSecondary,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

            if (isSelected && infoRight - badgeRect.Right > (int)Math.Round(22f * scaleFactor))
            {
                Font tf = tagFont ?? Font;
                var editRect = new Rectangle(badgeRect.Right + Math.Max(4, (int)Math.Round(5f * scaleFactor)), badgeRect.Y,
                    Math.Max(1, infoRight - badgeRect.Right - 2), badgeRect.Height);
                TextRenderer.DrawText(g, "编辑中", tf, editRect, Theme.Ink,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            }

            if (!isGhost && Focused && ShowFocusCues && isSelected)
            {
                PaintHelper.DrawFocusRing(g, RectangleF.Inflate(card, 2f * scaleFactor, 2f * scaleFactor), 1f, scaleFactor);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                for (int i = 0; i < slots.Count; i++)
                {
                    if (slots[i].ScaledThumb != null)
                    {
                        slots[i].ScaledThumb.Dispose();
                        slots[i].ScaledThumb = null;
                    }
                    if (slots[i].Thumb != null)
                    {
                        slots[i].Thumb.Dispose();
                        slots[i].Thumb = null;
                    }
                }
                slots.Clear();
            }
            base.Dispose(disposing);
        }
    }
}
