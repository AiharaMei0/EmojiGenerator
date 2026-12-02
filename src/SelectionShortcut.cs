using System;
using System.Media;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Forms;

namespace EmojiGenerator
{
    internal sealed class SelectionShortcut
    {
        internal const int HotkeyMessage = 0x0312;
        internal const int HotkeyId = 1;
        private readonly MainForm owner;
        private readonly Action<string, bool> report;
        private bool running;

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr window, int id);

        internal SelectionShortcut(MainForm owner, Action<string, bool> report)
        {
            this.owner = owner;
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

        internal async void Replace(Template template, Typeface font)
        {
            if (running) return;
            running = true;
            try
            {
                if (template == null || font == null)
                    throw new InvalidOperationException("请先在主窗口选择图片和字体。");
                var target = SelectionInput.Target.Capture();
                if (target == null || target.Window == owner.Handle)
                    throw new InvalidOperationException("请在要插入图片的输入框中选中文字。");

                string text = await ReadAccessibleAsync(target);
                bool useClipboard = String.IsNullOrWhiteSpace(text);
                if (useClipboard) text = (await SelectionInput.ReadAsync(target)).Text;
                if (owner.IsDisposed) return;

                using (RenderedImage result = BubbleRenderer.Render(template, font, text))
                {
                    var image = new ImageClipboard.Payload(result.Bitmap);
                    string current;
                    uint previousClipboard = ImageClipboard.GetClipboardSequenceNumber();
                    if (useClipboard)
                    {
                        SelectionInput.Result copy = await SelectionInput.ReadAsync(target);
                        current = copy.Text;
                        previousClipboard = copy.Sequence;
                    }
                    else current = await ReadAccessibleAsync(target);

                    if (owner.IsDisposed) return;
                    if (!String.Equals(text, current, StringComparison.Ordinal))
                        throw new InvalidOperationException("选中的文字已变化。请重新选中文字后再按快捷键。");
                    await SelectionInput.WaitForReadyAsync(target);
                    if (owner.IsDisposed) return;
                    uint imageSequence = ImageClipboard.Copy(owner.Handle, image, previousClipboard);
                    SelectionInput.Paste(target, imageSequence);
                    report("已向原选区粘贴图片。", false);
                }
            }
            catch (Exception error)
            {
                if (!owner.IsDisposed)
                {
                    report(error.Message, true);
                    SystemSounds.Exclamation.Play();
                }
            }
            finally { running = false; }
        }

        private static async Task<string> ReadAccessibleAsync(SelectionInput.Target target)
        {
            string text = await Task.Run(() =>
            {
                target.EnsureCurrent();
                return ReadAccessibleSelection();
            });
            target.EnsureCurrent();
            if (text == null) throw new InvalidOperationException("请选择可编辑输入框中的一段普通文字。");
            return text;
        }

        private static string ReadAccessibleSelection()
        {
            try
            {
                AutomationElement element = AutomationElement.FocusedElement;
                for (int depth = 0; element != null && depth < 12; depth++)
                {
                    if (element.Current.IsPassword) return null;
                    object value;
                    if (element.TryGetCurrentPattern(TextPattern.Pattern, out value))
                    {
                        var ranges = ((TextPattern)value).GetSelection();
                        if (ranges == null || ranges.Length == 0) return "";
                        if (ranges.Length != 1) return null;
                        var range = ranges[0];
                        string text = range.GetText(BubbleRenderer.TextLimit + 1);
                        if (String.IsNullOrWhiteSpace(text)) return "";
                        object readOnly = range.GetAttributeValue(TextPattern.IsReadOnlyAttribute);
                        if (readOnly is bool && (bool)readOnly) return null;
                        return text;
                    }
                    if (element.Current.ControlType == ControlType.Window) break;
                    element = TreeWalker.ControlViewWalker.GetParent(element);
                }
            }
            catch (ElementNotAvailableException) { }
            catch (InvalidOperationException) { }
            catch (COMException) { }
            catch (UnauthorizedAccessException) { }
            return "";
        }
    }
}
