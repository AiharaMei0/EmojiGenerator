using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace EmojiGenerator
{
    internal sealed class MainForm : ModernForm
    {
        private readonly Library library;
        private readonly SelectionShortcut selectionShortcut;
        private readonly HotkeyRegistration hotkeys;
        private readonly Timer timer = new Timer { Interval = 180 };

        // Left warm-paper editing folio
        private readonly EditorialPanel editorPane = new EditorialPanel
        {
            BackColor = Theme.Paper,
            BorderRight = true,
            RuleColor = Theme.MountSeam
        };
        private readonly BrandSeal brandSeal = new BrandSeal();
        private readonly Label titleLabel = new Label();
        private readonly DividerLine mastheadRule = new DividerLine { LineColor = Theme.Divider };
        private readonly Panel editorViewport = new Panel();
        private readonly Label assetsHeading = new Label();
        private readonly RoundedButton manageButton = new RoundedButton("管理素材和字体", ButtonVariant.Tonal);
        private readonly Label templateLabel = new Label();
        private readonly ModernComboBox templates = new ModernComboBox("图片素材");
        private readonly Label fontLabel = new Label();
        private readonly ModernComboBox fonts = new ModernComboBox("字体");
        private readonly DividerLine divider = new DividerLine { LineColor = Theme.Divider };
        private readonly Label textHeading = new Label();
        private readonly RoundedButton textStyleButton = new RoundedButton("颜色与描边", ButtonVariant.Tonal);
        private readonly RoundedTextBox input = new RoundedTextBox();
        private readonly Label keysHint = new Label();
        private readonly RoundedButton generate = new RoundedButton("生成并复制", ButtonVariant.Primary);

        // Right continuous deep olive-ink mounting surface
        private readonly EditorialPanel previewPane = new EditorialPanel { BackColor = Theme.MountBg };
        private readonly Label previewHeading = new Label();
        private readonly PillBadge metricsBadge = new PillBadge();
        private readonly DividerLine mountRule = new DividerLine { LineColor = Theme.MountRule };
        private readonly ImageCanvas preview = new ImageCanvas { AccessibleName = "表情包预览", DarkMount = true };
        private readonly ContextMenuStrip previewMenu;
        private readonly ToolStripMenuItem previewCopyItem;

        // Grounded bottom paper footer bar
        private readonly EditorialPanel footerBar = new EditorialPanel
        {
            BackColor = Theme.PaperFooter,
            BorderTop = true,
            RuleColor = Theme.Divider
        };
        private readonly StatusStripBar status = new StatusStripBar();
        private readonly PillBadge shortcutBadge = new PillBadge();
        private readonly RoundedButton shortcutSettings = new RoundedButton("设置快捷键", ButtonVariant.Tonal);

        private RenderedImage result;
        private Bitmap original;
        private Template originalTemplate;
        private Icon appIcon;
        private bool dirty = true;
        private ShortcutDialog shortcutDialog;
        private TextStyle textStyle;

        internal MainForm(Library library)
        {
            this.library = library;
            textStyle = TextStyle.Load(library.UserDirectory);
            hotkeys = new HotkeyRegistration(library.UserDirectory);
            selectionShortcut = new SelectionShortcut(this, SetShortcutStatus);

            Text = "表情包生成器";
            StartPosition = FormStartPosition.CenterScreen;
            appIcon = PaintHelper.CreateAppIcon();
            Icon = appIcon;

            SetupLabel(titleLabel, "表情包生成器", Theme.Ink, Theme.Paper, ContentAlignment.MiddleLeft);

            editorViewport.BackColor = Theme.Paper;
            editorViewport.Margin = Padding.Empty;
            editorViewport.Padding = Padding.Empty;

            SetupLabel(assetsHeading, "素材与字体", Theme.Ink, Theme.Paper, ContentAlignment.MiddleLeft);
            manageButton.AccessibleName = "管理素材和字体";
            manageButton.Click += ManageLibrary;

            SetupLabel(templateLabel, "图片素材", Theme.InkSecondary, Theme.Paper, ContentAlignment.MiddleLeft);
            SetupLabel(fontLabel, "字体", Theme.InkSecondary, Theme.Paper, ContentAlignment.MiddleLeft);
            SetupLabel(textHeading, "气泡文字", Theme.Ink, Theme.Paper, ContentAlignment.MiddleLeft);
            textStyleButton.AccessibleName = "文字颜色与描边";
            textStyleButton.Click += OpenTextStyle;

            input.AccessibleName = "气泡文字";
            input.Multiline = true;
            input.AcceptsReturn = true;
            input.ScrollBars = ScrollBars.Vertical;
            input.PlaceholderText = "输入要放进气泡的文字…";

            SetupLabel(keysHint, "Enter 换行 · Ctrl+Enter 生成", Theme.Muted, Theme.Paper, ContentAlignment.MiddleLeft);
            generate.AccessibleName = "生成并复制";

            SetupLabel(previewHeading, "预览", Theme.MountInk, Theme.MountBg, ContentAlignment.MiddleLeft);
            metricsBadge.FillColor = Theme.MountBadgeBg;
            metricsBadge.BorderColor = Theme.MountBadgeBorder;
            metricsBadge.ForeColor = Theme.MountBadgeText;
            metricsBadge.Visible = false;

            previewMenu = EditorialMenuRenderer.CreateContextMenu();
            previewCopyItem = new ToolStripMenuItem("复制图片", null, delegate { GenerateAndCopy(); })
            {
                ShortcutKeyDisplayString = "Ctrl+Enter"
            };
            previewMenu.Items.Add(previewCopyItem);
            previewMenu.Opening += delegate
            {
                if (dirty) RefreshPreview();
                previewCopyItem.Enabled = result != null;
            };
            preview.ContextMenuStrip = previewMenu;

            shortcutBadge.Borderless = true;
            shortcutBadge.ForeColor = Theme.InkSecondary;
            shortcutBadge.DotColor = Theme.SuccessDot;
            shortcutBadge.Cursor = Cursors.Hand;
            shortcutBadge.Click += OpenShortcutSettings;
            shortcutSettings.AccessibleName = "设置快捷键";
            shortcutSettings.Click += OpenShortcutSettings;

            editorViewport.Controls.AddRange(new Control[]
            {
                assetsHeading, manageButton,
                templateLabel, templates,
                fontLabel, fonts,
                divider,
                textHeading, textStyleButton, input, keysHint, generate
            });

            editorPane.Controls.AddRange(new Control[]
            {
                brandSeal, titleLabel, mastheadRule, editorViewport
            });

            previewPane.Controls.AddRange(new Control[]
            {
                previewHeading, metricsBadge, mountRule, preview
            });

            footerBar.Controls.AddRange(new Control[]
            {
                status, shortcutBadge, shortcutSettings
            });

            Controls.AddRange(new Control[]
            {
                editorPane, previewPane, footerBar
            });

            ApplyScale();
            ConfigureLogicalBounds(1060, 670, 620, 320);
            PerformSafeLayout();

            LoadPickers(null, null);
            templates.SelectedIndexChanged += SchedulePreview;
            fonts.SelectedIndexChanged += SchedulePreview;
            input.InputTextChanged += SchedulePreview;
            input.InputKeyDown += SelectAllText;
            generate.Click += delegate { GenerateAndCopy(); };
            timer.Tick += delegate { RefreshPreview(); };

            RefreshPreview();
            if (library.StartupIssues.Count > 0)
            {
                SetStatus(String.Join(" ", library.StartupIssues), StatusTone.Error);
            }
            Shown += delegate { input.FocusInput(); };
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
            titleLabel.Font = Ui.Fonts.Title;
            shortcutBadge.Font = Ui.Fonts.Caption;
            shortcutBadge.ScaleFactor = Ui.Factor;
            shortcutSettings.Font = Ui.Fonts.Caption;
            shortcutSettings.ScaleFactor = Ui.Factor;

            assetsHeading.Font = Ui.Fonts.Section;
            manageButton.Font = Ui.Fonts.Caption;
            manageButton.ScaleFactor = Ui.Factor;
            templateLabel.Font = Ui.Fonts.Label;
            templates.ApplyMetrics(Ui, 36);
            fontLabel.Font = Ui.Fonts.Label;
            fonts.ApplyMetrics(Ui, 36);
            textHeading.Font = Ui.Fonts.Section;
            textStyleButton.Font = Ui.Fonts.Caption;
            textStyleButton.ScaleFactor = Ui.Factor;
            input.Font = Ui.Fonts.Editor;
            input.ScaleFactor = Ui.Factor;
            keysHint.Font = Ui.Fonts.Caption;
            generate.Font = Ui.Fonts.ButtonPrimary;
            generate.ScaleFactor = Ui.Factor;

            previewHeading.Font = Ui.Fonts.Section;
            metricsBadge.Font = Ui.Fonts.Caption;
            metricsBadge.ScaleFactor = Ui.Factor;
            preview.Font = Ui.Fonts.Body;
            preview.ScaleFactor = Ui.Factor;
            previewMenu.Font = Ui.Fonts.Body;

            status.Font = Ui.Fonts.Caption;
            status.ScaleFactor = Ui.Factor;
        }

        protected override void LayoutContent()
        {
            int clientW = ClientSize.Width;
            int clientH = ClientSize.Height;
            if (clientW <= 0 || clientH <= 0) return;

            bool compactH = clientH < Ui.Px(540);
            bool tightH = clientH < Ui.Px(430);

            // Grounded slim paper footer bar (always visible, never overlapped)
            int footerH = Math.Max(Ui.LineHeight(Ui.Fonts.Caption, tightH ? 8 : 12), Ui.Px(tightH ? 28 : 34));
            int workspaceH = Math.Max(1, clientH - footerH);
            footerBar.Bounds = new Rectangle(0, workspaceH, clientW, footerH);
            LayoutFooter(tightH);

            // Asymmetric split: warm bone-white editing folio (left) + larger deep olive-ink mount (right)
            int editorPadX = Ui.Px(tightH ? 16 : 24);
            int managePrefW = manageButton.MeasurePreferredWidth(Ui, 11, 96);
            int sectionTitleW = Ui.Measure(assetsHeading.Text, Ui.Fonts.Section).Width;
            int minEditorInnerW = Math.Max(Ui.Px(244), sectionTitleW + managePrefW + Ui.Px(12));
            int minEditorW = minEditorInnerW + editorPadX * 2 + 1;
            int maxEditorW = Ui.Px(408);
            int desiredEditorW = (int)Math.Round(clientW * (tightH ? 0.41f : 0.355f));
            int editorW = Math.Max(minEditorW, Math.Min(maxEditorW, desiredEditorW));
            int minPreviewW = Ui.Px(260);
            if (clientW - editorW < minPreviewW)
            {
                editorW = Math.Max(Ui.Px(232), clientW - minPreviewW);
            }

            editorPane.Bounds = new Rectangle(0, 0, editorW, workspaceH);
            previewPane.Bounds = new Rectangle(editorW, 0, Math.Max(Ui.Px(160), clientW - editorW), workspaceH);

            // Shared editorial header baseline across both paper folio and dark mount
            int headerPadTop = Ui.Px(tightH ? 10 : (compactH ? 14 : 18));
            int titleH = Ui.LineHeight(Ui.Fonts.Title, tightH ? 2 : 4);
            int headerGapBelow = Ui.Px(tightH ? 8 : (compactH ? 10 : 14));
            int ruleY = headerPadTop + titleH + headerGapBelow;

            LayoutEditorFolio(compactH, tightH, editorPadX, headerPadTop, titleH, ruleY, managePrefW);
            LayoutPreviewMount(compactH, tightH, headerPadTop, titleH, ruleY);
        }

        private void LayoutFooter(bool tightH)
        {
            int padX = Ui.Px(tightH ? 16 : 24);
            int availW = Math.Max(60, footerBar.Width - padX * 2);
            int innerH = Math.Max(1, footerBar.Height - 1);

            Size badgeSize = shortcutBadge.MeasurePreferredSize(Ui);
            int buttonW = shortcutSettings.MeasurePreferredWidth(Ui, 10, 80);
            int buttonH = Math.Min(innerH, Math.Max(Ui.LineHeight(Ui.Fonts.Caption, 6), Ui.Px(25)));
            shortcutSettings.Bounds = new Rectangle(footerBar.Width - padX - buttonW,
                1 + (innerH - buttonH) / 2, buttonW, buttonH);
            int maxBadgeW = Math.Max(Ui.Px(100), (availW - buttonW) / 2);
            int badgeW = Math.Min(badgeSize.Width, maxBadgeW);
            int badgeH = Math.Min(innerH, badgeSize.Height);

            shortcutBadge.Bounds = new Rectangle(
                shortcutSettings.Left - Ui.Px(6) - badgeW,
                1 + (innerH - badgeH) / 2,
                badgeW,
                badgeH);

            int statusW = Math.Max(60, shortcutBadge.Left - padX - Ui.Px(12));
            status.Bounds = new Rectangle(padX, 1, statusW, innerH);
        }

        private void LayoutEditorFolio(bool compactH, bool tightH, int padX, int headerTop, int titleH, int ruleY, int managePrefW)
        {
            int innerW = Math.Max(1, editorPane.Width - padX * 2 - 1);
            int sealSize = Ui.Px(tightH ? 17 : 20);
            int sealGap = Ui.Px(tightH ? 8 : 10);

            brandSeal.Bounds = new Rectangle(padX, headerTop + (titleH - sealSize) / 2, sealSize, sealSize);
            titleLabel.Bounds = new Rectangle(
                brandSeal.Right + sealGap,
                headerTop,
                Math.Max(40, innerW - sealSize - sealGap),
                titleH);
            mastheadRule.Bounds = new Rectangle(padX, ruleY, innerW, 1);

            int bodyTop = ruleY + 1 + Ui.Px(tightH ? 8 : (compactH ? 12 : 16));
            int padBottom = Ui.Px(tightH ? 10 : (compactH ? 14 : 20));
            int viewH = Math.Max(0, editorPane.Height - bodyTop - padBottom);
            if (innerW <= 0 || viewH <= 0) return;

            editorViewport.Bounds = new Rectangle(padX, bodyTop, innerW, viewH);
            int viewW = innerW;

            int manageH = Math.Max(Ui.LineHeight(Ui.Fonts.Caption, tightH ? 8 : 10), Ui.Px(tightH ? 28 : 30));
            int sectionH = Math.Max(Ui.LineHeight(Ui.Fonts.Section, 2), manageH);
            int fieldLabelH = Ui.LineHeight(Ui.Fonts.Label, 2);
            int pickerH = Math.Max(templates.Height, fonts.Height);
            int styleButtonH = Math.Max(Ui.LineHeight(Ui.Fonts.Caption, 8), Ui.Px(tightH ? 27 : 30));
            int textHeadH = Math.Max(Ui.LineHeight(Ui.Fonts.Section, 2), styleButtonH);
            int hintH = Ui.LineHeight(Ui.Fonts.Caption, 2);
            int ctaH = Math.Max(Ui.LineHeight(Ui.Fonts.ButtonPrimary, tightH ? 12 : 16), Ui.Px(tightH ? 38 : (compactH ? 40 : 44)));
            int minInputH = Math.Max(Ui.Px(58), Ui.LineHeight(Ui.Fonts.Editor, 34));
            int dividerH = Math.Max(1, Ui.Px(1));

            // Spacing for normal stacked editorial layout
            int sAfterHead = Ui.Px(compactH ? 8 : 12);
            int sLabelGap = Ui.Px(4);
            int sBetweenPickers = Ui.Px(compactH ? 8 : 12);
            int sDivGap = Ui.Px(compactH ? 10 : 15);
            int sAfterTextHead = Ui.Px(compactH ? 6 : 9);
            int sAfterInput = Ui.Px(compactH ? 6 : 8);
            int sBeforeCta = Ui.Px(compactH ? 8 : 12);

            int stackedFixedH = sectionH + sAfterHead
                + fieldLabelH + sLabelGap + pickerH + sBetweenPickers
                + fieldLabelH + sLabelGap + pickerH + sDivGap
                + dividerH + sDivGap
                + textHeadH + sAfterTextHead
                + sAfterInput + hintH + sBeforeCta + ctaH;

            bool useStacked = viewH >= stackedFixedH + minInputH;

            // Compact side-by-side picker metrics for short heights
            int pickerGap = Ui.Px(10);
            bool canSideBySide = (viewW - pickerGap) / 2 >= Ui.Px(104);
            bool useSideBySide = !useStacked && canSideBySide;

            int cAfterHead = Ui.Px(6);
            int cLabelGap = Ui.Px(3);
            int cAfterPickers = Ui.Px(8);
            int cAfterTextHead = Ui.Px(4);
            int cAfterInput = Ui.Px(5);
            int cBeforeCta = Ui.Px(6);

            int requiredFixedH;
            if (useStacked)
            {
                requiredFixedH = stackedFixedH;
            }
            else if (useSideBySide)
            {
                requiredFixedH = sectionH + cAfterHead
                    + fieldLabelH + cLabelGap + pickerH + cAfterPickers
                    + textHeadH + cAfterTextHead
                    + cAfterInput + hintH + cBeforeCta + ctaH;
            }
            else
            {
                requiredFixedH = sectionH + cAfterHead
                    + fieldLabelH + cLabelGap + pickerH + Ui.Px(6)
                    + fieldLabelH + cLabelGap + pickerH + cAfterPickers
                    + textHeadH + cAfterTextHead
                    + cAfterInput + hintH + cBeforeCta + ctaH;
            }

            bool needsScroll = viewH < requiredFixedH + minInputH;
            int contentW = viewW;
            if (needsScroll)
            {
                contentW = Math.Max(Ui.Px(160), viewW - SystemInformation.VerticalScrollBarWidth - Ui.Px(4));
                if (useSideBySide && (contentW - pickerGap) / 2 < Ui.Px(104))
                {
                    useSideBySide = false;
                    requiredFixedH = sectionH + cAfterHead
                        + fieldLabelH + cLabelGap + pickerH + Ui.Px(6)
                        + fieldLabelH + cLabelGap + pickerH + cAfterPickers
                        + textHeadH + cAfterTextHead
                        + cAfterInput + hintH + cBeforeCta + ctaH;
                }
            }

            int savedScroll = needsScroll && editorViewport.AutoScroll ? -editorViewport.AutoScrollPosition.Y : 0;
            if (editorViewport.AutoScroll)
            {
                editorViewport.AutoScrollPosition = Point.Empty;
            }
            if (!needsScroll)
            {
                editorViewport.AutoScrollMinSize = Size.Empty;
                editorViewport.AutoScroll = false;
            }

            editorViewport.SuspendLayout();
            int totalContentH;
            try
            {
                int y = 0;
                int x = 0;
                int w = contentW;

                // Section 1 header: 素材与字体 + 管理素材和字体 button
                int manageW = Math.Min(managePrefW, Math.Max(Ui.Px(88), w - Ui.Px(76)));
                manageButton.Bounds = new Rectangle(x + w - manageW, y + (sectionH - manageH) / 2, manageW, manageH);
                assetsHeading.Bounds = new Rectangle(x, y, Math.Max(40, manageButton.Left - x - Ui.Px(8)), sectionH);
                y += sectionH + (useStacked ? sAfterHead : cAfterHead);

                if (useSideBySide)
                {
                    int leftColW = (w - pickerGap) / 2;
                    int rightColW = w - pickerGap - leftColW;
                    int rightColX = x + leftColW + pickerGap;

                    templateLabel.Bounds = new Rectangle(x, y, leftColW, fieldLabelH);
                    fontLabel.Bounds = new Rectangle(rightColX, y, rightColW, fieldLabelH);
                    y += fieldLabelH + cLabelGap;

                    templates.Bounds = new Rectangle(x, y, leftColW, templates.Height);
                    fonts.Bounds = new Rectangle(rightColX, y, rightColW, fonts.Height);
                    y += pickerH + cAfterPickers;

                    divider.Visible = false;
                }
                else
                {
                    int lblGap = useStacked ? sLabelGap : cLabelGap;
                    int betweenGap = useStacked ? sBetweenPickers : Ui.Px(6);

                    templateLabel.Bounds = new Rectangle(x, y, w, fieldLabelH);
                    y += fieldLabelH + lblGap;

                    templates.Bounds = new Rectangle(x, y, w, templates.Height);
                    y += templates.Height + betweenGap;

                    fontLabel.Bounds = new Rectangle(x, y, w, fieldLabelH);
                    y += fieldLabelH + lblGap;

                    fonts.Bounds = new Rectangle(x, y, w, fonts.Height);
                    y += fonts.Height + (useStacked ? sDivGap : cAfterPickers);

                    if (useStacked)
                    {
                        divider.Visible = true;
                        divider.Bounds = new Rectangle(x, y, w, dividerH);
                        y += dividerH + sDivGap;
                    }
                    else
                    {
                        divider.Visible = false;
                    }
                }

                // Bubble text heading
                int styleButtonW = textStyleButton.MeasurePreferredWidth(Ui, 11, 86);
                textStyleButton.Bounds = new Rectangle(x + w - styleButtonW, y + (textHeadH - styleButtonH) / 2,
                    styleButtonW, styleButtonH);
                textHeading.Bounds = new Rectangle(x, y, Math.Max(1, w - styleButtonW - Ui.Px(8)), textHeadH);
                y += textHeadH + (useStacked ? sAfterTextHead : cAfterTextHead);

                int afterInputGap = useStacked ? sAfterInput : cAfterInput;
                int beforeCtaGap = useStacked ? sBeforeCta : cBeforeCta;

                int inputH;
                if (needsScroll)
                {
                    inputH = minInputH;
                }
                else
                {
                    int remainingForInput = viewH - y - afterInputGap - hintH - beforeCtaGap - ctaH;
                    inputH = Math.Max(minInputH, remainingForInput);
                }

                input.Bounds = new Rectangle(x, y, w, inputH);
                y += inputH + afterInputGap;

                keysHint.Bounds = new Rectangle(x, y, w, hintH);
                y += hintH + beforeCtaGap;

                generate.Bounds = new Rectangle(x, y, w, ctaH);
                y += ctaH;
                totalContentH = y + Ui.Px(2);
            }
            finally
            {
                editorViewport.ResumeLayout(false);
            }

            if (needsScroll)
            {
                editorViewport.HorizontalScroll.Enabled = false;
                editorViewport.HorizontalScroll.Visible = false;
                editorViewport.AutoScroll = true;
                editorViewport.AutoScrollMinSize = new Size(0, totalContentH);
                int maxScroll = Math.Max(0, totalContentH - viewH);
                if (savedScroll > 0)
                {
                    editorViewport.AutoScrollPosition = new Point(0, Math.Min(savedScroll, maxScroll));
                }
            }
        }

        private void LayoutPreviewMount(bool compactH, bool tightH, int headerTop, int headerH, int ruleY)
        {
            int padX = Ui.Px(tightH ? 16 : 28);
            int innerW = Math.Max(1, previewPane.Width - padX * 2);

            bool hasMetrics = !String.IsNullOrEmpty(metricsBadge.Text);
            Size metricSize = hasMetrics ? metricsBadge.MeasurePreferredSize(Ui) : Size.Empty;
            if (hasMetrics)
            {
                int mw = Math.Min(metricSize.Width, Math.Max(Ui.Px(80), innerW - Ui.Px(70)));
                metricsBadge.Bounds = new Rectangle(
                    previewPane.Width - padX - mw,
                    headerTop + (headerH - metricSize.Height) / 2,
                    mw,
                    metricSize.Height);
                previewHeading.Bounds = new Rectangle(padX, headerTop, Math.Max(40, metricsBadge.Left - padX - Ui.Px(10)), headerH);
            }
            else
            {
                previewHeading.Bounds = new Rectangle(padX, headerTop, innerW, headerH);
            }

            mountRule.Bounds = new Rectangle(padX, ruleY, innerW, 1);

            int stageTop = ruleY + 1;
            int stageH = Math.Max(Ui.Px(40), previewPane.Height - stageTop);
            preview.Bounds = new Rectangle(0, stageTop, previewPane.Width, stageH);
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
            var template = templates.SelectedItem as Template;
            preview.Picture = null;
            if (result != null) { result.Dispose(); result = null; }
            generate.Enabled = false;
            SetMetrics("");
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
                if (template == null) SetStatus("请先添加一张图片素材。", StatusTone.Neutral);
                else if (!CanGenerate) SetStatus("输入文字即可实时预览排版。", StatusTone.Neutral);
                else
                {
                    result = BubbleRenderer.Render(template, (Typeface)fonts.SelectedItem, input.Text, textStyle);
                    preview.Picture = result.Bitmap;
                    SetMetrics(String.Format("{0} 行 · {1} px", result.LineCount, result.FontSize));
                    SetStatus("生成后可在聊天窗口或画图中粘贴。", StatusTone.Neutral);
                    generate.Enabled = true;
                }
            }
            catch (Exception error)
            {
                SetStatus(error.Message, StatusTone.Error);
            }
        }

        private void SetMetrics(string text)
        {
            bool show = !String.IsNullOrEmpty(text);
            metricsBadge.Text = text;
            metricsBadge.Visible = show;
            if (IsHandleCreated)
            {
                bool compactH = ClientSize.Height < Ui.Px(540);
                bool tightH = ClientSize.Height < Ui.Px(430);
                int headerPadTop = Ui.Px(tightH ? 10 : (compactH ? 14 : 18));
                int titleH = Ui.LineHeight(Ui.Fonts.Title, tightH ? 2 : 4);
                int ruleY = headerPadTop + titleH + Ui.Px(tightH ? 8 : (compactH ? 10 : 14));
                LayoutPreviewMount(compactH, tightH, headerPadTop, titleH, ruleY);
            }
        }

        private void GenerateAndCopy()
        {
            if (dirty) RefreshPreview();
            if (result == null) return;
            try
            {
                ImageClipboard.Copy(Handle, result.Bitmap);
                SetStatus("已复制图片，可切换到目标窗口按 Ctrl+V 粘贴。", StatusTone.Success);
            }
            catch (Exception)
            {
                SetStatus("无法写入剪贴板，请稍后再点一次「生成并复制」。", StatusTone.Error);
            }
        }

        private void SetShortcutStatus(string message, bool error)
        {
            SetStatus(message, error ? StatusTone.Error : StatusTone.Success);
        }

        private void OpenTextStyle(object sender, EventArgs e)
        {
            using (var dialog = new TextStyleDialog(textStyle))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                textStyle = dialog.Style;
                RefreshPreview();
                try { textStyle.Save(library.UserDirectory); }
                catch (Exception error) { SetStatus("本次已应用，保存样式失败。" + error.Message, StatusTone.Error); }
            }
        }

        private void SetStatus(string message, StatusTone tone)
        {
            status.SetMessage(message, tone);
        }

        private void ManageLibrary(object sender, EventArgs e)
        {
            var template = templates.SelectedItem as Template;
            var font = fonts.SelectedItem as Typeface;
            using (var dialog = new LibraryDialog(library, template, font))
            {
                bool confirmed = dialog.ShowDialog(this) == DialogResult.OK;
                LoadPickers(confirmed ? dialog.SelectedTemplate : template, confirmed ? dialog.SelectedFont : font);
                RefreshPreview();
            }
        }

        private void LoadPickers(Template template, Typeface font)
        {
            LoadPicker(templates, library.Templates, template);
            LoadPicker(fonts, library.Fonts, font);
        }

        private static void LoadPicker<T>(ComboBox picker, IReadOnlyList<T> entries, T selected) where T : LibraryEntry
        {
            picker.BeginUpdate();
            try
            {
                picker.Items.Clear();
                foreach (T item in entries) picker.Items.Add(item);
                picker.SelectedItem = selected;
                if (picker.SelectedIndex < 0 && picker.Items.Count > 0) picker.SelectedIndex = 0;
            }
            finally { picker.EndUpdate(); }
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
            hotkeys.Attach(Handle);
            RefreshShortcutBadge();
        }

        private void RefreshShortcutBadge()
        {
            bool temporary = hotkeys.Active.HasValue && hotkeys.Preferred.HasValue &&
                !Nullable.Equals(hotkeys.Active, hotkeys.Preferred);
            shortcutBadge.Text = hotkeys.Active.HasValue
                ? hotkeys.Active.Value + (temporary ? " 临时快捷键" : " 替换选中文字") : "快捷键不可用";
            shortcutBadge.DotColor = hotkeys.Active.HasValue && !temporary ? Theme.SuccessDot : Theme.WarningDot;
            if (hotkeys.Notice.Length > 0) SetStatus(hotkeys.Notice, StatusTone.Error);
            PerformSafeLayout();
        }

        private void OpenShortcutSettings(object sender, EventArgs e)
        {
            using (var dialog = new ShortcutDialog(hotkeys, Handle))
            {
                shortcutDialog = dialog;
                try
                {
                    if (dialog.ShowDialog(this) == DialogResult.OK)
                    {
                        RefreshShortcutBadge();
                        SetStatus("快捷键已生效：" + hotkeys.Active.Value + "。", StatusTone.Success);
                    }
                }
                finally { shortcutDialog = null; }
            }
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            hotkeys.Detach(Handle);
            base.OnHandleDestroyed(e);
        }

        protected override void WndProc(ref Message message)
        {
            if (hotkeys != null && hotkeys.IsCurrentMessage(message))
            {
                HotkeyBinding active = hotkeys.Active.Value;
                if (shortcutDialog != null) shortcutDialog.CaptureCurrent(active);
                else if (Enabled) selectionShortcut.Replace(templates.SelectedItem as Template, fonts.SelectedItem as Typeface, textStyle, active.Key);
                return;
            }
            base.WndProc(ref message);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                timer.Dispose();
                previewMenu.Dispose();
                preview.Picture = null;
                if (result != null) result.Dispose();
                if (original != null) original.Dispose();
                if (appIcon != null) appIcon.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
