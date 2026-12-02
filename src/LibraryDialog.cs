using System;
using System.Drawing;
using System.Windows.Forms;

namespace EmojiGenerator
{
    internal sealed class LibraryDialog : Form
    {
        private readonly Library library;
        private readonly LibraryList images = new LibraryList("图片素材列表");
        private readonly LibraryList fonts = new LibraryList("字体列表");
        private readonly Button deleteImage = Theme.Button("删除选中", false);
        private readonly Button deleteFont = Theme.Button("删除选中", false);
        private readonly Button renameImage = Theme.Button("重命名", false);
        private readonly Button renameFont = Theme.Button("重命名", false);
        private readonly Button generate = Theme.Button("生成并复制", true);
        private readonly Label hint = Theme.Label("拖动列表项调整顺序。", Theme.Body, Theme.Muted);
        private readonly bool hasText;

        internal Template SelectedTemplate { get { return images.SelectedItem as Template; } }
        internal Typeface SelectedFont { get { return fonts.SelectedItem as Typeface; } }
        internal bool GenerateRequested { get; private set; }

        internal LibraryDialog(Library library, Template selectedTemplate, Typeface selectedFont, bool hasText)
        {
            this.library = library;
            this.hasText = hasText;
            Text = "管理素材和字体";
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(692, 446);
            MinimumSize = new Size(560, 350);
            ShowInTaskbar = false;
            MinimizeBox = false;
            BackColor = Theme.Background;
            Font = Theme.Body;

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(18, 12, 18, 15),
                ColumnCount = 3, RowCount = 3 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 14));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 33));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 53));
            layout.Controls.Add(hint, 0, 0);
            layout.SetColumnSpan(hint, 3);
            layout.Controls.Add(CreatePane("图片素材", images, "添加素材", renameImage, deleteImage, AddImage), 0, 1);
            layout.Controls.Add(CreatePane("字体", fonts, "添加字体", renameFont, deleteFont, AddFont), 2, 1);
            Control footer = CreateFooter();
            layout.Controls.Add(footer, 0, 2);
            layout.SetColumnSpan(footer, 3);
            Controls.Add(layout);

            images.SelectedIndexChanged += delegate { UpdateActions(); };
            fonts.SelectedIndexChanged += delegate { UpdateActions(); };
            images.MoveRequested += delegate(LibraryEntry item, int index)
            {
                Run(delegate
                {
                    var template = (Template)item;
                    library.MoveTemplate(template, index);
                    images.Reload(library.Templates, template);
                });
            };
            fonts.MoveRequested += delegate(LibraryEntry item, int index)
            {
                Run(delegate
                {
                    var font = (Typeface)item;
                    library.MoveFont(font, index);
                    fonts.Reload(library.Fonts, font);
                });
            };
            renameImage.Click += delegate
            {
                Template selected = SelectedTemplate;
                if (Rename(selected)) images.Reload(library.Templates, selected);
            };
            renameFont.Click += delegate
            {
                Typeface selected = SelectedFont;
                if (Rename(selected)) fonts.Reload(library.Fonts, selected);
            };
            deleteImage.Click += delegate
            {
                Run(delegate
                {
                    int index = images.SelectedIndex;
                    library.RemoveTemplate(SelectedTemplate);
                    images.Reload(library.Templates, null, index);
                });
            };
            deleteFont.Click += delegate
            {
                Run(delegate
                {
                    int index = fonts.SelectedIndex;
                    library.RemoveFont(SelectedFont);
                    fonts.Reload(library.Fonts, null, index);
                });
            };
            images.Reload(library.Templates, selectedTemplate);
            fonts.Reload(library.Fonts, selectedFont);
            UpdateActions();
        }

        private static Control CreatePane(string title, LibraryList list, string addLabel, Button rename, Button remove,
            EventHandler addAction)
        {
            var pane = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = Color.White,
                Padding = new Padding(12, 8, 12, 12), ColumnCount = 3, RowCount = 3 };
            for (int i = 0; i < 3; i++) pane.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));
            pane.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            pane.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            pane.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            var label = Theme.Label(title, Theme.Heading, Theme.Ink);
            pane.Controls.Add(label, 0, 0);
            pane.SetColumnSpan(label, 3);
            pane.Controls.Add(list, 0, 1);
            pane.SetColumnSpan(list, 3);
            Button add = Theme.Button(addLabel, false);
            add.Margin = new Padding(0, 8, 4, 0);
            add.Click += addAction;
            pane.Controls.Add(add, 0, 2);
            rename.Margin = new Padding(4, 8, 4, 0);
            pane.Controls.Add(rename, 1, 2);
            remove.Margin = new Padding(4, 8, 0, 0);
            pane.Controls.Add(remove, 2, 2);
            return pane;
        }

        private Control CreateFooter()
        {
            var row = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 11, 0, 0), ColumnCount = 4, RowCount = 1 };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 86));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 8));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 132));
            var note = Theme.Label(hasText ? "使用主窗口中的文字。" : "在主窗口输入文字后即可生成。", Theme.Body, Theme.Muted);
            row.Controls.Add(note, 0, 0);
            Button close = Theme.Button("完成", false);
            close.DialogResult = DialogResult.OK;
            row.Controls.Add(close, 1, 0);
            CancelButton = close;
            generate.Click += delegate
            {
                GenerateRequested = true;
                DialogResult = DialogResult.OK;
            };
            row.Controls.Add(generate, 3, 0);
            return row;
        }

        private void AddImage(object sender, EventArgs e)
        {
            Template selected = AssetImport.PickTemplate(this, library);
            if (selected != null) images.Reload(library.Templates, selected);
        }

        private void AddFont(object sender, EventArgs e)
        {
            Typeface selected = AssetImport.PickFont(this, library);
            if (selected != null) fonts.Reload(library.Fonts, selected);
        }

        private void UpdateActions()
        {
            renameImage.Enabled = deleteImage.Enabled = SelectedTemplate != null && !SelectedTemplate.BuiltIn;
            renameFont.Enabled = deleteFont.Enabled = SelectedFont != null && !SelectedFont.BuiltIn;
            generate.Enabled = hasText && SelectedTemplate != null && SelectedFont != null;
        }

        private bool Rename(LibraryEntry item)
        {
            if (item == null || item.BuiltIn) return false;
            using (var dialog = new RenameDialog(item.Name))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return false;
                return Run(delegate { library.Rename(item, dialog.NewName); });
            }
        }

        private bool Run(Action action)
        {
            try
            {
                action();
                hint.Text = "拖动列表项调整顺序。";
                hint.ForeColor = Theme.Muted;
                return true;
            }
            catch (Exception error)
            {
                hint.Text = error.Message;
                hint.ForeColor = Theme.Error;
                return false;
            }
        }
    }
}
