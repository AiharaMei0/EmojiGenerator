using System;
using System.Drawing;
using System.Windows.Forms;

namespace EmojiGenerator
{
    internal sealed class TemplateDialog : ModernForm
    {
        private static readonly Color MountErrorBg = Color.FromArgb(62, 37, 34);
        private static readonly Color MountErrorBorder = Color.FromArgb(142, 74, 65);
        private static readonly Color MountErrorText = Color.FromArgb(244, 206, 199);

        private readonly Bitmap sourceBitmap;

        private readonly EditorialPanel optionsBar = new EditorialPanel
        {
            BackColor = Theme.Paper,
            BorderBottom = true,
            RuleColor = Theme.MountSeam
        };
        private readonly Label nameLabel = new Label();
        private readonly RoundedTextBox name = new RoundedTextBox();
        private readonly Label shapeLabel = new Label();
        private readonly ModernComboBox shape = new ModernComboBox("气泡形状");

        private readonly EditorialPanel stagePane = new EditorialPanel { BackColor = Theme.MountBg };
        private readonly Label stageHeading = new Label();
        private readonly Label stageHint = new Label();
        private readonly PillBadge selectionBadge = new PillBadge();
        private readonly DividerLine stageRule = new DividerLine { LineColor = Theme.MountRule };
        private readonly ImageCanvas canvas;

        private readonly EditorialPanel footerBar = new EditorialPanel
        {
            BackColor = Theme.PaperFooter,
            BorderTop = true,
            RuleColor = Theme.Divider
        };
        private readonly RoundedButton cancelButton = new RoundedButton("取消", ButtonVariant.Secondary);
        private readonly RoundedButton saveButton = new RoundedButton("保存素材", ButtonVariant.Primary);

        internal string TemplateName { get { return name.Text.Trim(); } }
        internal RectangleF Bubble { get { return canvas.Selection; } }
        internal bool Ellipse { get { return shape.SelectedIndex == 0; } }

        internal TemplateDialog(Bitmap bitmap, string suggestedName)
        {
            sourceBitmap = bitmap;
            Text = "添加图片素材";
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = true;
            ShowInTaskbar = false;
            ShowIcon = false;

            SetupLabel(nameLabel, "素材名称", Theme.InkSecondary, Theme.Paper, ContentAlignment.MiddleLeft);
            name.AccessibleName = "素材名称";
            name.Text = suggestedName ?? "";
            name.MaxLength = 80;
            name.PlaceholderText = "输入素材显示名称";

            SetupLabel(shapeLabel, "气泡形状", Theme.InkSecondary, Theme.Paper, ContentAlignment.MiddleLeft);
            shape.Items.AddRange(new object[] { "椭圆", "矩形" });
            shape.SelectedIndex = 0;

            optionsBar.Controls.AddRange(new Control[] { nameLabel, name, shapeLabel, shape });

            SetupLabel(stageHeading, "框选气泡区域", Theme.MountInk, Theme.MountBg, ContentAlignment.MiddleLeft);
            SetupLabel(stageHint, "拖出选框，拖框内移动，拖边缘或四角调整大小", Theme.MountMuted, Theme.MountBg, ContentAlignment.MiddleLeft);
            selectionBadge.Text = "未框选";
            selectionBadge.FillColor = Theme.MountBadgeBg;
            selectionBadge.BorderColor = Theme.MountBadgeBorder;
            selectionBadge.ForeColor = Theme.MountMuted;

            canvas = new ImageCanvas
            {
                Picture = bitmap,
                SelectionEnabled = true,
                DarkMount = true,
                AccessibleName = "拖动选择气泡区域",
                Cursor = Cursors.Cross
            };

            stagePane.Controls.AddRange(new Control[] { stageHeading, stageHint, selectionBadge, stageRule, canvas });

            cancelButton.DialogResult = DialogResult.Cancel;
            cancelButton.AccessibleName = "取消";
            saveButton.DialogResult = DialogResult.OK;
            saveButton.AccessibleName = "保存素材";
            saveButton.Enabled = false;
            AcceptButton = saveButton;
            CancelButton = cancelButton;

            footerBar.Controls.AddRange(new Control[] { cancelButton, saveButton });

            Controls.AddRange(new Control[] { optionsBar, stagePane, footerBar });

            ApplyScale();
            ConfigureLogicalBounds(800, 650, 500, 310);
            PerformSafeLayout();

            EventHandler update = delegate { UpdateSelectionState(); };
            name.InputTextChanged += update;
            canvas.SelectionChanged += update;
            shape.SelectedIndexChanged += delegate { canvas.Ellipse = Ellipse; };
            UpdateSelectionState();
        }

        private static void SetupLabel(Label label, string text, Color color, Color backColor, ContentAlignment align)
        {
            label.Text = text;
            label.ForeColor = color;
            label.BackColor = backColor;
            label.TextAlign = align;
            label.AutoSize = false;
            label.AutoEllipsis = true;
            label.UseMnemonic = false;
        }

        protected override void ApplyScale()
        {
            nameLabel.Font = Ui.Fonts.Label;
            name.Font = Ui.Fonts.Body;
            name.ScaleFactor = Ui.Factor;
            shapeLabel.Font = Ui.Fonts.Label;
            shape.ApplyMetrics(Ui, 36);

            stageHeading.Font = Ui.Fonts.Section;
            stageHint.Font = Ui.Fonts.Caption;
            selectionBadge.Font = Ui.Fonts.Caption;
            selectionBadge.ScaleFactor = Ui.Factor;
            canvas.Font = Ui.Fonts.Body;
            canvas.ScaleFactor = Ui.Factor;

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

            bool compactH = clientH < Ui.Px(440);
            int padX = Ui.Px(22);

            // Top warm-paper options bar (wraps cleanly to 2 rows if window is very narrow)
            int optPadY = Ui.Px(compactH ? 10 : 14);
            int fieldH = Math.Max(shape.Height, Math.Max(Ui.LineHeight(Ui.Fonts.Body, 14), Ui.Px(36)));
            int nameLblW = Ui.Measure(nameLabel.Text, Ui.Fonts.Label).Width + Ui.Px(10);
            int shapeLblW = Ui.Measure(shapeLabel.Text, Ui.Fonts.Label).Width + Ui.Px(10);
            int shapeW = Math.Max(Ui.Px(116), Ui.Measure("椭圆", Ui.Fonts.Body).Width + Ui.Px(54));
            int availInnerW = Math.Max(120, clientW - padX * 2);
            bool twoRowOptions = (availInnerW - nameLblW - shapeLblW - shapeW - Ui.Px(20)) < Ui.Px(140);

            int optInnerH = twoRowOptions ? (fieldH * 2 + Ui.Px(10)) : fieldH;
            int optBarH = optInnerH + optPadY * 2 + 1;
            optionsBar.Bounds = new Rectangle(0, 0, clientW, optBarH);

            var optInner = new Rectangle(padX, optPadY, availInnerW, optInnerH);
            if (!twoRowOptions)
            {
                int rightStart = optInner.Right - shapeW - shapeLblW;
                shape.Bounds = new Rectangle(optInner.Right - shapeW, optInner.Top + (fieldH - shape.Height) / 2, shapeW, shape.Height);
                shapeLabel.Bounds = new Rectangle(rightStart, optInner.Top, shapeLblW, fieldH);
                nameLabel.Bounds = new Rectangle(optInner.Left, optInner.Top, nameLblW, fieldH);
                int nameX = nameLabel.Right;
                name.Bounds = new Rectangle(nameX, optInner.Top, Math.Max(Ui.Px(80), rightStart - Ui.Px(18) - nameX), fieldH);
            }
            else
            {
                int lblW = Math.Max(nameLblW, shapeLblW);
                nameLabel.Bounds = new Rectangle(optInner.Left, optInner.Top, lblW, fieldH);
                name.Bounds = new Rectangle(optInner.Left + lblW, optInner.Top, Math.Max(Ui.Px(80), optInner.Width - lblW), fieldH);
                int row2Y = optInner.Top + fieldH + Ui.Px(10);
                shapeLabel.Bounds = new Rectangle(optInner.Left, row2Y, lblW, fieldH);
                int clampedShapeW = Math.Min(shapeW, Math.Max(Ui.Px(100), optInner.Width - lblW));
                shape.Bounds = new Rectangle(optInner.Left + lblW, row2Y + (fieldH - shape.Height) / 2, clampedShapeW, shape.Height);
            }

            // Bottom paper footer bar
            int btnH = Math.Max(Ui.LineHeight(Ui.Fonts.ButtonPrimary, 14), Ui.Px(compactH ? 34 : 38));
            int footerPadY = Ui.Px(compactH ? 10 : 12);
            int footerH = btnH + footerPadY * 2 + 1;
            int footerY = Math.Max(optBarH + 1, clientH - footerH);
            footerBar.Bounds = new Rectangle(0, footerY, clientW, clientH - footerY);

            int saveW = saveButton.MeasurePreferredWidth(Ui, 20, 114);
            int cancelW = cancelButton.MeasurePreferredWidth(Ui, 18, 88);
            int btnGap = Ui.Px(10);
            int btnY = 1 + Math.Max(0, (footerBar.Height - 1 - btnH) / 2);
            saveButton.Bounds = new Rectangle(Math.Max(padX, clientW - padX - saveW), btnY, saveW, btnH);
            cancelButton.Bounds = new Rectangle(Math.Max(padX, saveButton.Left - btnGap - cancelW), btnY, cancelW, btnH);

            // Continuous deep olive-ink mounting stage (never overlaps footer)
            int stageTop = optionsBar.Bottom;
            int stageH = Math.Max(Ui.Px(60), footerBar.Top - stageTop);
            stagePane.Bounds = new Rectangle(0, stageTop, clientW, stageH);

            LayoutStagePane(compactH, padX);
        }

        private void LayoutStagePane(bool compactH, int padX)
        {
            int padTop = Ui.Px(compactH ? 10 : 14);
            int innerW = Math.Max(1, stagePane.Width - padX * 2);
            if (innerW <= 0 || stagePane.Height <= 0) return;

            int badgeH = Math.Max(Ui.Px(24), Ui.LineHeight(Ui.Fonts.Caption, 6));
            int headH = Math.Max(Ui.LineHeight(Ui.Fonts.Section, 2), badgeH);
            // Reserve room for the pixel count so the canvas stays in place during a drag.
            string fullImageSize = String.Format("{0} × {1} px", sourceBitmap.Width, sourceBitmap.Height);
            int badgeW = Math.Min(Ui.Measure(fullImageSize, Ui.Fonts.Caption).Width + Ui.Px(40), innerW / 2);
            selectionBadge.Bounds = new Rectangle(
                stagePane.Width - padX - badgeW,
                padTop + (headH - badgeH) / 2,
                badgeW,
                badgeH);

            int headingW = Math.Min(Ui.Measure(stageHeading.Text, Ui.Fonts.Section).Width + Ui.Px(4),
                Math.Max(60, selectionBadge.Left - padX - Ui.Px(8)));
            stageHeading.Bounds = new Rectangle(padX, padTop, headingW, headH);

            int hintLeft = stageHeading.Right + Ui.Px(12);
            int hintAvailW = selectionBadge.Left - hintLeft - Ui.Px(10);
            int hintFullW = Ui.Measure(stageHint.Text, Ui.Fonts.Caption).Width + Ui.Px(4);
            int ruleY;
            if (hintAvailW >= hintFullW)
            {
                stageHint.Bounds = new Rectangle(hintLeft, padTop, hintAvailW, headH);
                stageHint.Visible = true;
                ruleY = padTop + headH + Ui.Px(compactH ? 8 : 10);
            }
            else
            {
                int hintH = Ui.LineHeight(Ui.Fonts.Caption, 2);
                stageHint.Bounds = new Rectangle(padX, padTop + headH + Ui.Px(4), innerW, hintH);
                stageHint.Visible = true;
                ruleY = stageHint.Bottom + Ui.Px(compactH ? 6 : 8);
            }

            stageRule.Bounds = new Rectangle(padX, ruleY, innerW, 1);

            int canvasTop = ruleY + 1;
            canvas.Bounds = new Rectangle(0, canvasTop, stagePane.Width, Math.Max(Ui.Px(40), stagePane.Height - canvasTop));
        }

        private void UpdateSelectionState()
        {
            int pxW = (int)Math.Round(Bubble.Width * sourceBitmap.Width);
            int pxH = (int)Math.Round(Bubble.Height * sourceBitmap.Height);
            bool validArea = Bubble.Width * sourceBitmap.Width >= 12f && Bubble.Height * sourceBitmap.Height >= 12f;

            if (Bubble.IsEmpty || (pxW <= 0 && pxH <= 0))
            {
                selectionBadge.Text = "未框选";
                selectionBadge.FillColor = Theme.MountBadgeBg;
                selectionBadge.BorderColor = Theme.MountBadgeBorder;
                selectionBadge.ForeColor = Theme.MountMuted;
                selectionBadge.DotColor = Color.Empty;
            }
            else if (validArea)
            {
                selectionBadge.Text = String.Format("{0} × {1} px", pxW, pxH);
                selectionBadge.FillColor = Theme.MountBadgeBg;
                selectionBadge.BorderColor = Theme.MountBadgeBorder;
                selectionBadge.ForeColor = Theme.MountBadgeText;
                selectionBadge.DotColor = Theme.Accent;
            }
            else
            {
                selectionBadge.Text = "区域过小";
                selectionBadge.FillColor = MountErrorBg;
                selectionBadge.BorderColor = MountErrorBorder;
                selectionBadge.ForeColor = MountErrorText;
                selectionBadge.DotColor = Color.Empty;
            }

            saveButton.Enabled = TemplateName.Length > 0 && validArea;
        }
    }
}
