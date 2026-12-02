using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace EmojiGenerator
{
    internal static class ImageClipboard
    {
        private const uint Dib = 8;
        private const uint Moveable = 0x0002;

        internal sealed class Payload
        {
            internal readonly byte[] Png;
            internal readonly byte[] Bmp;

            internal Payload(Bitmap image)
            {
                Png = PngBytes(image);
                Bmp = BmpBytes(image);
            }
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool OpenClipboard(IntPtr owner);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool CloseClipboard();
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool EmptyClipboard();
        [DllImport("user32.dll")]
        internal static extern uint GetClipboardSequenceNumber();
        [DllImport("user32.dll")]
        private static extern IntPtr GetClipboardOwner();
        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetClipboardData(uint format, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint RegisterClipboardFormat(string name);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr GlobalLock(IntPtr memory);
        [DllImport("kernel32.dll")]
        private static extern bool GlobalUnlock(IntPtr memory);
        [DllImport("kernel32.dll")]
        private static extern IntPtr GlobalFree(IntPtr memory);

        internal static void Copy(IntPtr owner, Bitmap image)
        {
            Copy(owner, new Payload(image), null);
        }

        internal static uint Copy(IntPtr owner, Payload image, uint? sourceSequence)
        {
            uint pngFormat = RegisterClipboardFormat("PNG");
            IntPtr png = IntPtr.Zero;
            IntPtr dib = IntPtr.Zero;
            try
            {
                if (pngFormat != 0) png = Allocate(image.Png, 0);
                dib = Allocate(image.Bmp, 14); // CF_DIB starts after the BMP file header.
                for (int attempt = 0; !OpenClipboard(owner); attempt++)
                {
                    if (attempt == 9) throw new Win32Exception(Marshal.GetLastWin32Error());
                    Thread.Sleep(30);
                }
                try
                {
                    if (sourceSequence.HasValue && GetClipboardSequenceNumber() != sourceSequence.Value)
                        throw new InvalidOperationException("剪贴板内容已变化，请重新生成。");
                    if (!EmptyClipboard()) throw new Win32Exception(Marshal.GetLastWin32Error());
                    bool wrotePng = png != IntPtr.Zero && SetClipboardData(pngFormat, png) != IntPtr.Zero;
                    if (wrotePng) png = IntPtr.Zero;
                    if (SetClipboardData(Dib, dib) != IntPtr.Zero) dib = IntPtr.Zero;
                    else if (!wrotePng) throw new Win32Exception(Marshal.GetLastWin32Error());
                }
                finally { CloseClipboard(); }
                uint sequence = GetClipboardSequenceNumber();
                if (sourceSequence.HasValue && GetClipboardOwner() != owner)
                    throw new InvalidOperationException("剪贴板内容已变化，请重新生成。");
                return sequence;
            }
            finally
            {
                if (png != IntPtr.Zero) GlobalFree(png);
                if (dib != IntPtr.Zero) GlobalFree(dib);
            }
        }

        private static byte[] PngBytes(Bitmap image)
        {
            using (var stream = new MemoryStream())
            {
                image.Save(stream, ImageFormat.Png);
                return stream.ToArray();
            }
        }

        private static byte[] BmpBytes(Bitmap image)
        {
            using (var flat = new Bitmap(image.Width, image.Height, PixelFormat.Format24bppRgb))
            using (var stream = new MemoryStream())
            {
                using (Graphics graphics = Graphics.FromImage(flat))
                {
                    graphics.PageUnit = GraphicsUnit.Pixel;
                    graphics.Clear(Color.White);
                    graphics.DrawImage(image, new Rectangle(0, 0, flat.Width, flat.Height),
                        0, 0, image.Width, image.Height, GraphicsUnit.Pixel);
                }
                flat.Save(stream, ImageFormat.Bmp);
                return stream.ToArray();
            }
        }

        private static IntPtr Allocate(byte[] bytes, int offset)
        {
            int length = bytes.Length - offset;
            IntPtr handle = GlobalAlloc(Moveable, (UIntPtr)length);
            if (handle == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
            IntPtr pointer = GlobalLock(handle);
            if (pointer == IntPtr.Zero)
            {
                int error = Marshal.GetLastWin32Error();
                GlobalFree(handle);
                throw new Win32Exception(error);
            }
            try { Marshal.Copy(bytes, offset, pointer, length); }
            finally { GlobalUnlock(handle); }
            return handle;
        }
    }
}
