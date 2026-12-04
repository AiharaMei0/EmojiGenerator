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
        // Neutral paper-white desk, crisp white manga sheets, and near-black ink lines (V2 palette).
        internal static readonly Color Canvas = Color.FromArgb(243, 243, 239);       // #F3F3EF
        internal static readonly Color Paper = Color.FromArgb(243, 243, 239);        // #F3F3EF
        internal static readonly Color PaperFooter = Color.FromArgb(248, 248, 245);  // #F8F8F5
        internal static readonly Color Surface = Color.FromArgb(255, 255, 255);      // #FFFFFF
        internal static readonly Color SurfaceHover = Color.FromArgb(239, 239, 235); // #EFEFEB
        internal static readonly Color SurfacePressed = Color.FromArgb(228, 228, 221);
        internal static readonly Color InputBg = Color.FromArgb(255, 255, 255);      // #FFFFFF
        internal static readonly Color StageRecess = Color.FromArgb(250, 249, 247);  // #FAF9F7

        internal static readonly Color TonalBg = Color.FromArgb(243, 243, 239);
        internal static readonly Color TonalHover = Color.FromArgb(234, 234, 228);
        internal static readonly Color TonalPressed = Color.FromArgb(222, 222, 215);
        internal static readonly Color TonalBorder = Color.FromArgb(189, 189, 181);

        // Crisp ink borders and editorial hairlines
        internal static readonly Color Border = Color.FromArgb(220, 220, 214);       // #DCDCD6
        internal static readonly Color BorderStrong = Color.FromArgb(23, 23, 21);    // #171715
        internal static readonly Color Divider = Color.FromArgb(220, 220, 214);      // #DCDCD6
        internal static readonly Color RowSelectedBg = Color.FromArgb(239, 239, 235);

        internal static readonly Color Ink = Color.FromArgb(23, 23, 21);             // #171715
        internal static readonly Color InkSecondary = Color.FromArgb(75, 75, 70);    // #4B4B46
        internal static readonly Color Muted = Color.FromArgb(114, 114, 108);        // #72726C
        internal static readonly Color Placeholder = Color.FromArgb(136, 136, 130);

        // Drafting paper mounting stage (light monochrome paper so full-color emoji art pops naturally)
        internal static readonly Color MountBg = Color.FromArgb(249, 249, 246);      // #F9F9F6
        internal static readonly Color MountRule = Color.FromArgb(23, 23, 21);
        internal static readonly Color MountSeam = Color.FromArgb(23, 23, 21);
        internal static readonly Color MountInk = Color.FromArgb(23, 23, 21);
        internal static readonly Color MountMuted = Color.FromArgb(114, 114, 108);
        internal static readonly Color MountBadgeBg = Color.FromArgb(255, 255, 255);
        internal static readonly Color MountBadgeBorder = Color.FromArgb(23, 23, 21);
        internal static readonly Color MountBadgeText = Color.FromArgb(23, 23, 21);

        // Crisp white mat & neutral checkerboard strictly inside transparent PNG bounds
        internal static readonly Color MatPaper = Color.FromArgb(255, 255, 255);
        internal static readonly Color MatOuterEdge = Color.FromArgb(206, 206, 198); // #CECEC6
        internal static readonly Color MatInnerEdge = Color.FromArgb(213, 213, 206); // #D5D5CE
        internal static readonly Color CheckerLight = Color.FromArgb(255, 255, 255);
        internal static readonly Color CheckerDark = Color.FromArgb(238, 238, 234);

        // Light stage fallback
        internal static readonly Color Stage = Color.FromArgb(249, 249, 246);
        internal static readonly Color StageBorder = Color.FromArgb(206, 206, 198);

        // Monochrome ink accent & semantic statuses
        internal static readonly Color Coral = Color.FromArgb(196, 196, 188);
        internal static readonly Color Accent = Color.FromArgb(23, 23, 21);
        internal static readonly Color AccentHover = Color.FromArgb(44, 44, 40);
        internal static readonly Color AccentPressed = Color.FromArgb(10, 10, 9);
        internal static readonly Color AccentInk = Color.FromArgb(255, 255, 255);
        internal static readonly Color AccentSoft = Color.FromArgb(239, 239, 235);
        internal static readonly Color AccentSoftHover = Color.FromArgb(230, 230, 223);
        internal static readonly Color AccentSoftPressed = Color.FromArgb(218, 218, 210);
        internal static readonly Color AccentBorder = Color.FromArgb(23, 23, 21);

        internal static readonly Color Success = Color.FromArgb(23, 23, 21);
        internal static readonly Color SuccessDot = Color.FromArgb(23, 23, 21);
        internal static readonly Color Error = Color.FromArgb(180, 35, 24);
        internal static readonly Color DangerText = Color.FromArgb(165, 32, 22);
        internal static readonly Color DangerHoverBg = Color.FromArgb(253, 239, 238);
        internal static readonly Color DangerPressedBg = Color.FromArgb(249, 224, 222);
        internal static readonly Color DangerBorder = Color.FromArgb(180, 35, 24);
        internal static readonly Color WarningDot = Color.FromArgb(156, 98, 24);
        internal static readonly Color NeutralDot = Color.FromArgb(114, 114, 108);

        internal static readonly Color BadgeBg = Color.FromArgb(243, 243, 239);
        internal static readonly Color BadgeBorder = Color.FromArgb(206, 206, 198);

        internal static readonly Color DisabledBg = Color.FromArgb(232, 232, 226);
        internal static readonly Color DisabledSurface = Color.FromArgb(244, 244, 240);
        internal static readonly Color DisabledBorder = Color.FromArgb(210, 210, 204);
        internal static readonly Color DisabledText = Color.FromArgb(148, 148, 142);
    }

    internal static class MotionSettings
    {
        private const uint SpiGetClientAreaAnimation = 0x1042;
        private static bool? overrideReduced;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, out bool pvParam, uint fWinIni);

        internal static bool ReducedMotion
        {
            get
            {
                if (overrideReduced.HasValue) return overrideReduced.Value;
                if (SystemInformation.TerminalServerSession) return true;
                try
                {
                    bool animationsEnabled;
                    if (SystemParametersInfo(SpiGetClientAreaAnimation, 0, out animationsEnabled, 0))
                        return !animationsEnabled;
                }
                catch (EntryPointNotFoundException) { }
                catch (DllNotFoundException) { }
                return false;
            }
        }

        internal static void SetOverrideForVerification(bool? reduced)
        {
            overrideReduced = reduced;
        }
    }

    internal sealed class UiFonts : IDisposable
    {
        private static readonly string UiSansFamily;
        private static readonly string DisplayFamily;
        private static readonly string MonoFamily;

        static UiFonts()
        {
            var installed = new Dictionary<string, FontFamily>(StringComparer.OrdinalIgnoreCase);
            using (var collection = new InstalledFontCollection())
            {
                foreach (FontFamily family in collection.Families)
                    installed[family.Name] = family;

                UiSansFamily = PickFamily(installed, new[]
                {
                    "Microsoft YaHei UI", "Microsoft YaHei", "DengXian", "SimHei", "Segoe UI"
                }, FontFamily.GenericSansSerif.Name, FontStyle.Regular);
                DisplayFamily = PickFamily(installed, new[]
                {
                    "Microsoft YaHei UI", "Source Han Sans SC", "Noto Sans SC", UiSansFamily
                }, UiSansFamily, FontStyle.Bold);
                MonoFamily = PickFamily(installed, new[]
                {
                    "Consolas", "Cascadia Mono", "Courier New"
                }, FontFamily.GenericMonospace.Name, FontStyle.Bold);
            }
        }

        private static string PickFamily(Dictionary<string, FontFamily> installed, string[] candidates, string fallback, FontStyle style)
        {
            for (int i = 0; i < candidates.Length; i++)
            {
                FontFamily family;
                if (installed.TryGetValue(candidates[i], out family) && family.IsStyleAvailable(style))
                    return family.Name;
            }
            return fallback;
        }

        internal readonly Font Title;
        internal readonly Font Section;
        internal readonly Font Label;
        internal readonly Font Body;
        internal readonly Font BodyBold;
        internal readonly Font ButtonPrimary;
        internal readonly Font Editor;
        internal readonly Font Caption;
        internal readonly Font CaptionBold;
        internal readonly Font MonoSmall;

        internal UiFonts(float scale)
        {
            Title = Create(DisplayFamily, 16f, scale, FontStyle.Bold);
            Section = Create(DisplayFamily, 13.5f, scale, FontStyle.Bold);
            Label = Create(UiSansFamily, 12f, scale, FontStyle.Bold);
            Body = Create(UiSansFamily, 13f, scale, FontStyle.Regular);
            BodyBold = Create(UiSansFamily, 13f, scale, FontStyle.Bold);
            ButtonPrimary = Create(DisplayFamily, 14.5f, scale, FontStyle.Bold);
            Editor = Create(UiSansFamily, 14f, scale, FontStyle.Regular);
            Caption = Create(UiSansFamily, 11.5f, scale, FontStyle.Regular);
            CaptionBold = Create(UiSansFamily, 11.5f, scale, FontStyle.Bold);
            MonoSmall = Create(MonoFamily, 10.5f, scale, FontStyle.Bold);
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
            BodyBold.Dispose();
            ButtonPrimary.Dispose();
            Editor.Dispose();
            Caption.Dispose();
            CaptionBold.Dispose();
            MonoSmall.Dispose();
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
                int darkMode = 0;
                DwmSetWindowAttribute(hwnd, 20, ref darkMode, sizeof(int));

                int borderColor = ToColorRef(Theme.Ink);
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
                float spread = (i - 1) * 0.7f * scale;
                float dy = i * 1.0f * scale;
                var shadowRect = new RectangleF(
                    cardRect.X - spread,
                    cardRect.Y + dy - spread * 0.35f,
                    cardRect.Width + spread * 2f,
                    cardRect.Height + spread * 1.3f);
                int alpha = Math.Max(3, baseAlpha / (i + 1));
                using (GraphicsPath path = RoundedRect(shadowRect, radius + spread))
                using (var brush = new SolidBrush(Color.FromArgb(alpha, Theme.Ink)))
                {
                    g.FillPath(brush, path);
                }
            }
        }

        private static readonly Dictionary<int, Bitmap> halftoneTiles = new Dictionary<int, Bitmap>();
        private static readonly Dictionary<int, TextureBrush> halftoneBrushes = new Dictionary<int, TextureBrush>();

        private static TextureBrush GetHalftoneBrush(int pitch)
        {
            TextureBrush brush;
            if (halftoneBrushes.TryGetValue(pitch, out brush)) return brush;
            Bitmap tile;
            if (!halftoneTiles.TryGetValue(pitch, out tile))
            {
                tile = new Bitmap(pitch, pitch, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (Graphics tg = Graphics.FromImage(tile))
                using (var dot = new SolidBrush(Theme.Ink))
                {
                    tg.Clear(Color.Transparent);
                    tg.SmoothingMode = SmoothingMode.AntiAlias;
                    float d = Math.Max(1.8f, pitch * 0.34f);
                    tg.FillEllipse(dot, 0.4f, 0.4f, d, d);
                    tg.FillEllipse(dot, pitch * 0.5f + 0.4f, pitch * 0.5f + 0.4f, d, d);
                }
                halftoneTiles[pitch] = tile;
            }
            brush = new TextureBrush(tile, WrapMode.Tile);
            halftoneBrushes[pitch] = brush;
            return brush;
        }

        internal static void FillHalftonePattern(Graphics g, Rectangle rect, float scale, bool fillWhiteBase)
        {
            if (rect.Width <= 0 || rect.Height <= 0) return;
            if (fillWhiteBase)
            {
                using (var white = new SolidBrush(Theme.Surface))
                    g.FillRectangle(white, rect);
            }
            int pitch = Math.Max(6, (int)Math.Round(7.5f * scale));
            g.FillRectangle(GetHalftoneBrush(pitch), rect);
        }

        // Localized right & bottom manga screen-tone edge shadow ONLY outside panel bounds.
        internal static void DrawHalftoneEdgeShadow(Graphics g, Rectangle panelBounds, int offsetPx, float scale)
        {
            if (panelBounds.Width <= 0 || panelBounds.Height <= 0 || offsetPx <= 0) return;
            int pitch = Math.Max(5, (int)Math.Round(6f * scale));
            TextureBrush brush = GetHalftoneBrush(pitch);
            var rightStrip = new Rectangle(
                panelBounds.Right,
                panelBounds.Top + offsetPx,
                offsetPx,
                Math.Max(0, panelBounds.Height));
            var bottomStrip = new Rectangle(
                panelBounds.Left + offsetPx,
                panelBounds.Bottom,
                Math.Max(0, panelBounds.Width - offsetPx),
                offsetPx);
            if (rightStrip.Width > 0 && rightStrip.Height > 0) g.FillRectangle(brush, rightStrip);
            if (bottomStrip.Width > 0 && bottomStrip.Height > 0) g.FillRectangle(brush, bottomStrip);
        }

        internal static void DrawFocusRing(Graphics g, RectangleF rect, float radius, float scale)
        {
            float penWidth = Math.Max(1.8f, 2f * scale);
            RectangleF haloRect = RectangleF.Inflate(rect, 1f, 1f);
            using (GraphicsPath haloPath = RoundedRect(haloRect, radius))
            using (GraphicsPath path = RoundedRect(rect, radius))
            using (var halo = new Pen(Theme.Surface, penWidth + 2f))
            using (var pen = new Pen(Theme.Ink, penWidth))
            {
                g.DrawPath(halo, haloPath);
                g.DrawPath(pen, path);
            }
        }

        internal static void DrawSealMark(Graphics g, RectangleF rect, bool showInnerFrame)
        {
            float size = Math.Min(rect.Width, rect.Height);
            if (size < 4f) return;
            GraphicsState state = g.Save();
            try
            {
                g.TranslateTransform(rect.X + (rect.Width - size) / 2f, rect.Y + (rect.Height - size) / 2f);
                g.ScaleTransform(size / 32f, size / 32f);
                using (var bg = new SolidBrush(Theme.Ink))
                using (var pen = new Pen(Theme.Surface, 2.2f))
                {
                    g.FillRectangle(bg, 1f, 1f, 30f, 30f);
                    pen.LineJoin = LineJoin.Miter;
                    g.DrawLines(pen, new[]
                    {
                        new PointF(6f, 7f), new PointF(26f, 7f), new PointF(26f, 20f),
                        new PointF(15f, 20f), new PointF(9.5f, 25.5f), new PointF(9.5f, 20f),
                        new PointF(6f, 20f), new PointF(6f, 7f)
                    });
                    using (var thin = new Pen(Theme.Surface, 1.8f))
                    {
                        g.DrawLine(thin, 10.5f, 11.8f, 21.5f, 11.8f);
                        if (showInnerFrame) g.DrawLine(thin, 10.5f, 15.8f, 17.2f, 15.8f);
                    }
                }
            }
            finally
            {
                g.Restore(state);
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
