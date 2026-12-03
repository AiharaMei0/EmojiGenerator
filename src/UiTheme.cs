using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace EmojiGenerator
{
    internal static class Theme
    {
        // Warm bone-white paper surfaces (editorial print folio)
        internal static readonly Color Canvas = Color.FromArgb(246, 243, 236);
        internal static readonly Color Paper = Color.FromArgb(246, 243, 236);
        internal static readonly Color PaperFooter = Color.FromArgb(239, 235, 226);
        internal static readonly Color Surface = Color.FromArgb(251, 249, 244);
        internal static readonly Color SurfaceHover = Color.FromArgb(237, 232, 221);
        internal static readonly Color SurfacePressed = Color.FromArgb(228, 222, 210);
        internal static readonly Color InputBg = Color.FromArgb(240, 236, 227);

        // Restrained stone-paper tonal button (neutral, never steals cinnabar from primary CTA)
        internal static readonly Color TonalBg = Color.FromArgb(235, 230, 219);
        internal static readonly Color TonalHover = Color.FromArgb(226, 220, 207);
        internal static readonly Color TonalPressed = Color.FromArgb(217, 210, 196);
        internal static readonly Color TonalBorder = Color.FromArgb(196, 188, 174);

        // Crisp hairlines & dividers
        internal static readonly Color Border = Color.FromArgb(208, 201, 188);
        internal static readonly Color BorderStrong = Color.FromArgb(164, 155, 140);
        internal static readonly Color Divider = Color.FromArgb(222, 216, 204);
        internal static readonly Color RowSelectedBg = Color.FromArgb(237, 232, 221);

        // Paper typography (pine-soot ink & warm smoke-brown)
        internal static readonly Color Ink = Color.FromArgb(31, 29, 26);
        internal static readonly Color InkSecondary = Color.FromArgb(87, 79, 70);
        internal static readonly Color Muted = Color.FromArgb(110, 101, 91);
        internal static readonly Color Placeholder = Color.FromArgb(112, 103, 91);

        // Deep olive-ink mounting surface (continuous dark specimen mount)
        internal static readonly Color MountBg = Color.FromArgb(33, 35, 31);
        internal static readonly Color MountRule = Color.FromArgb(52, 55, 49);
        internal static readonly Color MountSeam = Color.FromArgb(24, 26, 22);
        internal static readonly Color MountInk = Color.FromArgb(236, 232, 223);
        internal static readonly Color MountMuted = Color.FromArgb(174, 168, 156);
        internal static readonly Color MountBadgeBg = Color.FromArgb(44, 47, 41);
        internal static readonly Color MountBadgeBorder = Color.FromArgb(72, 76, 67);
        internal static readonly Color MountBadgeText = Color.FromArgb(222, 217, 205);

        // Thin paper mat border & neutral transparency checkerboard inside mount
        internal static readonly Color MatPaper = Color.FromArgb(239, 235, 226);
        internal static readonly Color MatOuterEdge = Color.FromArgb(62, 65, 58);
        internal static readonly Color MatInnerEdge = Color.FromArgb(208, 201, 188);
        internal static readonly Color CheckerLight = Color.FromArgb(255, 255, 255);
        internal static readonly Color CheckerDark = Color.FromArgb(235, 231, 223);

        // Light stage fallback
        internal static readonly Color Stage = Color.FromArgb(235, 231, 222);
        internal static readonly Color StageBorder = Color.FromArgb(208, 201, 188);

        // Cinnabar / iron-oxide red (primary action, focus, brand seal ONLY)
        internal static readonly Color Accent = Color.FromArgb(179, 58, 43);
        internal static readonly Color AccentHover = Color.FromArgb(156, 48, 35);
        internal static readonly Color AccentPressed = Color.FromArgb(132, 39, 28);
        internal static readonly Color AccentInk = Color.FromArgb(251, 249, 244);
        internal static readonly Color AccentSoft = Color.FromArgb(244, 230, 225);
        internal static readonly Color AccentSoftHover = Color.FromArgb(238, 218, 212);
        internal static readonly Color AccentSoftPressed = Color.FromArgb(230, 205, 198);
        internal static readonly Color AccentBorder = Color.FromArgb(212, 152, 142);

        // Semantic mineral pigments & disabled states (zero blue)
        internal static readonly Color Success = Color.FromArgb(45, 106, 79);
        internal static readonly Color SuccessDot = Color.FromArgb(56, 126, 94);
        internal static readonly Color Error = Color.FromArgb(166, 50, 38);
        internal static readonly Color DangerText = Color.FromArgb(148, 52, 41);
        internal static readonly Color DangerHoverBg = Color.FromArgb(246, 232, 228);
        internal static readonly Color DangerPressedBg = Color.FromArgb(238, 216, 210);
        internal static readonly Color DangerBorder = Color.FromArgb(212, 158, 149);
        internal static readonly Color WarningDot = Color.FromArgb(168, 107, 36);
        internal static readonly Color NeutralDot = Color.FromArgb(148, 139, 127);

        internal static readonly Color BadgeBg = Color.FromArgb(239, 235, 226);
        internal static readonly Color BadgeBorder = Color.FromArgb(210, 203, 190);

        internal static readonly Color DisabledBg = Color.FromArgb(228, 223, 213);
        internal static readonly Color DisabledSurface = Color.FromArgb(241, 237, 229);
        internal static readonly Color DisabledBorder = Color.FromArgb(218, 212, 200);
        internal static readonly Color DisabledText = Color.FromArgb(158, 150, 139);
    }

    internal sealed class UiFonts : IDisposable
    {
        private struct FontSpec
        {
            internal readonly string Family;
            internal readonly FontStyle Style;

            internal FontSpec(string family, FontStyle style)
            {
                Family = family;
                Style = style;
            }
        }

        private static readonly FontSpec TitleSpec;
        private static readonly FontSpec SectionSpec;
        private static readonly bool SectionIsSerif;
        private static readonly string UiSansFamily;

        static UiFonts()
        {
            var installed = new Dictionary<string, FontFamily>(StringComparer.OrdinalIgnoreCase);
            using (var collection = new InstalledFontCollection())
            {
                foreach (FontFamily family in collection.Families)
                {
                    if (!installed.ContainsKey(family.Name))
                        installed.Add(family.Name, family);
                }

                UiSansFamily = PickFamily(installed, new[]
                {
                    "Microsoft YaHei UI",
                    "Microsoft YaHei",
                    "DengXian",
                    "SimHei",
                    "Segoe UI"
                }, FontFamily.GenericSansSerif.Name);

                // Crisp outline Song/Ming serif fonts suitable for both display title and section headings
                FontSpec? outlineSerif = PickSpec(installed, new[]
                {
                    new FontSpec("Noto Serif SC SemiBold", FontStyle.Regular),
                    new FontSpec("Source Han Serif SC SemiBold", FontStyle.Regular),
                    new FontSpec("Source Han Serif CN SemiBold", FontStyle.Regular),
                    new FontSpec("Noto Serif SC", FontStyle.Bold),
                    new FontSpec("Source Han Serif SC", FontStyle.Bold),
                    new FontSpec("Source Han Serif CN", FontStyle.Bold),
                    new FontSpec("STZhongsong", FontStyle.Regular),
                    new FontSpec("STSong", FontStyle.Bold),
                    new FontSpec("Yu Mincho Demibold", FontStyle.Regular),
                    new FontSpec("Yu Mincho", FontStyle.Bold)
                });

                if (outlineSerif.HasValue)
                {
                    TitleSpec = outlineSerif.Value;
                    SectionSpec = outlineSerif.Value;
                    SectionIsSerif = true;
                }
                else
                {
                    // Reliable built-in Windows Songti fallback for display titles (>= 20px uses TrueType outlines)
                    FontSpec? builtInSerif = PickSpec(installed, new[]
                    {
                        new FontSpec("SimSun", FontStyle.Bold),
                        new FontSpec("NSimSun", FontStyle.Bold),
                        new FontSpec("FangSong", FontStyle.Bold),
                        new FontSpec("PMingLiU", FontStyle.Bold),
                        new FontSpec("Georgia", FontStyle.Bold)
                    });

                    TitleSpec = builtInSerif.HasValue
                        ? builtInSerif.Value
                        : new FontSpec(UiSansFamily, FontStyle.Bold);
                    // Avoid SimSun's 12-18px embedded bitmaps on smaller headings; keep crisp Heiti bold
                    SectionSpec = new FontSpec(UiSansFamily, FontStyle.Bold);
                    SectionIsSerif = false;
                }
            }
        }

        private static string PickFamily(Dictionary<string, FontFamily> installed, string[] candidates, string fallback)
        {
            for (int i = 0; i < candidates.Length; i++)
            {
                FontFamily family;
                if (installed.TryGetValue(candidates[i], out family) && family.IsStyleAvailable(FontStyle.Regular))
                    return family.Name;
            }
            return fallback;
        }

        private static FontSpec? PickSpec(Dictionary<string, FontFamily> installed, FontSpec[] candidates)
        {
            for (int i = 0; i < candidates.Length; i++)
            {
                FontFamily family;
                if (installed.TryGetValue(candidates[i].Family, out family) &&
                    family.IsStyleAvailable(candidates[i].Style))
                {
                    return new FontSpec(family.Name, candidates[i].Style);
                }
            }
            return null;
        }

        internal readonly Font Title;
        internal readonly Font Section;
        internal readonly Font Label;
        internal readonly Font Body;
        internal readonly Font ButtonPrimary;
        internal readonly Font Editor;
        internal readonly Font Caption;

        internal UiFonts(float scale)
        {
            Title = Create(TitleSpec.Family, 21.5f, scale, TitleSpec.Style);
            Section = Create(SectionSpec.Family, SectionIsSerif ? 15.5f : 14.5f, scale, SectionSpec.Style);
            Label = Create(UiSansFamily, 12.5f, scale, FontStyle.Regular);
            Body = Create(UiSansFamily, 13.5f, scale, FontStyle.Regular);
            ButtonPrimary = Create(UiSansFamily, 14f, scale, FontStyle.Bold);
            Editor = Create(UiSansFamily, 14.5f, scale, FontStyle.Regular);
            Caption = Create(UiSansFamily, 12f, scale, FontStyle.Regular);
        }

        private static Font Create(string familyName, float dipSize, float scale, FontStyle style)
        {
            float pixels = Math.Max(9f, dipSize * scale);
            return new Font(familyName, pixels, style, GraphicsUnit.Pixel);
        }

        public void Dispose()
        {
            Title.Dispose();
            Section.Dispose();
            Label.Dispose();
            Body.Dispose();
            ButtonPrimary.Dispose();
            Editor.Dispose();
            Caption.Dispose();
        }
    }

    internal sealed class UiScale : IDisposable
    {
        internal float Factor { get; private set; }
        internal int Dpi { get; private set; }
        internal UiFonts Fonts { get; private set; }

        internal UiScale(int dpi)
        {
            Update(dpi);
        }

        internal bool Update(int dpi)
        {
            if (dpi < 72) dpi = 96;
            if (Dpi == dpi && Fonts != null) return false;
            Dpi = dpi;
            Factor = dpi / 96f;
            UiFonts previous = Fonts;
            Fonts = new UiFonts(Factor);
            if (previous != null) previous.Dispose();
            return true;
        }

        internal int Px(float dip)
        {
            return (int)Math.Round(dip * Factor);
        }

        internal float Pxf(float dip)
        {
            return dip * Factor;
        }

        internal Padding Pad(int all)
        {
            int p = Px(all);
            return new Padding(p);
        }

        internal Padding Pad(int left, int top, int right, int bottom)
        {
            return new Padding(Px(left), Px(top), Px(right), Px(bottom));
        }

        internal Size Measure(string text, Font font)
        {
            if (String.IsNullOrEmpty(text)) return new Size(0, font.Height);
            return TextRenderer.MeasureText(text, font, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }

        internal int LineHeight(Font font, int extraDip)
        {
            return Math.Max(font.Height, Measure("国Ag", font).Height) + Px(extraDip);
        }

        public void Dispose()
        {
            if (Fonts != null)
            {
                Fonts.Dispose();
                Fonts = null;
            }
        }
    }

    internal static class DpiHelper
    {
        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern uint GetDpiForSystem();

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        internal static int SystemDpi()
        {
            try
            {
                uint dpi = GetDpiForSystem();
                if (dpi >= 72 && dpi <= 480) return (int)dpi;
            }
            catch (EntryPointNotFoundException) { }
            catch (DllNotFoundException) { }

            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
            {
                return (int)Math.Round(g.DpiX);
            }
        }

        internal static int WindowDpi(IntPtr hwnd)
        {
            if (hwnd != IntPtr.Zero)
            {
                try
                {
                    uint dpi = GetDpiForWindow(hwnd);
                    if (dpi >= 72 && dpi <= 480) return (int)dpi;
                }
                catch (EntryPointNotFoundException) { }
                catch (DllNotFoundException) { }
            }
            return SystemDpi();
        }

        internal static void ApplyWindowChrome(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                // Keep light caption buttons (dark glyphs) on warm bone-white paper title bar
                int darkMode = 0;
                DwmSetWindowAttribute(hwnd, 20, ref darkMode, sizeof(int));

                // Windows 11 22000+ chrome colors (COLORREF = 0x00BBGGRR)
                int borderColor = ToColorRef(Theme.BorderStrong);
                DwmSetWindowAttribute(hwnd, 34, ref borderColor, sizeof(int));

                int captionColor = ToColorRef(Theme.Paper);
                DwmSetWindowAttribute(hwnd, 35, ref captionColor, sizeof(int));

                int textColor = ToColorRef(Theme.Ink);
                DwmSetWindowAttribute(hwnd, 36, ref textColor, sizeof(int));
            }
            catch (EntryPointNotFoundException) { }
            catch (DllNotFoundException) { }
        }

        private static int ToColorRef(Color color)
        {
            return color.R | (color.G << 8) | (color.B << 16);
        }
    }

    internal static class PaintHelper
    {
        internal static GraphicsPath RoundedRect(RectangleF bounds, float radius)
        {
            var path = new GraphicsPath();
            if (bounds.Width <= 0 || bounds.Height <= 0) return path;
            float r = Math.Max(0f, Math.Min(radius, Math.Min(bounds.Width, bounds.Height) / 2f));
            if (r <= 0.5f)
            {
                path.AddRectangle(bounds);
                return path;
            }
            float d = r * 2f;
            path.AddArc(bounds.X, bounds.Y, d, d, 180f, 90f);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270f, 90f);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0f, 90f);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90f, 90f);
            path.CloseFigure();
            return path;
        }

        internal static void DrawElevationShadow(Graphics g, RectangleF cardRect, float radius, float scale, int layers, int baseAlpha)
        {
            for (int i = layers; i >= 1; i--)
            {
                float spread = (i - 1) * 0.8f * scale;
                float dy = i * 1.05f * scale;
                var shadowRect = new RectangleF(
                    cardRect.X - spread,
                    cardRect.Y + dy - spread * 0.35f,
                    cardRect.Width + spread * 2f,
                    cardRect.Height + spread * 1.35f);
                int alpha = Math.Max(3, baseAlpha / (i + 1));
                using (GraphicsPath path = RoundedRect(shadowRect, radius + spread))
                using (var brush = new SolidBrush(Color.FromArgb(alpha, 16, 15, 13)))
                {
                    g.FillPath(brush, path);
                }
            }
        }

        internal static void DrawFocusRing(Graphics g, RectangleF rect, float radius, float scale)
        {
            float penWidth = Math.Max(1.4f, 1.6f * scale);
            using (GraphicsPath path = RoundedRect(rect, radius))
            using (var pen = new Pen(Color.FromArgb(205, Theme.Accent), penWidth))
            {
                g.DrawPath(pen, path);
            }
        }

        internal static void DrawSealMark(Graphics g, RectangleF rect, bool showInnerFrame)
        {
            float s = Math.Min(rect.Width, rect.Height);
            if (s < 8f) return;
            float x = rect.X + (rect.Width - s) / 2f;
            float y = rect.Y + (rect.Height - s) / 2f;
            var sq = new RectangleF(x, y, s, s);
            float radius = Math.Max(1.5f, s * 0.11f);

            using (GraphicsPath bg = RoundedRect(sq, radius))
            using (var fill = new SolidBrush(Theme.Accent))
            {
                g.FillPath(fill, bg);
            }

            if (showInnerFrame && s >= 16f)
            {
                float inset = Math.Max(1.8f, s * 0.085f);
                var inner = new RectangleF(sq.X + inset, sq.Y + inset, sq.Width - inset * 2f, sq.Height - inset * 2f);
                using (GraphicsPath frame = RoundedRect(inner, Math.Max(1f, radius * 0.55f)))
                using (var pen = new Pen(Color.FromArgb(130, Theme.AccentInk), Math.Max(0.9f, s * 0.032f)))
                {
                    g.DrawPath(pen, frame);
                }
            }

            // Minimal incised speech bubble + tail in warm paper ink
            using (var white = new SolidBrush(Theme.AccentInk))
            {
                g.FillEllipse(white, x + s * 0.22f, y + s * 0.21f, s * 0.56f, s * 0.43f);
                g.FillEllipse(white, x + s * 0.34f, y + s * 0.67f, s * 0.13f, s * 0.10f);
                g.FillEllipse(white, x + s * 0.26f, y + s * 0.77f, s * 0.08f, s * 0.068f);
            }

            if (s >= 18f)
            {
                using (var line = new Pen(Theme.Accent, Math.Max(1.2f, s * 0.058f))
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round
                })
                {
                    g.DrawLine(line, x + s * 0.36f, y + s * 0.38f, x + s * 0.64f, y + s * 0.38f);
                    g.DrawLine(line, x + s * 0.41f, y + s * 0.49f, x + s * 0.59f, y + s * 0.49f);
                }
            }
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        internal static Icon CreateAppIcon()
        {
            const int size = 32;
            using (var bmp = new Bitmap(size, size))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);

                DrawSealMark(g, new RectangleF(1f, 1f, 30f, 30f), true);

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (Icon temp = Icon.FromHandle(hIcon))
                    {
                        return (Icon)temp.Clone();
                    }
                }
                finally
                {
                    DestroyIcon(hIcon);
                }
            }
        }
    }
}
