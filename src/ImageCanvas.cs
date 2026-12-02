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
        private PointF? dragStart;
        internal bool SelectionEnabled { get; set; }
        internal RectangleF Selection { get; private set; }
        internal event EventHandler SelectionChanged;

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
            Dock = DockStyle.Fill;
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Theme.Workspace;
        }

        private RectangleF DisplayBounds()
        {
            if (picture == null || Width <= 30 || Height <= 30) return RectangleF.Empty;
            float scale = Math.Min((Width - 28f) / picture.Width, (Height - 28f) / picture.Height);
            float width = picture.Width * scale;
            float height = picture.Height * scale;
            return new RectangleF((Width - width) / 2, (Height - height) / 2, width, height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            RectangleF area = DisplayBounds();
            if (area.IsEmpty)
            {
                TextRenderer.DrawText(e.Graphics, "选择一张图片素材", Theme.Body, ClientRectangle, Theme.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }

            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.FillRectangle(Brushes.White, area);
            e.Graphics.DrawImage(picture, area);
            using (var border = new Pen(Theme.Border)) e.Graphics.DrawRectangle(border, area.X, area.Y, area.Width, area.Height);
            if (Selection.IsEmpty) return;
            var selected = new RectangleF(area.X + Selection.X * area.Width, area.Y + Selection.Y * area.Height,
                Selection.Width * area.Width, Selection.Height * area.Height);
            using (var fill = new SolidBrush(Color.FromArgb(39, Theme.Accent)))
            using (var edge = new Pen(Theme.Accent, 2) { DashStyle = DashStyle.Dash })
            {
                if (Ellipse)
                {
                    e.Graphics.FillEllipse(fill, selected);
                    e.Graphics.DrawEllipse(edge, selected);
                }
                else
                {
                    e.Graphics.FillRectangle(fill, selected);
                    e.Graphics.DrawRectangle(edge, selected.X, selected.Y, selected.Width, selected.Height);
                }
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
            if (dragStart.HasValue) UpdateSelection(Normalize(e.Location, DisplayBounds()));
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left || !dragStart.HasValue) return;
            UpdateSelection(Normalize(e.Location, DisplayBounds()));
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
            return new PointF(Math.Max(0, Math.Min(1, (point.X - area.X) / area.Width)),
                Math.Max(0, Math.Min(1, (point.Y - area.Y) / area.Height)));
        }

        private void UpdateSelection(PointF point)
        {
            PointF start = dragStart.Value;
            Selection = RectangleF.FromLTRB(Math.Min(start.X, point.X), Math.Min(start.Y, point.Y),
                Math.Max(start.X, point.X), Math.Max(start.Y, point.Y));
            Invalidate();
            if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
        }
    }
}
