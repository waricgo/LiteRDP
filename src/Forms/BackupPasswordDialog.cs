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
        private CheckBox _chkShow;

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

        private void InitializeUi()
        {
            Text = _requireConfirm ? Loc.T("bak.export_title") : Loc.T("bak.import_title");
            Icon = Program.GetAppIcon();
            Font = new Font("Segoe UI", 9.5f);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(430, _requireConfirm ? 215 : 170);

            Label lblPrompt = new Label
            {
                Text = _requireConfirm ? Loc.T("bak.prompt_export") : Loc.T("bak.prompt_import"),
                Location = new Point(16, 14),
                Size = new Size(398, 38)
            };
            Controls.Add(lblPrompt);

            int y = 58;
            Label lblPass = new Label
            {
                Text = Loc.T("bak.lbl_pass"),
                Location = new Point(16, y + 3),
                AutoSize = true
            };
            Controls.Add(lblPass);

            _txtPass = new TextBox
            {
                Location = new Point(160, y),
                Size = new Size(254, 25),
                BorderStyle = BorderStyle.FixedSingle,
                UseSystemPasswordChar = true
            };
            DarkBorderHelper.Attach(_txtPass);
            Controls.Add(_txtPass);
            y += 34;

            if (_requireConfirm)
            {
                Label lblConfirm = new Label
                {
                    Text = Loc.T("bak.lbl_confirm"),
                    Location = new Point(16, y + 3),
                    AutoSize = true
                };
                Controls.Add(lblConfirm);

                _txtConfirm = new TextBox
                {
                    Location = new Point(160, y),
                    Size = new Size(254, 25),
                    BorderStyle = BorderStyle.FixedSingle,
                    UseSystemPasswordChar = true
                };
                DarkBorderHelper.Attach(_txtConfirm);
                Controls.Add(_txtConfirm);
                y += 34;
            }

            _chkShow = new CheckBox
            {
                Text = Loc.T("ed.chk_show_pass"),
                Location = new Point(160, y),
                AutoSize = true
            };
            _chkShow.CheckedChanged += delegate
            {
                bool hide = !_chkShow.Checked;
                _txtPass.UseSystemPasswordChar = hide;
                if (_txtConfirm != null) _txtConfirm.UseSystemPasswordChar = hide;
            };
            Controls.Add(_chkShow);
            y += 36;

            Button btnOk = new ThemedButton
            {
                Text = Loc.T("ed.btn_save"),
                Tag = "theme:primary",
                Location = new Point(206, y),
                Size = new Size(100, 30),
                FlatStyle = FlatStyle.Flat
            };
            if (!_requireConfirm) btnOk.Text = Loc.T("btn.import");
            btnOk.FlatAppearance.BorderSize = 0;
            btnOk.Click += OnOkClick;

            Button btnCancel = new ThemedButton
            {
                Text = Loc.T("ed.btn_cancel"),
                Location = new Point(314, y),
                Size = new Size(100, 30),
                DialogResult = DialogResult.Cancel
            };

            Controls.Add(btnOk);
            Controls.Add(btnCancel);
            AcceptButton = btnOk;
            CancelButton = btnCancel;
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
