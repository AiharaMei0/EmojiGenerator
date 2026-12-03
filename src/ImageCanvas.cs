using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace EmojiGenerator
{
    internal sealed class ImageCanvas : Control
    {
        private Bitmap picture;
        private bool ellipse = true;
        private bool darkMount = true;
        private PointF? dragStart;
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

            var selected = new RectangleF(
                area.X + Selection.X * area.Width,
                area.Y + Selection.Y * area.Height,
                Selection.Width * area.Width,
                Selection.Height * area.Height);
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

            // Registration anchor handles on shape perimeter
            float dotR = Math.Max(2.5f, 3f * scaleFactor);
            PointF[] anchors = Ellipse
                ? new[]
                {
                    new PointF(selected.Left + selected.Width / 2f, selected.Top),
                    new PointF(selected.Left + selected.Width / 2f, selected.Bottom),
                    new PointF(selected.Left, selected.Top + selected.Height / 2f),
                    new PointF(selected.Right, selected.Top + selected.Height / 2f)
                }
                : new[]
                {
                    new PointF(selected.Left, selected.Top),
                    new PointF(selected.Right, selected.Top),
                    new PointF(selected.Left, selected.Bottom),
                    new PointF(selected.Right, selected.Bottom)
                };
            using (var dotFill = new SolidBrush(Theme.Surface))
            using (var dotEdge = new Pen(Theme.Accent, Math.Max(1.3f, 1.5f * scaleFactor)))
            {
                for (int i = 0; i < anchors.Length; i++)
                {
                    g.FillEllipse(dotFill, anchors[i].X - dotR, anchors[i].Y - dotR, dotR * 2f, dotR * 2f);
                    g.DrawEllipse(dotEdge, anchors[i].X - dotR, anchors[i].Y - dotR, dotR * 2f, dotR * 2f);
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
            RectangleF area = DisplayBounds();
            if (!SelectionEnabled || e.Button != MouseButtons.Left || !area.Contains(e.Location)) return;
            dragStart = Normalize(e.Location, area);
            Capture = true;
            UpdateSelection(dragStart.Value);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragStart.HasValue)
            {
                RectangleF area = DisplayBounds();
                if (!area.IsEmpty) UpdateSelection(Normalize(e.Location, area));
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left || !dragStart.HasValue) return;
            RectangleF area = DisplayBounds();
            if (!area.IsEmpty) UpdateSelection(Normalize(e.Location, area));
            dragStart = null;
            Capture = false;
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture) dragStart = null;
        }

        private static PointF Normalize(Point point, RectangleF area)
        {
            return new PointF(
                Math.Max(0f, Math.Min(1f, (point.X - area.X) / area.Width)),
                Math.Max(0f, Math.Min(1f, (point.Y - area.Y) / area.Height)));
        }

        private void UpdateSelection(PointF point)
        {
            PointF start = dragStart.Value;
            Selection = RectangleF.FromLTRB(
                Math.Min(start.X, point.X),
                Math.Min(start.Y, point.Y),
                Math.Max(start.X, point.X),
                Math.Max(start.Y, point.Y));
            Invalidate();
            if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
        }
    }
}
