using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace EmojiGenerator
{
    internal enum ButtonVariant
    {
        Primary,
        Secondary,
        Tonal,
        Danger
    }

    internal enum StatusTone
    {
        Neutral,
        Success,
        Error
    }

    internal abstract class ModernForm : Form
    {
        private const int WmDpiChanged = 0x02E0;
        private int initialWidthDip = 800;
        private int initialHeightDip = 600;
        private int minWidthDip = 480;
        private int minHeightDip = 360;
        private bool layoutSuspended;
        private bool initialSized;

        internal UiScale Ui { get; private set; }

        [StructLayout(LayoutKind.Sequential)]
        private struct Rect
        {
            internal int Left;
            internal int Top;
            internal int Right;
            internal int Bottom;
        }

        protected ModernForm()
        {
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Ui = new UiScale(DpiHelper.SystemDpi());
            BackColor = Theme.Paper;
            ForeColor = Theme.Ink;
            Font = Ui.Fonts.Body;
        }

        protected void ConfigureLogicalBounds(int widthDip, int heightDip, int minWidthDipValue, int minHeightDipValue)
        {
            initialWidthDip = widthDip;
            initialHeightDip = heightDip;
            minWidthDip = minWidthDipValue;
            minHeightDip = minHeightDipValue;
            ApplyWindowSizing(true);
        }

        internal void ApplyDpiForVerification(int dpi, bool resizeToLogical)
        {
            Ui.Update(dpi);
            Font = Ui.Fonts.Body;
            ApplyScale();
            if (resizeToLogical)
            {
                ApplyWindowSizing(true);
            }
            else
            {
                UpdateMinimumSizeForWorkingArea();
            }
            PerformSafeLayout();
            Invalidate(true);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DpiHelper.ApplyWindowChrome(Handle);
            int actualDpi = DpiHelper.WindowDpi(Handle);
            bool dpiChanged = Ui.Update(actualDpi);
            if (dpiChanged)
            {
                Font = Ui.Fonts.Body;
                ApplyScale();
            }
            ApplyWindowSizing(dpiChanged || !initialSized);
            initialSized = true;
            PerformSafeLayout();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState != FormWindowState.Minimized)
            {
                PerformSafeLayout();
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmDpiChanged)
            {
                int newDpi = m.WParam.ToInt32() & 0xFFFF;
                if (Ui.Update(newDpi))
                {
                    Font = Ui.Fonts.Body;
                    ApplyScale();
                    UpdateMinimumSizeForWorkingArea();
                    if (m.LParam != IntPtr.Zero)
                    {
                        Rect suggested = (Rect)Marshal.PtrToStructure(m.LParam, typeof(Rect));
                        int w = Math.Max(MinimumSize.Width, suggested.Right - suggested.Left);
                        int h = Math.Max(MinimumSize.Height, suggested.Bottom - suggested.Top);
                        Rectangle area = CurrentWorkingArea();
                        w = Math.Min(w, Math.Max(MinimumSize.Width, area.Width));
                        h = Math.Min(h, Math.Max(MinimumSize.Height, area.Height));
                        SetBounds(suggested.Left, suggested.Top, w, h);
                    }
                    PerformSafeLayout();
                    Invalidate(true);
                }
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }

        private Rectangle CurrentWorkingArea()
        {
            Screen screen = IsHandleCreated
                ? Screen.FromHandle(Handle)
                : (Owner != null ? Screen.FromControl(Owner) : Screen.FromPoint(Cursor.Position));
            return screen.WorkingArea;
        }

        private void UpdateMinimumSizeForWorkingArea()
        {
            Rectangle area = CurrentWorkingArea();
            Size frame = FrameOverhead();
            int maxW = Math.Max(320, area.Width - Ui.Px(16));
            int maxH = Math.Max(220, area.Height - Ui.Px(16));
            int minW = Math.Min(Ui.Px(minWidthDip) + frame.Width, maxW);
            int minH = Math.Min(Ui.Px(minHeightDip) + frame.Height, maxH);
            MinimumSize = new Size(minW, minH);
        }

        private Size FrameOverhead()
        {
            if (IsHandleCreated)
            {
                Size delta = Size - ClientSize;
                if (delta.Width >= 0 && delta.Height >= 0 && delta.Width < 200 && delta.Height < 200)
                    return delta;
            }
            return new Size(SystemInformation.FrameBorderSize.Width * 2,
                SystemInformation.CaptionHeight + SystemInformation.FrameBorderSize.Height * 2);
        }

        private void ApplyWindowSizing(bool setClientSize)
        {
            UpdateMinimumSizeForWorkingArea();
            if (!setClientSize) return;
            Rectangle area = CurrentWorkingArea();
            Size frame = FrameOverhead();
            int maxClientW = Math.Max(280, area.Width - frame.Width - Ui.Px(28));
            int maxClientH = Math.Max(180, area.Height - frame.Height - Ui.Px(28));
            int targetW = Math.Min(Ui.Px(initialWidthDip), maxClientW);
            int targetH = Math.Min(Ui.Px(initialHeightDip), maxClientH);
            targetW = Math.Max(targetW, Math.Max(200, MinimumSize.Width - frame.Width));
            targetH = Math.Max(targetH, Math.Max(140, MinimumSize.Height - frame.Height));
            ClientSize = new Size(targetW, targetH);
        }

        protected void PerformSafeLayout()
        {
            if (layoutSuspended || IsDisposed) return;
            layoutSuspended = true;
            SuspendLayout();
            try
            {
                LayoutContent();
            }
            finally
            {
                ResumeLayout(false);
                layoutSuspended = false;
            }
        }

        protected abstract void ApplyScale();
        protected abstract void LayoutContent();

        protected override void Dispose(bool disposing)
        {
            if (disposing && Ui != null)
            {
                Ui.Dispose();
                Ui = null;
            }
            base.Dispose(disposing);
        }
    }

    internal sealed class EditorialPanel : Panel
    {
        private bool borderTop;
        private bool borderBottom;
        private bool borderLeft;
        private bool borderRight;
        private Color ruleColor = Theme.Divider;

        internal bool BorderTop
        {
            get { return borderTop; }
            set { borderTop = value; Invalidate(); }
        }

        internal bool BorderBottom
        {
            get { return borderBottom; }
            set { borderBottom = value; Invalidate(); }
        }

        internal bool BorderLeft
        {
            get { return borderLeft; }
            set { borderLeft = value; Invalidate(); }
        }

        internal bool BorderRight
        {
            get { return borderRight; }
            set { borderRight = value; Invalidate(); }
        }

        internal Color RuleColor
        {
            get { return ruleColor; }
            set { ruleColor = value; Invalidate(); }
        }

        internal EditorialPanel()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Theme.Paper;
            Margin = Padding.Empty;
            Padding = Padding.Empty;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (!borderTop && !borderBottom && !borderLeft && !borderRight) return;
            using (var pen = new Pen(ruleColor, 1f))
            {
                if (borderTop) e.Graphics.DrawLine(pen, 0, 0, Width, 0);
                if (borderBottom) e.Graphics.DrawLine(pen, 0, Height - 1, Width, Height - 1);
                if (borderLeft) e.Graphics.DrawLine(pen, 0, 0, 0, Height);
                if (borderRight) e.Graphics.DrawLine(pen, Width - 1, 0, Width - 1, Height);
            }
        }
    }

    internal sealed class BrandSeal : Control
    {
        internal BrandSeal()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            Color bg = Parent != null ? Parent.BackColor : Theme.Paper;
            using (var clear = new SolidBrush(bg))
            {
                g.FillRectangle(clear, ClientRectangle);
            }

            var rect = new RectangleF(0.5f, 0.5f, Math.Max(2f, Width - 1f), Math.Max(2f, Height - 1f));
            PaintHelper.DrawSealMark(g, rect, true);
        }
    }

    internal sealed class EditorialMenuRenderer : ToolStripProfessionalRenderer
    {
        internal EditorialMenuRenderer() : base(new EditorialMenuColorTable())
        {
            RoundedEdges = false;
        }

        internal static ContextMenuStrip CreateContextMenu()
        {
            return new ContextMenuStrip
            {
                ShowImageMargin = false,
                ShowCheckMargin = false,
                BackColor = Theme.Surface,
                ForeColor = Theme.Ink,
                Renderer = new EditorialMenuRenderer()
            };
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (var brush = new SolidBrush(Theme.Surface))
            {
                e.Graphics.FillRectangle(brush, e.AffectedBounds);
            }
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            var rect = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            using (var pen = new Pen(Theme.Border, 1f))
            {
                e.Graphics.DrawRectangle(pen, rect);
            }
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            var rect = new Rectangle(2, 1, Math.Max(1, e.Item.Width - 4), Math.Max(1, e.Item.Height - 2));
            bool active = e.Item.Selected && e.Item.Enabled;
            using (var brush = new SolidBrush(active ? Theme.RowSelectedBg : Theme.Surface))
            {
                e.Graphics.FillRectangle(brush, rect);
            }
            if (active)
            {
                using (var accent = new SolidBrush(Theme.Accent))
                {
                    e.Graphics.FillRectangle(accent, rect.X, rect.Y + 2, 2, Math.Max(1, rect.Height - 4));
                }
            }
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.ContentRectangle.Top + e.Item.ContentRectangle.Height / 2;
            using (var pen = new Pen(Theme.Divider, 1f))
            {
                e.Graphics.DrawLine(pen, 8, y, e.Item.Width - 8, y);
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Theme.Ink : Theme.DisabledText;
            base.OnRenderItemText(e);
        }

        private sealed class EditorialMenuColorTable : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return Theme.Surface; } }
            public override Color MenuBorder { get { return Theme.Border; } }
            public override Color MenuItemBorder { get { return Color.Transparent; } }
            public override Color MenuItemSelected { get { return Theme.RowSelectedBg; } }
            public override Color SeparatorDark { get { return Theme.Divider; } }
            public override Color SeparatorLight { get { return Theme.Surface; } }
            public override Color ImageMarginGradientBegin { get { return Theme.Surface; } }
            public override Color ImageMarginGradientMiddle { get { return Theme.Surface; } }
            public override Color ImageMarginGradientEnd { get { return Theme.Surface; } }
        }
    }

    internal sealed class SurfaceCard : Panel
    {
        private float scaleFactor = 1f;
        private float cornerRadiusDip = 3f;
        private int elevation = 1;

        internal float ScaleFactor
        {
            get { return scaleFactor; }
            set { scaleFactor = Math.Max(0.75f, value); Invalidate(); }
        }

        internal float CornerRadiusDip
        {
            get { return cornerRadiusDip; }
            set { cornerRadiusDip = value; Invalidate(); }
        }

        internal int Elevation
        {
            get { return elevation; }
            set { elevation = value; Invalidate(); }
        }

        internal int ShadowLeft { get { return (int)Math.Ceiling(1f * scaleFactor); } }
        internal int ShadowTop { get { return (int)Math.Ceiling(1f * scaleFactor); } }
        internal int ShadowRight { get { return (int)Math.Ceiling(1f * scaleFactor); } }
        internal int ShadowBottom { get { return (int)Math.Ceiling(2f * scaleFactor); } }

        internal Rectangle CardBounds
        {
            get
            {
                return new Rectangle(
                    ShadowLeft,
                    ShadowTop,
                    Math.Max(1, Width - ShadowLeft - ShadowRight),
                    Math.Max(1, Height - ShadowTop - ShadowBottom));
            }
        }

        internal Rectangle GetContentBounds(int padLeftPx, int padTopPx, int padRightPx, int padBottomPx)
        {
            Rectangle card = CardBounds;
            return new Rectangle(
                card.X + padLeftPx,
                card.Y + padTopPx,
                Math.Max(0, card.Width - padLeftPx - padRightPx),
                Math.Max(0, card.Height - padTopPx - padBottomPx));
        }

        internal SurfaceCard()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Theme.Paper;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Color outer = Parent != null ? Parent.BackColor : Theme.Paper;
            using (var bg = new SolidBrush(outer))
            {
                e.Graphics.FillRectangle(bg, ClientRectangle);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            Rectangle card = CardBounds;
            var cardF = new RectangleF(card.X, card.Y, card.Width - 1f, card.Height - 1f);
            float radius = cornerRadiusDip * scaleFactor;

            using (GraphicsPath path = PaintHelper.RoundedRect(cardF, radius))
            using (var fill = new SolidBrush(BackColor))
            using (var border = new Pen(Theme.Border, 1f))
            {
                g.FillPath(fill, path);
                g.DrawPath(border, path);
            }
        }
    }

    internal sealed class RoundedButton : Button
    {
        private ButtonVariant variant = ButtonVariant.Secondary;
        private float scaleFactor = 1f;
        private float cornerRadiusDip = 0f;
        private bool hovered;
        private bool pressed;
        private bool keyPressed;

        internal ButtonVariant Variant
        {
            get { return variant; }
            set { variant = value; Invalidate(); }
        }

        internal float ScaleFactor
        {
            get { return scaleFactor; }
            set { scaleFactor = Math.Max(0.75f, value); Invalidate(); }
        }

        internal float CornerRadiusDip
        {
            get { return cornerRadiusDip; }
            set { cornerRadiusDip = value; Invalidate(); }
        }

        internal RoundedButton(string text, ButtonVariant style)
        {
            Text = text;
            variant = style;
            UseVisualStyleBackColor = false;
            UseMnemonic = false;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            FlatAppearance.MouseDownBackColor = Color.Transparent;
            FlatAppearance.MouseOverBackColor = Color.Transparent;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            TabStop = true;
            Margin = Padding.Empty;
        }

        internal int MeasurePreferredWidth(UiScale scale, int horizontalPadDip, int minWidthDip)
        {
            Size textSize = scale.Measure(Text, Font);
            return Math.Max(scale.Px(minWidthDip), textSize.Width + scale.Px(horizontalPadDip * 2));
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new RoundedButtonAccessibleObject(this);
        }

        private sealed class RoundedButtonAccessibleObject : ButtonBaseAccessibleObject
        {
            internal RoundedButtonAccessibleObject(RoundedButton owner) : base(owner) { }

            public override void DoDefaultAction()
            {
                var button = Owner as RoundedButton;
                if (button != null && button.Enabled && button.Visible)
                {
                    button.PerformClick();
                }
            }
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
            Invalidate();
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            if (!Enabled) return;
            hovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hovered = false;
            pressed = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Enabled || e.Button != MouseButtons.Left) return;
            pressed = true;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            pressed = false;
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!Enabled) return;
            if (e.KeyCode == Keys.Space)
            {
                keyPressed = true;
                Invalidate();
            }
            else if (e.KeyCode == Keys.Enter)
            {
                PerformClick();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space && keyPressed)
            {
                keyPressed = false;
                Invalidate();
            }
            base.OnKeyUp(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            keyPressed = false;
            pressed = false;
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs pevent)
        {
            // Fully painted in OnPaint to avoid native button flicker
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            Color outer = Parent != null ? Parent.BackColor : Theme.Paper;
            using (var clear = new SolidBrush(outer))
            {
                g.FillRectangle(clear, ClientRectangle);
            }

            bool isDown = pressed || keyPressed;
            float shadowBottom = variant == ButtonVariant.Primary ? Math.Max(2f, 2.5f * scaleFactor) : Math.Max(1.5f, 1.8f * scaleFactor);
            float insetX = Math.Max(0.5f, 0.8f * scaleFactor);
            float insetTop = Math.Max(0.5f, 0.8f * scaleFactor);
            var body = new RectangleF(
                insetX,
                insetTop + (isDown ? Math.Max(1f, 1.2f * scaleFactor) : (hovered ? -Math.Max(0.5f, 0.8f * scaleFactor) : 0f)),
                Math.Max(2f, Width - insetX * 2f - 2f),
                Math.Max(2f, Height - insetTop - shadowBottom - 1f));
            float radius = 0f;

            Color fillColor;
            Color borderColor;
            Color textColor;
            bool drawBorder = true;

            if (!Enabled)
            {
                fillColor = variant == ButtonVariant.Primary ? Theme.DisabledBg : Theme.DisabledSurface;
                borderColor = Theme.DisabledBorder;
                textColor = Theme.DisabledText;
                drawBorder = true;
            }
            else if (variant == ButtonVariant.Primary)
            {
                fillColor = isDown ? Theme.AccentPressed : (hovered ? Theme.AccentHover : Theme.Accent);
                borderColor = Theme.AccentPressed;
                textColor = Theme.AccentInk;
                drawBorder = false;
                if (!isDown)
                {
                    var drop = new RectangleF(body.X, body.Y + Math.Max(1f, 1.2f * scaleFactor), body.Width, body.Height);
                    using (GraphicsPath sp = PaintHelper.RoundedRect(drop, radius))
                    using (var sb = new SolidBrush(Color.FromArgb(hovered ? 34 : 24, 38, 18, 14)))
                    {
                        g.FillPath(sb, sp);
                    }
                }
            }
            else if (variant == ButtonVariant.Tonal)
            {
                fillColor = isDown ? Theme.TonalPressed : (hovered ? Theme.TonalHover : Theme.TonalBg);
                borderColor = hovered || isDown ? Theme.BorderStrong : Theme.TonalBorder;
                textColor = Theme.Ink;
            }
            else if (variant == ButtonVariant.Danger)
            {
                fillColor = isDown ? Theme.DangerPressedBg : (hovered ? Theme.DangerHoverBg : Theme.Surface);
                borderColor = hovered || isDown ? Theme.DangerBorder : Theme.Border;
                textColor = hovered || isDown ? Theme.Error : Theme.DangerText;
            }
            else
            {
                fillColor = isDown ? Theme.SurfacePressed : (hovered ? Theme.SurfaceHover : Theme.Surface);
                borderColor = hovered || isDown ? Theme.BorderStrong : Theme.Border;
                textColor = Theme.Ink;
            }

            using (GraphicsPath path = PaintHelper.RoundedRect(body, radius))
            using (var brush = new SolidBrush(fillColor))
            {
                g.FillPath(brush, path);
                if (drawBorder)
                {
                    using (var pen = new Pen(borderColor, 1f))
                    {
                        g.DrawPath(pen, path);
                    }
                }
            }

            if (Focused && ShowFocusCues)
            {
                RectangleF focusRect = body;
                focusRect.Inflate(-Math.Max(1.5f, 1.8f * scaleFactor), -Math.Max(1.5f, 1.8f * scaleFactor));
                Color focusColor = variant == ButtonVariant.Primary
                    ? Color.FromArgb(225, Theme.AccentInk)
                    : Theme.Accent;
                using (GraphicsPath fp = PaintHelper.RoundedRect(focusRect, Math.Max(1.5f, radius - 1f)))
                using (var pen = new Pen(focusColor, Math.Max(1.2f, 1.4f * scaleFactor)))
                {
                    g.DrawPath(pen, fp);
                }
            }

            var textRect = Rectangle.Round(body);
            textRect.Inflate(-Math.Max(4, (int)Math.Round(6f * scaleFactor)), 0);
            TextRenderer.DrawText(g, Text, Font, textRect, textColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    internal sealed class RoundedTextBox : Control
    {
        private readonly TextBox inner = new TextBox();
        private readonly Label placeholder = new Label();
        private readonly ContextMenuStrip contextMenu;
        private readonly ToolStripMenuItem menuUndo;
        private readonly ToolStripMenuItem menuCut;
        private readonly ToolStripMenuItem menuCopy;
        private readonly ToolStripMenuItem menuPaste;
        private readonly ToolStripMenuItem menuDelete;
        private readonly ToolStripMenuItem menuSelectAll;
        private float scaleFactor = 1f;
        private bool hovered;
        private bool focused;
        private bool multiline;

        internal event EventHandler InputTextChanged;
        internal event KeyEventHandler InputKeyDown;

        internal TextBox InnerBox { get { return inner; } }

        public override string Text
        {
            get { return inner.Text; }
            set { inner.Text = value ?? ""; UpdatePlaceholderVisibility(); }
        }

        internal bool Multiline
        {
            get { return multiline; }
            set
            {
                multiline = value;
                inner.Multiline = value;
                inner.WordWrap = value;
                PositionInner();
            }
        }

        internal bool AcceptsReturn
        {
            get { return inner.AcceptsReturn; }
            set { inner.AcceptsReturn = value; }
        }

        internal ScrollBars ScrollBars
        {
            get { return inner.ScrollBars; }
            set { inner.ScrollBars = value; }
        }

        internal int MaxLength
        {
            get { return inner.MaxLength; }
            set { inner.MaxLength = value; }
        }

        internal string PlaceholderText
        {
            get { return placeholder.Text; }
            set { placeholder.Text = value ?? ""; UpdatePlaceholderVisibility(); }
        }

        internal float ScaleFactor
        {
            get { return scaleFactor; }
            set { scaleFactor = Math.Max(0.75f, value); PositionInner(); Invalidate(); }
        }

        internal new string AccessibleName
        {
            get { return inner.AccessibleName; }
            set { inner.AccessibleName = value; }
        }

        internal RoundedTextBox()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = false;
            Cursor = Cursors.IBeam;

            contextMenu = EditorialMenuRenderer.CreateContextMenu();
            menuUndo = new ToolStripMenuItem("撤销", null, delegate { inner.Undo(); }) { ShortcutKeyDisplayString = "Ctrl+Z" };
            menuCut = new ToolStripMenuItem("剪切", null, delegate { inner.Cut(); }) { ShortcutKeyDisplayString = "Ctrl+X" };
            menuCopy = new ToolStripMenuItem("复制", null, delegate { inner.Copy(); }) { ShortcutKeyDisplayString = "Ctrl+C" };
            menuPaste = new ToolStripMenuItem("粘贴", null, delegate { inner.Paste(); }) { ShortcutKeyDisplayString = "Ctrl+V" };
            menuDelete = new ToolStripMenuItem("删除", null, delegate
            {
                if (inner.SelectionLength > 0) inner.SelectedText = "";
            });
            menuSelectAll = new ToolStripMenuItem("全选", null, delegate { inner.SelectAll(); }) { ShortcutKeyDisplayString = "Ctrl+A" };
            contextMenu.Items.AddRange(new ToolStripItem[]
            {
                menuUndo,
                new ToolStripSeparator(),
                menuCut,
                menuCopy,
                menuPaste,
                menuDelete,
                new ToolStripSeparator(),
                menuSelectAll
            });
            contextMenu.Opening += OnContextMenuOpening;

            inner.BorderStyle = BorderStyle.None;
            inner.BackColor = Theme.InputBg;
            inner.ForeColor = Theme.Ink;
            inner.ContextMenuStrip = contextMenu;
            inner.TextChanged += OnInnerTextChanged;
            inner.KeyDown += OnInnerKeyDown;
            inner.GotFocus += OnInnerGotFocus;
            inner.LostFocus += OnInnerLostFocus;
            inner.MouseEnter += OnAnyMouseEnter;
            inner.MouseLeave += OnAnyMouseLeave;

            placeholder.AutoSize = false;
            placeholder.ForeColor = Theme.Placeholder;
            placeholder.BackColor = Theme.InputBg;
            placeholder.TextAlign = ContentAlignment.TopLeft;
            placeholder.Cursor = Cursors.IBeam;
            placeholder.Visible = false;
            placeholder.ContextMenuStrip = contextMenu;
            placeholder.MouseDown += delegate { inner.Focus(); };
            placeholder.MouseEnter += OnAnyMouseEnter;
            placeholder.MouseLeave += OnAnyMouseLeave;

            Controls.Add(inner);
            Controls.Add(placeholder);
            placeholder.BringToFront();
        }

        private void OnContextMenuOpening(object sender, System.ComponentModel.CancelEventArgs e)
        {
            bool editable = Enabled && !inner.ReadOnly;
            bool hasSelection = inner.SelectionLength > 0;
            bool hasClipboardText = false;
            try { hasClipboardText = Clipboard.ContainsText(); }
            catch (ExternalException) { }
            menuUndo.Enabled = editable && inner.CanUndo;
            menuCut.Enabled = editable && hasSelection;
            menuCopy.Enabled = hasSelection;
            menuPaste.Enabled = editable && hasClipboardText;
            menuDelete.Enabled = editable && hasSelection;
            menuSelectAll.Enabled = inner.TextLength > 0;
        }

        internal void SelectAll() { inner.SelectAll(); }

        internal bool FocusInput() { return inner.Focus(); }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            inner.Font = Font;
            placeholder.Font = Font;
            contextMenu.Font = Font;
            PositionInner();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            inner.Enabled = Enabled;
            SyncSurfaceColor();
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            PositionInner();
        }

        protected override void OnEnter(EventArgs e)
        {
            base.OnEnter(e);
            inner.Focus();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            inner.Focus();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            OnAnyMouseEnter(this, e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            OnAnyMouseLeave(this, e);
        }

        private void OnAnyMouseEnter(object sender, EventArgs e)
        {
            if (hovered) return;
            hovered = true;
            Invalidate();
        }

        private void OnAnyMouseLeave(object sender, EventArgs e)
        {
            if (!ClientRectangle.Contains(PointToClient(Cursor.Position)))
            {
                hovered = false;
                Invalidate();
            }
        }

        private void OnInnerGotFocus(object sender, EventArgs e)
        {
            focused = true;
            SyncSurfaceColor();
            Invalidate();
        }

        private void OnInnerLostFocus(object sender, EventArgs e)
        {
            focused = false;
            SyncSurfaceColor();
            Invalidate();
        }

        private void OnInnerTextChanged(object sender, EventArgs e)
        {
            UpdatePlaceholderVisibility();
            if (InputTextChanged != null) InputTextChanged(this, e);
        }

        private void OnInnerKeyDown(object sender, KeyEventArgs e)
        {
            if (InputKeyDown != null) InputKeyDown(this, e);
        }

        private void SyncSurfaceColor()
        {
            Color surface = !Enabled ? Theme.DisabledSurface : (focused ? Theme.Surface : Theme.InputBg);
            inner.BackColor = surface;
            placeholder.BackColor = surface;
        }

        private void UpdatePlaceholderVisibility()
        {
            placeholder.Visible = !String.IsNullOrEmpty(placeholder.Text) && String.IsNullOrEmpty(inner.Text);
        }

        private void PositionInner()
        {
            int padX = Math.Max(8, (int)Math.Round(10f * scaleFactor));
            int padY = Math.Max(6, (int)Math.Round(9f * scaleFactor));
            int availW = Math.Max(10, Width - padX * 2);
            if (multiline)
            {
                int availH = Math.Max(16, Height - padY * 2);
                inner.Bounds = new Rectangle(padX, padY, availW, availH);
                int phH = Math.Min(availH, Math.Max(Font.Height + 4, (int)Math.Round(24f * scaleFactor)));
                placeholder.Bounds = new Rectangle(padX + 1, padY, Math.Max(10, availW - 2), phH);
                placeholder.TextAlign = ContentAlignment.TopLeft;
            }
            else
            {
                int textH = Math.Max(Font.Height, inner.PreferredHeight);
                int y = Math.Max(2, (Height - textH) / 2);
                inner.Bounds = new Rectangle(padX, y, availW, textH);
                placeholder.Bounds = new Rectangle(padX + 1, y, Math.Max(10, availW - 2), textH);
                placeholder.TextAlign = ContentAlignment.MiddleLeft;
            }
            SyncSurfaceColor();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            Color outer = Parent != null ? Parent.BackColor : Theme.Paper;
            using (var clear = new SolidBrush(outer))
            {
                g.FillRectangle(clear, ClientRectangle);
            }

            var rect = new RectangleF(1f, 1f, Math.Max(2f, Width - 3f), Math.Max(2f, Height - 3f));
            float radius = 0f;
            Color bg = !Enabled ? Theme.DisabledSurface : Theme.Surface;
            Color border = !Enabled ? Theme.DisabledBorder : Theme.Ink;
            float borderWidth = focused ? Math.Max(1.8f, 2f * scaleFactor) : Math.Max(1.3f, 1.5f * scaleFactor);

            if (Enabled && (focused || hovered))
            {
                float off = focused ? Math.Max(2f, 2.5f * scaleFactor) : Math.Max(1.5f, 2f * scaleFactor);
                using (var sh = new SolidBrush(Color.FromArgb(focused ? 36 : 24, Theme.Ink)))
                    g.FillRectangle(sh, rect.X + off, rect.Y + off, rect.Width - off * 0.4f, rect.Height - off * 0.4f);
            }

            using (GraphicsPath path = PaintHelper.RoundedRect(rect, radius))
            using (var fill = new SolidBrush(bg))
            using (var pen = new Pen(border, borderWidth))
            {
                g.FillPath(fill, path);
                g.DrawPath(pen, path);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                contextMenu.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal sealed class ModernComboBox : ComboBox
    {
        private const int WmPaint = 0x000F;
        private const int WmEraseBkgnd = 0x0014;
        private const int WmPrintClient = 0x0318;
        private float scaleFactor = 1f;
        private bool hovered;
        private bool dropped;

        [StructLayout(LayoutKind.Sequential)]
        private struct PaintStruct
        {
            internal IntPtr Hdc;
            internal bool Erase;
            internal Rectangle PaintRect;
            internal bool Restore;
            internal bool IncUpdate;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
            internal byte[] Reserved;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr BeginPaint(IntPtr hwnd, ref PaintStruct ps);

        [DllImport("user32.dll")]
        private static extern bool EndPaint(IntPtr hwnd, ref PaintStruct ps);

        internal ModernComboBox(string accessibleName)
        {
            AccessibleName = accessibleName;
            DropDownStyle = ComboBoxStyle.DropDownList;
            DrawMode = DrawMode.OwnerDrawFixed;
            FlatStyle = FlatStyle.Flat;
            BackColor = Theme.Surface;
            ForeColor = Theme.Ink;
            IntegralHeight = false;
            Cursor = Cursors.Hand;
        }

        internal void ApplyMetrics(UiScale scale, int fieldHeightDip)
        {
            scaleFactor = scale.Factor;
            Font = scale.Fonts.Body;
            int targetHeight = Math.Max(scale.LineHeight(Font, 12), scale.Px(fieldHeightDip));
            ItemHeight = Math.Max(18, targetHeight - 6);
            DropDownHeight = Math.Max(scale.Px(160), ItemHeight * 7);
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hovered = false;
            Invalidate();
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        protected override void OnDropDown(EventArgs e)
        {
            base.OnDropDown(e);
            dropped = true;
            Invalidate();
        }

        protected override void OnDropDownClosed(EventArgs e)
        {
            base.OnDropDownClosed(e);
            dropped = false;
            Invalidate();
        }

        protected override void OnSelectedIndexChanged(EventArgs e)
        {
            base.OnSelectedIndexChanged(e);
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count)
            {
                using (var bg = new SolidBrush(Theme.Surface))
                    e.Graphics.FillRectangle(bg, e.Bounds);
                return;
            }

            bool isEdit = (e.State & DrawItemState.ComboBoxEdit) != 0;
            bool selected = (e.State & DrawItemState.Selected) != 0 && !isEdit;
            Color bgColor = selected ? Theme.RowSelectedBg : Theme.Surface;
            Color textColor = Theme.Ink;

            using (var bg = new SolidBrush(bgColor))
            {
                e.Graphics.FillRectangle(bg, e.Bounds);
            }

            if (selected)
            {
                int barW = Math.Max(2, (int)Math.Round(2.5f * scaleFactor));
                using (var bar = new SolidBrush(Theme.Accent))
                {
                    e.Graphics.FillRectangle(bar, e.Bounds.X, e.Bounds.Y + 2, barW, Math.Max(1, e.Bounds.Height - 4));
                }
            }
            else if (!isEdit && e.Index < Items.Count - 1)
            {
                using (var sep = new Pen(Theme.Divider, 1f))
                {
                    e.Graphics.DrawLine(sep, e.Bounds.Left + 8, e.Bounds.Bottom - 1, e.Bounds.Right - 8, e.Bounds.Bottom - 1);
                }
            }

            int padX = Math.Max(10, (int)Math.Round(11f * scaleFactor));
            var textRect = new Rectangle(e.Bounds.X + padX, e.Bounds.Y,
                Math.Max(0, e.Bounds.Width - padX * 2), e.Bounds.Height);
            string label = GetItemText(Items[e.Index]);
            TextRenderer.DrawText(e.Graphics, label, Font, textRect, textColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmEraseBkgnd)
            {
                m.Result = (IntPtr)1;
                return;
            }
            if (m.Msg == WmPrintClient)
            {
                if (m.WParam != IntPtr.Zero)
                {
                    using (Graphics target = Graphics.FromHdc(m.WParam))
                    {
                        PaintChrome(target);
                    }
                }
                m.Result = IntPtr.Zero;
                return;
            }
            if (m.Msg == WmPaint)
            {
                var ps = new PaintStruct();
                IntPtr hdc = BeginPaint(Handle, ref ps);
                if (hdc != IntPtr.Zero)
                {
                    try
                    {
                        using (Graphics target = Graphics.FromHdc(hdc))
                        {
                            PaintChrome(target);
                        }
                    }
                    finally
                    {
                        EndPaint(Handle, ref ps);
                    }
                }
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }

        private void PaintChrome(Graphics target)
        {
            int w = Math.Max(1, Width);
            int h = Math.Max(1, Height);
            using (BufferedGraphics buffer = BufferedGraphicsManager.Current.Allocate(target, new Rectangle(0, 0, w, h)))
            {
                Graphics g = buffer.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                Color outer = Parent != null ? Parent.BackColor : Theme.Paper;
                g.Clear(outer);

                bool active = Focused || dropped;
                var rect = new RectangleF(1f, 1f, Math.Max(2f, w - 3f), Math.Max(2f, h - 3f));
                float radius = 0f;
                Color bg = !Enabled ? Theme.DisabledSurface : Theme.Surface;
                Color border = !Enabled ? Theme.DisabledBorder : (active || hovered ? Theme.Ink : Theme.BorderStrong);
                float borderW = active ? Math.Max(1.6f, 1.8f * scaleFactor) : Math.Max(1.2f, 1.4f * scaleFactor);

                using (GraphicsPath path = PaintHelper.RoundedRect(rect, radius))
                using (var fill = new SolidBrush(bg))
                using (var pen = new Pen(border, borderW))
                {
                    g.FillPath(fill, path);
                    g.DrawPath(pen, path);
                }

                int chevronZone = Math.Max(26, (int)Math.Round(30f * scaleFactor));
                int padLeft = Math.Max(10, (int)Math.Round(11f * scaleFactor));
                var textRect = new Rectangle(padLeft, 1, Math.Max(0, w - padLeft - chevronZone), Math.Max(1, h - 2));
                string display = SelectedItem != null ? GetItemText(SelectedItem) : "";
                Color ink = Enabled ? Theme.Ink : Theme.DisabledText;
                TextRenderer.DrawText(g, display, Font, textRect, ink,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                // Crisp vector chevron
                float cx = w - chevronZone / 2f - 1f * scaleFactor;
                float cy = h / 2f;
                float arm = 4f * scaleFactor;
                float dy = 2.1f * scaleFactor;
                Color chevronColor = !Enabled ? Theme.DisabledText : (active ? Theme.Accent : Theme.InkSecondary);
                using (var pen = new Pen(chevronColor, Math.Max(1.3f, 1.5f * scaleFactor))
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                    LineJoin = LineJoin.Round
                })
                {
                    if (dropped)
                    {
                        g.DrawLines(pen, new[] {
                            new PointF(cx - arm, cy + dy),
                            new PointF(cx, cy - dy),
                            new PointF(cx + arm, cy + dy)
                        });
                    }
                    else
                    {
                        g.DrawLines(pen, new[] {
                            new PointF(cx - arm, cy - dy),
                            new PointF(cx, cy + dy),
                            new PointF(cx + arm, cy - dy)
                        });
                    }
                }

                buffer.Render(target);
            }
        }
    }

    internal sealed class PillBadge : Control
    {
        private float scaleFactor = 1f;
        private Color fillColor = Theme.BadgeBg;
        private Color borderColor = Theme.BadgeBorder;
        private Color dotColor = Color.Empty;
        private bool borderless;

        internal float ScaleFactor
        {
            get { return scaleFactor; }
            set { scaleFactor = Math.Max(0.75f, value); Invalidate(); }
        }

        internal Color FillColor
        {
            get { return fillColor; }
            set { fillColor = value; Invalidate(); }
        }

        internal Color BorderColor
        {
            get { return borderColor; }
            set { borderColor = value; Invalidate(); }
        }

        internal Color DotColor
        {
            get { return dotColor; }
            set { dotColor = value; Invalidate(); }
        }

        internal bool Borderless
        {
            get { return borderless; }
            set { borderless = value; Invalidate(); }
        }

        internal PillBadge()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            ForeColor = Theme.InkSecondary;
            TabStop = false;
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Invalidate();
        }

        internal Size MeasurePreferredSize(UiScale scale)
        {
            Size textSize = scale.Measure(Text, Font);
            int dotExtra = dotColor.IsEmpty ? 0 : scale.Px(14);
            int horizPad = borderless ? scale.Px(14) : scale.Px(26);
            int width = textSize.Width + horizPad + dotExtra;
            int height = Math.Max(scale.Px(24), textSize.Height + scale.Px(6));
            return new Size(width, height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            Color outer = Parent != null ? Parent.BackColor : Theme.Paper;
            using (var clear = new SolidBrush(outer)) g.FillRectangle(clear, ClientRectangle);

            if (String.IsNullOrEmpty(Text)) return;

            if (!borderless)
            {
                var rect = new RectangleF(0.5f, 0.5f, Math.Max(2f, Width - 2f), Math.Max(2f, Height - 2f));
                float radius = 2.5f * scaleFactor;
                using (GraphicsPath path = PaintHelper.RoundedRect(rect, radius))
                using (var fill = new SolidBrush(fillColor))
                using (var border = new Pen(borderColor, 1f))
                {
                    g.FillPath(fill, path);
                    g.DrawPath(border, path);
                }
            }

            int padX = borderless ? Math.Max(2, (int)Math.Round(4f * scaleFactor)) : Math.Max(8, (int)Math.Round(9f * scaleFactor));
            int textLeft = padX;
            if (!dotColor.IsEmpty)
            {
                float dotSize = Math.Max(5.5f, 6f * scaleFactor);
                float dotY = (Height - dotSize) / 2f;
                using (var dotBrush = new SolidBrush(dotColor))
                {
                    g.FillEllipse(dotBrush, padX, dotY, dotSize, dotSize);
                }
                textLeft = padX + (int)Math.Ceiling(dotSize + 6f * scaleFactor);
            }

            var textRect = new Rectangle(textLeft, 0, Math.Max(0, Width - textLeft - padX), Height);
            TextRenderer.DrawText(g, Text, Font, textRect, ForeColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    internal sealed class StatusStripBar : Control
    {
        private readonly ToolTip tip = new ToolTip();
        private float scaleFactor = 1f;
        private StatusTone tone = StatusTone.Neutral;

        internal float ScaleFactor
        {
            get { return scaleFactor; }
            set { scaleFactor = Math.Max(0.75f, value); Invalidate(); }
        }

        internal StatusStripBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = false;
            ForeColor = Theme.Muted;
        }

        internal void SetMessage(string message, StatusTone statusTone)
        {
            Text = message ?? "";
            tone = statusTone;
            ForeColor = statusTone == StatusTone.Error
                ? Theme.Error
                : (statusTone == StatusTone.Success ? Theme.Success : Theme.Muted);
            tip.SetToolTip(this, Text);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color bg = Parent != null ? Parent.BackColor : Theme.PaperFooter;
            using (var clear = new SolidBrush(bg)) g.FillRectangle(clear, ClientRectangle);

            if (String.IsNullOrEmpty(Text)) return;

            float dotSize = Math.Max(5.5f, 6.2f * scaleFactor);
            float dotX = Math.Max(1f, 2f * scaleFactor);
            float dotY = (Height - dotSize) / 2f;
            Color dotColor = tone == StatusTone.Error
                ? Theme.Error
                : (tone == StatusTone.Success ? Theme.SuccessDot : Theme.NeutralDot);

            using (var brush = new SolidBrush(dotColor))
            {
                g.FillEllipse(brush, dotX, dotY, dotSize, dotSize);
            }

            int textX = (int)Math.Ceiling(dotX + dotSize + 7f * scaleFactor);
            var textRect = new Rectangle(textX, 0, Math.Max(0, Width - textX), Height);
            TextRenderer.DrawText(g, Text, Font, textRect, ForeColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) tip.Dispose();
            base.Dispose(disposing);
        }
    }

    internal sealed class RoundedListFrame : Control
    {
        private Control child;
        private float scaleFactor = 1f;
        private bool childFocused;

        internal float ScaleFactor
        {
            get { return scaleFactor; }
            set { scaleFactor = Math.Max(0.75f, value); PositionChild(); Invalidate(); }
        }

        internal RoundedListFrame(Control content)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = false;
            child = content;
            child.GotFocus += delegate { childFocused = true; Invalidate(); };
            child.LostFocus += delegate { childFocused = false; Invalidate(); };
            Controls.Add(child);
            PositionChild();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            PositionChild();
        }

        private void PositionChild()
        {
            if (child == null) return;
            int insetX = Math.Max(3, (int)Math.Ceiling(3f * scaleFactor));
            int insetY = Math.Max(4, (int)Math.Ceiling(4f * scaleFactor));
            child.Bounds = new Rectangle(insetX, insetY, Math.Max(0, Width - insetX * 2), Math.Max(0, Height - insetY * 2));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            Color outer = Parent != null ? Parent.BackColor : Theme.Paper;
            using (var clear = new SolidBrush(outer)) g.FillRectangle(clear, ClientRectangle);

            var rect = new RectangleF(1f, 1f, Math.Max(2f, Width - 3f), Math.Max(2f, Height - 3f));
            float radius = 3f * scaleFactor;
            Color border = childFocused ? Theme.Accent : Theme.Border;
            float borderW = childFocused ? Math.Max(1.4f, 1.6f * scaleFactor) : 1f;
            using (GraphicsPath path = PaintHelper.RoundedRect(rect, radius))
            using (var fill = new SolidBrush(Theme.Surface))
            using (var pen = new Pen(border, borderW))
            {
                g.FillPath(fill, path);
                g.DrawPath(pen, path);
            }
        }
    }

    internal sealed class DividerLine : Control
    {
        private bool vertical;
        private Color lineColor = Theme.Divider;

        internal bool Vertical
        {
            get { return vertical; }
            set { vertical = value; Invalidate(); }
        }

        internal Color LineColor
        {
            get { return lineColor; }
            set { lineColor = value; Invalidate(); }
        }

        internal DividerLine()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            TabStop = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Color bg = Parent != null ? Parent.BackColor : Theme.Paper;
            using (var clear = new SolidBrush(bg)) e.Graphics.FillRectangle(clear, ClientRectangle);
            using (var pen = new Pen(lineColor, 1f))
            {
                if (vertical)
                {
                    int x = Width / 2;
                    e.Graphics.DrawLine(pen, x, 0, x, Height);
                }
                else
                {
                    int y = Height / 2;
                    e.Graphics.DrawLine(pen, 0, y, Width, y);
                }
            }
        }
    }
}
