using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace EmojiGenerator
{
    internal static class BrowserHost
    {
        private const string HostName = "local.emojigenerator.browser";
        private const int MessageLimit = 64 * 1024;
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        internal static readonly string ExtensionDirectory = Path.Combine(Program.BaseDirectory, "browser-extension");

        internal static void Register(string browserRegistryPath)
        {
            string manifest = Path.Combine(Program.BaseDirectory, HostName + ".json");
            string contents = Serializer().Serialize(new
            {
                name = HostName,
                description = "Emoji Generator",
                path = Application.ExecutablePath,
                type = "stdio",
                allowed_origins = new[] { ExtensionOrigin() }
            });
            if (!File.Exists(manifest) || File.ReadAllText(manifest, Utf8) != contents)
                File.WriteAllText(manifest, contents, Utf8);

            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(browserRegistryPath + @"\NativeMessagingHosts\" + HostName))
                key.SetValue("", manifest, RegistryValueKind.String);
        }

        private static string ExtensionOrigin()
        {
            string file = Path.Combine(ExtensionDirectory, "manifest.json");
            var manifest = Serializer().Deserialize<ExtensionManifest>(File.ReadAllText(file, Utf8));
            using (var hash = SHA256.Create())
            {
                byte[] digest = hash.ComputeHash(Convert.FromBase64String(manifest.key));
                var id = new StringBuilder(32);
                for (int i = 0; i < 16; i++)
                {
                    id.Append((char)('a' + (digest[i] >> 4)));
                    id.Append((char)('a' + (digest[i] & 15)));
                }
                return "chrome-extension://" + id + "/";
            }
        }

        internal static void Run(string origin)
        {
            object response;
            var json = Serializer();
            try
            {
                if (!String.Equals(origin.TrimEnd('/'), ExtensionOrigin().TrimEnd('/'), StringComparison.Ordinal))
                    throw new InvalidOperationException("此浏览器扩展未获授权。");
                using (var reader = new BinaryReader(Console.OpenStandardInput()))
                {
                    int length = reader.ReadInt32();
                    if (length <= 0 || length > MessageLimit)
                        throw new InvalidOperationException("内容过长，请只选择一小段文字。");
                    byte[] bytes = reader.ReadBytes(length);
                    if (bytes.Length != length) throw new EndOfStreamException();
                    response = Handle(json.Deserialize<Request>(Utf8.GetString(bytes)));
                }
            }
            catch (InvalidOperationException error) { response = new { ok = false, error = error.Message }; }
            catch (System.ComponentModel.Win32Exception)
            {
                response = new { ok = false, error = "无法写入 Windows 剪贴板，请重试。" };
            }
            catch (Exception)
            {
                response = new { ok = false, error = "本机表情包程序无法处理此次请求。" };
            }

            try
            {
                byte[] bytes = Utf8.GetBytes(json.Serialize(response));
                using (var writer = new BinaryWriter(Console.OpenStandardOutput()))
                {
                    writer.Write(bytes.Length);
                    writer.Write(bytes);
                }
            }
            catch (IOException) { }
        }

        private static object Handle(Request request)
        {
            if (request == null || (request.action != "catalog" && request.action != "generate"))
                throw new InvalidOperationException("无法识别浏览器请求。");
            using (var library = new Library(Program.AssetDirectory, Program.DataDirectory))
            {
                if (request.action == "catalog")
                {
                    return new
                    {
                        ok = true,
                        templates = library.Templates.Select(item => new { id = item.Id, title = item.Name }).ToArray(),
                        fonts = library.Fonts.Select(item => new { id = item.Id, title = item.Name }).ToArray()
                    };
                }

                var template = library.Templates.Find(item => item.Id == request.template);
                var font = library.Fonts.Find(item => item.Id == request.font);
                if (template == null || font == null)
                    throw new InvalidOperationException("找不到所选素材或字体，请从扩展图标刷新菜单。");
                if (String.IsNullOrWhiteSpace(request.text))
                    throw new InvalidOperationException("请先在网页中选中文字。");

                using (RenderedImage result = BubbleRenderer.Render(template, font, request.text))
                {
                    var window = new NativeWindow();
                    window.CreateHandle(new CreateParams());
                    try { ImageClipboard.Copy(window.Handle, result.Bitmap); }
                    finally { window.DestroyHandle(); }
                }
                return new { ok = true };
            }
        }

        private static JavaScriptSerializer Serializer()
        {
            return new JavaScriptSerializer { MaxJsonLength = MessageLimit, RecursionLimit = 10 };
        }

        private sealed class ExtensionManifest
        {
            public string key { get; set; }
        }

        private sealed class Request
        {
            public string action { get; set; }
            public string template { get; set; }
            public string font { get; set; }
            public string text { get; set; }
        }
    }
}
