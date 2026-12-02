using System;
using System.Drawing;
using System.Windows.Forms;

namespace EmojiGenerator
{
    internal sealed class TemplateDialog : Form
    {
        private readonly ImageCanvas canvas;
        private readonly TextBox name;
        private readonly ComboBox shape;

        internal string TemplateName { get { return name.Text.Trim(); } }
        internal RectangleF Bubble { get { return canvas.Selection; } }
        internal bool Ellipse { get { return shape.SelectedIndex == 0; } }

        internal TemplateDialog(Bitmap bitmap, string suggestedName)
        {
            Text = "添加图片素材";
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(730, 650);
            MinimumSize = new Size(490, 400);
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            Font = Theme.Body;
            BackColor = Theme.Background;

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16, 10, 16, 13),
                ColumnCount = 4, RowCount = 4 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 126));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 47));
            layout.Controls.Add(Theme.Label("素材名称", Theme.Body, Theme.Ink), 0, 0);
            name = new TextBox { AccessibleName = "素材名称", Text = suggestedName, MaxLength = 80, Dock = DockStyle.Fill,
                Margin = new Padding(0, 6, 8, 0) };
            layout.Controls.Add(name, 1, 0);
            layout.Controls.Add(Theme.Label("气泡形状", Theme.Body, Theme.Ink), 2, 0);
            shape = Theme.Picker("气泡形状");
            shape.Margin = new Padding(0, 6, 0, 0);
            shape.Items.AddRange(new object[] { "椭圆", "矩形" });
            shape.SelectedIndex = 0;
            layout.Controls.Add(shape, 3, 0);
            var hint = Theme.Label("拖框圈住气泡内部，给边线留一点空隙。", Theme.Body, Theme.Muted);
            layout.Controls.Add(hint, 0, 1);
            layout.SetColumnSpan(hint, 4);
            canvas = new ImageCanvas { Picture = bitmap, SelectionEnabled = true, AccessibleName = "拖动选择气泡区域",
                Margin = Padding.Empty, Cursor = Cursors.Cross };
            layout.Controls.Add(canvas, 0, 2);
            layout.SetColumnSpan(canvas, 4);

            Button cancel = Theme.Button("取消", false);
            cancel.DialogResult = DialogResult.Cancel;
            cancel.Margin = new Padding(0, 9, 8, 0);
            Button save = Theme.Button("保存素材", true);
            save.DialogResult = DialogResult.OK;
            save.Margin = new Padding(0, 9, 0, 0);
            save.Enabled = false;
            layout.Controls.Add(cancel, 2, 3);
            layout.Controls.Add(save, 3, 3);
            AcceptButton = save;
            CancelButton = cancel;
            Controls.Add(layout);

            EventHandler update = delegate
            {
                save.Enabled = TemplateName.Length > 0 && Bubble.Width * bitmap.Width >= 12 &&
                    Bubble.Height * bitmap.Height >= 12;
            };
            name.TextChanged += update;
            canvas.SelectionChanged += update;
            shape.SelectedIndexChanged += delegate { canvas.Ellipse = Ellipse; };
        }
    }
}
