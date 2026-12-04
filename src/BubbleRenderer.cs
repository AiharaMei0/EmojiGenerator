using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.Globalization;

namespace EmojiGenerator
{
    internal sealed class RenderedImage : IDisposable
    {
        internal readonly Bitmap Bitmap;
        internal readonly int FontSize;
        internal readonly int LineCount;
        private readonly Action<Bitmap, RectangleF> drawCaption;

        internal RenderedImage(Bitmap bitmap, int fontSize, int lineCount, Action<Bitmap, RectangleF> drawCaption = null)
        {
            Bitmap = bitmap;
            FontSize = fontSize;
            LineCount = lineCount;
            this.drawCaption = drawCaption;
        }

        internal RenderedImage AtPosition(Bitmap original, RectangleF normalizedBubble)
        {
            Bitmap bitmap = (Bitmap)original.Clone();
            try
            {
                if (drawCaption != null) drawCaption(bitmap, normalizedBubble);
                return new RenderedImage(bitmap, FontSize, LineCount, drawCaption);
            }
            catch
            {
                bitmap.Dispose();
                throw;
            }
        }

        public void Dispose() { Bitmap.Dispose(); }
    }

    internal static class BubbleRenderer
    {
        internal const int TextLimit = 500;
        private const string NoLineStart = "，。、；：？！）》」』】〕〉］｝…—,.!?;:%)]}”’";
        private const string NoLineEnd = "（《「『【〔〈［｛([{“‘";

        private sealed class Paragraph
        {
            internal readonly string Text;
            internal readonly int[] Starts;
            internal readonly int Offset;
            internal int Count { get { return Starts.Length - 1; } }

            internal Paragraph(string text, int offset)
            {
                Text = text;
                Offset = offset;
                var starts = new List<int>(StringInfo.ParseCombiningCharacters(text));
                starts.Add(text.Length);
                Starts = starts.ToArray();
            }

            internal char At(int index) { return Text[Starts[index]]; }
            internal string Slice(int start, int end) { return Text.Substring(Starts[start], Starts[end] - Starts[start]); }
        }

        private sealed class Line
        {
            internal readonly string Text;
            internal readonly Line Next;
            internal readonly double Cost;

            internal Line(string text, Line next, double cost)
            {
                Text = text;
                Next = next;
                Cost = cost;
            }
        }

        private sealed class Layout
        {
            internal readonly Line First;
            internal readonly int Rows;
            internal readonly float LineHeight;
            internal readonly float Step;

            internal Layout(Line first, int rows, float lineHeight, float step)
            {
                First = first;
                Rows = rows;
                LineHeight = lineHeight;
                Step = step;
            }
        }

        internal static RenderedImage Render(Template template, Typeface typeface, string input, TextStyle style)
        {
            return Render(template, typeface, input, style, null);
        }

        internal static RenderedImage Render(Template template, Typeface typeface, string input, TextStyle style, RectangleF? bubbleOverride)
        {
            return Render(template, typeface, input, style, bubbleOverride, null);
        }

        internal static RenderedImage Render(Template template, Typeface typeface, string input, TextStyle style,
            RectangleF? bubbleOverride, Bitmap original)
        {
            string text = input.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\t", "    ").Trim();
            if (text.Length > TextLimit)
                throw new InvalidOperationException("文字太长，请缩短后再生成。");
            Bitmap bitmap = original == null ? Library.OpenImage(template.ImagePath) : (Bitmap)original.Clone();
            try
            {
                if (text.Length == 0) return new RenderedImage(bitmap, 0, 0);
                RectangleF bubbleNorm = bubbleOverride.HasValue ? bubbleOverride.Value : template.Bubble;
                RectangleF bubble = PixelBounds(bitmap, bubbleNorm);
                var paragraphs = new List<Paragraph>();
                int offset = 0;
                foreach (string part in text.Split('\n'))
                {
                    var paragraph = new Paragraph(part.Trim(), offset);
                    paragraphs.Add(paragraph);
                    offset += paragraph.Count + 1;
                }

                Layout layout;
                int size;
                using (Graphics graphics = Graphics.FromImage(bitmap))
                using (StringFormat format = (StringFormat)StringFormat.GenericTypographic.Clone())
                {
                    graphics.PageUnit = GraphicsUnit.Pixel;
                    graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    format.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces;
                    int minimum = Math.Max(6, (int)Math.Min(Math.Min(bitmap.Width, bitmap.Height) * .018f,
                        Math.Min(bubble.Width, bubble.Height) * .10f));
                    int maximum = (int)(bubble.Height * .72f);
                    size = ChooseSize(graphics, typeface, format, paragraphs, bubble, template.Ellipse,
                        minimum, maximum, false, style.OutlineEnabled, out layout);
                    if (layout == null)
                        size = ChooseSize(graphics, typeface, format, paragraphs, bubble, template.Ellipse,
                            minimum, maximum, true, style.OutlineEnabled, out layout);
                    if (layout == null)
                        throw new InvalidOperationException("文字放不进这个气泡。请缩短内容或减少手动换行。");

                }
                // 平移只改变起笔坐标。保留本次断行和字号，按目标的真实像素坐标重画。
                Action<Bitmap, RectangleF> drawCaption = (target, bounds) =>
                    DrawCaption(target, PixelBounds(target, bounds), layout, typeface, size, style);
                drawCaption(bitmap, bubbleNorm);
                return new RenderedImage(bitmap, size, layout.Rows, drawCaption);
            }
            catch
            {
                bitmap.Dispose();
                throw;
            }
        }

        private static RectangleF PixelBounds(Bitmap bitmap, RectangleF normalized)
        {
            return new RectangleF(normalized.X * bitmap.Width, normalized.Y * bitmap.Height,
                normalized.Width * bitmap.Width, normalized.Height * bitmap.Height);
        }

        private static void DrawCaption(Bitmap bitmap, RectangleF bubble, Layout layout, Typeface typeface, int size, TextStyle style)
        {
            float center = bubble.Left + bubble.Width / 2;
            float y = bubble.Top + (bubble.Height - layout.LineHeight - (layout.Rows - 1) * layout.Step) / 2;
            using (Graphics graphics = Graphics.FromImage(bitmap))
            using (StringFormat format = (StringFormat)StringFormat.GenericTypographic.Clone())
            using (Font font = typeface.At(size))
            using (Brush ink = new SolidBrush(style.Fill))
            {
                graphics.PageUnit = GraphicsUnit.Pixel;
                graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                format.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces;
                format.Alignment = StringAlignment.Center;
                if (style.OutlineEnabled)
                {
                    Rectangle area = Rectangle.Intersect(Rectangle.Ceiling(bubble), new Rectangle(Point.Empty, bitmap.Size));
                    using (Brush white = new SolidBrush(Color.White))
                        TextOutline.Draw(graphics, area, TextStyle.OutlineRadius(size), style.Outline,
                            mask => DrawLines(mask, layout, font, white, format, center, y));
                }
                DrawLines(graphics, layout, font, ink, format, center, y);
            }
        }

        private static void DrawLines(Graphics graphics, Layout layout, Font font, Brush ink, StringFormat format, float x, float y)
        {
            for (Line line = layout.First; line != null; line = line.Next, y += layout.Step)
                graphics.DrawString(line.Text, font, ink, new PointF(x, y), format);
        }

        private static int ChooseSize(Graphics graphics, Typeface typeface, StringFormat format, List<Paragraph> paragraphs,
            RectangleF bubble, bool ellipse, int low, int high, bool allowWordSplit, bool outlined, out Layout best)
        {
            best = null;
            int bestSize = 0;
            while (low <= high)
            {
                int size = low + (high - low) / 2;
                Layout candidate;
                using (Font font = typeface.At(size))
                {
                    var fitter = new Fitter(graphics, font, format, paragraphs, allowWordSplit);
                    candidate = fitter.Fit(bubble, ellipse, outlined ? TextStyle.OutlineRadius(size) : 0);
                }
                if (candidate != null)
                {
                    best = candidate;
                    bestSize = size;
                    low = size + 1;
                }
                else high = size - 1;
            }
            return bestSize;
        }

        private static bool IsLatinWord(char value)
        {
            return (value >= 'A' && value <= 'Z') || (value >= 'a' && value <= 'z') ||
                (value >= '0' && value <= '9') || (value >= '\u00c0' && value <= '\u024f' && Char.IsLetter(value)) ||
                value == '\'' || value == '’' || value == '_';
        }

        private sealed class Fitter
        {
            private readonly Graphics graphics;
            private readonly Font font;
            private readonly StringFormat format;
            private readonly List<Paragraph> paragraphs;
            private readonly bool allowWordSplit;
            private readonly Dictionary<int, float> measured = new Dictionary<int, float>();
            private Dictionary<int, Line> cache;
            private float[] widths;

            internal Fitter(Graphics graphics, Font font, StringFormat format, List<Paragraph> paragraphs, bool allowWordSplit)
            {
                this.graphics = graphics;
                this.font = font;
                this.format = format;
                this.paragraphs = paragraphs;
                this.allowWordSplit = allowWordSplit;
            }

            internal Layout Fit(RectangleF bubble, bool ellipse, int outlineRadius)
            {
                float lineHeight = font.GetHeight(graphics);
                float step = lineHeight + Math.Max(font.Size * .08f, outlineRadius * 2);
                float inset = Math.Max(1, font.Size * .08f) + outlineRadius;
                float radiusY = bubble.Height / 2 - inset;
                float radiusX = bubble.Width / 2 - inset;
                if (radiusY <= 0 || radiusX <= 0 || lineHeight > radiusY * 2) return null;
                int capacity = (int)((2 * radiusY - lineHeight) / step) + 1;
                int maximum = 0;
                foreach (Paragraph paragraph in paragraphs) maximum += Math.Max(1, paragraph.Count);

                for (int rows = paragraphs.Count; rows <= Math.Min(capacity, maximum); rows++)
                {
                    widths = new float[rows];
                    for (int row = 0; row < rows; row++)
                    {
                        double edge = (Math.Abs(row - (rows - 1) / 2.0) * step + lineHeight / 2) / radiusY;
                        widths[row] = ellipse ? (float)(2 * radiusX * Math.Sqrt(Math.Max(0, 1 - edge * edge))) : 2 * radiusX;
                    }
                    cache = new Dictionary<int, Line>();
                    Line first = Find(0, 0, 0);
                    if (first != null) return new Layout(first, rows, lineHeight, step);
                }
                return null;
            }

            private Line Find(int paragraphIndex, int start, int row)
            {
                if (widths.Length - row < paragraphs.Count - paragraphIndex) return null;
                Paragraph paragraph = paragraphs[paragraphIndex];
                int key = row * (TextLimit + 1) + paragraph.Offset + start;
                Line best;
                if (cache.TryGetValue(key, out best)) return best;
                best = null;
                int end = start;
                do
                {
                    if (end < paragraph.Count) end++;
                    if (end < paragraph.Count && Char.IsWhiteSpace(paragraph.At(end - 1))) continue;
                    float width = Measure(paragraph, start, end);
                    if (width + font.Size * .08f > widths[row]) break;
                    int next = end;
                    while (next < paragraph.Count && Char.IsWhiteSpace(paragraph.At(next))) next++;
                    bool finished = next == paragraph.Count;
                    bool splitWord = !finished && next == end && IsLatinWord(paragraph.At(end - 1)) &&
                        IsLatinWord(paragraph.At(next));
                    if (splitWord && !allowWordSplit) continue;
                    if (!finished && (NoLineStart.IndexOf(paragraph.At(next)) >= 0 ||
                        NoLineEnd.IndexOf(paragraph.At(end - 1)) >= 0)) continue;

                    bool last = finished && paragraphIndex == paragraphs.Count - 1;
                    if (last != (row == widths.Length - 1)) continue;
                    Line rest = last ? null : Find(finished ? paragraphIndex + 1 : paragraphIndex, finished ? 0 : next, row + 1);
                    if (!last && rest == null) continue;
                    double slack = paragraph.Count == 0 ? 0 : (widths[row] - width) / widths[row];
                    double cost = slack * slack + (splitWord ? 1 : 0) + (rest == null ? 0 : rest.Cost);
                    if (best == null || cost < best.Cost)
                        best = new Line(paragraph.Slice(start, end), rest, cost);
                }
                while (end < paragraph.Count);
                cache[key] = best;
                return best;
            }

            private float Measure(Paragraph paragraph, int start, int end)
            {
                if (start == end) return 0;
                int key = (paragraph.Offset + start) * (TextLimit + 1) + paragraph.Offset + end;
                float width;
                if (!measured.TryGetValue(key, out width))
                {
                    width = graphics.MeasureString(paragraph.Slice(start, end), font, PointF.Empty, format).Width;
                    measured.Add(key, width);
                }
                return width;
            }
        }
    }
}
