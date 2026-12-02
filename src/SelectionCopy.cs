using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace EmojiGenerator
{
    internal static class SelectionCopy
    {
        private static readonly Keys[] Modifiers = { Keys.ControlKey, Keys.Menu, Keys.ShiftKey, Keys.LWin, Keys.RWin };
        private static readonly Input[] CopyKeys =
        {
            Key(Keys.ControlKey, false), Key(Keys.C, false), Key(Keys.C, true), Key(Keys.ControlKey, true)
        };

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
        internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll")]
        private static extern IntPtr GetClipboardOwner();
        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")]
        private static extern uint SendInput(uint count, Input[] input, int size);

        internal static async Task<Result> ReadAsync(IntPtr source, IntPtr generatorWindow)
        {
            // Give the cascading menu time to finish dismissing before restoring editor focus.
            await Task.Yield();
            uint sourceProcess = WindowProcess(source);
            if (sourceProcess == 0)
                throw new InvalidOperationException("原来的窗口已关闭，请重新选中文字。");

            IntPtr foreground = GetForegroundWindow();
            if (foreground != source)
            {
                if (foreground != IntPtr.Zero && WindowProcess(foreground) != WindowProcess(generatorWindow))
                    throw new InvalidOperationException("窗口已切换，请回到原来的窗口重新选中文字。");
                SetForegroundWindow(source);
            }

            var wait = Stopwatch.StartNew();
            while (GetForegroundWindow() != source || Array.Exists(Modifiers, key => (GetAsyncKeyState((int)key) & 0x8000) != 0))
            {
                if (wait.ElapsedMilliseconds >= 650)
                    throw new InvalidOperationException("请回到原来的窗口，选中文字后松开快捷键再试。");
                await Task.Delay(25);
            }

            uint before = ImageClipboard.GetClipboardSequenceNumber();
            int size = Marshal.SizeOf(typeof(Input));
            if (GetForegroundWindow() != source)
                throw new InvalidOperationException("窗口已切换，请重新选中文字。");
            uint sent = SendInput((uint)CopyKeys.Length, CopyKeys, size);
            if (sent != CopyKeys.Length)
            {
                if (sent > 0) SendInput(2, new[] { Key(Keys.C, true), Key(Keys.ControlKey, true) }, size);
                throw new InvalidOperationException("无法在原窗口执行复制，请重新选中文字后再试。");
            }

            wait.Restart();
            while (wait.ElapsedMilliseconds < 1500)
            {
                uint sequence = ImageClipboard.GetClipboardSequenceNumber();
                if (sequence != before && WindowProcess(GetClipboardOwner()) == sourceProcess)
                {
                    try
                    {
                        string text = Clipboard.GetText(TextDataFormat.UnicodeText);
                        if (!String.IsNullOrWhiteSpace(text) && WindowProcess(GetClipboardOwner()) == sourceProcess &&
                            ImageClipboard.GetClipboardSequenceNumber() == sequence)
                            return new Result(text, sequence);
                    }
                    catch (ExternalException) { }
                }
                await Task.Delay(30);
            }
            throw new InvalidOperationException("没能复制选中的文字。请在原窗口重新选中一段可复制的文字，再试一次。");
        }

        private static uint WindowProcess(IntPtr window)
        {
            uint process;
            return GetWindowThreadProcessId(window, out process) == 0 ? 0 : process;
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
    }
}
