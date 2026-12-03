using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace EmojiGenerator
{
    internal static class TextOutline
    {
        internal static void Draw(Graphics target, Rectangle area, int radius, Color color, Action<Graphics> drawGlyphs)
        {
            if (area.Width == 0 || area.Height == 0) return;
            using (var mask = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppArgb))
            {
                using (Graphics graphics = Graphics.FromImage(mask))
                {
                    graphics.PageUnit = GraphicsUnit.Pixel;
                    graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    graphics.TranslateTransform(-area.X, -area.Y);
                    drawGlyphs(graphics);
                }
                ExpandCoverage(mask, radius, color);
                target.DrawImageUnscaled(mask, area.Location);
            }
        }

        private static void ExpandCoverage(Bitmap bitmap, int radius, Color color)
        {
            int width = bitmap.Width, height = bitmap.Height;
            var coverage = new byte[width * height];
            var scratch = new byte[coverage.Length];
            var row = new byte[width * 4];
            var queue = new int[Math.Max(width, height)];
            BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height),
                ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                for (int y = 0; y < height; y++)
                {
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, row.Length);
                    for (int x = 0; x < width; x++) coverage[y * width + x] = row[x * 4 + 3];
                }

                // Use the same antialiased glyph mask as the fill, including imported fonts and fallback glyphs.
                for (int y = 0; y < height; y++) MaxLine(coverage, scratch, y * width, 1, width, radius, queue);
                for (int x = 0; x < width; x++) MaxLine(scratch, coverage, x, width, height, radius, queue);

                for (int x = 0; x < width; x++)
                {
                    row[x * 4] = color.B;
                    row[x * 4 + 1] = color.G;
                    row[x * 4 + 2] = color.R;
                }
                for (int y = 0; y < height; y++)
                {
                    for (int x = 0; x < width; x++) row[x * 4 + 3] = coverage[y * width + x];
                    Marshal.Copy(row, 0, IntPtr.Add(data.Scan0, y * data.Stride), row.Length);
                }
            }
            finally { bitmap.UnlockBits(data); }
        }

        private static void MaxLine(byte[] source, byte[] target, int start, int step, int length, int radius, int[] queue)
        {
            // Keep the candidates for the sliding maximum in descending alpha order.
            int head = 0, tail = 0, added = 0;
            for (int index = 0; index < length; index++)
            {
                while (head < tail && queue[head] < index - radius) head++;
                int end = Math.Min(length - 1, index + radius);
                while (added <= end)
                {
                    byte alpha = source[start + added * step];
                    while (head < tail && source[start + queue[tail - 1] * step] <= alpha) tail--;
                    queue[tail++] = added++;
                }
                target[start + index * step] = source[start + queue[head] * step];
            }
        }
    }
}
