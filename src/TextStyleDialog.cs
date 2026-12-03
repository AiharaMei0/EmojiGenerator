using System;
using System.Drawing;
using System.Windows.Forms;

namespace EmojiGenerator
{
    internal sealed class TextStyleDialog : ModernForm
    {
        private readonly Label fillLabel = MakeLabel("文字颜色");
        private readonly Label outlineLabel = MakeLabel("描边颜色");
        private readonly Label fillRgb = MakeLabel("");
        private readonly Label outlineRgb = MakeLabel("");
        private readonly Panel fillSwatch = new Panel { BorderStyle = BorderStyle.FixedSingle };
        private readonly Panel outlineSwatch = new Panel { BorderStyle = BorderStyle.FixedSingle };
        private readonly RoundedButton pickFill = new RoundedButton("调色盘", ButtonVariant.Secondary);
        private readonly RoundedButton pickOutline = new RoundedButton("调色盘", ButtonVariant.Secondary);
        private readonly DividerLine divider = new DividerLine();
        private readonly CheckBox outlineEnabled = new CheckBox { Text = "启用文字描边", FlatStyle = FlatStyle.Flat };
        private readonly EditorialPanel footer = new EditorialPanel { BackColor = Theme.PaperFooter, BorderTop = true };
        private readonly RoundedButton cancel = new RoundedButton("取消", ButtonVariant.Secondary);
        private readonly RoundedButton apply = new RoundedButton("应用", ButtonVariant.Primary);

        internal TextStyle Style
        {
            get { return new TextStyle(fillSwatch.BackColor, outlineEnabled.Checked, outlineSwatch.BackColor); }
        }

        internal TextStyleDialog(TextStyle style)
        {
            Text = "颜色与描边";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = MaximizeBox = ShowIcon = ShowInTaskbar = false;
            pickFill.AccessibleName = "选择文字颜色";
            pickOutline.AccessibleName = "选择描边颜色";
            fillSwatch.BackColor = style.Fill;
            outlineSwatch.BackColor = style.Outline;
            outlineEnabled.ForeColor = Theme.Ink;
            outlineEnabled.FlatAppearance.BorderColor = Theme.BorderStrong;
            outlineEnabled.FlatAppearance.CheckedBackColor = Theme.AccentSoft;
            outlineEnabled.Checked = style.OutlineEnabled;
            pickFill.TabIndex = 0;
            outlineEnabled.TabIndex = 1;
            pickOutline.TabIndex = 2;
            footer.TabIndex = 3;
            cancel.TabIndex = 0;
            apply.TabIndex = 1;
            cancel.DialogResult = DialogResult.Cancel;
            apply.DialogResult = DialogResult.OK;
            AcceptButton = apply;
            CancelButton = cancel;

            footer.Controls.AddRange(new Control[] { cancel, apply });
            Controls.AddRange(new Control[] { fillLabel, fillSwatch, fillRgb, pickFill, divider,
                outlineEnabled, outlineLabel, outlineSwatch, outlineRgb, pickOutline, footer });
            pickFill.Click += delegate { PickColor(fillSwatch); };
            pickOutline.Click += delegate { PickColor(outlineSwatch); };
            outlineEnabled.CheckedChanged += delegate { UpdateColors(); };
            UpdateColors();
            ApplyScale();
            ConfigureLogicalBounds(424, 224, 388, 218);
            PerformSafeLayout();
        }

        private static Label MakeLabel(string text)
        {
            return new Label { Text = text, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Theme.Ink,
                BackColor = Color.Transparent, UseMnemonic = false };
        }

        private void PickColor(Panel swatch)
        {
            using (var dialog = new ColorDialog { Color = swatch.BackColor, FullOpen = true, SolidColorOnly = true })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                swatch.BackColor = dialog.Color;
                UpdateColors();
            }
        }

        private void UpdateColors()
        {
            fillRgb.Text = Rgb(fillSwatch.BackColor);
            outlineRgb.Text = Rgb(outlineSwatch.BackColor);
            pickOutline.Enabled = outlineEnabled.Checked;
            outlineLabel.ForeColor = outlineEnabled.Checked ? Theme.Ink : Theme.Muted;
        }

        private static string Rgb(Color color)
        {
            return String.Format("RGB {0}, {1}, {2}", color.R, color.G, color.B);
        }

        protected override void ApplyScale()
        {
            fillLabel.Font = outlineLabel.Font = Ui.Fonts.Label;
            fillRgb.Font = outlineRgb.Font = Ui.Fonts.Caption;
            fillRgb.ForeColor = outlineRgb.ForeColor = Theme.Muted;
            outlineEnabled.Font = Ui.Fonts.Body;
            foreach (RoundedButton button in new[] { pickFill, pickOutline, cancel, apply })
            {
                button.Font = Ui.Fonts.Caption;
                button.ScaleFactor = Ui.Factor;
            }
        }

        protected override void LayoutContent()
        {
            int pad = Ui.Px(18);
            LayoutColorRow(fillLabel, fillSwatch, fillRgb, pickFill, pad, Ui.Px(22));
            divider.Bounds = new Rectangle(pad, Ui.Px(72), Math.Max(1, ClientSize.Width - pad * 2), 1);
            outlineEnabled.Bounds = new Rectangle(pad, Ui.Px(82), Math.Max(1, ClientSize.Width - pad * 2), Ui.Px(30));
            LayoutColorRow(outlineLabel, outlineSwatch, outlineRgb, pickOutline, pad, Ui.Px(120));

            int height = Ui.Px(52);
            int buttonHeight = Ui.Px(32);
            int saveWidth = apply.MeasurePreferredWidth(Ui, 12, 76);
            int cancelWidth = cancel.MeasurePreferredWidth(Ui, 12, 76);
            footer.Bounds = new Rectangle(0, ClientSize.Height - height, ClientSize.Width, height);
            apply.Bounds = new Rectangle(footer.Width - pad - saveWidth, (height - buttonHeight) / 2, saveWidth, buttonHeight);
            cancel.Bounds = new Rectangle(apply.Left - Ui.Px(8) - cancelWidth, apply.Top, cancelWidth, buttonHeight);
        }

        private void LayoutColorRow(Label name, Panel swatch, Label rgb, RoundedButton picker, int pad, int y)
        {
            int height = Ui.Px(34);
            int chipSize = Ui.Px(23);
            int buttonWidth = picker.MeasurePreferredWidth(Ui, 10, 78);
            name.Bounds = new Rectangle(pad, y, Ui.Px(86), height);
            swatch.Bounds = new Rectangle(name.Right, y + (height - chipSize) / 2, chipSize, chipSize);
            picker.Bounds = new Rectangle(ClientSize.Width - pad - buttonWidth, y, buttonWidth, height);
            int rgbX = swatch.Right + Ui.Px(8);
            rgb.Bounds = new Rectangle(rgbX, y, Math.Max(1, picker.Left - rgbX - Ui.Px(8)), height);
        }
    }
}
