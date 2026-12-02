using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace EmojiGenerator
{
    internal sealed class LibraryList : ListBox
    {
        private const string DragFormat = "EmojiGenerator.LibraryEntry";
        private static readonly Color RowHoverBg = Color.FromArgb(245, 241, 233);
        private Point mouseStart;
        private int mouseIndex = -1;
        private int draggedIndex = -1;
        private int dropPosition = -1;
        private int hoverIndex = -1;
        private int lastScroll;
        private float scaleFactor = 1f;
        private Font badgeFont;

        internal event Action<LibraryEntry, int> MoveRequested;

        internal LibraryList(string name)
        {
            AccessibleName = name;
            DrawMode = DrawMode.OwnerDrawFixed;
            IntegralHeight = false;
            BorderStyle = BorderStyle.None;
            BackColor = Theme.Surface;
            ForeColor = Theme.Ink;
            AllowDrop = true;
            Margin = Padding.Empty;
        }

        internal void ApplyMetrics(UiScale scale)
        {
            scaleFactor = scale.Factor;
            Font = scale.Fonts.Body;
            badgeFont = scale.Fonts.Caption;
            ItemHeight = Math.Max(scale.Px(38), scale.LineHeight(scale.Fonts.Body, 16));
            Invalidate();
        }

        internal void Reload<T>(IReadOnlyList<T> entries, T selected, int fallback = 0) where T : LibraryEntry
        {
            BeginUpdate();
            try
            {
                Items.Clear();
                foreach (T entry in entries) Items.Add(entry);
                SelectedItem = selected;
                if (SelectedIndex < 0 && Items.Count > 0) SelectedIndex = Math.Min(fallback, Items.Count - 1);
            }
            finally { EndUpdate(); }
            Invalidate();
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            using (var clear = new SolidBrush(Theme.Surface))
            {
                g.FillRectangle(clear, e.Bounds);
            }

            if (e.Index < 0 || e.Index >= Items.Count) return;

            var item = (LibraryEntry)Items[e.Index];
            bool selected = (e.State & DrawItemState.Selected) != 0;
            bool hovered = !selected && e.Index == hoverIndex;

            int padX = Math.Max(3, (int)Math.Round(3f * scaleFactor));
            int padY = Math.Max(2, (int)Math.Round(2f * scaleFactor));
            var rowRect = new RectangleF(
                e.Bounds.X + padX,
                e.Bounds.Y + padY,
                Math.Max(2f, e.Bounds.Width - padX * 2f - 1f),
                Math.Max(2f, e.Bounds.Height - padY * 2f - 1f));
            float radius = 2.5f * scaleFactor;

            if (selected)
            {
                using (GraphicsPath path = PaintHelper.RoundedRect(rowRect, radius))
                using (var fill = new SolidBrush(Theme.RowSelectedBg))
                {
                    g.FillPath(fill, path);
                }

                float barW = Math.Max(2.5f, 2.6f * scaleFactor);
                float barH = Math.Max(12f, rowRect.Height * 0.62f);
                var barRect = new RectangleF(rowRect.X + Math.Max(1f, 1.5f * scaleFactor), rowRect.Y + (rowRect.Height - barH) / 2f, barW, barH);
                using (var barBrush = new SolidBrush(Theme.Accent))
                {
                    g.FillRectangle(barBrush, barRect);
                }
            }
            else if (hovered)
            {
                using (GraphicsPath path = PaintHelper.RoundedRect(rowRect, radius))
                using (var fill = new SolidBrush(RowHoverBg))
                {
                    g.FillPath(fill, path);
                }
            }
            else if (e.Index < Items.Count - 1)
            {
                int sepPad = Math.Max(10, (int)Math.Round(10f * scaleFactor));
                using (var sep = new Pen(Theme.Divider, 1f))
                {
                    g.DrawLine(sep, e.Bounds.Left + sepPad, e.Bounds.Bottom - 1, e.Bounds.Right - sepPad, e.Bounds.Bottom - 1);
                }
            }

            // Drag handle (2x3 subtle warm dots)
            float dotSize = Math.Max(2f, 2.1f * scaleFactor);
            float dotGapX = Math.Max(3.5f, 4f * scaleFactor);
            float dotGapY = Math.Max(3.5f, 4.1f * scaleFactor);
            float gripX = rowRect.X + Math.Max(10f, 11f * scaleFactor);
            float gripH = dotGapY * 2f + dotSize;
            float gripY = rowRect.Y + (rowRect.Height - gripH) / 2f;
            Color gripColor = selected ? Color.FromArgb(165, Theme.Accent) : Color.FromArgb(182, 174, 161);
            using (var gripBrush = new SolidBrush(gripColor))
            {
                for (int row = 0; row < 3; row++)
                {
                    for (int col = 0; col < 2; col++)
                    {
                        g.FillEllipse(gripBrush, gripX + col * dotGapX, gripY + row * dotGapY, dotSize, dotSize);
                    }
                }
            }

            // Built-in editorial tag stamp on right (dynamically measured for any DPI)
            int rightLimit = e.Bounds.Right - Math.Max(10, (int)Math.Round(11f * scaleFactor));
            if (item.BuiltIn)
            {
                Font tagFont = badgeFont ?? Font;
                Size tagText = TextRenderer.MeasureText("默认", tagFont, new Size(int.MaxValue, int.MaxValue),
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                int tagPadX = Math.Max(6, (int)Math.Round(7f * scaleFactor));
                int tagW = tagText.Width + tagPadX * 2;
                int tagH = Math.Min(e.Bounds.Height - Math.Max(8, (int)Math.Round(10f * scaleFactor)),
                    Math.Max(tagText.Height + Math.Max(4, (int)Math.Round(4f * scaleFactor)), (int)Math.Round(19f * scaleFactor)));
                tagH = Math.Max(14, tagH);
                var tagRect = new RectangleF(rightLimit - tagW, e.Bounds.Y + (e.Bounds.Height - tagH) / 2f, tagW, tagH);

                using (GraphicsPath tp = PaintHelper.RoundedRect(tagRect, 2f * scaleFactor))
                using (var tf = new SolidBrush(selected ? Theme.Surface : Theme.BadgeBg))
                using (var tb = new Pen(Theme.BadgeBorder, 1f))
                {
                    g.FillPath(tf, tp);
                    g.DrawPath(tb, tp);
                }

                TextRenderer.DrawText(g, "默认", tagFont, Rectangle.Round(tagRect),
                    selected ? Theme.InkSecondary : Theme.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

                rightLimit = (int)tagRect.Left - Math.Max(8, (int)Math.Round(8f * scaleFactor));
            }

            // Entry name (crisp deep ink on both normal and selected warm-stone rows)
            int textLeft = (int)Math.Ceiling(gripX + dotGapX + dotSize + 9f * scaleFactor);
            var nameRect = new Rectangle(textLeft, e.Bounds.Y, Math.Max(0, rightLimit - textLeft), e.Bounds.Height);
            TextRenderer.DrawText(g, item.Name, Font, nameRect, Theme.Ink,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            // Drag insertion marker (cinnabar rule)
            if (dropPosition == e.Index || (dropPosition == Items.Count && e.Index == Items.Count - 1))
            {
                int y = dropPosition == e.Index ? e.Bounds.Top + 1 : e.Bounds.Bottom - 2;
                int lineInset = Math.Max(6, (int)Math.Round(6f * scaleFactor));
                float penW = Math.Max(2f, 2f * scaleFactor);
                using (var line = new Pen(Theme.Accent, penW))
                using (var cap = new SolidBrush(Theme.Accent))
                {
                    g.DrawLine(line, e.Bounds.Left + lineInset, y, e.Bounds.Right - lineInset, y);
                    float r = Math.Max(2.5f, 3f * scaleFactor);
                    g.FillEllipse(cap, e.Bounds.Left + lineInset - r, y - r, r * 2f, r * 2f);
                }
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            mouseIndex = e.Button == MouseButtons.Left ? IndexFromPoint(e.Location) : -1;
            mouseStart = e.Location;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = IndexFromPoint(e.Location);
            if (idx != hoverIndex)
            {
                hoverIndex = idx;
                Invalidate();
            }

            if (e.Button != MouseButtons.Left || mouseIndex < 0 || draggedIndex >= 0) return;
            Size threshold = SystemInformation.DragSize;
            if (Math.Abs(e.X - mouseStart.X) < threshold.Width / 2 &&
                Math.Abs(e.Y - mouseStart.Y) < threshold.Height / 2) return;
            draggedIndex = mouseIndex;
            mouseIndex = -1;
            try
            {
                var data = new DataObject();
                data.SetData(DragFormat, false, String.Empty);
                DoDragDrop(data, DragDropEffects.Move);
            }
            finally
            {
                draggedIndex = -1;
                SetDropPosition(-1);
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hoverIndex != -1)
            {
                hoverIndex = -1;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            mouseIndex = -1;
            base.OnMouseUp(e);
        }

        protected override void OnDragEnter(DragEventArgs e) { OnDragOver(e); }

        protected override void OnDragOver(DragEventArgs e)
        {
            e.Effect = DragDropEffects.None;
            if (draggedIndex < 0 || !e.Data.GetDataPresent(DragFormat, false)) return;
            Point location = PointToClient(new Point(e.X, e.Y));
            if (!ClientRectangle.Contains(location)) return;
            if (unchecked(Environment.TickCount - lastScroll) >= 100)
            {
                if (location.Y < ItemHeight / 3 && TopIndex > 0) TopIndex--;
                else if (location.Y >= ClientSize.Height - ItemHeight / 3 &&
                    TopIndex + Math.Max(1, ClientSize.Height / ItemHeight) < Items.Count) TopIndex++;
                lastScroll = Environment.TickCount;
            }
            SetDropPosition(PositionAt(location));
            e.Effect = DragDropEffects.Move;
        }

        protected override void OnDragLeave(EventArgs e)
        {
            SetDropPosition(-1);
            base.OnDragLeave(e);
        }

        protected override void OnDragDrop(DragEventArgs e)
        {
            Point location = PointToClient(new Point(e.X, e.Y));
            if (draggedIndex < 0 || !e.Data.GetDataPresent(DragFormat, false) || !ClientRectangle.Contains(location)) return;
            int position = PositionAt(location);
            int index = position > draggedIndex ? position - 1 : position;
            if (index != draggedIndex && MoveRequested != null)
                MoveRequested((LibraryEntry)Items[draggedIndex], index);
        }

        private int PositionAt(Point location)
        {
            int row = IndexFromPoint(location);
            if (row < 0) return Items.Count;
            Rectangle bounds = GetItemRectangle(row);
            return location.Y < bounds.Top + bounds.Height / 2 ? row : row + 1;
        }

        private void SetDropPosition(int position)
        {
            if (dropPosition == position) return;
            dropPosition = position;
            Invalidate();
        }
    }
}
