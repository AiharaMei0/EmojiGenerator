using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Xml.Linq;

namespace EmojiGenerator
{
    internal abstract class LibraryEntry
    {
        internal string Name { get; private set; }
        internal readonly string Key;
        internal readonly bool BuiltIn;

        protected LibraryEntry(string name, string key, bool builtIn)
        {
            Name = name;
            Key = key;
            BuiltIn = builtIn;
        }

        public override string ToString() { return Name; }

        internal void SetCustomName(string name)
        {
            if (BuiltIn) throw new InvalidOperationException("默认项目不能重命名。");
            Name = name;
        }
    }

    internal sealed class Template : LibraryEntry
    {
        internal readonly string ImagePath;
        internal readonly RectangleF Bubble;
        internal readonly bool Ellipse;

        internal Template(string name, string imagePath, RectangleF bubble, bool ellipse, bool builtIn = false)
            : base(name, KeyFor(imagePath), builtIn)
        {
            ImagePath = imagePath;
            Bubble = bubble;
            Ellipse = ellipse;
        }

        internal RectangleF PixelBubble(Size size)
        {
            return new RectangleF(Bubble.X * size.Width, Bubble.Y * size.Height,
                Bubble.Width * size.Width, Bubble.Height * size.Height);
        }

        internal static string KeyFor(string path) { return "image:" + Path.GetFileNameWithoutExtension(path); }
    }

    internal sealed class Typeface : LibraryEntry
    {
        internal readonly FontFamily Family;
        internal readonly string FilePath;
        private readonly FontStyle style;

        internal Typeface(string name, FontFamily family, string key, string filePath = null)
            : base(name, key, filePath == null)
        {
            Family = family;
            FilePath = filePath;
            foreach (FontStyle candidate in new[] { FontStyle.Regular, FontStyle.Bold, FontStyle.Italic, FontStyle.Bold | FontStyle.Italic })
            {
                if (!family.IsStyleAvailable(candidate)) continue;
                style = candidate;
                return;
            }
            throw new InvalidDataException("这个字体没有可用的字形样式。");
        }

        internal Font At(int size) { return new Font(Family, size, style, GraphicsUnit.Pixel); }

    }

    internal sealed class Library : IDisposable
    {
        private readonly List<Template> templates = new List<Template>();
        private readonly List<Typeface> fonts = new List<Typeface>();
        internal readonly IReadOnlyList<Template> Templates;
        internal readonly IReadOnlyList<Typeface> Fonts;
        internal readonly List<string> StartupIssues = new List<string>();
        internal readonly string UserDirectory;
        private readonly string templateDirectory;
        private readonly string fontDirectory;
        private readonly string settingsPath;
        private readonly HashSet<string> removed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<PrivateFontCollection> importedFonts = new List<PrivateFontCollection>();
        private readonly List<Typeface> retiredFonts = new List<Typeface>();
        private readonly HashSet<string> retiredFontFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        internal Library(string assetDirectory, string userDirectory)
        {
            UserDirectory = userDirectory;
            Templates = templates.AsReadOnly();
            Fonts = fonts.AsReadOnly();
            templateDirectory = Path.Combine(userDirectory, "Templates");
            fontDirectory = Path.Combine(userDirectory, "Fonts");
            settingsPath = Path.Combine(userDirectory, "Library.xml");
            XElement settings = ReadSettings();
            removed.UnionWith(Keys(settings, "removed"));
            AddBuiltInTemplate(assetDirectory, "Rem_happy.jpg", "蕾姆·开心", 27);
            AddBuiltInTemplate(assetDirectory, "Rem_sad.jpg", "蕾姆·难过", 24);
            AddInstalledFont("楷体", "KaiTi");
            AddInstalledFont("宋体", "SimSun");
            AddInstalledFont("黑体", "SimHei");
            if (fonts.Count == 0)
                fonts.Add(new Typeface("系统默认", FontFamily.GenericSansSerif, "font:default"));

            foreach (string file in Files(templateDirectory, "*.xml"))
            {
                if (removed.Contains(Template.KeyFor(file)))
                {
                    CleanFile(file);
                    CleanFile(Path.ChangeExtension(file, ".png"));
                    continue;
                }
                try { templates.Add(ReadTemplate(file)); }
                catch (Exception) { StartupIssues.Add("有一份素材无法读取。"); }
            }
            foreach (string file in Files(fontDirectory, "*"))
            {
                if (!IsFontFile(file)) continue;
                try { LoadFonts(file); }
                catch (Exception) { StartupIssues.Add("有一份字体无法读取。"); }
            }
            ApplyOrder(templates, Keys(settings, "templates"));
            ApplyOrder(fonts, Keys(settings, "fonts"));
            Dictionary<string, string> names = ReadNames(settings);
            foreach (LibraryEntry item in templates.Cast<LibraryEntry>().Concat(fonts))
            {
                string name;
                if (!item.BuiltIn && names.TryGetValue(item.Key, out name)) item.SetCustomName(name);
            }
        }

        private XElement ReadSettings()
        {
            try { return File.Exists(settingsPath) ? XElement.Load(settingsPath) : new XElement("library"); }
            catch (Exception)
            {
                StartupIssues.Add("素材和字体的排序记录无法读取，本次按默认顺序显示。");
                return new XElement("library");
            }
        }

        private static IEnumerable<string> Keys(XElement settings, string name)
        {
            XElement section = settings.Element(name);
            if (section == null) return new string[0];
            return section.Elements("item").Select(item => item.Value);
        }

        private static void ApplyOrder<T>(List<T> items, IEnumerable<string> keys) where T : LibraryEntry
        {
            var order = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (string key in keys)
                if (!order.ContainsKey(key)) order.Add(key, order.Count);
            T[] sorted = items.OrderBy(item => order.ContainsKey(item.Key) ? order[item.Key] : Int32.MaxValue).ToArray();
            items.Clear();
            items.AddRange(sorted);
        }

        private static Dictionary<string, string> ReadNames(XElement settings)
        {
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            XElement section = settings.Element("names");
            if (section == null) return names;
            foreach (XElement item in section.Elements("item"))
            {
                string key = (string)item.Attribute("key");
                if (!String.IsNullOrEmpty(key) && !String.IsNullOrWhiteSpace(item.Value) && item.Value.Length <= 80)
                    names[key] = item.Value;
            }
            return names;
        }

        private void SaveSettings(LibraryEntry renamed = null, string name = null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(settingsPath));
            string temporary = settingsPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            using (LockSettings())
            {
                XElement saved = ReadSettings();
                var deleted = new HashSet<string>(removed, StringComparer.OrdinalIgnoreCase);
                deleted.UnionWith(Keys(saved, "removed"));
                Dictionary<string, string> names = ReadNames(saved);
                foreach (string key in deleted) names.Remove(key);
                if (renamed != null)
                {
                    if (deleted.Contains(renamed.Key)) throw new InvalidOperationException("选中的项目已经移除。");
                    names[renamed.Key] = name;
                }
                try
                {
                    new XElement("library",
                        Section("templates", templates.Select(item => item.Key)),
                        Section("fonts", fonts.Select(item => item.Key)),
                        Section("removed", deleted.OrderBy(key => key, StringComparer.OrdinalIgnoreCase)),
                        new XElement("names", names.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase)
                            .Select(item => new XElement("item", new XAttribute("key", item.Key), item.Value)))).Save(temporary);
                    if (File.Exists(settingsPath)) File.Replace(temporary, settingsPath, null);
                    else File.Move(temporary, settingsPath);
                    removed.UnionWith(deleted);
                }
                finally { CleanFile(temporary); }
            }
        }

        private FileStream LockSettings()
        {
            for (int attempt = 0; ; attempt++)
            {
                try { return File.Open(settingsPath + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None); }
                catch (IOException)
                {
                    if (attempt == 9) throw;
                    Thread.Sleep(25);
                }
            }
        }

        private static XElement Section(string name, IEnumerable<string> keys)
        {
            return new XElement(name, keys.Select(key => new XElement("item", key)));
        }

        internal void MoveTemplate(Template item, int index) { Move(templates, item, index); }
        internal void MoveFont(Typeface item, int index) { Move(fonts, item, index); }

        internal void Rename(LibraryEntry item, string name)
        {
            if (item == null || item.BuiltIn) throw new InvalidOperationException("默认项目不能重命名。");
            if (!templates.Cast<LibraryEntry>().Concat(fonts).Contains(item))
                throw new InvalidOperationException("选中的项目已经移除。");
            name = (name ?? "").Trim();
            if (name.Length == 0 || name.Length > 80)
                throw new InvalidDataException("名称请输入 1 至 80 个字符。");
            if (name == item.Name) return;
            SaveSettings(item, name);
            item.SetCustomName(name);
        }

        private void Move<T>(List<T> items, T item, int index) where T : LibraryEntry
        {
            int from = items.IndexOf(item);
            if (from < 0 || index < 0 || index >= items.Count)
                throw new ArgumentOutOfRangeException("index");
            if (from == index) return;
            items.RemoveAt(from);
            items.Insert(index, item);
            try { SaveSettings(); }
            catch
            {
                items.RemoveAt(index);
                items.Insert(from, item);
                throw;
            }
        }

        internal void RemoveTemplate(Template item)
        {
            Remove(templates, item);
            CleanFile(Path.ChangeExtension(item.ImagePath, ".xml"));
            CleanFile(item.ImagePath);
        }

        internal void RemoveFont(Typeface item)
        {
            Remove(fonts, item);
            // A render started by the shortcut can still be using the family.
            retiredFonts.Add(item);
            if (!fonts.Any(font => String.Equals(font.FilePath, item.FilePath, StringComparison.OrdinalIgnoreCase)))
                retiredFontFiles.Add(item.FilePath);
        }

        private void Remove<T>(List<T> items, T item) where T : LibraryEntry
        {
            if (item == null || item.BuiltIn) throw new InvalidOperationException("默认项目不能删除。");
            int index = items.IndexOf(item);
            if (index < 0) throw new InvalidOperationException("选中的项目已经移除。");
            items.RemoveAt(index);
            bool added = removed.Add(item.Key);
            try { SaveSettings(); }
            catch
            {
                if (added) removed.Remove(item.Key);
                items.Insert(index, item);
                throw;
            }
        }

        private static void CleanFile(string path)
        {
            try { File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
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
                templates.Add(new Template(name, path, new RectangleF(x / 792f, 82 / 810f, 400 / 792f, 242 / 810f), true, true));
            else
                StartupIssues.Add("找不到内置素材 " + file + "。");
        }

        private void AddInstalledFont(string displayName, string familyName)
        {
            try { fonts.Add(new Typeface(displayName, new FontFamily(familyName), "font:" + familyName)); }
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
            var template = new Template(name, imagePath, bubble, ellipse);
            try
            {
                bitmap.Save(imagePath, ImageFormat.Png);
                new XElement("template", new XAttribute("name", name),
                    new XAttribute("shape", ellipse ? "ellipse" : "rectangle"),
                    new XAttribute("x", bubble.X), new XAttribute("y", bubble.Y),
                    new XAttribute("width", bubble.Width), new XAttribute("height", bubble.Height))
                    .Save(metadata + ".tmp");
                File.Move(metadata + ".tmp", metadata);
                templates.Add(template);
                SaveSettings();
            }
            catch
            {
                templates.Remove(template);
                CleanFile(metadata + ".tmp");
                CleanFile(metadata);
                CleanFile(imagePath);
                throw;
            }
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
            try
            {
                File.Copy(source, destination);
                return LoadFonts(destination, true);
            }
            catch
            {
                CleanFile(destination);
                throw;
            }
        }

        private Typeface LoadFonts(string file, bool persist = false)
        {
            var collection = new PrivateFontCollection();
            var loaded = new List<Typeface>();
            FontFamily[] families = new FontFamily[0];
            try
            {
                collection.AddFontFile(file);
                families = collection.Families;
                for (int index = 0; index < families.Length; index++)
                {
                    FontFamily family = families[index];
                    string key = "file:" + Path.GetFileName(file) + "#" + index.ToString(CultureInfo.InvariantCulture);
                    if (removed.Contains(key))
                    {
                        family.Dispose();
                        families[index] = null;
                        continue;
                    }
                    string name = family.GetName(CultureInfo.GetCultureInfo("zh-CN").LCID);
                    if (String.IsNullOrWhiteSpace(name)) name = family.Name;
                    loaded.Add(new Typeface(name + "（导入）", family, key, file));
                }
                if (families.Length == 0) throw new InvalidDataException("当前 Windows 无法加载这个字体文件。");
                if (loaded.Count == 0)
                {
                    collection.Dispose();
                    CleanFile(file);
                    return null;
                }
                fonts.AddRange(loaded);
                if (persist) SaveSettings();
                importedFonts.Add(collection);
                return loaded[0];
            }
            catch
            {
                foreach (Typeface font in loaded) fonts.Remove(font);
                foreach (FontFamily family in families)
                    if (family != null) family.Dispose();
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
            foreach (Typeface font in fonts.Concat(retiredFonts)) font.Family.Dispose();
            foreach (PrivateFontCollection collection in importedFonts) collection.Dispose();
            foreach (string file in retiredFontFiles) CleanFile(file);
        }
    }
}
