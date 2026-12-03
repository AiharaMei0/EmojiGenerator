using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace EmojiGenerator
{
    internal sealed class ImageCanvas : Control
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
        private SelectionDrag dragMode;
        private PointF dragStart;
        private RectangleF selectionAtDragStart;
        private float scaleFactor = 1f;
        private string emptyMessage = "选择一张图片素材";

        internal bool SelectionEnabled { get; set; }
        internal RectangleF Selection { get; private set; }
        internal event EventHandler SelectionChanged;

        internal bool DarkMount
        {
            get { return darkMount; }
            set { darkMount = value; Invalidate(); }
        }

        internal float ScaleFactor
        {
            get { return scaleFactor; }
            set { scaleFactor = Math.Max(0.75f, value); Invalidate(); }
        }

        internal string EmptyMessage
        {
            get { return emptyMessage; }
            set { emptyMessage = value ?? ""; Invalidate(); }
        }

        internal Bitmap Picture
        {
            get { return picture; }
            set { picture = value; Invalidate(); }
        }

        internal bool Ellipse
        {
            get { return ellipse; }
            set { ellipse = value; Invalidate(); }
        }

        internal ImageCanvas()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = false;
        }

        private float MatThickness()
        {
            float minDim = Math.Min(Width, Height);
            return Math.Max(4f, Math.Min(6.5f * scaleFactor, minDim * 0.024f));
        }

        private RectangleF DisplayBounds()
        {
            if (picture == null) return RectangleF.Empty;
            float minDim = Math.Min(Width, Height);
            float mat = MatThickness();
            float outerMargin = Math.Max(12f, Math.Min(30f * scaleFactor, minDim * 0.085f));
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
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            Color bg = darkMount ? Theme.MountBg : (Parent != null ? Parent.BackColor : Theme.Stage);
            using (var clear = new SolidBrush(bg))
            {
                g.FillRectangle(clear, ClientRectangle);
            }

            RectangleF area = DisplayBounds();
            if (area.IsEmpty)
            {
                Color emptyColor = darkMount ? Theme.MountMuted : Theme.Muted;
                TextRenderer.DrawText(g, emptyMessage, Font, ClientRectangle, emptyColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                return;
            }

            // Thin paper-colored mat border framing the artwork on the dark mounting surface
            float mat = (float)Math.Round(MatThickness());
            var matRect = new RectangleF(
                area.X - mat,
                area.Y - mat,
                area.Width + mat * 2f,
                area.Height + mat * 2f);

            if (darkMount)
            {
                // Quiet physical print depth on dark olive-ink board
                for (int i = 3; i >= 1; i--)
                {
                    float spread = i * 1.4f * scaleFactor;
                    float dy = i * 1.6f * scaleFactor;
                    var shadow = new RectangleF(
                        matRect.X - spread * 0.5f,
                        matRect.Y + dy,
                        matRect.Width + spread,
                        matRect.Height + spread * 0.6f);
                    using (var sb = new SolidBrush(Color.FromArgb(32 / i, 8, 9, 7)))
                    {
                        g.FillRectangle(sb, shadow);
                    }
                }
            }

            using (var matFill = new SolidBrush(Theme.MatPaper))
            using (var matOuter = new Pen(darkMount ? Theme.MatOuterEdge : Theme.Border, 1f))
            {
                g.FillRectangle(matFill, matRect);
                g.DrawRectangle(matOuter, matRect.X, matRect.Y, matRect.Width, matRect.Height);
            }

            // Neutral light checkerboard strictly inside image bounds for transparent PNGs
            DrawCheckerboard(g, area);

            // Render original artwork unmodified (no color tint, no added border in export)
            GraphicsState imgState = g.Save();
            try
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(picture, area);
            }
            finally
            {
                g.Restore(imgState);
            }

            // Crisp hairline aperture separating artwork from thin paper mat
            using (var innerEdge = new Pen(Theme.MatInnerEdge, 1f))
            {
                g.DrawRectangle(innerEdge, area.X - 0.5f, area.Y - 0.5f, area.Width + 1f, area.Height + 1f);
            }

            if (Selection.IsEmpty) return;

            RectangleF selected = SelectionBounds(area);
            if (selected.Width < 1f || selected.Height < 1f) return;

            float strokeW = Math.Max(1.6f, 2f * scaleFactor);
            using (var fill = new SolidBrush(Color.FromArgb(32, Theme.Accent)))
            using (var halo = new Pen(Color.FromArgb(230, Theme.Surface), strokeW + 2f))
            using (var edge = new Pen(Theme.Accent, strokeW) { DashStyle = DashStyle.Dash })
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

            // An ellipse uses the same resize frame as a rectangular selection.
            if (Ellipse)
            {
                using (var frame = new Pen(Color.FromArgb(170, Theme.Surface)) { DashStyle = DashStyle.Dot })
                {
                    g.DrawRectangle(frame, selected.X, selected.Y, selected.Width, selected.Height);
                }
            }

            float dotR = Math.Max(2.5f, 3f * scaleFactor);
            using (var dotFill = new SolidBrush(Theme.Surface))
            using (var dotEdge = new Pen(Theme.Accent, Math.Max(1.3f, 1.5f * scaleFactor)))
            {
                foreach (SelectionDrag handle in ResizeHandles)
                {
                    float x = HasEdge(handle, SelectionDrag.Left) ? selected.Left
                        : HasEdge(handle, SelectionDrag.Right) ? selected.Right : selected.Left + selected.Width / 2f;
                    float y = HasEdge(handle, SelectionDrag.Top) ? selected.Top
                        : HasEdge(handle, SelectionDrag.Bottom) ? selected.Bottom : selected.Top + selected.Height / 2f;
                    g.FillEllipse(dotFill, x - dotR, y - dotR, dotR * 2f, dotR * 2f);
                    g.DrawEllipse(dotEdge, x - dotR, y - dotR, dotR * 2f, dotR * 2f);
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
                            {
                                g.FillRectangle(dark, x, y, step, step);
                            }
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
            if (!SelectionEnabled || e.Button != MouseButtons.Left || dragMode != SelectionDrag.None) return;

            RectangleF area = DisplayBounds();
            dragMode = HitTestSelection(e.Location, area);
            if (dragMode == SelectionDrag.None) return;

            dragStart = Normalize(e.Location, area);
            selectionAtDragStart = Selection;
            Cursor = DragCursor(dragMode);
            Capture = true;
            DragSelection(e.Location, area);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!SelectionEnabled) return;

            RectangleF area = DisplayBounds();
            if (dragMode == SelectionDrag.None)
            {
                Cursor = DragCursor(HitTestSelection(e.Location, area));
            }
            else if (!area.IsEmpty)
            {
                DragSelection(e.Location, area);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left || dragMode == SelectionDrag.None) return;
            RectangleF area = DisplayBounds();
            if (!area.IsEmpty) DragSelection(e.Location, area);
            dragMode = SelectionDrag.None;
            Capture = false;
            Cursor = DragCursor(HitTestSelection(e.Location, area));
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture) dragMode = SelectionDrag.None;
        }

        private RectangleF SelectionBounds(RectangleF area)
        {
            return new RectangleF(
                area.X + Selection.X * area.Width,
                area.Y + Selection.Y * area.Height,
                Selection.Width * area.Width,
                Selection.Height * area.Height);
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
                    // Leave a grip area in the middle even when the selection is narrow.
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
    }
}
