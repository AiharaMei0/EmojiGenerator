using System;
using System.Drawing;
using System.Windows.Forms;

namespace EmojiGenerator
{
    internal sealed class LibraryDialog : ModernForm
    {
        private const string DefaultHint = "拖动列表项可调整主窗口下拉顺序，重启后保留。";

        private readonly Library library;
        private readonly EditorialPanel hintBar = new EditorialPanel
        {
            BackColor = Theme.PaperFooter,
            BorderBottom = true,
            RuleColor = Theme.Divider
        };
        private readonly StatusStripBar hint = new StatusStripBar();

        private readonly Label imagesTitle = new Label();
        private readonly Label imagesCount = new Label();
        private readonly LibraryList images = new LibraryList("图片素材列表");
        private readonly RoundedListFrame imagesFrame;
        private readonly RoundedButton addImage = new RoundedButton("添加", ButtonVariant.Tonal);
        private readonly RoundedButton renameImage = new RoundedButton("重命名", ButtonVariant.Secondary);
        private readonly RoundedButton deleteImage = new RoundedButton("删除", ButtonVariant.Danger);

        private readonly DividerLine columnRule = new DividerLine { Vertical = true, LineColor = Theme.Divider };

        private readonly Label fontsTitle = new Label();
        private readonly Label fontsCount = new Label();
        private readonly LibraryList fonts = new LibraryList("字体列表");
        private readonly RoundedListFrame fontsFrame;
        private readonly RoundedButton addFont = new RoundedButton("添加", ButtonVariant.Tonal);
        private readonly RoundedButton renameFont = new RoundedButton("重命名", ButtonVariant.Secondary);
        private readonly RoundedButton deleteFont = new RoundedButton("删除", ButtonVariant.Danger);

        private readonly EditorialPanel footerBar = new EditorialPanel
        {
            BackColor = Theme.PaperFooter,
            BorderTop = true,
            RuleColor = Theme.Divider
        };
        private readonly RoundedButton closeButton = new RoundedButton("完成", ButtonVariant.Primary);

        internal Template SelectedTemplate { get { return images.SelectedItem as Template; } }
        internal Typeface SelectedFont { get { return fonts.SelectedItem as Typeface; } }

        internal LibraryDialog(Library library, Template selectedTemplate, Typeface selectedFont)
        {
            this.library = library;
            Text = "管理素材和字体";
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            ShowIcon = false;
            MinimizeBox = false;

            imagesFrame = new RoundedListFrame(images);
            fontsFrame = new RoundedListFrame(fonts);

            SetupLabel(imagesTitle, "图片素材", Theme.Ink, Theme.Paper, ContentAlignment.MiddleLeft);
            SetupLabel(imagesCount, "", Theme.Muted, Theme.Paper, ContentAlignment.MiddleRight);
            SetupLabel(fontsTitle, "字体", Theme.Ink, Theme.Paper, ContentAlignment.MiddleLeft);
            SetupLabel(fontsCount, "", Theme.Muted, Theme.Paper, ContentAlignment.MiddleRight);

            addImage.AccessibleName = "添加图片素材";
            renameImage.AccessibleName = "重命名图片素材";
            deleteImage.AccessibleName = "删除图片素材";
            addFont.AccessibleName = "添加字体";
            renameFont.AccessibleName = "重命名字体";
            deleteFont.AccessibleName = "删除字体";

            closeButton.DialogResult = DialogResult.OK;
            closeButton.AccessibleName = "完成";
            CancelButton = closeButton;

            hint.SetMessage(DefaultHint, StatusTone.Neutral);
            hintBar.Controls.Add(hint);
            footerBar.Controls.Add(closeButton);

            Controls.AddRange(new Control[]
            {
                hintBar,
                imagesTitle, imagesCount, imagesFrame, addImage, renameImage, deleteImage,
                columnRule,
                fontsTitle, fontsCount, fontsFrame, addFont, renameFont, deleteFont,
                footerBar
            });

            ApplyScale();
            ConfigureLogicalBounds(780, 510, 520, 300);
            PerformSafeLayout();

            addImage.Click += AddImage;
            addFont.Click += AddFont;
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
            UpdateCounts();
            UpdateActions();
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
            hint.Font = Ui.Fonts.Caption;
            hint.ScaleFactor = Ui.Factor;

            imagesTitle.Font = Ui.Fonts.Section;
            imagesCount.Font = Ui.Fonts.Caption;
            imagesFrame.ScaleFactor = Ui.Factor;
            images.ApplyMetrics(Ui);
            ApplyActionButtonScale(addImage);
            ApplyActionButtonScale(renameImage);
            ApplyActionButtonScale(deleteImage);

            fontsTitle.Font = Ui.Fonts.Section;
            fontsCount.Font = Ui.Fonts.Caption;
            fontsFrame.ScaleFactor = Ui.Factor;
            fonts.ApplyMetrics(Ui);
            ApplyActionButtonScale(addFont);
            ApplyActionButtonScale(renameFont);
            ApplyActionButtonScale(deleteFont);

            closeButton.Font = Ui.Fonts.ButtonPrimary;
            closeButton.ScaleFactor = Ui.Factor;
        }

        private void ApplyActionButtonScale(RoundedButton button)
        {
            button.Font = Ui.Fonts.Label;
            button.ScaleFactor = Ui.Factor;
        }

        protected override void LayoutContent()
        {
            int clientW = ClientSize.Width;
            int clientH = ClientSize.Height;
            if (clientW <= 0 || clientH <= 0) return;

            bool compactH = clientH < Ui.Px(380);
            int padX = Ui.Px(22);

            // Top paper hint band
            int hintBarH = Math.Max(Ui.LineHeight(Ui.Fonts.Caption, compactH ? 10 : 14), Ui.Px(compactH ? 30 : 36));
            hintBar.Bounds = new Rectangle(0, 0, clientW, hintBarH);
            hint.Bounds = new Rectangle(padX, 0, Math.Max(80, clientW - padX * 2), Math.Max(1, hintBarH - 1));

            // Bottom paper footer bar with primary Cinnabar close button
            int closeH = Math.Max(Ui.LineHeight(Ui.Fonts.ButtonPrimary, 14), Ui.Px(compactH ? 34 : 38));
            int footerPadY = Ui.Px(compactH ? 10 : 12);
            int footerH = closeH + footerPadY * 2 + 1;
            int footerY = Math.Max(hintBarH + 1, clientH - footerH);
            footerBar.Bounds = new Rectangle(0, footerY, clientW, clientH - footerY);
            int closeW = closeButton.MeasurePreferredWidth(Ui, 22, 108);
            closeButton.Bounds = new Rectangle(
                Math.Max(padX, clientW - padX - closeW),
                1 + Math.Max(0, (footerBar.Height - 1 - closeH) / 2),
                closeW,
                closeH);

            // Two-column archival catalog separated by a crisp vertical hairline
            int bodyTop = hintBar.Bottom + Ui.Px(compactH ? 12 : 18);
            int bodyBottom = footerBar.Top - Ui.Px(compactH ? 12 : 18);
            int bodyH = Math.Max(1, bodyBottom - bodyTop);

            int centerGap = Ui.Px(28);
            int totalInnerW = Math.Max(Ui.Px(260), clientW - padX * 2);
            int leftW = (totalInnerW - centerGap) / 2;
            int rightW = totalInnerW - centerGap - leftW;
            int leftX = padX;
            int rightX = leftX + leftW + centerGap;

            columnRule.Bounds = new Rectangle(leftX + leftW + centerGap / 2, bodyTop, 1, bodyH);

            LayoutColumn(new Rectangle(leftX, bodyTop, leftW, bodyH), imagesTitle, imagesCount, imagesFrame, addImage, renameImage, deleteImage);
            LayoutColumn(new Rectangle(rightX, bodyTop, rightW, bodyH), fontsTitle, fontsCount, fontsFrame, addFont, renameFont, deleteFont);
        }

        private void LayoutColumn(Rectangle inner, Label title, Label count, RoundedListFrame frame,
            RoundedButton addBtn, RoundedButton renameBtn, RoundedButton deleteBtn)
        {
            if (inner.Width <= 0 || inner.Height <= 0) return;

            int headH = Ui.LineHeight(Ui.Fonts.Section, 4);
            int countW = Math.Max(Ui.Px(46), Ui.Measure(count.Text, Ui.Fonts.Caption).Width + Ui.Px(6));
            count.Bounds = new Rectangle(inner.Right - countW, inner.Top, countW, headH);
            title.Bounds = new Rectangle(inner.Left, inner.Top, Math.Max(40, count.Left - inner.Left - Ui.Px(6)), headH);

            int btnH = Math.Max(Ui.LineHeight(Ui.Fonts.Label, 12), Ui.Px(34));
            int btnY = inner.Bottom - btnH;
            int btnGap = Ui.Px(8);
            int availBtnW = Math.Max(60, inner.Width - btnGap * 2);

            // Distribute widths based on measured labels so "重命名" never clips on narrow widths
            int prefAdd = addBtn.MeasurePreferredWidth(Ui, 10, 56);
            int prefRename = renameBtn.MeasurePreferredWidth(Ui, 10, 68);
            int prefDelete = deleteBtn.MeasurePreferredWidth(Ui, 10, 56);
            int prefSum = prefAdd + prefRename + prefDelete;
            int wAdd;
            int wRename;
            int wDelete;
            if (prefSum <= availBtnW)
            {
                int extra = availBtnW - prefSum;
                wAdd = prefAdd + extra / 3;
                wRename = prefRename + extra / 3;
                wDelete = availBtnW - wAdd - wRename;
            }
            else
            {
                wAdd = Math.Max(20, availBtnW * prefAdd / prefSum);
                wRename = Math.Max(20, availBtnW * prefRename / prefSum);
                wDelete = Math.Max(20, availBtnW - wAdd - wRename);
            }

            addBtn.Bounds = new Rectangle(inner.Left, btnY, wAdd, btnH);
            renameBtn.Bounds = new Rectangle(addBtn.Right + btnGap, btnY, wRename, btnH);
            deleteBtn.Bounds = new Rectangle(renameBtn.Right + btnGap, btnY, wDelete, btnH);

            int listTop = inner.Top + headH + Ui.Px(10);
            int listH = Math.Max(Ui.Px(36), btnY - Ui.Px(12) - listTop);
            frame.Bounds = new Rectangle(inner.Left, listTop, inner.Width, listH);
        }

        private void AddImage(object sender, EventArgs e)
        {
            Template selected = AssetImport.PickTemplate(this, library);
            if (selected != null)
            {
                images.Reload(library.Templates, selected);
                UpdateCounts();
                UpdateActions();
            }
        }

        private void AddFont(object sender, EventArgs e)
        {
            Typeface selected = AssetImport.PickFont(this, library);
            if (selected != null)
            {
                fonts.Reload(library.Fonts, selected);
                UpdateCounts();
                UpdateActions();
            }
        }

        private void UpdateCounts()
        {
            imagesCount.Text = String.Format("{0} 项", library.Templates.Count);
            fontsCount.Text = String.Format("{0} 项", library.Fonts.Count);
        }

        private void UpdateActions()
        {
            renameImage.Enabled = deleteImage.Enabled = SelectedTemplate != null && !SelectedTemplate.BuiltIn;
            renameFont.Enabled = deleteFont.Enabled = SelectedFont != null && !SelectedFont.BuiltIn;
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
                UpdateCounts();
                UpdateActions();
                hint.SetMessage(DefaultHint, StatusTone.Neutral);
                return true;
            }
            catch (Exception error)
            {
                hint.SetMessage(error.Message, StatusTone.Error);
                return false;
            }
        }
    }
}
