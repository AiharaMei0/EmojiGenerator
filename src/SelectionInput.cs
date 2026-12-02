using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace EmojiGenerator
{
    internal static class SelectionInput
    {
        private static readonly Keys[] Modifiers = { Keys.ControlKey, Keys.Menu, Keys.ShiftKey, Keys.LWin, Keys.RWin };

        internal sealed class Target
        {
            internal readonly IntPtr Window;
            internal readonly Keys TriggerKey;
            private readonly IntPtr control;

            private Target(IntPtr window, IntPtr control, Keys triggerKey)
            {
                Window = window;
                this.control = control;
                TriggerKey = triggerKey;
            }

            internal static Target Capture(Keys triggerKey)
            {
                IntPtr window = GetForegroundWindow();
                IntPtr focus = FocusedControl(window);
                return focus == IntPtr.Zero ? null : new Target(window, focus, triggerKey);
            }

            internal void EnsureCurrent()
            {
                if (FocusedControl(Window) != control)
                    throw new InvalidOperationException("焦点已变化。请重新选中文字，再按主窗口显示的快捷键。");
            }
        }

        internal sealed class Result
        {
            internal readonly string Text;
            internal readonly uint Sequence;

            internal Result(string text, uint sequence)
            {
                Text = text;
                Sequence = sequence;
            }
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        private static extern bool GetGUIThreadInfo(uint thread, ref GuiThread info);
        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")]
        private static extern uint SendInput(uint count, Input[] input, int size);

        internal static async Task WaitForReadyAsync(Target target)
        {
            var wait = Stopwatch.StartNew();
            while (KeysHeld(target))
            {
                target.EnsureCurrent();
                if (wait.ElapsedMilliseconds >= 900)
                    throw new InvalidOperationException("请松开快捷键后再试。");
                await Task.Delay(25);
            }
            target.EnsureCurrent();
        }

        internal static async Task<Result> ReadAsync(Target target)
        {
            await WaitForReadyAsync(target);
            uint before = ImageClipboard.GetClipboardSequenceNumber();
            SendShortcut(target, Keys.C, "无法复制原输入框中的选区。");

            var wait = Stopwatch.StartNew();
            while (wait.ElapsedMilliseconds < 1500)
            {
                target.EnsureCurrent();
                uint sequence = ImageClipboard.GetClipboardSequenceNumber();
                if (sequence != before)
                {
                    try
                    {
                        string text = Clipboard.GetText(TextDataFormat.UnicodeText);
                        target.EnsureCurrent();
                        if (!String.IsNullOrWhiteSpace(text) && ImageClipboard.GetClipboardSequenceNumber() == sequence)
                            return new Result(text, sequence);
                    }
                    catch (ExternalException) { }
                }
                await Task.Delay(30);
            }
            throw new InvalidOperationException("没能复制选中的文字。请在原窗口重新选中一段可复制的文字，再试一次。");
        }

        internal static void Paste(Target target, uint sequence)
        {
            if (ImageClipboard.GetClipboardSequenceNumber() != sequence)
                throw new InvalidOperationException("剪贴板内容已变化，请重新生成。");
            SendShortcut(target, Keys.V, "图片已复制。可在原选区按 Ctrl+V 粘贴。");
        }

        private static bool KeysHeld(Target target)
        {
            return (GetAsyncKeyState((int)target.TriggerKey) & 0x8000) != 0 ||
                Array.Exists(Modifiers, key => (GetAsyncKeyState((int)key) & 0x8000) != 0);
        }

        private static void SendShortcut(Target target, Keys key, string error)
        {
            var input = new[] { Key(Keys.ControlKey, false), Key(key, false), Key(key, true), Key(Keys.ControlKey, true) };
            int size = Marshal.SizeOf(typeof(Input));
            target.EnsureCurrent();
            if (KeysHeld(target)) throw new InvalidOperationException("请松开按键后再试。");
            uint sent = SendInput((uint)input.Length, input, size);
            if (sent == input.Length) return;
            if (sent > 0) SendInput(2, new[] { Key(key, true), Key(Keys.ControlKey, true) }, size);
            throw new InvalidOperationException(error);
        }

        private static IntPtr FocusedControl(IntPtr window)
        {
            if (window == IntPtr.Zero || GetForegroundWindow() != window) return IntPtr.Zero;
            var info = new GuiThread { Size = Marshal.SizeOf(typeof(GuiThread)) };
            return GetGUIThreadInfo(0, ref info) && info.Active == window ? info.Focus : IntPtr.Zero;
        }

        private static Input Key(Keys key, bool up)
        {
            return new Input { Type = 1, Data = new InputData
            {
                Keyboard = new KeyboardInput { Key = (ushort)key, Flags = up ? 2u : 0u }
            } };
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Input
        {
            internal uint Type;
            internal InputData Data;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputData
        {
            [FieldOffset(0)] internal KeyboardInput Keyboard;
            // The union must also be large enough for its native MOUSEINPUT member.
            [FieldOffset(0)] private MouseInput mouse;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KeyboardInput
        {
            internal ushort Key;
            internal ushort ScanCode;
            internal uint Flags;
            internal uint Time;
            internal UIntPtr ExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MouseInput
        {
            internal int X;
            internal int Y;
            internal uint MouseData;
            internal uint Flags;
            internal uint Time;
            internal UIntPtr ExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct GuiThread
        {
            internal int Size;
            internal uint Flags;
            internal IntPtr Active;
            internal IntPtr Focus;
            internal IntPtr Capture;
            internal IntPtr MenuOwner;
            internal IntPtr MoveSize;
            internal IntPtr Caret;
            internal int Left;
            internal int Top;
            internal int Right;
            internal int Bottom;
        }
    }
}
