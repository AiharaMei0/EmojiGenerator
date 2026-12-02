using System;
using System.Drawing;
using System.Windows.Forms;

namespace EmojiGenerator
{
    internal sealed class RenameDialog : Form
    {
        private readonly TextBox name;
        internal string NewName { get { return name.Text.Trim(); } }

        internal RenameDialog(string previousName)
        {
            Text = "重命名";
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(370, 131);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = Theme.Background;
            Font = Theme.Body;

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(15, 9, 15, 12),
                ColumnCount = 4, RowCount = 3 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 8));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
            Label label = Theme.Label("新名称", Theme.Body, Theme.Ink);
            layout.Controls.Add(label, 0, 0);
            layout.SetColumnSpan(label, 4);
            name = new TextBox { AccessibleName = "新名称", Text = previousName, MaxLength = 80,
                Dock = DockStyle.Fill, Margin = Padding.Empty };
            layout.Controls.Add(name, 0, 1);
            layout.SetColumnSpan(name, 4);
            Button cancel = Theme.Button("取消", false);
            cancel.DialogResult = DialogResult.Cancel;
            layout.Controls.Add(cancel, 1, 2);
            Button save = Theme.Button("保存", true);
            save.DialogResult = DialogResult.OK;
            layout.Controls.Add(save, 3, 2);
            AcceptButton = save;
            CancelButton = cancel;
            name.TextChanged += delegate { save.Enabled = NewName.Length > 0; };
            Shown += delegate { name.Focus(); name.SelectAll(); };
            Controls.Add(layout);
        }
    }
}
