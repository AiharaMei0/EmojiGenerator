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
        private readonly ContextMenuStrip menu = new ContextMenuStrip { Font = Theme.Body };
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
        }

        internal static bool Register(IntPtr window)
        {
            const uint alt = 0x0001;
            const uint control = 0x0002;
            const uint noRepeat = 0x4000;
            return RegisterHotKey(window, HotkeyId, alt | control | noRepeat, (uint)Keys.E);
        }

        internal static void Unregister(IntPtr window) { UnregisterHotKey(window, HotkeyId); }

        internal void OpenAtCursor()
        {
            if (reading || menu.Visible) return;
            reading = true;
            Point position = Cursor.Position;
            IntPtr foreground = SelectionCopy.GetForegroundWindow();
            if (foreground == IntPtr.Zero) { reading = false; return; }
            ThreadPool.QueueUserWorkItem(delegate
            {
                string text;
                try { text = ReadSelection(AutomationElement.FocusedElement); }
                catch (ElementNotAvailableException) { text = ""; }
                catch (InvalidOperationException) { text = ""; }
                catch (COMException) { text = ""; }
                catch (UnauthorizedAccessException) { text = ""; }
                try
                {
                    owner.BeginInvoke((MethodInvoker)delegate
                    {
                        reading = false;
                        if (SelectionCopy.GetForegroundWindow() == foreground) ShowMenu(text, position, foreground);
                    });
                }
                catch (InvalidOperationException) { }
            });
        }

        private static string ReadSelection(AutomationElement focused)
        {
            const int limit = BubbleRenderer.TextLimit + 1;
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
                    }
                    return text.ToString();
                }
                if (focused.Current.ControlType == ControlType.Window) break;
                focused = TreeWalker.ControlViewWalker.GetParent(focused);
            }
            return "";
        }

        private void ShowMenu(string text, Point position, IntPtr source)
        {
            while (menu.Items.Count > 0) menu.Items[0].Dispose();
            if (text == null)
                menu.Items.Add(new ToolStripMenuItem("密码输入框不支持生成表情") { Enabled = false });
            else if (text.Length > BubbleRenderer.TextLimit)
                menu.Items.Add(new ToolStripMenuItem("选中文字太长，请缩短后重试") { Enabled = false });
            else if (library.Templates.Count == 0)
                menu.Items.Add(new ToolStripMenuItem("请先在主窗口添加图片素材") { Enabled = false });
            else
            {
                var root = new ToolStripMenuItem("生成表情");
                foreach (Template template in library.Templates)
                {
                    var image = new ToolStripMenuItem(template.Name);
                    foreach (Typeface font in library.Fonts)
                    {
                        var option = new ToolStripMenuItem(font.Name);
                        option.Click += delegate { Generate(template, font, text, source); };
                        image.DropDownItems.Add(option);
                    }
                    root.DropDownItems.Add(image);
                }
                menu.Items.Add(root);
            }
            menu.Show(position);
        }

        private async void Generate(Template template, Typeface font, string text, IntPtr source)
        {
            if (reading) return;
            reading = true;
            try
            {
                uint? sourceSequence = null;
                if (String.IsNullOrWhiteSpace(text))
                {
                    menu.Close(ToolStripDropDownCloseReason.ItemClicked);
                    SelectionCopy.Result selection = await SelectionCopy.ReadAsync(source, owner.Handle);
                    if (owner.IsDisposed) return;
                    text = selection.Text;
                    sourceSequence = selection.Sequence;
                }
                using (RenderedImage result = BubbleRenderer.Render(template, font, text))
                    ImageClipboard.Copy(owner.Handle, result.Bitmap, sourceSequence);
                report("已复制图片。按 Ctrl+V 粘贴。", false);
            }
            catch (Exception error)
            {
                if (!owner.IsDisposed)
                    MessageBox.Show(error.Message, "生成表情", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally { reading = false; }
        }

        public void Dispose() { menu.Dispose(); }
    }
}
