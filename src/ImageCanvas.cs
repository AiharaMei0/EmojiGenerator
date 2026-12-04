using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace EmojiGenerator
{
    internal enum CanvasEditMode
    {
        None,
        Text,
        Move
    }

    internal sealed class ImageCanvas : Control, IAmbientSurface
    {
        [Flags]
        private enum SelectionDrag
        {
            None = 0,
            Left = 1,
            Right = 2,
            Top = 4,
            Bottom = 8,
            Create = 16,
            Move = 32
        }

        private static readonly SelectionDrag[] ResizeHandles =
        {
            SelectionDrag.Left | SelectionDrag.Top, SelectionDrag.Top, SelectionDrag.Right | SelectionDrag.Top,
            SelectionDrag.Left, SelectionDrag.Right,
            SelectionDrag.Left | SelectionDrag.Bottom, SelectionDrag.Bottom, SelectionDrag.Right | SelectionDrag.Bottom
        };

        private Bitmap picture;
        private bool ellipse = true;
        private bool darkMount = true;
        private bool selectionEnabled;
        private SelectionDrag dragMode;
        private SelectionDrag hoverMode;
        private PointF dragStart;
        private RectangleF selectionAtDragStart;
        private float scaleFactor = 1f;
        private string emptyMessage = "选择一张图片素材";
        private Bitmap selectionBackdrop;
        private Color backdropColor;
        private Bitmap artPlate;
        private Rectangle artPlateRect;
        private Size artPlateClientSize;

        // V2 main-editor extensions: breathing monochrome backdrop, liquid wave overlay, real bubble move/text click
        private MotionEngine motion;
        private CanvasEditMode editMode = CanvasEditMode.None;
        private RectangleF activeBubble;
        private bool bubbleHovered;
        private bool movingBubble;
        private PointF moveStartNorm;
        private RectangleF bubbleAtMoveStart;
        private Font moveHintFont;

        internal bool SelectionEnabled
        {
            get { return selectionEnabled; }
            set
            {
                if (selectionEnabled == value) return;
                selectionEnabled = value;
                TabStop = value;
                ClearBackdrop();
                Invalidate();
            }
        }

        internal RectangleF Selection { get; private set; }
        internal event EventHandler SelectionChanged;

        internal event Action<RectangleF> BubbleMoved;
        internal event EventHandler BubbleMoveCommitted;
        internal event EventHandler BubbleTextClicked;
        internal event EventHandler BubbleResetRequested;

        internal CanvasEditMode EditMode
        {
            get { return editMode; }
            set
            {
                if (editMode == value) return;
                editMode = value;
                movingBubble = false;
                bubbleHovered = false;
                if (!selectionEnabled) Cursor = Cursors.Default;
                InvalidateBubbleRegion();
            }
        }

        internal RectangleF ActiveBubble
        {
            get { return activeBubble; }
            set
            {
                if (activeBubble == value) return;
                InvalidateBubbleRegion();
                activeBubble = value;
                InvalidateBubbleRegion();
            }
        }

        internal Font MoveHintFont
        {
            get { return moveHintFont; }
            set { moveHintFont = value; Invalidate(); }
        }

        internal bool DarkMount
        {
            get { return darkMount; }
            set { if (darkMount != value) { darkMount = value; ClearBackdrop(); Invalidate(); } }
        }

        internal float ScaleFactor
        {
            get { return scaleFactor; }
            set
            {
                float next = Math.Max(0.75f, value);
                if (scaleFactor == next) return;
                scaleFactor = next;
                ClearBackdrop();
                Invalidate();
            }
        }

        internal string EmptyMessage
        {
            get { return emptyMessage; }
            set { emptyMessage = value ?? ""; Invalidate(); }
        }

        internal Bitmap Picture
        {
            get { return picture; }
            set { picture = value; ClearBackdrop(); Invalidate(); }
        }

        internal bool Ellipse
        {
            get { return ellipse; }
            set { ellipse = value; Invalidate(); }
        }

        internal ImageCanvas()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = false;
            BackColor = Theme.MountBg;
        }

        internal void AttachMotion(MotionEngine engine)
        {
            motion = engine;
            if (motion != null)
            {
                motion.RegisterFieldTarget(this);
            }
        }

        internal void ClearBackdrop()
        {
            if (selectionBackdrop != null)
            {
                selectionBackdrop.Dispose();
                selectionBackdrop = null;
            }
            if (artPlate != null)
            {
                artPlate.Dispose();
                artPlate = null;
                artPlateRect = Rectangle.Empty;
            }
        }

        public void InvalidateAmbientMargins()
        {
            if (IsDisposed || !Visible || Width <= 0 || Height <= 0) return;
            RectangleF area = DisplayBounds();
            if (area.IsEmpty)
            {
                Invalidate();
                return;
            }
            int mat = (int)Math.Ceiling(MatThickness()) + 4;
            Rectangle inner = Rectangle.Round(RectangleF.Inflate(area, mat, mat));
            inner.Intersect(ClientRectangle);

            if (inner.Top > 0) Invalidate(new Rectangle(0, 0, Width, inner.Top));
            if (inner.Bottom < Height) Invalidate(new Rectangle(0, inner.Bottom, Width, Height - inner.Bottom));
            if (inner.Left > 0) Invalidate(new Rectangle(0, inner.Top, inner.Left, inner.Height));
            if (inner.Right < Width) Invalidate(new Rectangle(inner.Right, inner.Top, Width - inner.Right, inner.Height));
        }

        private float MatThickness()
        {
            float minDim = Math.Min(Width, Height);
            return Math.Max(3f, Math.Min(5.5f * scaleFactor, minDim * 0.02f));
        }

        internal RectangleF GetImageDisplayBounds()
        {
            return DisplayBounds();
        }

        private RectangleF DisplayBounds()
        {
            if (picture == null) return RectangleF.Empty;
            float minDim = Math.Min(Width, Height);
            float mat = MatThickness();
            float outerMargin = Math.Max(14f, Math.Min(28f * scaleFactor, minDim * 0.075f));
            float totalInset = outerMargin + mat;
            float availW = Width - totalInset * 2f;
            float availH = Height - totalInset * 2f;
            if (availW <= 12f || availH <= 12f)
            {
                totalInset = Math.Max(6f, mat + 4f);
                availW = Width - totalInset * 2f;
                availH = Height - totalInset * 2f;
            }
            if (availW <= 12f || availH <= 12f) return RectangleF.Empty;
            float scale = Math.Min(availW / picture.Width, availH / picture.Height);
            float width = (float)Math.Round(picture.Width * scale);
            float height = (float)Math.Round(picture.Height * scale);
            float left = (float)Math.Floor((Width - width) / 2f);
            float top = (float)Math.Floor((Height - height) / 2f);
            return new RectangleF(left, top, Math.Max(1f, width), Math.Max(1f, height));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color bg = darkMount ? Theme.MountBg : (Parent != null ? Parent.BackColor : Theme.Stage);
            RectangleF area = DisplayBounds();

            if (SelectionEnabled && !area.IsEmpty)
            {
                // The imported image stays fixed while the eight selection handles move.
                if (selectionBackdrop == null || selectionBackdrop.Size != ClientSize || backdropColor != bg)
                {
                    ClearBackdrop();
                    selectionBackdrop = new Bitmap(Math.Max(1, Width), Math.Max(1, Height), System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                    using (Graphics buffer = Graphics.FromImage(selectionBackdrop))
                        DrawMount(buffer, area, bg, false, ClientRectangle);
                    backdropColor = bg;
                }
                g.DrawImageUnscaled(selectionBackdrop, 0, 0);
            }
            else
            {
                DrawMount(g, area, bg, motion != null, e.ClipRectangle);
            }

            if (area.IsEmpty)
            {
                Color emptyColor = darkMount ? Theme.MountMuted : Theme.Muted;
                TextRenderer.DrawText(g, emptyMessage, Font, ClientRectangle, emptyColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                if (motion != null) motion.PaintLiquidOverlay(g, this);
                return;
            }

            if (SelectionEnabled && !Selection.IsEmpty)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                DrawSelection(g, area);
            }
            else if (!SelectionEnabled && editMode != CanvasEditMode.None && !activeBubble.IsEmpty)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                DrawBubbleEditOverlay(g, area);
            }

            if (SelectionEnabled && Focused && ShowFocusCues)
            {
                Rectangle focus = Rectangle.Round(area);
                focus.Inflate(2, 2);
                ControlPaint.DrawFocusRectangle(g, focus, Theme.Accent, Theme.MatPaper);
            }

            // Screen-only decorative liquid ink wavefront (NEVER touches exported/copied bitmaps!)
            if (motion != null)
            {
                motion.PaintLiquidOverlay(g, this);
            }
        }

        private void EnsureArtPlate(RectangleF area)
        {
            float mat = (float)Math.Round(MatThickness());
            RectangleF matRect = RectangleF.Inflate(area, mat, mat);
            int padShX = Math.Max(3, (int)Math.Ceiling(3f * scaleFactor));
            int padShY = Math.Max(4, (int)Math.Ceiling(4f * scaleFactor));
            Rectangle plateBounds = new Rectangle(
                (int)Math.Floor(matRect.X) - 1,
                (int)Math.Floor(matRect.Y) - 1,
                (int)Math.Ceiling(matRect.Width) + padShX + 2,
                (int)Math.Ceiling(matRect.Height) + padShY + 2);

            if (artPlate != null && artPlateClientSize == ClientSize && artPlateRect == plateBounds)
                return;

            if (artPlate != null) artPlate.Dispose();
            artPlateRect = plateBounds;
            artPlateClientSize = ClientSize;
            artPlate = new Bitmap(Math.Max(1, plateBounds.Width), Math.Max(1, plateBounds.Height),
                System.Drawing.Imaging.PixelFormat.Format32bppPArgb);

            using (Graphics pg = Graphics.FromImage(artPlate))
            {
                pg.Clear(Color.Transparent);
                pg.TranslateTransform(-plateBounds.X, -plateBounds.Y);

                // Soft crisp paper drop shadow behind pure-white emoji mat
                using (var shadow = new SolidBrush(Color.FromArgb(16, Theme.Ink)))
                    pg.FillRectangle(shadow, matRect.X + 2f * scaleFactor, matRect.Y + 3f * scaleFactor, matRect.Width, matRect.Height);
                using (var matFill = new SolidBrush(Theme.MatPaper))
                using (var matEdge = new Pen(Theme.MatOuterEdge, Math.Max(1.2f, 1.4f * scaleFactor)))
                {
                    pg.FillRectangle(matFill, matRect);
                    pg.DrawRectangle(matEdge, matRect.X, matRect.Y, matRect.Width, matRect.Height);
                }

                DrawCheckerboard(pg, area);
                GraphicsState imgState = pg.Save();
                try
                {
                    pg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    pg.PixelOffsetMode = PixelOffsetMode.Half;
                    pg.DrawImage(picture, area);
                }
                finally
                {
                    pg.Restore(imgState);
                }

                using (var innerEdge = new Pen(Theme.MatInnerEdge, 1f))
                    pg.DrawRectangle(innerEdge, area.X - 0.5f, area.Y - 0.5f, area.Width + 1f, area.Height + 1f);
            }
        }

        private void DrawMount(Graphics g, RectangleF area, Color bg, bool useBreathingField, Rectangle clipRect)
        {
            Rectangle[] occluded = null;
            RectangleF matRect = RectangleF.Empty;
            if (!area.IsEmpty)
            {
                float mat = (float)Math.Round(MatThickness());
                matRect = RectangleF.Inflate(area, mat, mat);
                occluded = new[] { Rectangle.Round(matRect) };
            }

            if (useBreathingField && motion != null)
            {
                motion.PaintBreathingField(g, this, clipRect, bg, 16f, 44, 0.92f, true, 12, occluded);
            }
            else
            {
                g.Clear(bg);
                g.SmoothingMode = SmoothingMode.None;
                if (darkMount)
                {
                    int pitch = Math.Max(11, (int)Math.Round(15 * scaleFactor));
                    using (var tile = new Bitmap(pitch, pitch))
                    {
                        int dotSize = Math.Max(1, (int)Math.Round(scaleFactor));
                        using (Graphics dots = Graphics.FromImage(tile))
                        using (var ink = new SolidBrush(Color.FromArgb(30, Theme.Ink)))
                            dots.FillRectangle(ink, pitch / 2, pitch / 2, dotSize, dotSize);
                        using (var raster = new TextureBrush(tile, WrapMode.Tile))
                            g.FillRectangle(raster, ClientRectangle);
                    }
                }
            }

            if (darkMount) DrawStageCornerMarks(g);
            if (area.IsEmpty) return;

            // Fast cached plate blit (zero repeated HighQualityBicubic resampling, skipped during idle margin paints!)
            EnsureArtPlate(area);
            if (g.IsVisible(artPlateRect))
            {
                g.DrawImageUnscaled(artPlate, artPlateRect.X, artPlateRect.Y);
            }
            if (darkMount) DrawCropMarks(g, matRect);
        }

        private void InvalidateBubbleRegion()
        {
            if (!IsHandleCreated) return;
            RectangleF area = DisplayBounds();
            if (area.IsEmpty || activeBubble.IsEmpty)
            {
                Invalidate();
                return;
            }
            RectangleF rect = MapNormalizedRect(activeBubble, area);
            int padX = Math.Max(48, (int)Math.Ceiling(86f * scaleFactor));
            int padY = Math.Max(34, (int)Math.Ceiling(42f * scaleFactor));
            Rectangle dirty = Rectangle.Round(RectangleF.Inflate(rect, padX, padY));
            dirty.Intersect(ClientRectangle);
            if (!dirty.IsEmpty) Invalidate(dirty);
        }

        private void DrawStageCornerMarks(Graphics g)
        {
            int inset = Math.Max(8, (int)Math.Round(12f * scaleFactor));
            int len = Math.Max(10, (int)Math.Round(14f * scaleFactor));
            if (Width < inset * 2 + len * 2 || Height < inset * 2 + len * 2) return;
            using (var pen = new Pen(Color.FromArgb(182, 182, 174), Math.Max(1.2f, 1.4f * scaleFactor)))
            {
                // Top-left
                g.DrawLine(pen, inset, inset, inset + len, inset);
                g.DrawLine(pen, inset, inset, inset, inset + len);
                // Top-right
                g.DrawLine(pen, Width - inset - len, inset, Width - inset, inset);
                g.DrawLine(pen, Width - inset, inset, Width - inset, inset + len);
                // Bottom-left
                g.DrawLine(pen, inset, Height - inset, inset + len, Height - inset);
                g.DrawLine(pen, inset, Height - inset - len, inset, Height - inset);
                // Bottom-right
                g.DrawLine(pen, Width - inset - len, Height - inset, Width - inset, Height - inset);
                g.DrawLine(pen, Width - inset, Height - inset - len, Width - inset, Height - inset);
            }
        }

        private void DrawCropMarks(Graphics g, RectangleF frame)
        {
            float margin = Math.Min(Math.Min(frame.Left, Width - frame.Right), Math.Min(frame.Top, Height - frame.Bottom));
            float length = Math.Min(7f * scaleFactor, (margin - 3f) * .55f);
            if (length < 3f) return;
            float gap = Math.Max(2f, length * .48f);
            using (var pen = new Pen(Color.FromArgb(138, Theme.MountMuted), Math.Max(1f, scaleFactor)))
            {
                for (int i = 0; i < 4; i++)
                {
                    int dx = (i & 1) == 0 ? -1 : 1, dy = i < 2 ? -1 : 1;
                    float x = dx < 0 ? frame.Left : frame.Right, y = dy < 0 ? frame.Top : frame.Bottom;
                    g.DrawLine(pen, x + dx * gap, y, x + dx * (gap + length), y);
                    g.DrawLine(pen, x, y + dy * gap, x, y + dy * (gap + length));
                }
            }
        }

        private void DrawBubbleEditOverlay(Graphics g, RectangleF area)
        {
            RectangleF rect = MapNormalizedRect(activeBubble, area);
            if (rect.Width < 4f || rect.Height < 4f) return;

            if (editMode == CanvasEditMode.Text)
            {
                // Keep artwork 100% spotless at rest; reveal delicate dashed bubble hint only on hover!
                if (!bubbleHovered) return;
                using (var fill = new SolidBrush(Color.FromArgb(10, Theme.Ink)))
                using (var edge = new Pen(Color.FromArgb(145, Theme.Ink), Math.Max(1.3f, 1.5f * scaleFactor)))
                {
                    edge.DashStyle = DashStyle.Custom;
                    edge.DashPattern = new[] { 4f, 3f };
                    if (Ellipse)
                    {
                        g.FillEllipse(fill, rect);
                        g.DrawEllipse(edge, rect);
                    }
                    else
                    {
                        g.FillRectangle(fill, rect);
                        g.DrawRectangle(edge, rect.X, rect.Y, rect.Width, rect.Height);
                    }
                }
            }
            else if (editMode == CanvasEditMode.Move)
            {
                float sw = Math.Max(1.4f, 1.5f * scaleFactor);
                using (var fill = new SolidBrush(Color.FromArgb(movingBubble ? 20 : 10, Theme.Ink)))
                using (var halo = new Pen(Color.FromArgb(220, Theme.Surface), sw + 1.8f))
                using (var edge = new Pen(Theme.Ink, sw))
                {
                    g.FillRectangle(fill, rect);
                    g.DrawRectangle(halo, rect.X, rect.Y, rect.Width, rect.Height);
                    g.DrawRectangle(edge, rect.X, rect.Y, rect.Width, rect.Height);
                }

                // 4 crisp white-filled ink corner anchors
                float r = Math.Max(3.2f, 3.6f * scaleFactor);
                using (var wb = new SolidBrush(Theme.Surface))
                using (var ep = new Pen(Theme.Ink, Math.Max(1.3f, 1.5f * scaleFactor)))
                {
                    PointF[] corners =
                    {
                        new PointF(rect.Left, rect.Top),
                        new PointF(rect.Right, rect.Top),
                        new PointF(rect.Left, rect.Bottom),
                        new PointF(rect.Right, rect.Bottom)
                    };
                    for (int i = 0; i < corners.Length; i++)
                    {
                        g.FillRectangle(wb, corners[i].X - r, corners[i].Y - r, r * 2f, r * 2f);
                        g.DrawRectangle(ep, corners[i].X - r, corners[i].Y - r, r * 2f, r * 2f);
                    }
                }

                // Crisp ink hint pill above the move frame
                const string tip = "按住拖动位置 · 双击复位";
                Font tf = moveHintFont ?? Font;
                Size sz = TextRenderer.MeasureText(tip, tf, new Size(int.MaxValue, int.MaxValue),
                    TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                int pw = sz.Width + Math.Max(12, (int)Math.Round(14f * scaleFactor));
                int ph = sz.Height + Math.Max(4, (int)Math.Round(5f * scaleFactor));
                int px = Math.Max(4, Math.Min(Width - pw - 4, (int)Math.Round(rect.X + (rect.Width - pw) / 2f)));
                int py = (int)Math.Round(rect.Top) - ph - Math.Max(6, (int)Math.Round(7f * scaleFactor));
                if (py < 4) py = (int)Math.Round(rect.Bottom) + Math.Max(6, (int)Math.Round(7f * scaleFactor));
                var pill = new Rectangle(px, py, pw, ph);
                using (var pb = new SolidBrush(Theme.Ink))
                    g.FillRectangle(pb, pill);
                TextRenderer.DrawText(g, tip, tf, pill, Theme.Surface,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            }
        }

        private void DrawSelection(Graphics g, RectangleF area)
        {
            RectangleF selected = SelectionBounds(area);
            if (selected.Width < 1f || selected.Height < 1f) return;

            SelectionDrag active = dragMode == SelectionDrag.None ? hoverMode : dragMode;
            bool highlighted = active != SelectionDrag.None && active != SelectionDrag.Create;
            float strokeW = Math.Max(1.6f, 2f * scaleFactor);
            using (var fill = new SolidBrush(Color.FromArgb(highlighted ? 32 : 16, Theme.Ink)))
            using (var halo = new Pen(Color.FromArgb(230, Theme.Surface), strokeW + 2f))
            using (var edge = new Pen(Theme.Ink, strokeW) { DashStyle = highlighted ? DashStyle.Solid : DashStyle.Dash })
            {
                if (Ellipse)
                {
                    g.FillEllipse(fill, selected);
                    g.DrawEllipse(halo, selected);
                    g.DrawEllipse(edge, selected);
                }
                else
                {
                    g.FillRectangle(fill, selected);
                    g.DrawRectangle(halo, selected.X, selected.Y, selected.Width, selected.Height);
                    g.DrawRectangle(edge, selected.X, selected.Y, selected.Width, selected.Height);
                }
            }

            if (!SelectionEnabled) return;

            if (Ellipse)
            {
                using (var frame = new Pen(Color.FromArgb(165, Theme.Ink)) { DashStyle = DashStyle.Dot })
                {
                    g.DrawRectangle(frame, selected.X, selected.Y, selected.Width, selected.Height);
                }
            }

            float dotR = Math.Max(3f, 3.4f * scaleFactor);
            using (var dotFill = new SolidBrush(Theme.Surface))
            using (var activeFill = new SolidBrush(Theme.Ink))
            using (var dotEdge = new Pen(Theme.Ink, Math.Max(1.3f, 1.5f * scaleFactor)))
            {
                foreach (SelectionDrag handle in ResizeHandles)
                {
                    float x = HasEdge(handle, SelectionDrag.Left) ? selected.Left
                        : HasEdge(handle, SelectionDrag.Right) ? selected.Right : selected.Left + selected.Width / 2f;
                    float y = HasEdge(handle, SelectionDrag.Top) ? selected.Top
                        : HasEdge(handle, SelectionDrag.Bottom) ? selected.Bottom : selected.Top + selected.Height / 2f;
                    float radius = handle == active ? dotR + scaleFactor : dotR;
                    g.FillRectangle(handle == active ? activeFill : dotFill, x - radius, y - radius, radius * 2f, radius * 2f);
                    g.DrawRectangle(dotEdge, x - radius, y - radius, radius * 2f, radius * 2f);
                }
            }
        }

        private void DrawCheckerboard(Graphics g, RectangleF area)
        {
            GraphicsState state = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.None;
                g.PixelOffsetMode = PixelOffsetMode.Default;
                g.SetClip(area);
                using (var light = new SolidBrush(Theme.CheckerLight))
                using (var dark = new SolidBrush(Theme.CheckerDark))
                {
                    g.FillRectangle(light, area);
                    int step = Math.Max(8, (int)Math.Round(9f * scaleFactor));
                    int left = (int)Math.Floor(area.Left);
                    int top = (int)Math.Floor(area.Top);
                    int right = (int)Math.Ceiling(area.Right);
                    int bottom = (int)Math.Ceiling(area.Bottom);
                    for (int y = top, row = 0; y < bottom; y += step, row++)
                    {
                        for (int x = left, col = 0; x < right; x += step, col++)
                        {
                            if (((row + col) & 1) == 1)
                                g.FillRectangle(dark, x, y, step, step);
                        }
                    }
                }
            }
            finally
            {
                g.Restore(state);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;

            RectangleF area = DisplayBounds();
            if (SelectionEnabled)
            {
                if (dragMode != SelectionDrag.None) return;
                dragMode = HitTestSelection(e.Location, area);
                if (dragMode == SelectionDrag.None) return;

                dragStart = Normalize(e.Location, area);
                selectionAtDragStart = Selection;
                Cursor = DragCursor(dragMode);
                Capture = true;
                DragSelection(e.Location, area);
                return;
            }

            if (area.IsEmpty || activeBubble.IsEmpty) return;
            RectangleF bubbleRect = MapNormalizedRect(activeBubble, area);

            if (editMode == CanvasEditMode.Text)
            {
                if (RectangleF.Inflate(bubbleRect, 8f * scaleFactor, 8f * scaleFactor).Contains(e.Location))
                {
                    // Defer focus cleanly past native mouse focus processing so input keeps focus reliably!
                    if (BubbleTextClicked != null)
                        BeginInvoke(new Action(delegate { if (!IsDisposed && BubbleTextClicked != null) BubbleTextClicked(this, EventArgs.Empty); }));
                }
            }
            else if (editMode == CanvasEditMode.Move)
            {
                if (RectangleF.Inflate(bubbleRect, 10f * scaleFactor, 10f * scaleFactor).Contains(e.Location))
                {
                    movingBubble = true;
                    moveStartNorm = Normalize(e.Location, area);
                    bubbleAtMoveStart = activeBubble;
                    Capture = true;
                    Cursor = Cursors.SizeAll;
                    InvalidateBubbleRegion();
                }
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            RectangleF area = DisplayBounds();

            if (SelectionEnabled)
            {
                if (dragMode == SelectionDrag.None)
                {
                    SelectionDrag hit = HitTestSelection(e.Location, area);
                    if (hit != hoverMode)
                    {
                        hoverMode = hit;
                        Invalidate();
                    }
                    Cursor = DragCursor(hit);
                }
                else if (!area.IsEmpty)
                {
                    DragSelection(e.Location, area);
                }
                return;
            }

            if (area.IsEmpty || activeBubble.IsEmpty) return;

            if (movingBubble)
            {
                PointF cur = Normalize(e.Location, area);
                float dx = cur.X - moveStartNorm.X;
                float dy = cur.Y - moveStartNorm.Y;
                float nx = Clamp(bubbleAtMoveStart.X + dx, 0f, Math.Max(0f, 1f - bubbleAtMoveStart.Width));
                float ny = Clamp(bubbleAtMoveStart.Y + dy, 0f, Math.Max(0f, 1f - bubbleAtMoveStart.Height));
                var next = new RectangleF(nx, ny, bubbleAtMoveStart.Width, bubbleAtMoveStart.Height);
                if (next != activeBubble)
                {
                    InvalidateBubbleRegion();
                    activeBubble = next;
                    InvalidateBubbleRegion();
                    if (BubbleMoved != null) BubbleMoved(next);
                }
                return;
            }

            RectangleF bubbleRect = MapNormalizedRect(activeBubble, area);
            bool hitBubble = RectangleF.Inflate(bubbleRect, 8f * scaleFactor, 8f * scaleFactor).Contains(e.Location);
            if (hitBubble != bubbleHovered)
            {
                bubbleHovered = hitBubble;
                InvalidateBubbleRegion();
            }

            if (editMode == CanvasEditMode.Text)
                Cursor = hitBubble ? Cursors.IBeam : Cursors.Default;
            else if (editMode == CanvasEditMode.Move)
                Cursor = hitBubble ? Cursors.SizeAll : Cursors.Default;
            else
                Cursor = Cursors.Default;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;

            if (SelectionEnabled)
            {
                if (dragMode == SelectionDrag.None) return;
                RectangleF area = DisplayBounds();
                if (!area.IsEmpty) DragSelection(e.Location, area);
                dragMode = SelectionDrag.None;
                Capture = false;
                Cursor = DragCursor(HitTestSelection(e.Location, area));
                return;
            }

            if (movingBubble)
            {
                movingBubble = false;
                Capture = false;
                InvalidateBubbleRegion();
                if (BubbleMoveCommitted != null) BubbleMoveCommitted(this, EventArgs.Empty);
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (SelectionEnabled || e.Button != MouseButtons.Left || editMode != CanvasEditMode.Move) return;
            RectangleF area = DisplayBounds();
            if (area.IsEmpty || activeBubble.IsEmpty) return;
            RectangleF bubbleRect = MapNormalizedRect(activeBubble, area);
            if (RectangleF.Inflate(bubbleRect, 10f * scaleFactor, 10f * scaleFactor).Contains(e.Location))
            {
                if (BubbleResetRequested != null) BubbleResetRequested(this, EventArgs.Empty);
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hoverMode != SelectionDrag.None)
            {
                hoverMode = SelectionDrag.None;
                Invalidate();
            }
            if (bubbleHovered)
            {
                bubbleHovered = false;
                Invalidate();
            }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture)
            {
                dragMode = SelectionDrag.None;
                movingBubble = false;
            }
        }

        private static RectangleF MapNormalizedRect(RectangleF normalized, RectangleF area)
        {
            return new RectangleF(
                area.X + normalized.X * area.Width,
                area.Y + normalized.Y * area.Height,
                normalized.Width * area.Width,
                normalized.Height * area.Height);
        }

        private RectangleF SelectionBounds(RectangleF area)
        {
            return MapNormalizedRect(Selection, area);
        }

        private SelectionDrag HitTestSelection(Point point, RectangleF area)
        {
            if (area.IsEmpty) return SelectionDrag.None;
            RectangleF bounds = SelectionBounds(area);
            if (!bounds.IsEmpty)
            {
                float tolerance = Math.Max(5f, 6f * scaleFactor);
                RectangleF frame = RectangleF.Inflate(bounds, tolerance, tolerance);
                if (frame.Contains(point))
                {
                    float insetX = Math.Min(tolerance, bounds.Width / 3f);
                    float insetY = Math.Min(tolerance, bounds.Height / 3f);
                    SelectionDrag edges = SelectionDrag.None;
                    if (point.X <= bounds.Left + insetX) edges |= SelectionDrag.Left;
                    if (point.X >= bounds.Right - insetX) edges |= SelectionDrag.Right;
                    if (point.Y <= bounds.Top + insetY) edges |= SelectionDrag.Top;
                    if (point.Y >= bounds.Bottom - insetY) edges |= SelectionDrag.Bottom;
                    return edges == SelectionDrag.None ? SelectionDrag.Move : edges;
                }
            }
            return area.Contains(point) ? SelectionDrag.Create : SelectionDrag.None;
        }

        private static Cursor DragCursor(SelectionDrag mode)
        {
            switch (mode)
            {
                case SelectionDrag.Move: return Cursors.SizeAll;
                case SelectionDrag.Left:
                case SelectionDrag.Right: return Cursors.SizeWE;
                case SelectionDrag.Top:
                case SelectionDrag.Bottom: return Cursors.SizeNS;
                case SelectionDrag.Left | SelectionDrag.Top:
                case SelectionDrag.Right | SelectionDrag.Bottom: return Cursors.SizeNWSE;
                case SelectionDrag.Right | SelectionDrag.Top:
                case SelectionDrag.Left | SelectionDrag.Bottom: return Cursors.SizeNESW;
                case SelectionDrag.Create: return Cursors.Cross;
                default: return Cursors.Default;
            }
        }

        private static bool HasEdge(SelectionDrag mode, SelectionDrag edge)
        {
            return (mode & edge) != SelectionDrag.None;
        }

        private static PointF Normalize(Point point, RectangleF area)
        {
            return new PointF(
                (point.X - area.X) / area.Width,
                (point.Y - area.Y) / area.Height);
        }

        private void DragSelection(Point location, RectangleF area)
        {
            PointF point = Normalize(location, area);
            RectangleF original = selectionAtDragStart;
            float dx = point.X - dragStart.X;
            float dy = point.Y - dragStart.Y;

            if (dragMode == SelectionDrag.Create)
            {
                float x = Clamp(point.X, 0f, 1f);
                float y = Clamp(point.Y, 0f, 1f);
                UpdateSelection(RectangleF.FromLTRB(
                    Math.Min(dragStart.X, x), Math.Min(dragStart.Y, y),
                    Math.Max(dragStart.X, x), Math.Max(dragStart.Y, y)));
            }
            else if (dragMode == SelectionDrag.Move)
            {
                UpdateSelection(new RectangleF(
                    Clamp(original.X + dx, 0f, 1f - original.Width),
                    Clamp(original.Y + dy, 0f, 1f - original.Height),
                    original.Width, original.Height));
            }
            else
            {
                float left = original.Left;
                float right = original.Right;
                float top = original.Top;
                float bottom = original.Bottom;
                float minWidth = Math.Min(original.Width, 1f / picture.Width);
                float minHeight = Math.Min(original.Height, 1f / picture.Height);
                if (HasEdge(dragMode, SelectionDrag.Left)) left = Clamp(left + dx, 0f, right - minWidth);
                if (HasEdge(dragMode, SelectionDrag.Right)) right = Clamp(right + dx, left + minWidth, 1f);
                if (HasEdge(dragMode, SelectionDrag.Top)) top = Clamp(top + dy, 0f, bottom - minHeight);
                if (HasEdge(dragMode, SelectionDrag.Bottom)) bottom = Clamp(bottom + dy, top + minHeight, 1f);
                float width = left == original.Left && right == original.Right ? original.Width : right - left;
                float height = top == original.Top && bottom == original.Bottom ? original.Height : bottom - top;
                UpdateSelection(new RectangleF(left, top, width, height));
            }
        }

        private static float Clamp(float value, float min, float max)
        {
            return Math.Max(min, Math.Min(value, max));
        }

        private void UpdateSelection(RectangleF selection)
        {
            if (Selection == selection) return;
            Selection = selection;
            Invalidate();
            if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ClearBackdrop();
            }
            base.Dispose(disposing);
        }
    }
}
