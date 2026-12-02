using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace EmojiGenerator
{
    internal sealed class SelectionAnchor : IDisposable
    {
        private const int MouseDown = 0x0201;
        private const int MouseUp = 0x0202;
        private readonly HookProcedure callback;
        private readonly IntPtr hook;
        private IntPtr mouseWindow;
        private Point mouseStart;
        private Point mouseEnd;
        private bool dragged;

        private delegate IntPtr HookProcedure(int code, IntPtr message, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SetWindowsHookEx(int type, HookProcedure procedure, IntPtr module, uint thread);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")]
        private static extern bool UnhookWindowsHookEx(IntPtr handle);
        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr window, uint flags);
        [DllImport("user32.dll")]
        private static extern bool GetGUIThreadInfo(uint thread, ref GuiThread info);
        [DllImport("user32.dll")]
        private static extern bool ClientToScreen(IntPtr window, ref Point point);

        internal SelectionAnchor()
        {
            callback = ObserveMouse;
            const int lowLevelMouse = 14;
            hook = SetWindowsHookEx(lowLevelMouse, callback, GetModuleHandle(null), 0);
        }

        private IntPtr ObserveMouse(int code, IntPtr message, IntPtr data)
        {
            if (code == 0 && (message.ToInt32() == MouseDown || message.ToInt32() == MouseUp))
            {
                var input = (MouseInput)Marshal.PtrToStructure(data, typeof(MouseInput));
                const uint injected = 1;
                if ((input.Flags & injected) == 0)
                {
                    IntPtr target = GetAncestor(WindowFromPoint(input.Position), 2);
                    if (message.ToInt32() == MouseDown)
                    {
                        mouseWindow = target;
                        mouseStart = mouseEnd = input.Position;
                        dragged = false;
                    }
                    else if (target != IntPtr.Zero && target == mouseWindow)
                    {
                        mouseEnd = input.Position;
                        dragged = Math.Abs(mouseStart.X - mouseEnd.X) >= 4 || Math.Abs(mouseStart.Y - mouseEnd.Y) >= 4;
                    }
                }
            }
            return CallNextHookEx(hook, code, message, data);
        }

        internal Rectangle Resolve(IntPtr source, Point pointer, int textHeight)
        {
            if (mouseWindow == source && dragged) return MouseBounds(textHeight);
            Rectangle caret = CaretBounds(source);
            if (!caret.IsEmpty) return caret;
            if (mouseWindow == source) return MouseBounds(textHeight);
            return new Rectangle(pointer, new Size(1, 1));
        }

        private Rectangle MouseBounds(int textHeight)
        {
            // A horizontal drag outlines the line in either direction.
            bool sameLine = Math.Abs(mouseStart.Y - mouseEnd.Y) < textHeight / 2;
            int left = sameLine ? Math.Min(mouseStart.X, mouseEnd.X) : mouseEnd.X;
            int right = sameLine ? Math.Max(mouseStart.X, mouseEnd.X) : mouseEnd.X;
            return Rectangle.FromLTRB(left, mouseEnd.Y - textHeight / 2, right + 1, mouseEnd.Y + textHeight / 2);
        }

        private static Rectangle CaretBounds(IntPtr source)
        {
            var info = new GuiThread { Size = Marshal.SizeOf(typeof(GuiThread)) };
            if (!GetGUIThreadInfo(0, ref info) || info.Active != source || info.Caret == IntPtr.Zero)
                return Rectangle.Empty;
            Point top = new Point(info.Left, info.Top);
            Point bottom = new Point(info.Right, info.Bottom);
            if (!ClientToScreen(info.Caret, ref top) || !ClientToScreen(info.Caret, ref bottom) || bottom.Y <= top.Y)
                return Rectangle.Empty;
            return Rectangle.FromLTRB(top.X, top.Y, Math.Max(top.X + 1, bottom.X), bottom.Y);
        }

        public void Dispose()
        {
            if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MouseInput
        {
            internal Point Position;
            internal uint Data;
            internal uint Flags;
            internal uint Time;
            internal UIntPtr Extra;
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
