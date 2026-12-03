using System;
using System.Drawing;
using System.Windows.Forms;

namespace EmojiGenerator
{
    internal sealed class RenameDialog : ModernForm
    {
        private readonly Label label = new Label();
        private readonly RoundedTextBox name = new RoundedTextBox();
        private readonly EditorialPanel footerBar = new EditorialPanel
        {
            BackColor = Theme.PaperFooter,
            BorderTop = true,
            RuleColor = Theme.Divider
        };
        private readonly RoundedButton cancelButton = new RoundedButton("取消", ButtonVariant.Secondary);
        private readonly RoundedButton saveButton = new RoundedButton("保存", ButtonVariant.Primary);

        internal string NewName { get { return name.Text.Trim(); } }

        internal RenameDialog(string previousName)
        {
            Text = "重命名";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            ShowInTaskbar = false;
            ShowIcon = false;
            MaximizeBox = false;
            MinimizeBox = false;

            label.Text = "新名称";
            label.ForeColor = Theme.InkSecondary;
            label.BackColor = Theme.Paper;
            label.TextAlign = ContentAlignment.MiddleLeft;
            label.AutoSize = false;
            label.UseMnemonic = false;

            name.AccessibleName = "新名称";
            name.Text = previousName ?? "";
            name.MaxLength = 80;
            name.PlaceholderText = "请输入新名称";

            cancelButton.DialogResult = DialogResult.Cancel;
            cancelButton.AccessibleName = "取消";
            saveButton.DialogResult = DialogResult.OK;
            saveButton.AccessibleName = "保存";
            saveButton.Enabled = NewName.Length > 0;
            AcceptButton = saveButton;
            CancelButton = cancelButton;

            footerBar.Controls.AddRange(new Control[] { cancelButton, saveButton });
            Controls.AddRange(new Control[] { label, name, footerBar });

            ApplyScale();
            ConfigureLogicalBounds(430, 186, 360, 168);
            PerformSafeLayout();

            name.InputTextChanged += delegate { saveButton.Enabled = NewName.Length > 0; };
            Shown += delegate { name.FocusInput(); name.SelectAll(); };
        }

        protected override void ApplyScale()
        {
            label.Font = Ui.Fonts.Label;
            name.Font = Ui.Fonts.Body;
            name.ScaleFactor = Ui.Factor;
            cancelButton.Font = Ui.Fonts.Body;
            cancelButton.ScaleFactor = Ui.Factor;
            saveButton.Font = Ui.Fonts.ButtonPrimary;
            saveButton.ScaleFactor = Ui.Factor;
        }

        protected override void LayoutContent()
        {
            int clientW = ClientSize.Width;
            int clientH = ClientSize.Height;
            if (clientW <= 0 || clientH <= 0) return;

            int padX = Ui.Px(22);
            int btnH = Math.Max(Ui.LineHeight(Ui.Fonts.ButtonPrimary, 14), Ui.Px(36));
            int footerPadY = Ui.Px(12);
            int footerH = btnH + footerPadY * 2 + 1;
            int footerY = Math.Max(1, clientH - footerH);
            footerBar.Bounds = new Rectangle(0, footerY, clientW, clientH - footerY);

            int saveW = saveButton.MeasurePreferredWidth(Ui, 20, 94);
            int cancelW = cancelButton.MeasurePreferredWidth(Ui, 18, 86);
            int btnGap = Ui.Px(10);
            int btnY = 1 + Math.Max(0, (footerBar.Height - 1 - btnH) / 2);
            saveButton.Bounds = new Rectangle(Math.Max(padX, clientW - padX - saveW), btnY, saveW, btnH);
            cancelButton.Bounds = new Rectangle(Math.Max(padX, saveButton.Left - btnGap - cancelW), btnY, cancelW, btnH);

            int bodyH = Math.Max(1, footerBar.Top);
            int innerW = Math.Max(Ui.Px(180), clientW - padX * 2);
            int lblH = Ui.LineHeight(Ui.Fonts.Label, 2);
            int fieldH = Math.Max(Ui.LineHeight(Ui.Fonts.Body, 14), Ui.Px(36));
            int groupH = lblH + Ui.Px(6) + fieldH;
            int startY = Math.Max(Ui.Px(12), (bodyH - groupH) / 2);

            label.Bounds = new Rectangle(padX, startY, innerW, lblH);
            name.Bounds = new Rectangle(padX, label.Bottom + Ui.Px(6), innerW, fieldH);
        }
    }
}
