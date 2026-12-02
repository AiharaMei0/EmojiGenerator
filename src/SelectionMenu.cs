using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;

namespace EmojiGenerator
{
    internal sealed class SelectionMenu : IDisposable
    {
        internal const int HotkeyMessage = 0x0312;
        internal const int HotkeyId = 1;
        private readonly MainForm owner;
        private readonly Library library;
        private readonly Action<string, bool> report;
        private readonly Font menuFont = new Font(Theme.Body.FontFamily, 14f);
        private readonly ContextMenuStrip menu = new ContextMenuStrip();
        private readonly SelectionAnchor anchor = new SelectionAnchor();
        private readonly float scale;
        private bool reading;

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr window, int id);

        internal SelectionMenu(MainForm owner, Library library, Action<string, bool> report)
        {
            this.owner = owner;
            this.library = library;
            this.report = report;
            using (Graphics graphics = Graphics.FromHwnd(IntPtr.Zero))
                scale = graphics.DpiX / 96f;
            StyleMenu(menu);
        }

        internal static bool Register(IntPtr window)
        {
            const uint alt = 0x0001;
            const uint control = 0x0002;
            const uint noRepeat = 0x4000;
            return RegisterHotKey(window, HotkeyId, alt | control | noRepeat, (uint)Keys.E);
        }

        internal static void Unregister(IntPtr window) { UnregisterHotKey(window, HotkeyId); }

        internal void OpenNearSelection()
        {
            if (reading || menu.Visible) return;
            reading = true;
            IntPtr foreground = SelectionCopy.GetForegroundWindow();
            if (foreground == IntPtr.Zero) { reading = false; return; }
            Rectangle fallback = anchor.Resolve(foreground, Cursor.Position, Pixels(24));
            ThreadPool.QueueUserWorkItem(delegate
            {
                string text;
                Rectangle bounds = Rectangle.Empty;
                try { text = ReadSelection(AutomationElement.FocusedElement, out bounds); }
                catch (ElementNotAvailableException) { text = ""; }
                catch (InvalidOperationException) { text = ""; }
                catch (COMException) { text = ""; }
                catch (UnauthorizedAccessException) { text = ""; }
                try
                {
                    owner.BeginInvoke((MethodInvoker)delegate {
                        CompleteSelection(text, bounds.IsEmpty ? fallback : bounds, foreground);
                    });
                }
                catch (InvalidOperationException) { }
            });
        }

        private async void CompleteSelection(string text, Rectangle bounds, IntPtr foreground)
        {
            try
            {
                if (SelectionCopy.GetForegroundWindow() != foreground) return;
                uint? sequence = null;
                if (text != null && String.IsNullOrWhiteSpace(text))
                {
                    SelectionCopy.Result copy = await SelectionCopy.ReadAsync(foreground);
                    if (copy == null || owner.IsDisposed) return;
                    text = copy.Text;
                    sequence = copy.Sequence;
                }
                if (SelectionCopy.GetForegroundWindow() == foreground)
                    ShowMenu(text, bounds, sequence, null);
            }
            catch (Exception error)
            {
                if (!owner.IsDisposed && SelectionCopy.GetForegroundWindow() == foreground)
                    ShowMenu(null, bounds, null, error.Message);
            }
            finally { reading = false; }
        }

        private static string ReadSelection(AutomationElement focused, out Rectangle bounds)
        {
            const int limit = BubbleRenderer.TextLimit + 1;
            bounds = Rectangle.Empty;
            for (int depth = 0; focused != null && depth < 12; depth++)
            {
                if (focused.Current.IsPassword) return null;
                object value;
                if (focused.TryGetCurrentPattern(TextPattern.Pattern, out value))
                {
                    var text = new StringBuilder();
                    var selection = ((TextPattern)value).GetSelection();
                    if (selection == null) return "";
                    foreach (var range in selection)
                    {
                        int remaining = limit - text.Length;
                        if (remaining <= 0) break;
                        string part = range.GetText(remaining);
                        if (String.IsNullOrEmpty(part)) continue;
                        if (text.Length != 0) text.Append('\n');
                        text.Append(part);
                        Rectangle visible = VisibleTextBounds(range);
                        if (!visible.IsEmpty) bounds = visible;
                    }
                    return text.ToString();
                }
                if (focused.Current.ControlType == ControlType.Window) break;
                focused = TreeWalker.ControlViewWalker.GetParent(focused);
            }
            return "";
        }

        private static Rectangle VisibleTextBounds(System.Windows.Automation.Text.TextPatternRange range)
        {
            Rectangle result = Rectangle.Empty;
            try
            {
                foreach (var rect in range.GetBoundingRectangles())
                    if (rect.Width >= 1 && rect.Height >= 1)
                        result = Rectangle.Ceiling(new RectangleF((float)rect.X, (float)rect.Y, (float)rect.Width, (float)rect.Height));
            }
            catch (ElementNotAvailableException) { }
            catch (InvalidOperationException) { }
            catch (COMException) { }
            return result;
        }

        private int Pixels(int value) { return (int)Math.Round(value * scale); }

        private void StyleMenu(ToolStripDropDownMenu popup)
        {
            popup.Font = menuFont;
            popup.ShowImageMargin = false;
            popup.ShowCheckMargin = false;
            popup.MinimumSize = new Size(Pixels(164), 0);
        }

        private ToolStripMenuItem MenuItem(string name)
        {
            Size label = TextRenderer.MeasureText(name, menuFont);
            return new ToolStripMenuItem(name)
            {
                Font = menuFont,
                Padding = new Padding(Pixels(10), 0, Pixels(12), 0),
                AutoSize = false,
                Size = new Size(Math.Max(Pixels(162), label.Width + Pixels(38)), Math.Max(Pixels(40), label.Height + Pixels(12)))
            };
        }

        private void ShowMenu(string text, Rectangle bounds, uint? sourceSequence, string error)
        {
            while (menu.Items.Count > 0) menu.Items[0].Dispose();
            string notice = error;
            if (notice == null)
            {
                if (text == null) notice = "密码输入框不支持生成表情";
                else if (text.Length > BubbleRenderer.TextLimit) notice = "选中文字太长，请缩短后重试";
                else if (library.Templates.Count == 0) notice = "请先在主窗口添加图片素材";
            }

            if (notice != null)
            {
                ToolStripMenuItem item = MenuItem(notice);
                item.Enabled = false;
                menu.Items.Add(item);
            }
            else
            {
                var root = MenuItem("生成表情");
                StyleMenu((ToolStripDropDownMenu)root.DropDown);
                foreach (Template template in library.Templates)
                {
                    var image = MenuItem(template.Name);
                    StyleMenu((ToolStripDropDownMenu)image.DropDown);
                    foreach (Typeface font in library.Fonts)
                    {
                        var option = MenuItem(font.Name);
                        option.Click += delegate { Generate(template, font, text, sourceSequence); };
                        image.DropDownItems.Add(option);
                    }
                    root.DropDownItems.Add(image);
                }
                menu.Items.Add(root);
            }
            menu.PerformLayout();
            Rectangle workArea = Screen.FromRectangle(bounds).WorkingArea;
            menu.Show(PlaceBeside(bounds, menu.GetPreferredSize(Size.Empty), workArea, Pixels(9)));
        }

        private static Point PlaceBeside(Rectangle text, Size popup, Rectangle work, int gap)
        {
            int x = text.Right + gap;
            int y = text.Top;
            if (x + popup.Width > work.Right)
            {
                x = text.Left - gap - popup.Width;
                if (x < work.Left)
                {
                    x = text.Left;
                    y = text.Bottom + gap + popup.Height <= work.Bottom ? text.Bottom + gap : text.Top - gap - popup.Height;
                }
            }
            return new Point(Math.Max(work.Left, Math.Min(x, work.Right - popup.Width)),
                Math.Max(work.Top, Math.Min(y, work.Bottom - popup.Height)));
        }

        private void Generate(Template template, Typeface font, string text, uint? sourceSequence)
        {
            try
            {
                using (RenderedImage result = BubbleRenderer.Render(template, font, text))
                    ImageClipboard.Copy(owner.Handle, result.Bitmap, sourceSequence);
                report("已复制图片。按 Ctrl+V 粘贴。", false);
            }
            catch (Exception error)
            {
                if (!owner.IsDisposed)
                    MessageBox.Show(error.Message, "生成表情", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        public void Dispose()
        {
            anchor.Dispose();
            menu.Dispose();
            menuFont.Dispose();
        }
    }
}
