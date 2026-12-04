using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace EmojiGenerator
{
    internal sealed class MainForm : ModernForm, IAmbientSurface
    {
        private readonly Library library;
        private readonly SelectionShortcut selectionShortcut;
        private readonly HotkeyRegistration hotkeys;
        private readonly MotionEngine motion;
        private readonly Timer previewTimer = new Timer { Interval = 150 };
        private readonly Timer dragRenderTimer = new Timer { Interval = 36 };

        // Step ①: Top horizontal manga asset band ("① 挑表情")
        private readonly MangaSheetPanel shelfBand;
        private readonly EditorialPanel mastheadCell = new EditorialPanel
        {
            BackColor = Theme.PaperFooter,
            BorderRight = true,
            RuleColor = Theme.Ink
        };
        private readonly BrandSeal brandSeal = new BrandSeal();
        private readonly Label brandTitle = new Label();
        private readonly Label shelfStepTag = new Label();
        private readonly Label shelfStepHint = new Label();
        private readonly AssetStripControl assetStrip;
        private readonly EditorialPanel shelfActionsCell = new EditorialPanel
        {
            BackColor = Theme.PaperFooter,
            BorderLeft = true,
            RuleColor = Theme.Divider
        };
        private readonly MangaButton importTemplateButton;
        private readonly MangaButton manageLibraryButton;

        // Step ② (Left Hero Panel): Largest editing canvas with independent hand-drawn tool ring
        private readonly MangaSheetPanel canvasPanel;
        private readonly Label canvasStepLabel = new Label();
        private readonly Label canvasAssetName = new Label();
        private readonly InkChoiceGroup toolChoiceGroup;
        private readonly MangaButton resetOffsetButton;
        private readonly ImageCanvas preview = new ImageCanvas { AccessibleName = "表情包预览", DarkMount = true };
        private readonly StatusStripBar status = new StatusStripBar();
        private readonly Label canvasReadout = new Label();
        private readonly ContextMenuStrip previewMenu;
        private readonly ToolStripMenuItem previewCopyItem;
        private readonly ToolStripMenuItem previewSaveItem;

        // Step ② & ③ (Right Editorial Sheet): Text input, font hand-drawn ring, style, breathe strip, paper-press Copy
        private readonly MangaSheetPanel editorialSheet;
        private readonly Panel editorialScroll = new Panel();
        private readonly Label textStepTitle = new Label();
        private readonly Label textHintLabel = new Label();
        private readonly MangaButton clearTextButton;
        private readonly RoundedTextBox input = new RoundedTextBox();

        private readonly Label styleSectionTitle = new Label();
        private readonly MangaButton styleDialogButton;
        private readonly Label fontRowLabel = new Label();
        private readonly InkChoiceGroup fontChoiceGroup;
        private readonly ModernComboBox moreFonts = new ModernComboBox("全部字体");
        private readonly Label colorRowLabel = new Label();
        private readonly MangaSwatchStrip colorSwatches;
        private readonly Label strokeRowLabel = new Label();
        private readonly MangaSegStrip strokeStrip;

        private readonly SheetBreatheStrip sheetBreatheStrip;

        private readonly Panel copySection = new Panel();
        private readonly Label copyStepTitle = new Label();
        private readonly Label copyStepHint = new Label();
        private readonly PaperCopyButton generateButton;
        private readonly MangaButton savePngButton;
        private readonly MangaButton shortcutButton;

        // State & resource ownership
        private readonly Dictionary<string, PointF> bubbleOffsets = new Dictionary<string, PointF>(StringComparer.OrdinalIgnoreCase);
        private readonly List<Font> fontPreviewCache = new List<Font>();
        private int editorialMidRuleY = -1;
        private Template currentTemplate;
        private Typeface currentFont;
        private CanvasEditMode currentMode = CanvasEditMode.Text;
        private RenderedImage result;
        private Bitmap original;
        private Template originalTemplate;
        private Icon appIcon;
        private bool dirty = true;
        private bool bubblePositionPending;
        private bool suppressFontEvents;
        private ShortcutDialog shortcutDialog;
        private TextStyle textStyle;

        internal MainForm(Library library)
        {
            this.library = library;
            textStyle = TextStyle.Load(library.UserDirectory);
            hotkeys = new HotkeyRegistration(library.UserDirectory);
            selectionShortcut = new SelectionShortcut(this, SetShortcutStatus);
            motion = new MotionEngine(this);
            motion.RegisterFieldTarget(this);

            Text = "表情包生成器";
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Paper;
            appIcon = PaintHelper.CreateAppIcon();
            Icon = appIcon;

            // Construct motion-aware manga controls
            shelfBand = new MangaSheetPanel(motion);
            assetStrip = new AssetStripControl(motion) { AccessibleName = "图片素材带" };
            importTemplateButton = new MangaButton(motion, "导入图片", MangaButtonKind.DashedImport) { AccessibleName = "导入本地图片素材" };
            manageLibraryButton = new MangaButton(motion, "管理", MangaButtonKind.Outline) { AccessibleName = "管理素材和字体" };

            canvasPanel = new MangaSheetPanel(motion);
            toolChoiceGroup = new InkChoiceGroup(motion) { AccessibleName = "画布工具切换", ItemGapDip = 14 };
            resetOffsetButton = new MangaButton(motion, "复位位置", MangaButtonKind.Outline) { AccessibleName = "复位气泡文字位置", Enabled = false };

            editorialSheet = new MangaSheetPanel(motion);
            clearTextButton = new MangaButton(motion, "清空", MangaButtonKind.Link) { AccessibleName = "清空文字" };
            styleDialogButton = new MangaButton(motion, "颜色与描边…", MangaButtonKind.Link) { AccessibleName = "打开颜色与描边设置" };
            fontChoiceGroup = new InkChoiceGroup(motion) { AccessibleName = "字体选择", ItemGapDip = 12 };
            colorSwatches = new MangaSwatchStrip(motion) { AccessibleName = "快速字色" };
            strokeStrip = new MangaSegStrip(motion, new[] { "关", "白边", "墨边" }) { AccessibleName = "快速描边" };
            sheetBreatheStrip = new SheetBreatheStrip(motion);

            generateButton = new PaperCopyButton(motion, "复制表情") { AccessibleName = "生成并复制" };
            savePngButton = new MangaButton(motion, "另存 PNG", MangaButtonKind.Link) { AccessibleName = "另存为 PNG 图片" };
            shortcutButton = new MangaButton(motion, "快捷键", MangaButtonKind.Link) { AccessibleName = "设置全局快捷键" };

            // Register standard panels/controls for seamless unbroken liquid wave propagation
            AttachLiquidOverlay(
                mastheadCell, shelfActionsCell, editorialScroll, copySection, status,
                brandSeal, brandTitle, shelfStepTag, shelfStepHint,
                canvasStepLabel, canvasAssetName, canvasReadout,
                textStepTitle, textHintLabel, styleSectionTitle, fontRowLabel, colorRowLabel, strokeRowLabel,
                copyStepTitle, copyStepHint);
            editorialScroll.Paint += OnEditorialScrollPaint;
            preview.AttachMotion(motion);

            // Configure top shelf band ("① 挑表情")
            SetupLabel(brandTitle, "表情工坊", Theme.Ink, Theme.PaperFooter, ContentAlignment.MiddleLeft);
            SetupLabel(shelfStepTag, "① 挑表情", Theme.Ink, Theme.PaperFooter, ContentAlignment.MiddleLeft);
            SetupLabel(shelfStepHint, "按住拖动可换序", Theme.Muted, Theme.PaperFooter, ContentAlignment.MiddleLeft);
            mastheadCell.Controls.AddRange(new Control[] { brandSeal, brandTitle, shelfStepTag, shelfStepHint });

            importTemplateButton.Click += ImportTemplateQuick;
            manageLibraryButton.Click += ManageLibrary;
            shelfActionsCell.Controls.AddRange(new Control[] { importTemplateButton, manageLibraryButton });

            shelfBand.Controls.AddRange(new Control[] { mastheadCell, assetStrip, shelfActionsCell });

            // Configure hero editing canvas ("② 画布")
            SetupLabel(canvasStepLabel, "② 画布", Theme.Muted, Theme.Surface, ContentAlignment.MiddleLeft);
            SetupLabel(canvasAssetName, "", Theme.Ink, Theme.Surface, ContentAlignment.MiddleLeft);
            SetupLabel(canvasReadout, "气泡居中", Theme.Muted, Theme.Surface, ContentAlignment.MiddleRight);

            toolChoiceGroup.SetItems(new[]
            {
                new InkChoiceItem { Key = "move", Label = "移动", ShortcutTag = "V", Glyph = InkChoiceGlyph.Move, TiltDeg = -3.9f, VariantSeed = 0 },
                new InkChoiceItem { Key = "text", Label = "加字", ShortcutTag = "T", Glyph = InkChoiceGlyph.Text, TiltDeg = -2.4f, VariantSeed = 1 }
            }, "text", false);
            toolChoiceGroup.SelectedIndexChanged += OnToolChoiceChanged;
            resetOffsetButton.Click += delegate { ResetCurrentBubbleOffset(); };

            preview.EditMode = CanvasEditMode.Text;
            preview.BubbleTextClicked += OnCanvasBubbleTextClicked;
            preview.BubbleMoved += OnCanvasBubbleMoved;
            preview.BubbleMoveCommitted += OnCanvasBubbleMoveCommitted;
            preview.BubbleResetRequested += delegate { ResetCurrentBubbleOffset(); };

            previewMenu = EditorialMenuRenderer.CreateContextMenu();
            previewCopyItem = new ToolStripMenuItem("复制图片", null, delegate { GenerateAndCopy(); })
            {
                ShortcutKeyDisplayString = "Ctrl+Enter"
            };
            previewSaveItem = new ToolStripMenuItem("另存为 PNG…", null, delegate { SaveAsPng(); });
            previewMenu.Items.Add(previewCopyItem);
            previewMenu.Items.Add(previewSaveItem);
            previewMenu.Opening += delegate
            {
                RefreshPendingPreview();
                bool ready = result != null;
                previewCopyItem.Enabled = ready;
                previewSaveItem.Enabled = ready;
            };
            preview.ContextMenuStrip = previewMenu;

            canvasPanel.Controls.AddRange(new Control[]
            {
                canvasStepLabel, canvasAssetName, toolChoiceGroup, resetOffsetButton,
                preview, status, canvasReadout
            });

            // Configure right editorial sheet ("② 气泡台词" + "字形与墨色" + "③ 复制表情")
            editorialScroll.BackColor = Theme.Surface;
            editorialScroll.Margin = Padding.Empty;
            editorialScroll.Padding = Padding.Empty;

            SetupLabel(textStepTitle, "② 气泡台词", Theme.Ink, Theme.Surface, ContentAlignment.MiddleLeft);
            SetupLabel(textHintLabel, "Enter 换行", Theme.Muted, Theme.Surface, ContentAlignment.MiddleRight);
            clearTextButton.Click += delegate
            {
                input.Text = "";
                input.FocusInput();
                SchedulePreview(this, EventArgs.Empty);
            };

            input.AccessibleName = "气泡文字";
            input.Multiline = true;
            input.AcceptsReturn = true;
            input.ScrollBars = ScrollBars.Vertical;
            input.PlaceholderText = "输入要放进气泡的文字…";

            SetupLabel(styleSectionTitle, "字形与墨色", Theme.Ink, Theme.Surface, ContentAlignment.MiddleLeft);
            styleDialogButton.Click += OpenTextStyle;
            SetupLabel(fontRowLabel, "字体", Theme.Ink, Theme.Surface, ContentAlignment.MiddleLeft);
            SetupLabel(colorRowLabel, "字色", Theme.Ink, Theme.Surface, ContentAlignment.MiddleLeft);
            SetupLabel(strokeRowLabel, "描边", Theme.Ink, Theme.Surface, ContentAlignment.MiddleLeft);

            fontChoiceGroup.SelectedIndexChanged += OnFontChoiceChanged;
            moreFonts.SelectedIndexChanged += OnMoreFontsChanged;
            colorSwatches.SwatchPicked += OnQuickColorPicked;
            strokeStrip.SelectedIndexChanged += OnQuickStrokeChanged;

            editorialScroll.Controls.AddRange(new Control[]
            {
                textStepTitle, textHintLabel, clearTextButton, input,
                styleSectionTitle, styleDialogButton,
                fontRowLabel, fontChoiceGroup, moreFonts,
                colorRowLabel, colorSwatches,
                strokeRowLabel, strokeStrip
            });

            copySection.BackColor = Theme.Surface;
            copySection.Margin = Padding.Empty;
            copySection.Padding = Padding.Empty;
            SetupLabel(copyStepTitle, "③ 复制表情", Theme.Ink, Theme.Surface, ContentAlignment.MiddleLeft);
            SetupLabel(copyStepHint, "悬停轻抬 · 按下沉纸", Theme.Muted, Theme.Surface, ContentAlignment.MiddleRight);
            generateButton.Click += delegate { GenerateAndCopy(); };
            savePngButton.Click += delegate { SaveAsPng(); };
            shortcutButton.Click += OpenShortcutSettings;

            copySection.Controls.AddRange(new Control[]
            {
                copyStepTitle, copyStepHint, generateButton, savePngButton, shortcutButton
            });

            editorialSheet.Controls.AddRange(new Control[]
            {
                editorialScroll, sheetBreatheStrip, copySection
            });

            Controls.AddRange(new Control[]
            {
                shelfBand, canvasPanel, editorialSheet
            });

            // Wire core events
            assetStrip.SelectedTemplateChanged += OnAssetSelected;
            assetStrip.MoveRequested += OnAssetMoveRequested;
            input.InputTextChanged += SchedulePreview;
            input.InputKeyDown += OnInputKeyDown;
            previewTimer.Tick += delegate { RefreshPreview(); };
            dragRenderTimer.Tick += delegate { RefreshPendingPreview(); };

            ApplyScale();
            ConfigureLogicalBounds(1180, 740, 720, 460);
            ReloadLibraryViews(null, null);
            SyncStyleControls();
            PerformSafeLayout();

            RefreshPreview();
            if (library.StartupIssues.Count > 0)
            {
                SetStatus(String.Join(" ", library.StartupIssues), StatusTone.Error);
            }
            Shown += delegate { input.FocusInput(); };
        }

        private void AttachLiquidOverlay(params Control[] controls)
        {
            for (int i = 0; i < controls.Length; i++)
            {
                Control ctrl = controls[i];
                if (ctrl == null) continue;
                motion.RegisterOverlayTarget(ctrl);
                ctrl.Paint += OnPassiveOverlayPaint;
            }
        }

        private void OnPassiveOverlayPaint(object sender, PaintEventArgs e)
        {
            var ctrl = sender as Control;
            if (ctrl != null && motion != null)
                motion.PaintLiquidOverlay(e.Graphics, ctrl);
        }

        private void OnEditorialScrollPaint(object sender, PaintEventArgs e)
        {
            if (editorialMidRuleY > 0)
            {
                int scrollY = editorialScroll.AutoScroll ? editorialScroll.AutoScrollPosition.Y : 0;
                int y = editorialMidRuleY + scrollY;
                using (var pen = new Pen(Theme.Divider, 1f))
                    e.Graphics.DrawLine(pen, 0, y, editorialScroll.Width, y);
            }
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
            motion.ScaleFactor = Ui.Factor;
            shelfBand.ScaleFactor = Ui.Factor;
            canvasPanel.ScaleFactor = Ui.Factor;
            editorialSheet.ScaleFactor = Ui.Factor;

            brandTitle.Font = Ui.Fonts.Title;
            shelfStepTag.Font = Ui.Fonts.CaptionBold;
            shelfStepHint.Font = Ui.Fonts.Caption;

            assetStrip.IndexFont = Ui.Fonts.MonoSmall;
            assetStrip.TagFont = Ui.Fonts.CaptionBold;
            assetStrip.ScaleFactor = Ui.Factor;
            assetStrip.Font = Ui.Fonts.BodyBold;

            importTemplateButton.Font = Ui.Fonts.CaptionBold;
            importTemplateButton.ScaleFactor = Ui.Factor;
            manageLibraryButton.Font = Ui.Fonts.CaptionBold;
            manageLibraryButton.ScaleFactor = Ui.Factor;

            canvasStepLabel.Font = Ui.Fonts.CaptionBold;
            canvasAssetName.Font = Ui.Fonts.Title;
            toolChoiceGroup.ShortcutFont = Ui.Fonts.MonoSmall;
            toolChoiceGroup.ScaleFactor = Ui.Factor;
            toolChoiceGroup.Font = Ui.Fonts.BodyBold;
            resetOffsetButton.Font = Ui.Fonts.CaptionBold;
            resetOffsetButton.ScaleFactor = Ui.Factor;

            preview.MoveHintFont = Ui.Fonts.CaptionBold;
            preview.ScaleFactor = Ui.Factor;
            preview.Font = Ui.Fonts.Body;
            previewMenu.Font = Ui.Fonts.Body;

            status.Font = Ui.Fonts.Caption;
            status.ScaleFactor = Ui.Factor;
            canvasReadout.Font = Ui.Fonts.MonoSmall;

            textStepTitle.Font = Ui.Fonts.Section;
            textHintLabel.Font = Ui.Fonts.Caption;
            clearTextButton.Font = Ui.Fonts.Caption;
            clearTextButton.ScaleFactor = Ui.Factor;
            input.Font = Ui.Fonts.Editor;
            input.ScaleFactor = Ui.Factor;

            styleSectionTitle.Font = Ui.Fonts.Section;
            styleDialogButton.Font = Ui.Fonts.Caption;
            styleDialogButton.ScaleFactor = Ui.Factor;
            fontRowLabel.Font = Ui.Fonts.Label;
            fontChoiceGroup.ShortcutFont = Ui.Fonts.MonoSmall;
            fontChoiceGroup.ScaleFactor = Ui.Factor;
            fontChoiceGroup.Font = Ui.Fonts.BodyBold;
            moreFonts.ApplyMetrics(Ui, 30);

            colorRowLabel.Font = Ui.Fonts.Label;
            colorSwatches.ScaleFactor = Ui.Factor;
            strokeRowLabel.Font = Ui.Fonts.Label;
            strokeStrip.Font = Ui.Fonts.CaptionBold;
            strokeStrip.ScaleFactor = Ui.Factor;

            copyStepTitle.Font = Ui.Fonts.Section;
            copyStepHint.Font = Ui.Fonts.Caption;
            generateButton.KeycapFont = Ui.Fonts.MonoSmall;
            generateButton.ScaleFactor = Ui.Factor;
            generateButton.Font = Ui.Fonts.ButtonPrimary;
            savePngButton.Font = Ui.Fonts.Caption;
            savePngButton.ScaleFactor = Ui.Factor;
            shortcutButton.Font = Ui.Fonts.Caption;
            shortcutButton.ScaleFactor = Ui.Factor;

            if (library != null && library.Fonts.Count > 0)
            {
                RebuildFontChoiceItems(currentFont, false);
            }
        }

        protected override void LayoutContent()
        {
            int clientW = ClientSize.Width;
            int clientH = ClientSize.Height;
            if (clientW <= 0 || clientH <= 0) return;

            bool compact = clientW <= Ui.Px(980) || clientH <= Ui.Px(640);
            bool tight = clientH <= Ui.Px(540);

            int deskPadX = Ui.Px(compact ? 14 : 24);
            int deskPadTop = Ui.Px(compact ? 12 : 20);
            int deskPadBottom = Ui.Px(compact ? 14 : 22);
            int bandGap = Ui.Px(compact ? 12 : 18);
            int colGap = Ui.Px(compact ? 14 : 20);
            int toneShadow = Ui.Px(compact ? 5 : 6);

            int contentW = Math.Max(Ui.Px(360), clientW - deskPadX * 2 - toneShadow);

            // ── 1. Top Horizontal Shelf Band ("① 挑表情") ──
            int shelfH = Ui.Px(tight ? 72 : (compact ? 80 : 98));
            shelfBand.Bounds = new Rectangle(deskPadX, deskPadTop, contentW, shelfH);
            LayoutShelfBand(compact, tight);

            // ── 2. Asymmetric Manga Spread Below (Left Hero Canvas + Right Editorial Sheet) ──
            int spreadTop = shelfBand.Bottom + bandGap;
            int spreadH = Math.Max(Ui.Px(260), clientH - spreadTop - deskPadBottom - toneShadow);

            int minRightW = Ui.Px(compact ? 292 : 326);
            int maxRightW = Ui.Px(compact ? 336 : 382);
            int desiredRightW = (int)Math.Round(contentW * (compact ? 0.37f : 0.335f));
            int rightW = Math.Max(minRightW, Math.Min(maxRightW, desiredRightW));
            int minCanvasW = Ui.Px(260);
            if (contentW - colGap - rightW < minCanvasW)
            {
                rightW = Math.Max(Ui.Px(240), contentW - colGap - minCanvasW);
            }
            int canvasW = Math.Max(Ui.Px(200), contentW - colGap - rightW);

            canvasPanel.Bounds = new Rectangle(deskPadX, spreadTop, canvasW, spreadH);
            editorialSheet.Bounds = new Rectangle(canvasPanel.Right + colGap, spreadTop, rightW, spreadH);

            LayoutCanvasPanel(compact, tight);
            LayoutEditorialSheet(compact, tight);

            // Repaint desk so halftone edge shadows under canvasPanel & editorialSheet stay aligned
            Invalidate();
        }

        private void LayoutShelfBand(bool compact, bool tight)
        {
            int bw = Math.Max(2, Ui.Px(2));
            int innerH = Math.Max(20, shelfBand.Height - bw * 2);
            int innerW = Math.Max(40, shelfBand.Width - bw * 2);

            int mastW = Ui.Px(compact ? 124 : 154);
            int apX = Ui.Px(compact ? 7 : 10);
            int apY = Ui.Px(compact ? 6 : 9);
            int gap = Ui.Px(6);
            int importW = Ui.Px(compact ? 72 : 82);
            int manageW = manageLibraryButton.MeasurePreferredWidth(Ui, 8, compact ? 52 : 58);
            int actionsW = apX * 2 + importW + gap + manageW;
            if (innerW < mastW + actionsW + Ui.Px(140))
            {
                mastW = Ui.Px(112);
            }

            mastheadCell.Bounds = new Rectangle(bw, bw, mastW, innerH);
            shelfActionsCell.Bounds = new Rectangle(shelfBand.Width - bw - actionsW, bw, actionsW, innerH);
            assetStrip.CompactMode = compact;
            assetStrip.Bounds = new Rectangle(mastheadCell.Right, bw, Math.Max(40, shelfActionsCell.Left - mastheadCell.Right), innerH);

            // Layout masthead contents
            int mpX = Ui.Px(compact ? 9 : 13);
            int mpY = Ui.Px(compact ? 7 : 10);
            int sealSz = Ui.Px(compact ? 20 : 23);
            int titleH = Ui.LineHeight(Ui.Fonts.Title, 2);
            brandSeal.Bounds = new Rectangle(mpX, mpY + Math.Max(0, (titleH - sealSz) / 2), sealSz, sealSz);
            brandTitle.Bounds = new Rectangle(brandSeal.Right + Ui.Px(6), mpY, Math.Max(20, mastheadCell.Width - brandSeal.Right - Ui.Px(8)), titleH);

            int tagH = Ui.LineHeight(Ui.Fonts.CaptionBold, 0);
            int hintH = Ui.LineHeight(Ui.Fonts.Caption, 0);
            int botY = mastheadCell.Height - mpY - hintH;
            shelfStepHint.Visible = !tight;
            if (!tight)
            {
                shelfStepHint.Bounds = new Rectangle(mpX, botY, mastheadCell.Width - mpX * 2, hintH);
                shelfStepTag.Bounds = new Rectangle(mpX, Math.Max(brandTitle.Bottom + 2, botY - tagH - 1), mastheadCell.Width - mpX * 2, tagH);
            }
            else
            {
                shelfStepTag.Bounds = new Rectangle(mpX, mastheadCell.Height - mpY - tagH, mastheadCell.Width - mpX * 2, tagH);
            }

            // Layout right shelf action buttons (Import dashed tile + compact Manage button)
            int btnH = Math.Max(24, shelfActionsCell.Height - apY * 2);
            importTemplateButton.Bounds = new Rectangle(apX, apY, importW, btnH);
            manageLibraryButton.Bounds = new Rectangle(importTemplateButton.Right + gap, apY, manageW, btnH);
        }

        private void LayoutCanvasPanel(bool compact, bool tight)
        {
            int bw = Math.Max(2, Ui.Px(2));
            int padX = Ui.Px(compact ? 12 : 16);
            int topH = Ui.Px(tight ? 40 : (compact ? 44 : 52));
            int footH = Ui.Px(compact ? 28 : 34);

            canvasPanel.HeaderDividerY = bw + topH;
            canvasPanel.FooterDividerY = canvasPanel.Height - bw - footH;

            // Top bar: "② 画布 <name>" | [移动 V / 加字 T] | [复位位置]
            int topY = bw;
            int resetW = resetOffsetButton.MeasurePreferredWidth(Ui, 8, compact ? 64 : 74);
            int resetH = Math.Min(topH - Ui.Px(8), Ui.Px(compact ? 28 : 30));
            resetOffsetButton.Bounds = new Rectangle(
                canvasPanel.Width - bw - padX - resetW,
                topY + (topH - resetH) / 2,
                resetW,
                resetH);

            var nameFont = compact ? Ui.Fonts.Section : Ui.Fonts.Title;
            if (!ReferenceEquals(canvasAssetName.Font, nameFont)) canvasAssetName.Font = nameFont;

            int stepW = Ui.Measure(canvasStepLabel.Text, Ui.Fonts.CaptionBold).Width + Ui.Px(6);
            canvasStepLabel.Bounds = new Rectangle(bw + padX, topY, stepW, topH);
            int nameLeft = canvasStepLabel.Right + Ui.Px(4);
            int toolRight = resetOffsetButton.Left - Ui.Px(8);
            int toolW = Math.Min(toolChoiceGroup.MeasurePreferredWidth(Ui), Math.Max(0, toolRight - nameLeft));
            int toolH = Math.Max(28, topH - Ui.Px(4));
            int minNameW = Ui.Px(compact ? 96 : 128);
            int minToolX = nameLeft + minNameW + Ui.Px(6);
            int centeredToolX = (canvasPanel.Width - toolW) / 2;
            int toolX = Math.Max(nameLeft, Math.Min(Math.Max(centeredToolX, minToolX), toolRight - toolW));
            toolChoiceGroup.Bounds = new Rectangle(toolX, topY + (topH - toolH) / 2, toolW, toolH);
            int nameH = Math.Min(topH, Ui.LineHeight(nameFont, 2));
            canvasAssetName.Bounds = new Rectangle(nameLeft, topY + (topH - nameH) / 2, Math.Max(0, toolX - nameLeft - Ui.Px(6)), nameH);

            // Center largest preview canvas
            int stageTop = canvasPanel.HeaderDividerY + 1;
            int stageH = Math.Max(Ui.Px(80), canvasPanel.FooterDividerY - stageTop);
            preview.Bounds = new Rectangle(bw, stageTop, Math.Max(20, canvasPanel.Width - bw * 2), stageH);

            // Bottom status strip
            int footTop = canvasPanel.FooterDividerY + 1;
            int footInnerH = Math.Max(16, canvasPanel.Height - bw - footTop);
            LayoutCanvasFooterStrip(bw, padX, footTop, footInnerH);
        }

        private void LayoutCanvasFooterStrip(int bw, int padX, int footTop, int footInnerH)
        {
            int readoutW = Math.Max(Ui.Px(96), Ui.Measure(canvasReadout.Text, Ui.Fonts.MonoSmall).Width + Ui.Px(14));
            readoutW = Math.Min(readoutW, Math.Max(Ui.Px(84), (canvasPanel.Width - padX * 2) * 45 / 100));
            canvasReadout.Bounds = new Rectangle(canvasPanel.Width - bw - padX - readoutW, footTop, readoutW, footInnerH);
            status.Bounds = new Rectangle(bw + padX, footTop, Math.Max(40, canvasReadout.Left - (bw + padX) - Ui.Px(8)), footInnerH);
        }

        private void LayoutEditorialSheet(bool compact, bool tight)
        {
            int bw = Math.Max(2, Ui.Px(2));
            int innerW = Math.Max(40, editorialSheet.Width - bw * 2);
            int innerH = Math.Max(80, editorialSheet.Height - bw * 2);
            int padX = Ui.Px(compact ? 12 : 16);

            // 1. Pinned bottom Copy section ("③ 复制表情") — ALWAYS visible & reachable!
            int copyHeadH = Ui.LineHeight(Ui.Fonts.Section, 2);
            int copyPadTop = Ui.Px(tight ? 7 : (compact ? 9 : 12));
            int copyPadBot = Ui.Px(tight ? 7 : (compact ? 9 : 12));
            int paperStageH = Ui.Px(tight ? 58 : (compact ? 64 : 78));
            int copyFootH = Math.Max(Ui.LineHeight(Ui.Fonts.Caption, 4), Ui.Px(22));
            int copyGap = Ui.Px(compact ? 6 : 8);
            int copyH = copyPadTop + copyHeadH + copyGap + paperStageH + copyGap + copyFootH + copyPadBot;

            copySection.Bounds = new Rectangle(bw, bw + Math.Max(0, innerH - copyH), innerW, Math.Min(copyH, innerH));
            LayoutCopySection(padX, copyPadTop, copyHeadH, copyGap, paperStageH, copyFootH);

            // 2. Measure required upper content height to decide whether breathing spacer or local scroll appears
            int availAboveCopy = Math.Max(40, copySection.Top - bw);
            bool showMoreFonts = moreFonts.Visible;

            int secPadY = Ui.Px(tight ? 7 : (compact ? 9 : 13));
            int headH = Ui.LineHeight(Ui.Fonts.Section, 2);
            int rowGap = Ui.Px(tight ? 5 : (compact ? 7 : 10));
            int minInputH = Ui.Px(tight ? 48 : (compact ? 56 : 82));
            int fontRowH = Ui.Px(compact ? 36 : 42);
            int moreFontH = showMoreFonts ? (moreFonts.Height + rowGap) : 0;
            int swatchRowH = Ui.Px(compact ? 28 : 30);
            int strokeRowH = Ui.Px(compact ? 26 : 28);

            int textSecH = secPadY + headH + rowGap + minInputH + secPadY;
            int styleSecH = secPadY + headH + rowGap + fontRowH + moreFontH + rowGap + swatchRowH + rowGap + strokeRowH + secPadY;
            int totalUpperNeeded = textSecH + 1 + styleSecH;

            int breatheH = 0;
            bool needScroll = availAboveCopy < totalUpperNeeded;
            if (!needScroll)
            {
                int spare = availAboveCopy - totalUpperNeeded;
                if (spare >= Ui.Px(26) && !tight)
                {
                    // Share spare space calmly between text box growth & breathing monochrome strip
                    int extraInput = Math.Min(Ui.Px(36), spare / 2);
                    minInputH += extraInput;
                    textSecH += extraInput;
                    totalUpperNeeded += extraInput;
                    breatheH = Math.Max(0, availAboveCopy - totalUpperNeeded);
                }
                else if (spare > 0)
                {
                    minInputH += spare;
                    textSecH += spare;
                    totalUpperNeeded += spare;
                }
            }

            if (breatheH >= Ui.Px(14))
            {
                sheetBreatheStrip.Visible = true;
                sheetBreatheStrip.Bounds = new Rectangle(bw, copySection.Top - breatheH, innerW, breatheH);
                editorialScroll.Bounds = new Rectangle(bw, bw, innerW, Math.Max(20, sheetBreatheStrip.Top - bw));
                editorialSheet.SetInnerRuleYs();
            }
            else
            {
                sheetBreatheStrip.Visible = false;
                editorialScroll.Bounds = new Rectangle(bw, bw, innerW, availAboveCopy);
                editorialSheet.SetInnerRuleYs(copySection.Top - 1);
            }

            // Layout scrollable upper area cleanly
            int savedScroll = needScroll && editorialScroll.AutoScroll ? -editorialScroll.AutoScrollPosition.Y : 0;
            if (editorialScroll.AutoScroll) editorialScroll.AutoScrollPosition = Point.Empty;
            if (!needScroll)
            {
                editorialScroll.AutoScrollMinSize = Size.Empty;
                editorialScroll.AutoScroll = false;
            }

            int scrollContentW = needScroll
                ? Math.Max(Ui.Px(160), innerW - SystemInformation.VerticalScrollBarWidth - Ui.Px(2))
                : innerW;
            int w = Math.Max(40, scrollContentW - padX * 2);

            editorialScroll.SuspendLayout();
            try
            {
                int y = secPadY;

                // Section A: "② 气泡台词" + "Enter 换行" + "清空"
                int clearW = clearTextButton.MeasurePreferredWidth(Ui, 4, 34);
                int hintW = Ui.Measure(textHintLabel.Text, Ui.Fonts.Caption).Width + Ui.Px(4);
                clearTextButton.Bounds = new Rectangle(padX + w - clearW, y, clearW, headH);
                textHintLabel.Bounds = new Rectangle(clearTextButton.Left - Ui.Px(8) - hintW, y, hintW, headH);
                textStepTitle.Bounds = new Rectangle(padX, y, Math.Max(40, textHintLabel.Left - padX - Ui.Px(4)), headH);
                y += headH + rowGap;

                input.Bounds = new Rectangle(padX, y, w, minInputH);
                y += minInputH + secPadY;

                // Hairline separator between text input section and style section
                editorialMidRuleY = y;
                y += 1 + secPadY;

                // Section B: "字形与墨色" + "颜色与描边…"
                int dlgW = styleDialogButton.MeasurePreferredWidth(Ui, 4, 72);
                styleDialogButton.Bounds = new Rectangle(padX + w - dlgW, y, dlgW, headH);
                styleSectionTitle.Bounds = new Rectangle(padX, y, Math.Max(40, styleDialogButton.Left - padX - Ui.Px(6)), headH);
                y += headH + rowGap;

                // Font row with independent hand-drawn ink circle
                int lblW = Ui.Px(40);
                fontRowLabel.Bounds = new Rectangle(padX, y, lblW, fontRowH);
                fontChoiceGroup.Bounds = new Rectangle(fontRowLabel.Right + Ui.Px(2), y, Math.Max(80, w - lblW - Ui.Px(2)), fontRowH);
                y += fontRowH + rowGap;

                if (showMoreFonts)
                {
                    moreFonts.Bounds = new Rectangle(padX + lblW + Ui.Px(2), y, Math.Max(80, w - lblW - Ui.Px(2)), moreFonts.Height);
                    y += moreFonts.Height + rowGap;
                }

                // Color swatches row
                int swW = Math.Min(w - lblW - Ui.Px(4), colorSwatches.PreferredWidth(Ui));
                colorRowLabel.Bounds = new Rectangle(padX, y, lblW, swatchRowH);
                colorSwatches.Bounds = new Rectangle(padX + w - swW, y, swW, swatchRowH);
                y += swatchRowH + rowGap;

                // Stroke toggle row
                int segW = Math.Min(w - lblW - Ui.Px(4), strokeStrip.PreferredWidth(Ui));
                strokeRowLabel.Bounds = new Rectangle(padX, y, lblW, strokeRowH);
                strokeStrip.Bounds = new Rectangle(padX + w - segW, y, segW, strokeRowH);
                y += strokeRowH + secPadY;

                if (needScroll)
                {
                    editorialScroll.HorizontalScroll.Enabled = false;
                    editorialScroll.HorizontalScroll.Visible = false;
                    editorialScroll.AutoScroll = true;
                    editorialScroll.AutoScrollMinSize = new Size(0, y + Ui.Px(4));
                    if (savedScroll > 0)
                    {
                        int maxS = Math.Max(0, y + Ui.Px(4) - editorialScroll.Height);
                        editorialScroll.AutoScrollPosition = new Point(0, Math.Min(savedScroll, maxS));
                    }
                }
            }
            finally
            {
                editorialScroll.ResumeLayout(false);
            }
        }

        private void LayoutCopySection(int padX, int padTop, int headH, int gap, int stageH, int footH)
        {
            int w = Math.Max(40, copySection.Width - padX * 2);
            int y = padTop;

            int hintW = Ui.Measure(copyStepHint.Text, Ui.Fonts.Caption).Width + Ui.Px(4);
            copyStepHint.Bounds = new Rectangle(padX + w - hintW, y, hintW, headH);
            copyStepTitle.Bounds = new Rectangle(padX, y, Math.Max(40, copyStepHint.Left - padX - Ui.Px(4)), headH);
            y += headH + gap;

            generateButton.Bounds = new Rectangle(padX, y, w, stageH);
            y += stageH + gap;

            int saveW = savePngButton.MeasurePreferredWidth(Ui, 4, 56);
            savePngButton.Bounds = new Rectangle(padX + w - saveW, y, saveW, footH);
            int scW = Math.Min(Math.Max(Ui.Px(60), savePngButton.Left - padX - Ui.Px(8)),
                shortcutButton.MeasurePreferredWidth(Ui, 4, 72));
            shortcutButton.Bounds = new Rectangle(padX, y, scW, footH);
        }

        public void InvalidateAmbientMargins()
        {
            if (IsDisposed || !Visible || ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
            int w = ClientSize.Width;
            int h = ClientSize.Height;

            // Invalidate ONLY the exposed outer desk rims and inter-panel gutters (never opaque panel interiors)
            if (shelfBand.Top > 0) Invalidate(new Rectangle(0, 0, w, shelfBand.Top));
            if (shelfBand.Left > 0) Invalidate(new Rectangle(0, shelfBand.Top, shelfBand.Left, h - shelfBand.Top));
            if (editorialSheet.Right < w) Invalidate(new Rectangle(editorialSheet.Right, shelfBand.Top, w - editorialSheet.Right, h - shelfBand.Top));
            int spreadGapH = canvasPanel.Top - shelfBand.Bottom;
            if (spreadGapH > 0) Invalidate(new Rectangle(shelfBand.Left, shelfBand.Bottom, shelfBand.Width, spreadGapH));
            int colGapW = editorialSheet.Left - canvasPanel.Right;
            if (colGapW > 0) Invalidate(new Rectangle(canvasPanel.Right, canvasPanel.Top, colGapW, Math.Max(canvasPanel.Height, editorialSheet.Height)));
            int botTop = Math.Max(canvasPanel.Bottom, editorialSheet.Bottom);
            if (botTop < h) Invalidate(new Rectangle(0, botTop, w, h - botTop));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            // 1. Calm breathing monochrome paper/halftone desk field strictly outside occluded panels
            Rectangle[] occluded = { shelfBand.Bounds, canvasPanel.Bounds, editorialSheet.Bounds };
            motion.PaintBreathingField(e.Graphics, this, e.ClipRectangle, Theme.Paper, 15f, 54, 1.0f, true, 14, occluded);

            // 2. Localized 6px monochrome halftone edge shadows ONLY outside right & bottom edges of main panels
            int toneOff = Ui.Px(ClientSize.Width <= Ui.Px(980) || ClientSize.Height <= Ui.Px(640) ? 5 : 6);
            Rectangle cb = canvasPanel.Bounds;
            if (e.Graphics.IsVisible(new Rectangle(cb.Right, cb.Top, toneOff + 2, cb.Height + toneOff + 2)) ||
                e.Graphics.IsVisible(new Rectangle(cb.Left, cb.Bottom, cb.Width + toneOff + 2, toneOff + 2)))
            {
                PaintHelper.DrawHalftoneEdgeShadow(e.Graphics, cb, toneOff, Ui.Factor);
            }
            Rectangle eb = editorialSheet.Bounds;
            if (e.Graphics.IsVisible(new Rectangle(eb.Right, eb.Top, toneOff + 2, eb.Height + toneOff + 2)) ||
                e.Graphics.IsVisible(new Rectangle(eb.Left, eb.Bottom, eb.Width + toneOff + 2, toneOff + 2)))
            {
                PaintHelper.DrawHalftoneEdgeShadow(e.Graphics, eb, toneOff, Ui.Factor);
            }

            // 3. Decorative liquid ink wavefront overlay across desk margins & gutters
            motion.PaintLiquidOverlay(e.Graphics, this);
        }

        /* ── Real Library / Asset / Font Wiring (zero hardcoded demo assets) ── */
        private void ReloadLibraryViews(Template preferredTemplate, Typeface preferredFont)
        {
            Template nextTemplate = preferredTemplate ?? currentTemplate;
            if (nextTemplate != null && !ContainsEntry(library.Templates, nextTemplate))
                nextTemplate = FindByKey(library.Templates, nextTemplate.Key);
            if (nextTemplate == null && library.Templates.Count > 0)
                nextTemplate = library.Templates[0];

            currentTemplate = nextTemplate;
            assetStrip.Reload(library.Templates, currentTemplate);
            currentTemplate = assetStrip.SelectedTemplate;
            canvasAssetName.Text = currentTemplate != null ? currentTemplate.Name : "暂无素材";

            Typeface nextFont = preferredFont ?? currentFont;
            if (nextFont != null && !ContainsEntry(library.Fonts, nextFont))
                nextFont = FindByKey(library.Fonts, nextFont.Key);
            if (nextFont == null && library.Fonts.Count > 0)
                nextFont = library.Fonts[0];
            currentFont = nextFont;

            RebuildFontChoiceItems(currentFont, false);
            UpdateBubbleOverlay();
        }

        private void RebuildFontChoiceItems(Typeface selected, bool animate)
        {
            DisposeFontPreviewCache();
            suppressFontEvents = true;
            try
            {
                var items = new List<InkChoiceItem>();
                int quickCount = Math.Min(3, library.Fonts.Count);
                float[] tilts = { -3.5f, -2.1f, -4.2f };
                float pxSize = Math.Max(11f, 13.5f * Ui.Factor);

                for (int i = 0; i < quickCount; i++)
                {
                    Typeface tf = library.Fonts[i];
                    Font previewFont = null;
                    try
                    {
                        previewFont = new Font(tf.Family, pxSize, FontStyle.Bold, GraphicsUnit.Pixel);
                        fontPreviewCache.Add(previewFont);
                    }
                    catch
                    {
                        try
                        {
                            previewFont = new Font(tf.Family, pxSize, FontStyle.Regular, GraphicsUnit.Pixel);
                            fontPreviewCache.Add(previewFont);
                        }
                        catch { previewFont = null; }
                    }

                    items.Add(new InkChoiceItem
                    {
                        Key = tf.Key,
                        Label = tf.Name,
                        Glyph = InkChoiceGlyph.None,
                        CustomFont = previewFont,
                        TiltDeg = tilts[i % tilts.Length],
                        VariantSeed = i
                    });
                }

                string quickKey = null;
                if (selected != null)
                {
                    for (int i = 0; i < quickCount; i++)
                    {
                        if (String.Equals(library.Fonts[i].Key, selected.Key, StringComparison.OrdinalIgnoreCase))
                        {
                            quickKey = selected.Key;
                            break;
                        }
                    }
                }

                fontChoiceGroup.SetItems(items, quickKey, animate);
                if (quickKey == null && selected != null)
                {
                    // Selected custom font is outside first 3 -> clear hand circle on quick row
                    fontChoiceGroup.SelectIndex(-1, false, false);
                }

                bool hasExtraFonts = library.Fonts.Count > 3;
                moreFonts.Visible = hasExtraFonts;
                moreFonts.BeginUpdate();
                try
                {
                    moreFonts.Items.Clear();
                    foreach (Typeface tf in library.Fonts) moreFonts.Items.Add(tf);
                    if (selected != null) moreFonts.SelectedItem = selected;
                    else if (moreFonts.Items.Count > 0) moreFonts.SelectedIndex = 0;
                }
                finally { moreFonts.EndUpdate(); }
            }
            finally
            {
                suppressFontEvents = false;
            }
            PerformSafeLayout();
        }

        private void DisposeFontPreviewCache()
        {
            for (int i = 0; i < fontPreviewCache.Count; i++)
                fontPreviewCache[i].Dispose();
            fontPreviewCache.Clear();
        }

        private static bool ContainsEntry<T>(IReadOnlyList<T> list, T item) where T : LibraryEntry
        {
            for (int i = 0; i < list.Count; i++)
                if (ReferenceEquals(list[i], item)) return true;
            return false;
        }

        private static T FindByKey<T>(IReadOnlyList<T> list, string key) where T : LibraryEntry
        {
            for (int i = 0; i < list.Count; i++)
                if (String.Equals(list[i].Key, key, StringComparison.OrdinalIgnoreCase)) return list[i];
            return null;
        }

        /* ── Tool, Font, Style & Asset Interaction Handlers ── */
        private void OnToolChoiceChanged(object sender, EventArgs e)
        {
            string key = toolChoiceGroup.SelectedKey;
            SetEditMode(String.Equals(key, "move", StringComparison.OrdinalIgnoreCase) ? CanvasEditMode.Move : CanvasEditMode.Text, false);
        }

        private void SetEditMode(CanvasEditMode next, bool syncControl)
        {
            if (currentMode == next && !syncControl) return;
            currentMode = next;
            preview.EditMode = next;
            if (syncControl)
                toolChoiceGroup.SelectKey(next == CanvasEditMode.Move ? "move" : "text", true);

            if (next == CanvasEditMode.Move)
                SetStatus("移动模式 · 在画布上按住气泡文字即可拖动，双击复位", StatusTone.Neutral);
            else
                SetStatus("加字模式 · 保留表情原色，文字已按气泡自动居中适配", StatusTone.Neutral);
        }

        private void OnFontChoiceChanged(object sender, EventArgs e)
        {
            if (suppressFontEvents) return;
            string key = fontChoiceGroup.SelectedKey;
            if (String.IsNullOrEmpty(key)) return;
            Typeface picked = FindByKey(library.Fonts, key);
            if (picked == null || ReferenceEquals(picked, currentFont)) return;
            currentFont = picked;
            if (moreFonts.Visible)
            {
                suppressFontEvents = true;
                moreFonts.SelectedItem = currentFont;
                suppressFontEvents = false;
            }
            SchedulePreview(this, EventArgs.Empty);
        }

        private void OnMoreFontsChanged(object sender, EventArgs e)
        {
            if (suppressFontEvents) return;
            var picked = moreFonts.SelectedItem as Typeface;
            if (picked == null || ReferenceEquals(picked, currentFont)) return;
            currentFont = picked;

            suppressFontEvents = true;
            try
            {
                bool inTop3 = false;
                for (int i = 0; i < Math.Min(3, library.Fonts.Count); i++)
                {
                    if (ReferenceEquals(library.Fonts[i], picked))
                    {
                        fontChoiceGroup.SelectIndex(i, true, false);
                        inTop3 = true;
                        break;
                    }
                }
                if (!inTop3) fontChoiceGroup.SelectIndex(-1, false, false);
            }
            finally { suppressFontEvents = false; }
            SchedulePreview(this, EventArgs.Empty);
        }

        private void OnAssetSelected(object sender, EventArgs e)
        {
            currentTemplate = assetStrip.SelectedTemplate;
            canvasAssetName.Text = currentTemplate != null ? currentTemplate.Name : "暂无素材";
            UpdateBubbleOverlay();
            RefreshPreview();
        }

        private void OnAssetMoveRequested(Template template, int newIndex)
        {
            try
            {
                library.MoveTemplate(template, newIndex);
                assetStrip.Reload(library.Templates, currentTemplate);
                SetStatus(String.Format("素材顺序已保存：「{0}」已移至第 {1} 格。", template.Name, newIndex + 1), StatusTone.Success);
            }
            catch (Exception error)
            {
                assetStrip.Reload(library.Templates, currentTemplate);
                SetStatus("调整顺序失败：" + error.Message, StatusTone.Error);
            }
        }

        private void OnQuickColorPicked(Color picked)
        {
            bool outlineOn = textStyle.OutlineEnabled;
            Color outlineColor = textStyle.Outline;
            // Choosing pure white fill with outline off -> automatically enable ink outline for legibility
            if (picked.R > 240 && picked.G > 240 && picked.B > 240 && !outlineOn)
            {
                outlineOn = true;
                outlineColor = Theme.Ink;
            }
            ApplyTextStyle(new TextStyle(picked, outlineOn, outlineColor));
        }

        private void OnQuickStrokeChanged(object sender, EventArgs e)
        {
            int idx = strokeStrip.SelectedIndex;
            TextStyle next;
            if (idx == 0) next = new TextStyle(textStyle.Fill, false, textStyle.Outline);
            else if (idx == 1) next = new TextStyle(textStyle.Fill, true, Color.White);
            else next = new TextStyle(textStyle.Fill, true, Theme.Ink);
            ApplyTextStyle(next);
        }

        private void ApplyTextStyle(TextStyle next)
        {
            textStyle = next;
            SyncStyleControls();
            RefreshPreview();
            try { textStyle.Save(library.UserDirectory); }
            catch (Exception error) { SetStatus("本次已应用，保存样式失败。" + error.Message, StatusTone.Error); }
        }

        private void SyncStyleControls()
        {
            colorSwatches.ActiveColor = textStyle.Fill;
            if (!textStyle.OutlineEnabled)
                strokeStrip.SelectedIndex = 0;
            else if (textStyle.Outline.R > 180 && textStyle.Outline.G > 180 && textStyle.Outline.B > 180)
                strokeStrip.SelectedIndex = 1;
            else
                strokeStrip.SelectedIndex = 2;
        }

        private void OpenTextStyle(object sender, EventArgs e)
        {
            using (var dialog = new TextStyleDialog(textStyle))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                ApplyTextStyle(dialog.Style);
            }
        }

        /* ── Real Bubble Position Editing & Canvas Direct Manipulation ── */
        private RectangleF? CurrentBubbleOverride()
        {
            if (currentTemplate == null) return null;
            PointF off;
            if (!bubbleOffsets.TryGetValue(currentTemplate.Key, out off)) return null;
            if (Math.Abs(off.X) < 1e-4f && Math.Abs(off.Y) < 1e-4f) return null;
            RectangleF b = currentTemplate.Bubble;
            float nx = Math.Max(0f, Math.Min(1f - b.Width, b.X + off.X));
            float ny = Math.Max(0f, Math.Min(1f - b.Height, b.Y + off.Y));
            return new RectangleF(nx, ny, b.Width, b.Height);
        }

        private RectangleF CurrentActiveBubble()
        {
            if (currentTemplate == null) return RectangleF.Empty;
            RectangleF? ov = CurrentBubbleOverride();
            return ov.HasValue ? ov.Value : currentTemplate.Bubble;
        }

        private void UpdateBubbleOverlay()
        {
            if (currentTemplate == null)
            {
                preview.ActiveBubble = RectangleF.Empty;
                resetOffsetButton.Enabled = false;
                UpdateCanvasReadout();
                return;
            }
            preview.Ellipse = currentTemplate.Ellipse;
            preview.ActiveBubble = CurrentActiveBubble();
            resetOffsetButton.Enabled = CurrentBubbleOverride().HasValue;
            UpdateCanvasReadout();
        }

        private void OnCanvasBubbleTextClicked(object sender, EventArgs e)
        {
            input.FocusInput();
            input.SelectAll();
        }

        private void OnCanvasBubbleMoved(RectangleF movedBubble)
        {
            if (currentTemplate == null) return;
            float dx = movedBubble.X - currentTemplate.Bubble.X;
            float dy = movedBubble.Y - currentTemplate.Bubble.Y;
            bubbleOffsets[currentTemplate.Key] = new PointF(dx, dy);
            resetOffsetButton.Enabled = Math.Abs(dx) > 0.002f || Math.Abs(dy) > 0.002f;
            UpdateCanvasReadout();
            bubblePositionPending = true;
            if (!dragRenderTimer.Enabled) dragRenderTimer.Start();
        }

        private void OnCanvasBubbleMoveCommitted(object sender, EventArgs e)
        {
            RefreshPendingPreview();
        }

        private void ResetCurrentBubbleOffset()
        {
            if (currentTemplate == null) return;
            bubbleOffsets.Remove(currentTemplate.Key);
            UpdateBubbleOverlay();
            RefreshPreview();
            SetStatus("已将气泡文字位置复位到默认中心。", StatusTone.Neutral);
        }

        private void UpdateCanvasReadout()
        {
            string posText = "气泡居中";
            if (currentTemplate != null)
            {
                PointF off;
                if (bubbleOffsets.TryGetValue(currentTemplate.Key, out off) &&
                    (Math.Abs(off.X) > 0.002f || Math.Abs(off.Y) > 0.002f))
                {
                    int px = (int)Math.Round(off.X * (original != null ? original.Width : 800));
                    int py = (int)Math.Round(off.Y * (original != null ? original.Height : 800));
                    posText = String.Format("偏移 {0}{1},{2}{3}", px >= 0 ? "+" : "", px, py >= 0 ? "+" : "", py);
                }
            }
            if (result != null && result.LineCount > 0)
                canvasReadout.Text = String.Format("{0}行 {1}px · {2}", result.LineCount, result.FontSize, posText);
            else
                canvasReadout.Text = posText;

            if (IsHandleCreated && canvasPanel.FooterDividerY > 0)
            {
                bool compact = ClientSize.Width <= Ui.Px(980) || ClientSize.Height <= Ui.Px(640);
                int bw = Math.Max(2, Ui.Px(2));
                int padX = Ui.Px(compact ? 12 : 16);
                int footTop = canvasPanel.FooterDividerY + 1;
                int footInnerH = Math.Max(16, canvasPanel.Height - bw - footTop);
                LayoutCanvasFooterStrip(bw, padX, footTop, footInnerH);
            }
        }

        /* ── Preview Rendering, Copy & PNG Export (100% pure bitmap, zero decorative ripples) ── */
        private bool CanGenerate
        {
            get { return currentTemplate != null && currentFont != null && !String.IsNullOrWhiteSpace(input.Text); }
        }

        private void SchedulePreview(object sender, EventArgs e)
        {
            dirty = true;
            generateButton.Enabled = CanGenerate;
            savePngButton.Enabled = CanGenerate;
            previewTimer.Stop();
            previewTimer.Start();
        }

        private void RefreshPreview()
        {
            previewTimer.Stop();
            dragRenderTimer.Stop();
            dirty = false;
            bubblePositionPending = false;

            Template template = currentTemplate;
            RenderedImage previousResult = result;
            Bitmap previousOriginal = null;
            result = null;
            Bitmap nextPicture = null;
            bool nextEnabled = false;

            try
            {
                if (template != originalTemplate)
                {
                    previousOriginal = original;
                    original = null;
                    originalTemplate = null;
                    if (template != null) original = Library.OpenImage(template.ImagePath);
                    originalTemplate = template;
                }

                nextPicture = original;
                UpdateBubbleOverlay();

                if (template == null)
                {
                    SetStatus("请先导入一张图片素材。", StatusTone.Neutral);
                }
                else if (currentFont == null)
                {
                    SetStatus("请先选择或导入一种字体。", StatusTone.Neutral);
                }
                else if (!CanGenerate)
                {
                    SetStatus("输入气泡台词即可实时预览排版。", StatusTone.Neutral);
                }
                else
                {
                    result = BubbleRenderer.Render(template, currentFont, input.Text, textStyle, CurrentBubbleOverride(), original);
                    nextPicture = result.Bitmap;
                    nextEnabled = true;
                    SetStatus(currentMode == CanvasEditMode.Move
                        ? "移动模式 · 拖动气泡可微调落点，完成后点「复制表情」"
                        : "就绪 · 保留表情原色，按 Ctrl+Enter 或点「复制表情」即可粘贴", StatusTone.Neutral);
                }
            }
            catch (Exception error)
            {
                SetStatus(error.Message, StatusTone.Error);
            }

            preview.Picture = nextPicture;
            if (previousResult != null) previousResult.Dispose();
            if (previousOriginal != null) previousOriginal.Dispose();
            generateButton.Enabled = nextEnabled;
            savePngButton.Enabled = nextEnabled;
            UpdateCanvasReadout();
        }

        private void RefreshPendingPreview()
        {
            dragRenderTimer.Stop();
            if (dirty)
            {
                RefreshPreview();
                return;
            }
            if (!bubblePositionPending) return;
            bubblePositionPending = false;
            if (result == null) return;

            RenderedImage previous = result;
            try
            {
                result = previous.AtPosition(original, CurrentActiveBubble());
                preview.Picture = result.Bitmap;
            }
            catch (Exception error)
            {
                if (result != previous) result.Dispose();
                result = null;
                preview.Picture = original;
                generateButton.Enabled = false;
                savePngButton.Enabled = false;
                SetStatus(error.Message, StatusTone.Error);
            }
            finally { previous.Dispose(); }
        }

        private void GenerateAndCopy()
        {
            RefreshPendingPreview();
            if (result == null) return;
            try
            {
                ImageClipboard.Copy(Handle, result.Bitmap);
                SetStatus("已复制高清图片，可切换到聊天窗口按 Ctrl+V 粘贴。", StatusTone.Success);
            }
            catch (Exception)
            {
                SetStatus("无法写入剪贴板，请稍后再点一次「复制表情」。", StatusTone.Error);
            }
        }

        private void SaveAsPng()
        {
            RefreshPendingPreview();
            if (result == null) return;
            using (var dialog = new SaveFileDialog
            {
                Title = "另存表情图片",
                Filter = "PNG 图片|*.png",
                FileName = (currentTemplate != null ? currentTemplate.Name : "表情包") + ".png"
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    result.Bitmap.Save(dialog.FileName, ImageFormat.Png);
                    SetStatus("已另存为 PNG：" + Path.GetFileName(dialog.FileName), StatusTone.Success);
                }
                catch (Exception error)
                {
                    SetStatus("保存 PNG 失败：" + error.Message, StatusTone.Error);
                }
            }
        }

        private void ImportTemplateQuick(object sender, EventArgs e)
        {
            Template added = AssetImport.PickTemplate(this, library);
            if (added != null)
            {
                ReloadLibraryViews(added, currentFont);
                RefreshPreview();
                SetStatus("已导入新素材「" + added.Name + "」。", StatusTone.Success);
            }
        }

        private void ManageLibrary(object sender, EventArgs e)
        {
            using (var dialog = new LibraryDialog(library, currentTemplate, currentFont))
            {
                bool confirmed = dialog.ShowDialog(this) == DialogResult.OK;
                ReloadLibraryViews(confirmed ? dialog.SelectedTemplate : currentTemplate,
                    confirmed ? dialog.SelectedFont : currentFont);
                RefreshPreview();
            }
        }

        /* ── Keyboard Shortcuts (Never hijack text input; Esc exits input cleanly) ── */
        private void OnInputKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.A)
            {
                input.SelectAll();
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Escape)
            {
                preview.Focus();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.Enter))
            {
                if (generateButton.Enabled || CanGenerate)
                {
                    generateButton.TriggerVisualPress();
                    motion.TriggerRippleAtControl(generateButton, 0.92f);
                    GenerateAndCopy();
                }
                return true;
            }

            // Never hijack single-letter tool shortcuts while typing inside the text box or dropdown!
            if (!input.InnerBox.Focused && !moreFonts.Focused)
            {
                if (keyData == Keys.V)
                {
                    SetEditMode(CanvasEditMode.Move, true);
                    motion.TriggerRippleAtControl(toolChoiceGroup, 0.85f);
                    return true;
                }
                if (keyData == Keys.T)
                {
                    SetEditMode(CanvasEditMode.Text, true);
                    motion.TriggerRippleAtControl(toolChoiceGroup, 0.85f);
                    return true;
                }
            }

            return base.ProcessCmdKey(ref message, keyData);
        }

        /* ── Global Hotkey Wiring ── */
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
            shortcutButton.Text = hotkeys.Active.HasValue
                ? ("快捷键 " + hotkeys.Active.Value + (temporary ? "(临时)" : ""))
                : "设置快捷键";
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

        private void SetShortcutStatus(string message, bool error)
        {
            SetStatus(message, error ? StatusTone.Error : StatusTone.Success);
        }

        private void SetStatus(string message, StatusTone tone)
        {
            status.SetMessage(message, tone);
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
                else if (Enabled) selectionShortcut.Replace(currentTemplate, currentFont, textStyle, active.Key, CurrentBubbleOverride());
                return;
            }
            base.WndProc(ref message);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                previewTimer.Dispose();
                dragRenderTimer.Dispose();
                motion.Dispose();
                previewMenu.Dispose();
                DisposeFontPreviewCache();
                preview.Picture = null;
                if (result != null) result.Dispose();
                if (original != null) original.Dispose();
                if (appIcon != null) appIcon.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
