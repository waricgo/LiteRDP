using System;
using System.Drawing;
using System.Windows.Forms;
using LiteRDP.Controls;
using LiteRDP.Services;

namespace LiteRDP.Forms
{
    /// <summary>
    /// Модальный диалог ввода мастер-пароля для зашифрованного экспорта/импорта бэкапа (.lrdpbak).
    /// </summary>
    public sealed class BackupPasswordDialog : Form
    {
        private readonly bool _requireConfirm;
        private TextBox _txtPass;
        private TextBox _txtConfirm;
        private ThemedCheckBox _chkShow;

        public string MasterPassword
        {
            get { return _txtPass != null ? _txtPass.Text : ""; }
        }

        public BackupPasswordDialog(bool isExport)
        {
            _requireConfirm = isExport;
            InitializeUi();
            ThemeService.ApplyToForm(this);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ThemeService.ApplyDarkTitleBar(Handle, ThemeService.IsDark);
        }

        private int MeasureTextWidth(string text)
        {
            return TextRenderer.MeasureText(
                text ?? "",
                Font,
                new Size(2000, 100),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
        }

        private void InitializeUi()
        {
            Text = _requireConfirm ? Loc.T("bak.export_title") : Loc.T("bak.import_title");
            Icon = Program.GetAppIcon();
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleMode = AutoScaleMode.Font;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;

            int dlgW = 476;
            int margin = 16;
            int promptW = dlgW - margin * 2;
            string promptText = _requireConfirm ? Loc.T("bak.prompt_export") : Loc.T("bak.prompt_import");
            Size promptMeasured = TextRenderer.MeasureText(
                promptText,
                Font,
                new Size(promptW, 0),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            int promptH = Math.Max(34, promptMeasured.Height + 6);

            Label lblPrompt = new Label
            {
                Text = promptText,
                Location = new Point(margin, 14),
                Size = new Size(promptW, promptH),
                UseMnemonic = false
            };
            Controls.Add(lblPrompt);

            int y = 14 + promptH + 10;
            string passText = Loc.T("bak.lbl_pass");
            Label lblPass = new Label
            {
                Text = passText,
                Location = new Point(margin, y + 3),
                AutoSize = true,
                UseMnemonic = false
            };
            Controls.Add(lblPass);

            int maxLblW = MeasureTextWidth(passText);
            Label lblConfirm = null;
            if (_requireConfirm)
            {
                string confirmText = Loc.T("bak.lbl_confirm");
                lblConfirm = new Label
                {
                    Text = confirmText,
                    AutoSize = true,
                    UseMnemonic = false
                };
                maxLblW = Math.Max(maxLblW, MeasureTextWidth(confirmText));
            }

            int inpX = Math.Max(200, margin + maxLblW + 14);
            int inpW = Math.Max(180, dlgW - margin - inpX);
            if (inpX + inpW + margin > dlgW)
            {
                dlgW = inpX + inpW + margin;
                lblPrompt.Width = dlgW - margin * 2;
            }

            _txtPass = new TextBox
            {
                Location = new Point(inpX, y),
                Size = new Size(inpW, 25),
                BorderStyle = BorderStyle.FixedSingle,
                UseSystemPasswordChar = true
            };
            DarkBorderHelper.Attach(_txtPass);
            Controls.Add(_txtPass);
            y += 34;

            if (_requireConfirm && lblConfirm != null)
            {
                lblConfirm.Location = new Point(margin, y + 3);
                Controls.Add(lblConfirm);

                _txtConfirm = new TextBox
                {
                    Location = new Point(inpX, y),
                    Size = new Size(inpW, 25),
                    BorderStyle = BorderStyle.FixedSingle,
                    UseSystemPasswordChar = true
                };
                DarkBorderHelper.Attach(_txtConfirm);
                Controls.Add(_txtConfirm);
                y += 34;
            }

            _chkShow = new ThemedCheckBox
            {
                Text = Loc.T("ed.chk_show_pass"),
                Location = new Point(inpX, y),
                AutoSize = true
            };
            _chkShow.CheckedChanged += delegate
            {
                bool hide = !_chkShow.Checked;
                _txtPass.UseSystemPasswordChar = hide;
                if (_txtConfirm != null) _txtConfirm.UseSystemPasswordChar = hide;
            };
            Controls.Add(_chkShow);
            y += Math.Max(34, _chkShow.GetPreferredSize(Size.Empty).Height + 12);

            string okText = _requireConfirm ? Loc.T("ed.btn_save") : Loc.T("btn.import");
            string cancelText = Loc.T("ed.btn_cancel");
            int okW = Math.Max(100, TextRenderer.MeasureText(okText, Font, new Size(int.MaxValue, 30), TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width + 20);
            int cancelW = Math.Max(100, TextRenderer.MeasureText(cancelText, Font, new Size(int.MaxValue, 30), TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width + 20);

            Button btnCancel = new ThemedButton
            {
                Text = cancelText,
                Location = new Point(dlgW - margin - cancelW, y),
                Size = new Size(cancelW, 30),
                DialogResult = DialogResult.Cancel
            };

            Button btnOk = new ThemedButton
            {
                Text = okText,
                Tag = "theme:primary",
                Location = new Point(btnCancel.Left - 8 - okW, y),
                Size = new Size(okW, 30),
                FlatStyle = FlatStyle.Flat
            };
            btnOk.FlatAppearance.BorderSize = 0;
            btnOk.Click += OnOkClick;

            Controls.Add(btnOk);
            Controls.Add(btnCancel);
            AcceptButton = btnOk;
            CancelButton = btnCancel;
            ClientSize = new Size(dlgW, y + 30 + 16);
        }

        private void OnOkClick(object sender, EventArgs e)
        {
            if (string.IsNullOrEmpty(_txtPass.Text))
            {
                MessageBox.Show(this, Loc.T("bak.err_empty"), "LiteRDP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _txtPass.Focus();
                return;
            }
            if (_requireConfirm && _txtConfirm != null && _txtPass.Text != _txtConfirm.Text)
            {
                MessageBox.Show(this, Loc.T("bak.err_mismatch"), "LiteRDP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _txtConfirm.Focus();
                return;
            }
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
