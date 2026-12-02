using System;
using System.Drawing;
using System.Windows.Forms;

namespace EmojiGenerator
{
    internal sealed class ShortcutDialog : ModernForm
    {
        private readonly HotkeyRegistration registration;
        private readonly IntPtr ownerHandle;
        private readonly Panel body = new Panel { AutoScroll = true };
        private readonly Label heading = MakeLabel("替换选中文字", Theme.Ink);
        private readonly Label current = MakeLabel("", Theme.InkSecondary);
        private readonly Panel sample = new Panel { BackColor = Theme.MountBg };
        private readonly Label modeLabel = MakeLabel("", Theme.MountMuted);
        private readonly Label chordLabel = MakeLabel("", Theme.MountInk);
        private readonly RoundedButton recordButton = new RoundedButton("按键录入", ButtonVariant.Secondary);
        private readonly Label manualLabel = MakeLabel("手动组合", Theme.InkSecondary);
        private readonly CheckBox ctrl = Modifier("Ctrl");
        private readonly CheckBox alt = Modifier("Alt");
        private readonly CheckBox shift = Modifier("Shift");
        private readonly ModernComboBox mainKey = new ModernComboBox("主键");
        private readonly Label feedback = MakeLabel("", Theme.Muted);
        private readonly EditorialPanel footer = new EditorialPanel { BackColor = Theme.PaperFooter, BorderTop = true };
        private readonly RoundedButton autoButton = new RoundedButton("恢复自动", ButtonVariant.Tonal);
        private readonly RoundedButton cancelButton = new RoundedButton("取消", ButtonVariant.Secondary);
        private readonly RoundedButton saveButton = new RoundedButton("保存", ButtonVariant.Primary);
        private bool updating;
        private bool recording;
        private bool automatic;
        private HotkeyBinding? candidate;

        internal ShortcutDialog(HotkeyRegistration registration, IntPtr ownerHandle)
        {
            this.registration = registration;
            this.ownerHandle = ownerHandle;
            Text = "快捷键设置";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = MaximizeBox = ShowIcon = ShowInTaskbar = false;
            current.Text = "当前生效　" + (registration.Active.HasValue ? registration.Active.Value.ToString() : "暂无可用快捷键");
            for (char key = 'A'; key <= 'Z'; key++) mainKey.Items.Add(key.ToString());
            for (char key = '0'; key <= '9'; key++) mainKey.Items.Add(key.ToString());
            for (int i = 1; i <= 11; i++) mainKey.Items.Add("F" + i);
            cancelButton.DialogResult = DialogResult.Cancel;
            AcceptButton = saveButton;
            CancelButton = cancelButton;

            sample.Controls.AddRange(new Control[] { modeLabel, chordLabel, recordButton });
            body.Controls.AddRange(new Control[] { heading, current, sample, manualLabel, ctrl, alt, shift, mainKey, feedback });
            footer.Controls.AddRange(new Control[] { autoButton, cancelButton, saveButton });
            Controls.AddRange(new Control[] { body, footer });
            body.TabIndex = 0;
            footer.TabIndex = 1;
            sample.TabIndex = 0;
            ctrl.TabIndex = 1; alt.TabIndex = 2; shift.TabIndex = 3; mainKey.TabIndex = 4;
            autoButton.TabIndex = 0; cancelButton.TabIndex = 1; saveButton.TabIndex = 2;
            recordButton.Click += delegate
            {
                if (recording) EndRecording();
                else
                {
                    recording = true;
                    recordButton.Text = "结束录入";
                    saveButton.Enabled = false;
                    ShowFeedback("请按下组合键，Esc 退出录入。也可用下方选项手动组合。", Theme.InkSecondary);
                }
            };
            recordButton.Leave += delegate { if (recording) EndRecording(); };
            Deactivate += delegate { if (recording) EndRecording(); };
            ctrl.CheckedChanged += ManualChange;
            alt.CheckedChanged += ManualChange;
            shift.CheckedChanged += ManualChange;
            mainKey.SelectedIndexChanged += ManualChange;
            autoButton.Click += delegate { SelectAutomatic(); };
            saveButton.Click += delegate
            {
                string error;
                if (!registration.TryApply(ownerHandle, automatic ? null : candidate, out error))
                {
                    ShowFeedback(error, Theme.Error);
                    return;
                }
                DialogResult = DialogResult.OK;
            };

            if (registration.Preferred.HasValue) SelectBinding(registration.Preferred.Value);
            else SelectAutomatic();
            if (registration.Notice.Length > 0) ShowFeedback(registration.Notice, Theme.Error);
            ApplyScale();
            ConfigureLogicalBounds(466, 332, 386, 270);
            PerformSafeLayout();
        }

        private static Label MakeLabel(string text, Color color)
        {
            return new Label { Text = text, ForeColor = color, BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };
        }

        private static CheckBox Modifier(string text)
        {
            var check = new CheckBox { Text = text, AccessibleName = text, ForeColor = Theme.Ink,
                AutoSize = false, FlatStyle = FlatStyle.Flat, BackColor = Theme.Paper };
            check.FlatAppearance.CheckedBackColor = Theme.AccentSoft;
            check.FlatAppearance.BorderColor = Theme.BorderStrong;
            return check;
        }

        private void ShowFeedback(string text, Color color)
        {
            feedback.Text = text;
            feedback.ForeColor = color;
            feedback.AccessibleName = text;
        }

        private void FillFields(HotkeyBinding binding)
        {
            updating = true;
            ctrl.Checked = (binding.Modifiers & Keys.Control) != 0;
            alt.Checked = (binding.Modifiers & Keys.Alt) != 0;
            shift.Checked = (binding.Modifiers & Keys.Shift) != 0;
            int key = (int)binding.Key;
            mainKey.SelectedIndex = key >= (int)Keys.F1 ? 36 + key - (int)Keys.F1
                : (key >= (int)Keys.A ? key - (int)Keys.A : 26 + key - (int)Keys.D0);
            updating = false;
        }

        private void SelectBinding(HotkeyBinding binding)
        {
            FillFields(binding);
            ManualChange(this, EventArgs.Empty);
        }

        private void SelectAutomatic()
        {
            automatic = true;
            candidate = null;
            HotkeyBinding key = HotkeyBinding.Automatic(Keys.A);
            string error;
            bool available = registration.CanApply(ownerHandle, key, out error);
            if (!available)
            {
                key = HotkeyBinding.Automatic(Keys.G);
                available = registration.CanApply(ownerHandle, key, out error);
            }
            FillFields(key);
            modeLabel.Text = "自动选择";
            chordLabel.Text = available ? key.ToString() : "暂无可用组合";
            saveButton.Enabled = available;
            ShowFeedback(available ? "优先使用 Ctrl+Alt+A，被占用时选用 Ctrl+Alt+G。" :
                "自动组合当前不可用，请手动选择其他键。", available ? Theme.Muted : Theme.Error);
        }

        private void ManualChange(object sender, EventArgs e)
        {
            if (updating || mainKey.SelectedIndex < 0) return;
            int i = mainKey.SelectedIndex;
            Keys key = i < 26 ? Keys.A + i : (i < 36 ? Keys.D0 + (i - 26) : Keys.F1 + (i - 36));
            Keys mods = (ctrl.Checked ? Keys.Control : Keys.None) | (alt.Checked ? Keys.Alt : Keys.None) |
                (shift.Checked ? Keys.Shift : Keys.None);
            HotkeyBinding binding;
            string error;
            automatic = false;
            modeLabel.Text = "自定义组合";
            chordLabel.Text = (ctrl.Checked ? "Ctrl+" : "") + (alt.Checked ? "Alt+" : "") +
                (shift.Checked ? "Shift+" : "") + mainKey.SelectedItem;
            bool valid = HotkeyBinding.TryCreate(key | mods, out binding, out error);
            candidate = valid ? (HotkeyBinding?)binding : null;
            saveButton.Enabled = valid && registration.CanApply(ownerHandle, binding, out error);
            ShowFeedback(saveButton.Enabled ? "此组合可用，保存后生效。" : error, saveButton.Enabled ? Theme.Success : Theme.Error);
        }

        private void EndRecording()
        {
            recording = false;
            recordButton.Text = "按键录入";
            if (automatic) SelectAutomatic();
            else ManualChange(this, EventArgs.Empty);
        }

        internal void CaptureCurrent(HotkeyBinding binding)
        {
            if (!recording || !ContainsFocus) return;
            recording = false;
            recordButton.Text = "按键录入";
            SelectBinding(binding);
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keyData)
        {
            if (recording)
            {
                Keys key = keyData & Keys.KeyCode;
                if (keyData == Keys.Escape) { EndRecording(); return true; }
                if (keyData == Keys.Tab || keyData == (Keys.Shift | Keys.Tab))
                {
                    EndRecording();
                    return base.ProcessCmdKey(ref message, keyData);
                }
                if (key == Keys.ControlKey || key == Keys.ShiftKey || key == Keys.Menu) return true;
                HotkeyBinding binding;
                string error;
                if (HotkeyBinding.TryCreate(keyData, out binding, out error)) CaptureCurrent(binding);
                else ShowFeedback(error, Theme.Error);
                return true;
            }
            return base.ProcessCmdKey(ref message, keyData);
        }

        protected override void ApplyScale()
        {
            heading.Font = chordLabel.Font = Ui.Fonts.Title;
            current.Font = manualLabel.Font = modeLabel.Font = feedback.Font = Ui.Fonts.Caption;
            ctrl.Font = alt.Font = shift.Font = Ui.Fonts.Body;
            mainKey.ApplyMetrics(Ui, 32);
            foreach (RoundedButton button in new[] { recordButton, autoButton, cancelButton, saveButton })
            {
                button.ScaleFactor = Ui.Factor;
                button.Font = button == saveButton ? Ui.Fonts.ButtonPrimary : Ui.Fonts.Body;
            }
        }

        protected override void LayoutContent()
        {
            if (Ui == null || ClientSize.Width <= 0) return;
            int pad = Ui.Px(22), gap = Ui.Px(8), w = ClientSize.Width;
            int actionH = Math.Max(Ui.Px(34), Ui.LineHeight(Ui.Fonts.ButtonPrimary, 12));
            int footerH = actionH + Ui.Px(22);
            footer.SetBounds(0, Math.Max(0, ClientSize.Height - footerH), w, footerH);
            int buttonY = (footerH - actionH) / 2;
            int saveW = saveButton.MeasurePreferredWidth(Ui, 16, 80);
            int cancelW = cancelButton.MeasurePreferredWidth(Ui, 14, 72);
            saveButton.SetBounds(w - pad - saveW, buttonY, saveW, actionH);
            cancelButton.SetBounds(saveButton.Left - gap - cancelW, buttonY, cancelW, actionH);
            autoButton.SetBounds(pad, buttonY, autoButton.MeasurePreferredWidth(Ui, 12, 82), actionH);

            body.SetBounds(0, 0, w, footer.Top);
            int titleH = Ui.LineHeight(heading.Font, 2), smallH = Ui.LineHeight(current.Font, 2);
            int cardH = Ui.Px(70), rowH = Math.Max(mainKey.Height, Ui.Px(34));
            int bodyHeight = Ui.Px(15 + 4 + 12 + 12 + 3 + 4 + 4) + titleH + smallH * 4 + cardH + rowH;
            body.AutoScrollMinSize = new Size(0, bodyHeight);
            int x = pad, y = Ui.Px(15) + body.AutoScrollPosition.Y;
            int inner = body.ClientSize.Width - 2 * pad;
            heading.SetBounds(x, y, inner, titleH);
            current.SetBounds(x, heading.Bottom + Ui.Px(4), inner, smallH);
            sample.SetBounds(x, current.Bottom + Ui.Px(12), inner, cardH);
            int inset = Ui.Px(14);
            int recordW = recordButton.MeasurePreferredWidth(Ui, 12, 88);
            recordButton.SetBounds(inner - inset - recordW, (cardH - actionH) / 2, recordW, actionH);
            int textWidth = Math.Max(1, recordButton.Left - inset - gap);
            int textTop = (cardH - smallH - titleH) / 2;
            modeLabel.SetBounds(inset, textTop, textWidth, smallH);
            chordLabel.SetBounds(inset, modeLabel.Bottom, textWidth, titleH);
            manualLabel.SetBounds(x, sample.Bottom + Ui.Px(12), inner, smallH);
            y = manualLabel.Bottom + Ui.Px(3);
            foreach (CheckBox mod in new[] { ctrl, alt, shift })
            {
                int width = Math.Max(Ui.Px(58), mod.GetPreferredSize(Size.Empty).Width + Ui.Px(6));
                mod.SetBounds(x, y, width, rowH);
                x += width + Ui.Px(2);
            }
            mainKey.SetBounds(x + gap, y + (rowH - mainKey.Height) / 2,
                Math.Max(Ui.Px(55), inner + pad - x - gap), mainKey.Height);
            feedback.SetBounds(pad, y + rowH + Ui.Px(4), inner, smallH * 2);
            feedback.TextAlign = ContentAlignment.TopLeft;
        }
    }
}
