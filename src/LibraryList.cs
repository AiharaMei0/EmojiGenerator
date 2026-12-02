using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace EmojiGenerator
{
    internal sealed class LibraryList : ListBox
    {
        private const string DragFormat = "EmojiGenerator.LibraryEntry";
        private Point mouseStart;
        private int mouseIndex = -1;
        private int draggedIndex = -1;
        private int dropPosition = -1;
        private int lastScroll;

        internal event Action<LibraryEntry, int> MoveRequested;

        internal LibraryList(string name)
        {
            AccessibleName = name;
            DrawMode = DrawMode.OwnerDrawFixed;
            Font = Theme.Body;
            ItemHeight = Font.Height + 16;
            IntegralHeight = false;
            BorderStyle = BorderStyle.FixedSingle;
            AllowDrop = true;
            Dock = DockStyle.Fill;
            Margin = Padding.Empty;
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
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            e.DrawBackground();
            if (e.Index < 0 || e.Index >= Items.Count) return;
            var item = (LibraryEntry)Items[e.Index];
            bool selected = (e.State & DrawItemState.Selected) != 0;
            Color ink = selected ? SystemColors.HighlightText : Theme.Ink;
            int rightInset = item.BuiltIn ? 60 : 10;
            var name = new Rectangle(e.Bounds.X + 10, e.Bounds.Y,
                Math.Max(0, e.Bounds.Width - 10 - rightInset), e.Bounds.Height);
            const TextFormatFlags format = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(e.Graphics, item.Name, Font, name, ink, format);
            if (item.BuiltIn)
            {
                var origin = new Rectangle(e.Bounds.Right - 56, e.Bounds.Y, 46, e.Bounds.Height);
                TextRenderer.DrawText(e.Graphics, "默认", Font, origin, selected ? ink : Theme.Muted,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            }
            e.DrawFocusRectangle();

            if (dropPosition == e.Index || (dropPosition == Items.Count && e.Index == Items.Count - 1))
            {
                int y = dropPosition == e.Index ? e.Bounds.Top + 1 : e.Bounds.Bottom - 2;
                using (var line = new Pen(selected ? ink : Theme.Accent, 2))
                    e.Graphics.DrawLine(line, e.Bounds.Left + 3, y, e.Bounds.Right - 4, y);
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
