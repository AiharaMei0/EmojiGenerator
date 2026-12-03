using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Xml;
using System.Xml.Linq;

namespace EmojiGenerator
{
    internal sealed class TextStyle
    {
        internal static readonly TextStyle Default = new TextStyle(Color.Black, false, Color.White);
        internal readonly Color Fill;
        internal readonly bool OutlineEnabled;
        internal readonly Color Outline;

        internal TextStyle(Color fill, bool outlineEnabled, Color outline)
        {
            Fill = fill;
            OutlineEnabled = outlineEnabled;
            Outline = outline;
        }

        internal static int OutlineRadius(float fontSize)
        {
            return Math.Max(1, Math.Min(8, (int)Math.Round(fontSize * .05f)));
        }

        internal static TextStyle Load(string directory)
        {
            string path = Path.Combine(directory, "TextStyle.xml");
            if (!File.Exists(path)) return Default;
            try
            {
                XElement settings = XElement.Load(path);
                if (settings.Name != "text-style") return Default;
                bool enabled;
                Boolean.TryParse((string)settings.Attribute("outline-enabled"), out enabled);
                return new TextStyle(ReadColor(settings, "fill", Default.Fill), enabled,
                    ReadColor(settings, "outline", Default.Outline));
            }
            catch (IOException) { return Default; }
            catch (UnauthorizedAccessException) { return Default; }
            catch (XmlException) { return Default; }
        }

        internal void Save(string directory)
        {
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "TextStyle.xml");
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                new XElement("text-style",
                    new XAttribute("fill", Hex(Fill)),
                    new XAttribute("outline-enabled", OutlineEnabled),
                    new XAttribute("outline", Hex(Outline))).Save(temp);
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        private static string Hex(Color color)
        {
            return (color.ToArgb() & 0xffffff).ToString("X6", CultureInfo.InvariantCulture);
        }

        private static Color ReadColor(XElement settings, string name, Color fallback)
        {
            string value = (string)settings.Attribute(name);
            int rgb;
            return value != null && value.Length == 6 &&
                Int32.TryParse(value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out rgb)
                ? Color.FromArgb(unchecked((int)0xff000000) | rgb) : fallback;
        }
    }
}
