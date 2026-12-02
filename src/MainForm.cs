using System;
using System.Drawing;
using System.Windows.Forms;

namespace EmojiGenerator
{
    internal sealed class MainForm : Form
    {
        private readonly Library library;
        private readonly ComboBox templates = Theme.Picker("图片素材");
        private readonly ComboBox fonts = Theme.Picker("字体");
        private readonly TextBox input = new TextBox();
        private readonly ImageCanvas preview = new ImageCanvas { AccessibleName = "表情包预览" };
        private readonly Label metrics = Theme.Label("", Theme.Body, Theme.Muted);
        private readonly Label status = Theme.Label("", Theme.Body, Theme.Muted);
        private readonly Button generate = Theme.Button("生成并复制", true);
        private readonly Timer timer = new Timer { Interval = 180 };
        private readonly Label shortcut = Theme.Label("", Theme.Body, Theme.Muted);
        private readonly SelectionShortcut selectionShortcut;
        private RenderedImage result;
        private Bitmap original;
        private Template originalTemplate;
        private bool dirty = true;

        internal MainForm(Library library)
        {
            this.library = library;
            selectionShortcut = new SelectionShortcut(this, SetStatus);
            Text = "表情包生成器";
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(1000, 660);
            MinimumSize = new Size(820, 550);
            BackColor = Theme.Background;
            ForeColor = Theme.Ink;
            Font = Theme.Body;

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(24, 15, 24, 18),
                ColumnCount = 1, RowCount = 3 };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            root.Controls.Add(CreateHeader(), 0, 0);
            Controls.Add(root);

            var columns = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 2, RowCount = 1 };
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 340));
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            columns.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            columns.Controls.Add(CreateEditor(), 0, 0);
            columns.Controls.Add(CreatePreview(), 1, 0);
            root.Controls.Add(columns, 0, 1);
            root.Controls.Add(status, 0, 2);

            metrics.TextAlign = ContentAlignment.MiddleRight;
            foreach (Template template in library.Templates) templates.Items.Add(template);
            LoadFonts(library.Fonts[0]);
            if (templates.Items.Count > 0) templates.SelectedIndex = 0;
            templates.SelectedIndexChanged += SchedulePreview;
            fonts.SelectedIndexChanged += SchedulePreview;
            input.TextChanged += SchedulePreview;
            input.KeyDown += SelectAllText;
            generate.Click += delegate { GenerateAndCopy(); };
            timer.Tick += delegate { RefreshPreview(); };
            RefreshPreview();
            if (library.StartupIssues.Count > 0) SetStatus(String.Join(" ", library.StartupIssues), true);
            Shown += delegate { input.Focus(); };
        }

        private Control CreateHeader()
        {
            var header = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 3, RowCount = 1 };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 252));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 116));
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            header.Controls.Add(Theme.Label(Text, Theme.Title, Theme.Ink), 0, 0);
            shortcut.Margin = new Padding(0, 0, 14, 0);
            shortcut.TextAlign = ContentAlignment.MiddleRight;
            header.Controls.Add(shortcut, 1, 0);
            Button setup = Theme.Button("浏览器右键", false);
            setup.Margin = new Padding(0, 10, 0, 12);
            setup.Click += delegate { using (var browser = new BrowserSetup()) browser.ShowDialog(this); };
            header.Controls.Add(setup, 2, 0);
            return header;
        }

        private Control CreateEditor()
        {
            var editor = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 16, 0),
                BackColor = Color.White, Padding = new Padding(20, 15, 20, 18), ColumnCount = 1, RowCount = 10 };
            editor.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (int height in new[] { 27, 35, 11, 27, 35, 13, 30 })
                editor.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            editor.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            editor.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            editor.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
            editor.Controls.Add(Theme.Label("图片素材", Theme.Heading, Theme.Ink), 0, 0);
            editor.Controls.Add(PickerRow(templates, "添加素材", AddTemplate), 0, 1);
            editor.Controls.Add(Theme.Label("字体", Theme.Heading, Theme.Ink), 0, 3);
            editor.Controls.Add(PickerRow(fonts, "添加字体", ImportFont), 0, 4);
            editor.Controls.Add(Theme.Label("气泡文字", Theme.Heading, Theme.Ink), 0, 6);

            input.AccessibleName = "气泡文字";
            input.Multiline = true;
            input.AcceptsReturn = true;
            input.Dock = DockStyle.Fill;
            input.Margin = Padding.Empty;
            input.ScrollBars = ScrollBars.Vertical;
            input.Font = new Font(Theme.Body.FontFamily, 13);
            input.BackColor = Theme.Background;
            input.BorderStyle = BorderStyle.FixedSingle;
            editor.Controls.Add(input, 0, 7);
            editor.Controls.Add(Theme.Label("Enter 换行   ·   Ctrl+Enter 生成", Theme.Body, Theme.Muted), 0, 8);
            editor.Controls.Add(generate, 0, 9);
            return editor;
        }

        private static Control PickerRow(ComboBox picker, string label, EventHandler action)
        {
            var row = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 3, RowCount = 1 };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 8));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
            row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var button = Theme.Button(label, false);
            button.Click += action;
            row.Controls.Add(picker, 0, 0);
            row.Controls.Add(button, 2, 0);
            return row;
        }

        private Control CreatePreview()
        {
            var card = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = Color.White,
                Padding = new Padding(16, 8, 16, 16), ColumnCount = 2, RowCount = 2 };
            card.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));
            card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, 37));
            card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            card.Controls.Add(Theme.Label("预览", Theme.Heading, Theme.Ink), 0, 0);
            card.Controls.Add(metrics, 1, 0);
            card.Controls.Add(preview, 0, 1);
            card.SetColumnSpan(preview, 2);
            preview.Margin = Padding.Empty;
            return card;
        }

        private void SchedulePreview(object sender, EventArgs e)
        {
            dirty = true;
            generate.Enabled = CanGenerate;
            timer.Stop();
            timer.Start();
        }

        private bool CanGenerate
        {
            get { return templates.SelectedItem != null && fonts.SelectedItem != null && !String.IsNullOrWhiteSpace(input.Text); }
        }

        private void RefreshPreview()
        {
            timer.Stop();
            dirty = false;
            var template = (Template)templates.SelectedItem;
            preview.Picture = null;
            if (result != null) { result.Dispose(); result = null; }
            generate.Enabled = false;
            metrics.Text = "";
            try
            {
                if (template != originalTemplate)
                {
                    if (original != null) original.Dispose();
                    original = null;
                    originalTemplate = null;
                    if (template != null) original = Library.OpenImage(template.ImagePath);
                    originalTemplate = template;
                }
                preview.Picture = original;
                if (template == null) SetStatus("请先添加一张图片素材。", false);
                else if (!CanGenerate) SetStatus("输入文字即可预览排版。", false);
                else
                {
                    result = BubbleRenderer.Render(template, (Typeface)fonts.SelectedItem, input.Text);
                    preview.Picture = result.Bitmap;
                    metrics.Text = String.Format("{0} 行  ·  {1} px", result.LineCount, result.FontSize);
                    SetStatus("生成后可在聊天窗口或画图中粘贴。", false);
                    generate.Enabled = true;
                }
            }
            catch (Exception error) { SetStatus(error.Message, true); }
        }

        private void GenerateAndCopy()
        {
            if (dirty) RefreshPreview();
            if (result == null) return;
            try
            {
                ImageClipboard.Copy(Handle, result.Bitmap);
                SetStatus("已复制图片。切换到目标窗口，按 Ctrl+V 粘贴。", false);
            }
            catch (Exception) { SetStatus("无法写入剪贴板，请稍后再点一次「生成并复制」。", true); }
        }

        private void SetStatus(string message, bool error)
        {
            status.Text = message;
            status.ForeColor = error ? Theme.Error : Theme.Muted;
        }

        private void AddTemplate(object sender, EventArgs e)
        {
            using (var picker = new OpenFileDialog { Title = "选择图片素材", Filter = "图片文件|*.png;*.jpg;*.jpeg;*.bmp" })
            {
                if (picker.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    using (Bitmap image = Library.OpenImage(picker.FileName))
                    using (var dialog = new TemplateDialog(image, System.IO.Path.GetFileNameWithoutExtension(picker.FileName)))
                    {
                        if (dialog.ShowDialog(this) != DialogResult.OK) return;
                        Template template = library.AddTemplate(dialog.TemplateName, image, dialog.Bubble, dialog.Ellipse);
                        templates.Items.Add(template);
                        templates.SelectedItem = template;
                    }
                }
                catch (Exception error) { ShowImportError("图片导入失败", error); }
            }
        }

        private void ImportFont(object sender, EventArgs e)
        {
            using (var picker = new OpenFileDialog { Title = "选择字体文件", Filter = "字体文件|*.ttf;*.ttc;*.otf" })
            {
                if (picker.ShowDialog(this) != DialogResult.OK) return;
                try { LoadFonts(library.AddFont(picker.FileName)); }
                catch (Exception error) { ShowImportError("字体导入失败", error); }
            }
        }

        private void LoadFonts(Typeface selected)
        {
            fonts.BeginUpdate();
            foreach (Typeface font in library.Fonts)
                if (!fonts.Items.Contains(font)) fonts.Items.Add(font);
            fonts.SelectedItem = selected;
            fonts.EndUpdate();
        }

        private void ShowImportError(string message, Exception error)
        {
            MessageBox.Show(this, message + "。\n" + error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private void SelectAllText(object sender, KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.A)
            {
                input.SelectAll();
                e.SuppressKeyPress = true;
            }
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.Enter))
            {
                GenerateAndCopy();
                return true;
            }
            return base.ProcessCmdKey(ref message, keyData);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            shortcut.Text = SelectionShortcut.Register(Handle)
                ? "Ctrl+Alt+E 替换选中文字"
                : "Ctrl+Alt+E 当前不可用";
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            SelectionShortcut.Unregister(Handle);
            base.OnHandleDestroyed(e);
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == SelectionShortcut.HotkeyMessage && message.WParam.ToInt32() == SelectionShortcut.HotkeyId)
            {
                selectionShortcut.Replace((Template)templates.SelectedItem, (Typeface)fonts.SelectedItem);
                return;
            }
            base.WndProc(ref message);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                timer.Dispose();
                preview.Picture = null;
                if (result != null) result.Dispose();
                if (original != null) original.Dispose();
                input.Font.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
