using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Xml.Linq;

namespace EmojiGenerator
{
    internal sealed class Template
    {
        internal string Id { get { return Path.GetFileNameWithoutExtension(ImagePath); } }
        internal readonly string Name;
        internal readonly string ImagePath;
        internal readonly RectangleF Bubble;
        internal readonly bool Ellipse;

        internal Template(string name, string imagePath, RectangleF bubble, bool ellipse)
        {
            Name = name;
            ImagePath = imagePath;
            Bubble = bubble;
            Ellipse = ellipse;
        }

        internal RectangleF PixelBubble(Size size)
        {
            return new RectangleF(Bubble.X * size.Width, Bubble.Y * size.Height,
                Bubble.Width * size.Width, Bubble.Height * size.Height);
        }

        public override string ToString() { return Name; }
    }

    internal sealed class Typeface
    {
        internal readonly string Id;
        internal readonly string Name;
        internal readonly FontFamily Family;
        private readonly FontStyle style;

        internal Typeface(string id, string name, FontFamily family)
        {
            Id = id;
            Name = name;
            Family = family;
            foreach (FontStyle candidate in new[] { FontStyle.Regular, FontStyle.Bold, FontStyle.Italic, FontStyle.Bold | FontStyle.Italic })
            {
                if (!family.IsStyleAvailable(candidate)) continue;
                style = candidate;
                return;
            }
            throw new InvalidDataException("这个字体没有可用的字形样式。");
        }

        internal Font At(int size) { return new Font(Family, size, style, GraphicsUnit.Pixel); }

        public override string ToString() { return Name; }
    }

    internal sealed class Library : IDisposable
    {
        internal readonly List<Template> Templates = new List<Template>();
        internal readonly List<Typeface> Fonts = new List<Typeface>();
        internal readonly List<string> StartupIssues = new List<string>();
        private readonly string templateDirectory;
        private readonly string fontDirectory;
        private readonly List<PrivateFontCollection> importedFonts = new List<PrivateFontCollection>();

        internal Library(string assetDirectory, string userDirectory)
        {
            templateDirectory = Path.Combine(userDirectory, "Templates");
            fontDirectory = Path.Combine(userDirectory, "Fonts");
            AddBuiltInTemplate(assetDirectory, "Rem_happy.jpg", "蕾姆·开心", 27);
            AddBuiltInTemplate(assetDirectory, "Rem_sad.jpg", "蕾姆·难过", 24);
            AddInstalledFont("楷体", "KaiTi");
            AddInstalledFont("宋体", "SimSun");
            AddInstalledFont("黑体", "SimHei");
            if (Fonts.Count == 0)
                Fonts.Add(new Typeface("default", "系统默认", FontFamily.GenericSansSerif));

            foreach (string file in Files(templateDirectory, "*.xml"))
            {
                try { Templates.Add(ReadTemplate(file)); }
                catch (Exception) { StartupIssues.Add("有一份素材无法读取。"); }
            }
            foreach (string file in Files(fontDirectory, "*"))
            {
                if (!IsFontFile(file)) continue;
                try { LoadFonts(file); }
                catch (Exception) { StartupIssues.Add("有一份字体无法读取。"); }
            }
        }

        private static string[] Files(string directory, string pattern)
        {
            if (!Directory.Exists(directory)) return new string[0];
            string[] files = Directory.GetFiles(directory, pattern);
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            return files;
        }

        private void AddBuiltInTemplate(string directory, string file, string name, int x)
        {
            string path = Path.Combine(directory, file);
            if (File.Exists(path))
                Templates.Add(new Template(name, path, new RectangleF(x / 792f, 82 / 810f, 400 / 792f, 242 / 810f), true));
            else
                StartupIssues.Add("找不到内置素材 " + file + "。");
        }

        private void AddInstalledFont(string displayName, string familyName)
        {
            try { Fonts.Add(new Typeface(familyName, displayName, new FontFamily(familyName))); }
            catch (ArgumentException)
            {
                StartupIssues.Add("Windows 缺少" + displayName + "，可通过「添加字体」导入字体文件。");
            }
        }

        private static Template ReadTemplate(string file)
        {
            XElement data = XElement.Load(file);
            var bubble = new RectangleF((float)data.Attribute("x"), (float)data.Attribute("y"),
                (float)data.Attribute("width"), (float)data.Attribute("height"));
            string imagePath = Path.ChangeExtension(file, ".png");
            string name = (string)data.Attribute("name");
            string shape = (string)data.Attribute("shape");
            if (String.IsNullOrWhiteSpace(name) || (shape != "ellipse" && shape != "rectangle") ||
                !ValidBubble(bubble) || !File.Exists(imagePath))
                throw new InvalidDataException();
            return new Template(name, imagePath, bubble, shape == "ellipse");
        }

        private static bool ValidBubble(RectangleF bubble)
        {
            return bubble.Left >= 0 && bubble.Top >= 0 && bubble.Right <= 1.000001f &&
                bubble.Bottom <= 1.000001f && bubble.Width > 0 && bubble.Height > 0;
        }

        internal Template AddTemplate(string name, Bitmap bitmap, RectangleF bubble, bool ellipse)
        {
            if (String.IsNullOrWhiteSpace(name) || !ValidBubble(bubble))
                throw new InvalidDataException("请输入素材名称，并框选图片中的气泡。");
            Directory.CreateDirectory(templateDirectory);
            string prefix = Path.Combine(templateDirectory, Guid.NewGuid().ToString("N"));
            string imagePath = prefix + ".png";
            string metadata = prefix + ".xml";
            try
            {
                bitmap.Save(imagePath, ImageFormat.Png);
                new XElement("template", new XAttribute("name", name),
                    new XAttribute("shape", ellipse ? "ellipse" : "rectangle"),
                    new XAttribute("x", bubble.X), new XAttribute("y", bubble.Y),
                    new XAttribute("width", bubble.Width), new XAttribute("height", bubble.Height))
                    .Save(metadata + ".tmp");
                File.Move(metadata + ".tmp", metadata);
            }
            catch
            {
                File.Delete(metadata + ".tmp");
                File.Delete(imagePath);
                throw;
            }
            var template = new Template(name, imagePath, bubble, ellipse);
            Templates.Add(template);
            return template;
        }

        private static bool IsFontFile(string path)
        {
            string extension = Path.GetExtension(path).ToLowerInvariant();
            return extension == ".ttf" || extension == ".ttc" || extension == ".otf";
        }

        internal Typeface AddFont(string source)
        {
            if (!IsFontFile(source)) throw new InvalidDataException("请选择 TTF、TTC 或 OTF 字体文件。");
            Directory.CreateDirectory(fontDirectory);
            string destination = Path.Combine(fontDirectory, Guid.NewGuid().ToString("N") + Path.GetExtension(source));
            File.Copy(source, destination);
            try { return LoadFonts(destination); }
            catch
            {
                File.Delete(destination);
                throw;
            }
        }

        private Typeface LoadFonts(string file)
        {
            var collection = new PrivateFontCollection();
            try
            {
                collection.AddFontFile(file);
                var fonts = new List<Typeface>();
                foreach (FontFamily family in collection.Families)
                {
                    string name = family.GetName(CultureInfo.GetCultureInfo("zh-CN").LCID);
                    if (String.IsNullOrWhiteSpace(name)) name = family.Name;
                    string id = Path.GetFileNameWithoutExtension(file) + "/" + family.Name;
                    fonts.Add(new Typeface(id, name + "（导入）", family));
                }
                if (fonts.Count == 0) throw new InvalidDataException("当前 Windows 无法加载这个字体文件。");
                importedFonts.Add(collection);
                Fonts.AddRange(fonts);
                return fonts[0];
            }
            catch
            {
                collection.Dispose();
                throw;
            }
        }

        internal static Bitmap OpenImage(string file)
        {
            using (var source = Image.FromFile(file))
            {
                if ((long)source.Width * source.Height > 40000000)
                    throw new InvalidDataException("图片超过 4000 万像素，请缩小后再添加。");
                const int orientationTag = 0x0112;
                if (Array.IndexOf(source.PropertyIdList, orientationTag) >= 0)
                {
                    byte[] orientation = source.GetPropertyItem(orientationTag).Value;
                    var transforms = new[] { RotateFlipType.RotateNoneFlipNone, RotateFlipType.RotateNoneFlipX,
                        RotateFlipType.Rotate180FlipNone, RotateFlipType.Rotate180FlipX, RotateFlipType.Rotate90FlipX,
                        RotateFlipType.Rotate90FlipNone, RotateFlipType.Rotate270FlipX, RotateFlipType.Rotate270FlipNone };
                    if (orientation.Length >= 2 && orientation[0] >= 1 && orientation[0] <= transforms.Length)
                        source.RotateFlip(transforms[orientation[0] - 1]);
                }
                var copy = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb);
                using (Graphics graphics = Graphics.FromImage(copy))
                {
                    graphics.PageUnit = GraphicsUnit.Pixel;
                    graphics.CompositingMode = CompositingMode.SourceCopy;
                    graphics.DrawImage(source, new Rectangle(0, 0, copy.Width, copy.Height),
                        0, 0, source.Width, source.Height, GraphicsUnit.Pixel);
                }
                return copy;
            }
        }

        public void Dispose()
        {
            foreach (Typeface font in Fonts) font.Family.Dispose();
            foreach (PrivateFontCollection collection in importedFonts) collection.Dispose();
        }
    }
}
