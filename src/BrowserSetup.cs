using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace EmojiGenerator
{
    internal sealed class BrowserSetup : Form
    {
        internal BrowserSetup()
        {
            Text = "设置浏览器右键菜单";
            ClientSize = new Size(560, 224);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            BackColor = Theme.Background;
            Font = Theme.Body;

            var panel = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(20, 12, 20, 14),
                ColumnCount = 2, RowCount = 5 };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            foreach (int height in new[] { 31, 56, 24, 38, 44 })
                panel.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            AddWide(panel, Theme.Label("每个浏览器只需设置一次", Theme.Heading, Theme.Ink), 0);
            AddWide(panel, Theme.Label("打开扩展页面后，开启「开发人员模式」，点击「加载解压缩的扩展」，选择下方文件夹。", Theme.Body, Theme.Muted), 1);
            AddWide(panel, Theme.Label("扩展文件夹", Theme.Body, Theme.Ink), 2);
            AddWide(panel, new TextBox { Text = BrowserHost.ExtensionDirectory, ReadOnly = true, Dock = DockStyle.Fill,
                Margin = new Padding(0, 2, 0, 4), AccessibleName = "扩展文件夹" }, 3);
            var edge = Theme.Button("打开 Edge 扩展页", false);
            edge.Margin = new Padding(0, 2, 6, 3);
            edge.Click += delegate { OpenBrowser(@"Microsoft\Edge\Application\msedge.exe", @"Software\Microsoft\Edge", "edge://extensions"); };
            panel.Controls.Add(edge, 0, 4);
            var chrome = Theme.Button("打开 Chrome 扩展页", false);
            chrome.Margin = new Padding(6, 2, 0, 3);
            chrome.Click += delegate { OpenBrowser(@"Google\Chrome\Application\chrome.exe", @"Software\Google\Chrome", "chrome://extensions"); };
            panel.Controls.Add(chrome, 1, 4);
            Controls.Add(panel);
        }

        private static void AddWide(TableLayoutPanel panel, Control control, int row)
        {
            panel.Controls.Add(control, 0, row);
            panel.SetColumnSpan(control, 2);
        }

        private void OpenBrowser(string relativePath, string registryPath, string url)
        {
            try
            {
                foreach (var directory in new[] { Environment.SpecialFolder.ProgramFilesX86,
                    Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.LocalApplicationData })
                {
                    string folder = Environment.GetFolderPath(directory);
                    if (String.IsNullOrEmpty(folder)) continue;
                    string exe = Path.Combine(folder, relativePath);
                    if (!File.Exists(exe)) continue;
                    BrowserHost.Register(registryPath);
                    Process.Start(exe, url);
                    Process.Start("explorer.exe", "\"" + BrowserHost.ExtensionDirectory + "\"");
                    return;
                }
                MessageBox.Show(this, "找不到这个浏览器，请打开已安装的 Edge 或 Chrome。", Text);
            }
            catch (Exception error)
            {
                MessageBox.Show(this, "浏览器设置未完成。\n" + error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
