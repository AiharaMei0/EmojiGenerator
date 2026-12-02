using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace EmojiGenerator
{
    internal static class Program
    {
        internal static readonly string BaseDirectory = AppDomain.CurrentDomain.BaseDirectory;
        internal static readonly string AssetDirectory = Path.Combine(BaseDirectory, "img");
        internal static readonly string DataDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EmojiGenerator");

        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length > 0 && args[0].StartsWith("chrome-extension://", StringComparison.Ordinal))
            {
                BrowserHost.Run(args[0]);
                return;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                using (var library = new Library(AssetDirectory, DataDirectory))
                using (var form = new MainForm(library))
                    Application.Run(form);
            }
            catch (Exception error)
            {
                MessageBox.Show("启动失败。\n" + error.Message, "表情包生成器", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    internal static class Theme
    {
        internal static readonly Color Ink = Color.FromArgb(29, 42, 60);
        internal static readonly Color Muted = Color.FromArgb(82, 100, 122);
        internal static readonly Color Background = Color.FromArgb(245, 248, 252);
        internal static readonly Color Workspace = Color.FromArgb(229, 238, 249);
        internal static readonly Color Border = Color.FromArgb(199, 213, 230);
        internal static readonly Color Accent = Color.FromArgb(33, 83, 157);
        internal static readonly Color Error = Color.FromArgb(157, 52, 35);
        internal static readonly Font Body = new Font("Microsoft YaHei UI", 10);
        internal static readonly Font Heading = new Font("Microsoft YaHei UI", 12, FontStyle.Bold);
        internal static readonly Font Title = new Font("Microsoft YaHei UI", 21, FontStyle.Bold);

        internal static Label Label(string text, Font font, Color color)
        {
            return new Label { Text = text, Font = font, ForeColor = color, Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty, AutoEllipsis = true };
        }

        internal static Button Button(string text, bool primary)
        {
            var button = new Button
            {
                Text = text, Dock = DockStyle.Fill, FlatStyle = FlatStyle.Flat, Margin = Padding.Empty,
                Cursor = Cursors.Hand, ForeColor = primary ? Color.White : Accent,
                BackColor = primary ? Accent : Color.White, Font = primary ? Heading : Body
            };
            button.FlatAppearance.BorderColor = primary ? Accent : Border;
            button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(24, 67, 130) : Workspace;
            return button;
        }

        internal static ComboBox Picker(string name)
        {
            return new ComboBox { AccessibleName = name, DropDownStyle = ComboBoxStyle.DropDownList,
                Dock = DockStyle.Fill, Margin = Padding.Empty, FlatStyle = FlatStyle.Flat, BackColor = Background };
        }
    }
}
