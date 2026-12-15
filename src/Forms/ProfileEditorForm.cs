using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using LiteRDP.Controls;
using LiteRDP.Models;
using LiteRDP.Services;

namespace LiteRDP.Forms
{
    /// <summary>
    /// Диалог настройки профиля виртуалки: доступы, фиксированное разрешение + SmartSizing,
    /// параметры локального окна и гибкий проброс устройств.
    /// </summary>
    public sealed class ProfileEditorForm : Form
    {
        private readonly VmProfile _source;
        private HostResourcesSnapshot _resources;
        private ToolTip _toolTip;
        private bool _updatingPresets;
        private bool _updatingWinSize;

        // Вкладка 1: Подключение
        private TextBox _txtName;
        private TextBox _txtGroup;
        private TextBox _txtHost;
        private NumericUpDown _numPort;
        private TextBox _txtUsername;
        private TextBox _txtPassword;
        private ThemedCheckBox _chkShowPassword;
        private TextBox _txtDomain;
        private ThemedCheckBox _chkAutoReconnect;
        private ThemedCheckBox _chkAdminConsole;
        private ComboBox _cmbHypervisor;
        private ThemedCheckBox _chkHyperVAutoStart;
        private ThemedCheckBox _chkHyperVAutoIp;
        private ComboBox _cmbHyperVVmName;
        private Button _btnRefreshHyperV;
        private Button _btnHyperVAdmins;
        private Button _btnBrowseVmx;
        private Label _lblHvHint;
        private bool _updatingHypervisor;

        // Вкладка 2: Экран и Окно
        private ComboBox _cmbRemotePreset;
        private NumericUpDown _numRemoteW;
        private NumericUpDown _numRemoteH;
        private ComboBox _cmbColorDepth;
        private ThemedCheckBox _chkSmartSizing;
        private ThemedCheckBox _chkUseMultimon;
        private ComboBox _cmbWinPreset;
        private ComboBox _cmbAspectRatio;
        private NumericUpDown _numWinW;
        private NumericUpDown _numWinH;
        private ThemedCheckBox _chkLockSize;
        private ThemedCheckBox _chkRememberBounds;
        private ThemedCheckBox _chkTopMost;
        private ThemedCheckBox _chkBorderless;
        private TabControl _tabs;
        private ComboBox _cmbKeyboardHook;
        private ThemedCheckBox _chkFontSmoothing;
        private ThemedCheckBox _chkWallpaper;
        private ThemedCheckBox _chkDirectX;
        private ThemedCheckBox _chkBgScroll;

        // Вкладка 3: Устройства и Ресурсы
        private ThemedCheckBox _chkClipboard;
        private ComboBox _cmbAudioMode;
        private ComboBox _cmbAudioQuality;
        private ThemedCheckBox _chkMicrophone;
        private ComboBox _cmbDriveMode;
        private ThemedCheckedListBox _clbDrives;
        private ThemedCheckBox _chkDynamicDrives;
        private ThemedCheckBox _chkPrinters;
        private ThemedCheckBox _chkPorts;
        private ThemedCheckBox _chkSmartCards;
        private ComboBox _cmbCameraMode;
        private ThemedCheckedListBox _clbCameras;
        private ComboBox _cmbDeviceMode;
        private ThemedCheckedListBox _clbDevices;
        private ThemedCheckBox _chkDynamicDevices;
        private Button _btnRescanDevices;

        public VmProfile ResultProfile { get; private set; }

        public ProfileEditorForm(VmProfile existing)
        {
            _source = existing != null ? existing : new VmProfile();
            InitializeUi();
            LoadHostDevicesAsyncFriendly();
            PopulateFromProfile(_source);
            ThemeService.ApplyToForm(this);
        }

        public void SelectTab(int index)
        {
            if (_tabs != null && index >= 0 && index < _tabs.TabPages.Count)
            {
                _tabs.SelectedIndex = index;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ThemeService.ApplyDarkTitleBar(Handle, ThemeService.IsDark);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            ClampToWorkingArea();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ClampToWorkingArea();
        }

        private void ClampToWorkingArea()
        {
            Rectangle wa = Screen.FromControl(this).WorkingArea;
            int frameW = Math.Max(0, Width - ClientSize.Width);
            int frameH = Math.Max(0, Height - ClientSize.Height);
            int maxW = Math.Max(320, wa.Width - frameW - 8);
            int maxH = Math.Max(320, wa.Height - frameH - 8);
            if (ClientSize.Width > maxW || ClientSize.Height > maxH)
            {
                ClientSize = new Size(Math.Min(ClientSize.Width, maxW), Math.Min(ClientSize.Height, maxH));
            }
            if (Left < wa.Left) Left = wa.Left;
            if (Top < wa.Top) Top = wa.Top;
            if (Right > wa.Right) Left = Math.Max(wa.Left, wa.Right - Width);
            if (Bottom > wa.Bottom) Top = Math.Max(wa.Top, wa.Bottom - Height);
        }

        private int MeasureTextWidth(string text, Font font)
        {
            return TextRenderer.MeasureText(
                text ?? "",
                font ?? Font,
                new Size(2000, 100),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
        }

        private void InitializeUi()
        {
            Text = string.IsNullOrWhiteSpace(_source.Host) && string.IsNullOrWhiteSpace(_source.Name)
                ? Loc.T("ed.new_vm")
                : Loc.Tf("ed.edit_vm", string.IsNullOrWhiteSpace(_source.Name) ? _source.Host : _source.Name);

            Icon = Program.GetAppIcon();
            Font = new Font("Segoe UI", 9.5f);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(724, 665);

            _toolTip = new ToolTip
            {
                InitialDelay = 200,
                AutoPopDelay = 12000,
                ReshowDelay = 100,
                ShowAlways = true
            };

            TabControl tabs = new ThemedTabControl
            {
                Location = new Point(12, 12),
                Size = new Size(700, 594),
                Font = Font,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
            };
            _tabs = tabs;
            Controls.Add(tabs);

            TabPage tabConn = new TabPage(Loc.T("ed.tab_conn")) { Padding = new Padding(12), AutoScroll = true, Font = Font };
            TabPage tabDisplay = new TabPage(Loc.T("ed.tab_display")) { Padding = new Padding(12), Font = Font };
            TabPage tabDevices = new TabPage(Loc.T("ed.tab_devices")) { Padding = new Padding(8), AutoScroll = true, Font = Font };

            tabs.TabPages.Add(tabConn);
            tabs.TabPages.Add(tabDisplay);
            tabs.TabPages.Add(tabDevices);

            BuildConnectionTab(tabConn);
            BuildDisplayTab(tabDisplay);
            BuildDevicesTab(tabDevices);

            string expText = Loc.T("ed.btn_lrdp");
            string saveText = Loc.T("ed.btn_save");
            string cancelText = Loc.T("ed.btn_cancel");
            int expW = Math.Max(155, MeasureTextWidth(expText, Font) + 22);
            int saveW = Math.Max(120, MeasureTextWidth(saveText, Font) + 22);
            int cancelW = Math.Max(120, MeasureTextWidth(cancelText, Font) + 22);

            Button btnCancel = new ThemedButton
            {
                Text = cancelText,
                Size = new Size(cancelW, 32),
                Location = new Point(ClientSize.Width - 12 - cancelW, 618),
                DialogResult = DialogResult.Cancel,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right
            };

            Button btnSave = new ThemedButton
            {
                Text = saveText,
                Tag = "theme:primary",
                Size = new Size(saveW, 32),
                Location = new Point(btnCancel.Left - 12 - saveW, 618),
                BackColor = Color.FromArgb(25, 118, 210),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right
            };
            btnSave.FlatAppearance.BorderSize = 0;
            btnSave.Click += OnSaveClick;

            Button btnExportLrdp = new ThemedButton
            {
                Text = expText,
                Size = new Size(Math.Min(expW, btnSave.Left - 24), 32),
                Location = new Point(12, 618),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left
            };
            btnExportLrdp.Click += OnExportLrdpClick;
            _toolTip.SetToolTip(btnExportLrdp, Loc.T("btn.lrdp.hint"));

            Controls.Add(btnExportLrdp);
            Controls.Add(btnSave);
            Controls.Add(btnCancel);
            AcceptButton = btnSave;
            CancelButton = btnCancel;
        }

        private void BuildConnectionTab(TabPage page)
        {
            int y = 10;
            int lblX = 14;
            int rightEdge = 666;
            string[] leftKeys = new string[]
            {
                "ed.lbl_name", "ed.lbl_group", "ed.lbl_host",
                "ed.lbl_user", "ed.lbl_pass", "ed.lbl_domain"
            };
            int maxLblW = 0;
            foreach (string key in leftKeys)
            {
                maxLblW = Math.Max(maxLblW, MeasureTextWidth(Loc.T(key), Font));
            }
            int inpX = Math.Max(180, lblX + maxLblW + 14);
            int inpW = Math.Max(220, rightEdge - inpX);

            AddLabel(page, Loc.T("ed.lbl_name"), lblX, y + 3);
            _txtName = AddTextBox(page, inpX, y, inpW);
            y += 34;

            AddLabel(page, Loc.T("ed.lbl_group"), lblX, y + 3);
            _txtGroup = AddTextBox(page, inpX, y, inpW);
            y += 34;

            AddLabel(page, Loc.T("ed.lbl_host"), lblX, y + 3);
            _numPort = new ThemedNumericUpDown
            {
                Location = new Point(rightEdge - 68, y),
                Size = new Size(68, 25),
                Minimum = 1,
                Maximum = 65535,
                Value = 3389
            };
            Label lblPort = AddLabel(page, Loc.T("ed.lbl_port"), rightEdge - 120, y + 3);
            int portLblW = MeasureTextWidth(lblPort.Text, Font);
            lblPort.Left = _numPort.Left - 8 - portLblW;
            _txtHost = AddTextBox(page, inpX, y, Math.Max(140, lblPort.Left - 10 - inpX));
            page.Controls.Add(_numPort);
            y += 34;

            AddLabel(page, Loc.T("ed.lbl_user"), lblX, y + 3);
            _txtUsername = AddTextBox(page, inpX, y, inpW);
            y += 34;

            AddLabel(page, Loc.T("ed.lbl_pass"), lblX, y + 3);
            _chkShowPassword = new ThemedCheckBox
            {
                Text = Loc.T("ed.chk_show_pass"),
                Font = Font,
                AutoSize = true
            };
            page.Controls.Add(_chkShowPassword);
            int showPassRoom = Math.Max(128, _chkShowPassword.GetPreferredSize(Size.Empty).Width + 4);
            _chkShowPassword.Location = new Point(rightEdge - showPassRoom, y + 3);
            _txtPassword = AddTextBox(page, inpX, y, Math.Max(160, _chkShowPassword.Left - 10 - inpX));
            _txtPassword.UseSystemPasswordChar = true;
            _chkShowPassword.CheckedChanged += delegate
            {
                _txtPassword.UseSystemPasswordChar = !_chkShowPassword.Checked;
            };
            y += 34;

            AddLabel(page, Loc.T("ed.lbl_domain"), lblX, y + 3);
            _txtDomain = AddTextBox(page, inpX, y, inpW);
            y += 34;

            string secText = Loc.T("ed.lbl_sec_info");
            Size secMeasured = TextRenderer.MeasureText(
                secText,
                Font,
                new Size(inpW, 0),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            int secH = Math.Max(22, secMeasured.Height + 4);
            Label lblSecInfo = new Label
            {
                Text = secText,
                Tag = "theme:muted",
                ForeColor = Color.FromArgb(95, 105, 120),
                Location = new Point(inpX, y),
                Size = new Size(inpW, secH),
                UseMnemonic = false
            };
            page.Controls.Add(lblSecInfo);
            y += secH + 6;

            _chkAutoReconnect = new ThemedCheckBox
            {
                Text = Loc.T("ed.chk_autoreconnect"),
                Location = new Point(inpX, y),
                AutoSize = true
            };
            page.Controls.Add(_chkAutoReconnect);
            y += 26;

            _chkAdminConsole = new ThemedCheckBox
            {
                Text = Loc.T("ed.chk_admin"),
                Location = new Point(inpX, y),
                AutoSize = true
            };
            page.Controls.Add(_chkAdminConsole);
            y += 30;

            int grpW = 672;
            GroupBox grpHv = new ThemedGroupBox
            {
                Text = Loc.T("ed.grp_hv"),
                Font = Font,
                Location = new Point(10, y),
                Size = new Size(grpW, 174)
            };
            page.Controls.Add(grpHv);

            Label lblHv = AddLabel(grpHv, Loc.T("ed.lbl_hv"), 14, 27);
            Label lblHvVm = AddLabel(grpHv, Loc.T("ed.lbl_hv_vm"), 14, 60);
            int hvInpX = Math.Max(168, 14 + Math.Max(MeasureTextWidth(lblHv.Text, Font), MeasureTextWidth(lblHvVm.Text, Font)) + 10);

            string hvAdminsText = Loc.T("ed.btn_hv_admins");
            string browseVmxText = Loc.T("ed.btn_browse_vmx");
            int hvActionW = Math.Max(194, Math.Max(MeasureTextWidth(hvAdminsText, Font), MeasureTextWidth(browseVmxText, Font)) + 20);
            int hvActionX = grpW - 14 - hvActionW;

            _cmbHypervisor = new ThemedComboBox
            {
                Location = new Point(hvInpX, 24),
                Size = new Size(Math.Max(160, hvActionX - 10 - hvInpX), 25),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbHypervisor.Items.AddRange(new object[]
            {
                Loc.T("ed.hv_none"),
                Loc.T("ed.hv_hyperv"),
                Loc.T("ed.hv_vbox"),
                Loc.T("ed.hv_vmware")
            });
            _cmbHypervisor.SelectedIndexChanged += OnHypervisorTypeChanged;
            grpHv.Controls.Add(_cmbHypervisor);

            _btnHyperVAdmins = new ThemedButton
            {
                Text = hvAdminsText,
                Location = new Point(hvActionX, 23),
                Size = new Size(hvActionW, 27),
                Visible = false
            };
            _btnHyperVAdmins.Click += delegate { HyperVService.AddCurrentUserToHyperVAdmins(this); };
            grpHv.Controls.Add(_btnHyperVAdmins);

            _btnBrowseVmx = new ThemedButton
            {
                Text = browseVmxText,
                Location = new Point(hvActionX, 23),
                Size = new Size(hvActionW, 27),
                Visible = false
            };
            _btnBrowseVmx.Click += OnBrowseVmxClick;
            grpHv.Controls.Add(_btnBrowseVmx);

            string refreshText = Loc.T("ed.btn_refresh");
            int refreshW = Math.Max(118, MeasureTextWidth(refreshText, Font) + 20);
            _btnRefreshHyperV = new ThemedButton
            {
                Text = refreshText,
                Location = new Point(grpW - 14 - refreshW, 56),
                Size = new Size(refreshW, 27)
            };
            _btnRefreshHyperV.Click += delegate { RefreshHypervisorVmList(true); };
            grpHv.Controls.Add(_btnRefreshHyperV);

            _cmbHyperVVmName = new ThemedComboBox
            {
                Location = new Point(hvInpX, 57),
                Size = new Size(Math.Max(160, _btnRefreshHyperV.Left - 8 - hvInpX), 25),
                DropDownStyle = ComboBoxStyle.DropDown
            };
            grpHv.Controls.Add(_cmbHyperVVmName);

            _chkHyperVAutoStart = new ThemedCheckBox
            {
                Text = Loc.T("ed.chk_hv_start"),
                Font = new Font(Font, FontStyle.Bold),
                Location = new Point(14, 93),
                AutoSize = true
            };
            grpHv.Controls.Add(_chkHyperVAutoStart);

            _chkHyperVAutoIp = new ThemedCheckBox
            {
                Text = Loc.T("ed.chk_hv_ip"),
                Font = Font,
                AutoSize = true
            };
            grpHv.Controls.Add(_chkHyperVAutoIp);

            int startW = _chkHyperVAutoStart.GetPreferredSize(Size.Empty).Width;
            int ipW = _chkHyperVAutoIp.GetPreferredSize(Size.Empty).Width;
            int hintY;
            if (14 + startW + 18 + ipW <= grpW - 14)
            {
                int ipX = Math.Max(14 + startW + 18, Math.Min(405, grpW - 14 - ipW));
                _chkHyperVAutoIp.Location = new Point(ipX, 93);
                hintY = 122;
                grpHv.Height = 172;
            }
            else
            {
                _chkHyperVAutoIp.Location = new Point(14, 118);
                hintY = 146;
                grpHv.Height = 196;
            }

            _lblHvHint = new Label
            {
                Text = "",
                Tag = "theme:muted",
                ForeColor = Color.FromArgb(90, 100, 115),
                Location = new Point(14, hintY),
                Size = new Size(grpW - 28, 42),
                UseMnemonic = false
            };
            grpHv.Controls.Add(_lblHvHint);
        }

        private void BuildDisplayTab(TabPage page)
        {
            int grpW = 672;
            GroupBox grpRemote = new ThemedGroupBox
            {
                Text = Loc.T("ed.grp_remote"),
                Font = Font,
                Location = new Point(10, 8),
                Size = new Size(grpW, 184)
            };
            page.Controls.Add(grpRemote);

            Label lblRemotePreset = AddLabel(grpRemote, Loc.T("ed.lbl_remote_preset"), 16, 30);
            Label lblRemoteWh = AddLabel(grpRemote, Loc.T("ed.lbl_wh"), 16, 66);
            int remoteInpX = Math.Max(180, 16 + Math.Max(MeasureTextWidth(lblRemotePreset.Text, Font), MeasureTextWidth(lblRemoteWh.Text, Font)) + 10);

            _cmbColorDepth = new ThemedComboBox
            {
                Location = new Point(grpW - 14 - 84, 27),
                Size = new Size(84, 25),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbColorDepth.Items.AddRange(new object[] { "32-bit", "24-bit", "16-bit" });
            grpRemote.Controls.Add(_cmbColorDepth);

            Label lblColor = AddLabel(grpRemote, Loc.T("ed.lbl_color"), _cmbColorDepth.Left - 150, 30);
            int colorRoom = Math.Max(150, MeasureTextWidth(lblColor.Text, Font) + 10);
            lblColor.Left = _cmbColorDepth.Left - colorRoom;

            _cmbRemotePreset = new ThemedComboBox
            {
                Location = new Point(remoteInpX, 27),
                Size = new Size(Math.Max(140, lblColor.Left - 14 - remoteInpX), 25),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbRemotePreset.Items.AddRange(new object[]
            {
                "1920 x 1080 (Full HD)",
                "2560 x 1440 (2K)",
                "1600 x 900",
                "1366 x 768",
                "1280 x 720 (HD)",
                Loc.T("ed.custom")
            });
            _cmbRemotePreset.SelectedIndexChanged += OnRemotePresetChanged;
            grpRemote.Controls.Add(_cmbRemotePreset);

            _numRemoteW = new ThemedNumericUpDown { Location = new Point(remoteInpX, 63), Size = new Size(85, 25), Minimum = 640, Maximum = 7680, Value = 1920 };
            Label lblX = new Label { Text = "x", Location = new Point(remoteInpX + 92, 66), AutoSize = true };
            _numRemoteH = new ThemedNumericUpDown { Location = new Point(remoteInpX + 108, 63), Size = new Size(85, 25), Minimum = 480, Maximum = 4320, Value = 1080 };
            _numRemoteW.ValueChanged += OnRemoteDimensionChanged;
            _numRemoteH.ValueChanged += OnRemoteDimensionChanged;
            grpRemote.Controls.Add(_numRemoteW);
            grpRemote.Controls.Add(lblX);
            grpRemote.Controls.Add(_numRemoteH);

            _chkSmartSizing = new ThemedCheckBox
            {
                Text = Loc.T("ed.chk_smart"),
                Font = new Font(Font, FontStyle.Bold),
                Location = new Point(16, 102),
                AutoSize = true
            };
            grpRemote.Controls.Add(_chkSmartSizing);

            Label lblHint = new Label
            {
                Text = Loc.T("ed.lbl_smart_hint"),
                Tag = "theme:muted",
                ForeColor = Color.FromArgb(90, 100, 115),
                Location = new Point(36, 126),
                Size = new Size(grpW - 50, 22),
                UseMnemonic = false
            };
            grpRemote.Controls.Add(lblHint);

            _chkUseMultimon = new ThemedCheckBox
            {
                Text = Loc.T("ed.chk_multimon"),
                Location = new Point(16, 152),
                AutoSize = true
            };
            grpRemote.Controls.Add(_chkUseMultimon);

            GroupBox grpWin = new ThemedGroupBox
            {
                Text = Loc.T("ed.grp_win"),
                Font = Font,
                Location = new Point(10, 198),
                Size = new Size(grpW, 218)
            };
            page.Controls.Add(grpWin);

            Label lblWinPreset = AddLabel(grpWin, Loc.T("ed.lbl_win_preset"), 16, 30);
            Label lblWinWh = AddLabel(grpWin, Loc.T("ed.lbl_wh"), 16, 66);
            int winInpX = Math.Max(180, 16 + Math.Max(MeasureTextWidth(lblWinPreset.Text, Font), MeasureTextWidth(lblWinWh.Text, Font)) + 10);

            _cmbAspectRatio = new ThemedComboBox
            {
                Location = new Point(grpW - 14 - 160, 27),
                Size = new Size(160, 25),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbAspectRatio.Items.AddRange(new object[]
            {
                Loc.T("ed.ratio_auto"),
                "16:9",
                "16:10",
                "4:3",
                "21:9",
                Loc.T("ed.ratio_free")
            });
            _cmbAspectRatio.SelectedIndexChanged += OnAspectRatioChanged;
            grpWin.Controls.Add(_cmbAspectRatio);

            Label lblRatio = AddLabel(grpWin, Loc.T("ed.lbl_ratio"), _cmbAspectRatio.Left - 105, 30);
            int ratioRoom = Math.Max(105, MeasureTextWidth(lblRatio.Text, Font) + 10);
            lblRatio.Left = _cmbAspectRatio.Left - ratioRoom;

            _cmbWinPreset = new ThemedComboBox
            {
                Location = new Point(winInpX, 27),
                Size = new Size(Math.Max(140, lblRatio.Left - 14 - winInpX), 25),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbWinPreset.Items.AddRange(new object[]
            {
                "320 x 180",
                "400 x 225",
                "480 x 270 (25%)",
                "640 x 360 (33%)",
                "800 x 450",
                "960 x 540 (50%)",
                "1280 x 720 (67%)",
                "1600 x 900",
                "1920 x 1080 (100%)",
                Loc.T("ed.custom")
            });
            _cmbWinPreset.SelectedIndexChanged += OnWindowPresetChanged;
            grpWin.Controls.Add(_cmbWinPreset);

            _numWinW = new ThemedNumericUpDown { Location = new Point(winInpX, 63), Size = new Size(85, 25), Minimum = 160, Maximum = 7680, Value = 1280 };
            Label lblX2 = new Label { Text = "x", Location = new Point(winInpX + 92, 66), AutoSize = true };
            _numWinH = new ThemedNumericUpDown { Location = new Point(winInpX + 108, 63), Size = new Size(85, 25), Minimum = 90, Maximum = 4320, Value = 720 };
            _numWinW.ValueChanged += OnWindowWidthChanged;
            _numWinH.ValueChanged += OnWindowHeightChanged;
            grpWin.Controls.Add(_numWinW);
            grpWin.Controls.Add(lblX2);
            grpWin.Controls.Add(_numWinH);

            int quickStartX = Math.Max(394, _numWinH.Right + 12);
            int quickStep = Math.Max(60, (grpW - 14 - quickStartX + 4) / 4);
            AddQuickSizeBtn(grpWin, "320x180", quickStartX, 62, 320, 180);
            AddQuickSizeBtn(grpWin, "480x270", quickStartX + quickStep, 62, 480, 270);
            AddQuickSizeBtn(grpWin, "640x360", quickStartX + quickStep * 2, 62, 640, 360);
            AddQuickSizeBtn(grpWin, "960x540", quickStartX + quickStep * 3, 62, 960, 540);

            _chkLockSize = new ThemedCheckBox
            {
                Text = Loc.T("ed.chk_lock"),
                Location = new Point(16, 102),
                AutoSize = true
            };
            _chkRememberBounds = new ThemedCheckBox
            {
                Text = Loc.T("ed.chk_remember"),
                Location = new Point(16, 130),
                AutoSize = true
            };
            _chkTopMost = new ThemedCheckBox
            {
                Text = Loc.T("ed.chk_topmost"),
                Location = new Point(16, 158),
                AutoSize = true
            };
            _chkBorderless = new ThemedCheckBox
            {
                Text = Loc.T("ed.chk_borderless"),
                Location = new Point(16, 186),
                AutoSize = true
            };

            grpWin.Controls.Add(_chkLockSize);
            grpWin.Controls.Add(_chkRememberBounds);
            grpWin.Controls.Add(_chkTopMost);
            grpWin.Controls.Add(_chkBorderless);

            GroupBox grpInput = new ThemedGroupBox
            {
                Text = Loc.T("ed.grp_input"),
                Font = Font,
                Location = new Point(10, 424),
                Size = new Size(grpW, 125)
            };
            page.Controls.Add(grpInput);

            Label lblKeys = AddLabel(grpInput, Loc.T("ed.lbl_keys"), 16, 28);
            int kbInpX = Math.Max(180, 16 + MeasureTextWidth(lblKeys.Text, Font) + 10);
            _cmbKeyboardHook = new ThemedComboBox
            {
                Location = new Point(kbInpX, 25),
                Size = new Size(Math.Max(220, grpInput.Width - 16 - kbInpX), 25),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbKeyboardHook.Items.AddRange(new object[]
            {
                Loc.T("ed.kb_local"),
                Loc.T("ed.kb_remote"),
                Loc.T("ed.kb_fullscreen")
            });
            grpInput.Controls.Add(_cmbKeyboardHook);

            _chkFontSmoothing = new ThemedCheckBox { Text = Loc.T("ed.chk_cleartype"), Location = new Point(16, 62), AutoSize = true };
            _chkWallpaper = new ThemedCheckBox { Text = Loc.T("ed.chk_wallpaper"), AutoSize = true };
            _chkDirectX = new ThemedCheckBox { Text = Loc.T("ed.chk_directx"), Location = new Point(16, 90), AutoSize = true };
            _chkBgScroll = new ThemedCheckBox { Text = Loc.T("ed.chk_bg_scroll"), AutoSize = true };

            grpInput.Controls.Add(_chkFontSmoothing);
            grpInput.Controls.Add(_chkWallpaper);
            grpInput.Controls.Add(_chkDirectX);
            grpInput.Controls.Add(_chkBgScroll);

            int col1MaxW = Math.Max(_chkFontSmoothing.GetPreferredSize(Size.Empty).Width, _chkDirectX.GetPreferredSize(Size.Empty).Width);
            int col2MaxW = Math.Max(_chkWallpaper.GetPreferredSize(Size.Empty).Width, _chkBgScroll.GetPreferredSize(Size.Empty).Width);
            int col2X = Math.Max(310, 16 + col1MaxW + 20);
            if (col2X + col2MaxW > grpW - 14)
            {
                col2X = Math.Max(16 + col1MaxW + 12, grpW - 14 - col2MaxW);
            }
            _chkWallpaper.Location = new Point(col2X, 62);
            _chkBgScroll.Location = new Point(col2X, 90);
        }

        private void BuildDevicesTab(TabPage page)
        {
            int grpW = 672;
            GroupBox grpAudio = new ThemedGroupBox
            {
                Text = Loc.T("ed.grp_audio"),
                Font = Font,
                Location = new Point(10, 6),
                Size = new Size(grpW, 114)
            };
            page.Controls.Add(grpAudio);

            _chkClipboard = new ThemedCheckBox
            {
                Text = Loc.T("ed.chk_clipboard"),
                Location = new Point(14, 22),
                AutoSize = true,
                UseMnemonic = false
            };
            grpAudio.Controls.Add(_chkClipboard);

            Label lblAudio = AddLabel(grpAudio, Loc.T("ed.lbl_audio"), 14, 55);
            int audioModeX = Math.Max(118, 14 + MeasureTextWidth(lblAudio.Text, Font) + 10);

            Label lblAudioQ = AddLabel(grpAudio, Loc.T("ed.lbl_audio_q"), grpW - 300, 55);
            int audioQRoom = Math.Max(78, MeasureTextWidth(lblAudioQ.Text, Font) + 10);

            int availCombos = (grpW - 14) - audioModeX - 12 - audioQRoom;
            int audioQualW = Math.Max(170, Math.Min(232, availCombos - Math.Min(212, availCombos / 2)));

            _cmbAudioQuality = new ThemedComboBox
            {
                Location = new Point(grpW - 14 - audioQualW, 52),
                Size = new Size(audioQualW, 25),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbAudioQuality.Items.AddRange(new object[]
            {
                Loc.T("ed.audio_q_dyn"),
                Loc.T("ed.audio_q_med"),
                Loc.T("ed.audio_q_high")
            });
            grpAudio.Controls.Add(_cmbAudioQuality);

            lblAudioQ.Left = _cmbAudioQuality.Left - audioQRoom;

            _cmbAudioMode = new ThemedComboBox
            {
                Location = new Point(audioModeX, 52),
                Size = new Size(Math.Max(130, lblAudioQ.Left - 12 - audioModeX), 25),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbAudioMode.Items.AddRange(new object[]
            {
                Loc.T("ed.audio_local"),
                Loc.T("ed.audio_remote"),
                Loc.T("ed.audio_off")
            });
            grpAudio.Controls.Add(_cmbAudioMode);

            _chkMicrophone = new ThemedCheckBox
            {
                Text = Loc.T("ed.chk_mic"),
                Location = new Point(14, 84),
                AutoSize = true
            };
            grpAudio.Controls.Add(_chkMicrophone);

            GroupBox grpDrives = new ThemedGroupBox
            {
                Text = Loc.T("ed.grp_drives"),
                Font = Font,
                Location = new Point(10, 126),
                Size = new Size(grpW, 148)
            };
            page.Controls.Add(grpDrives);

            Label lblDriveMode = AddLabel(grpDrives, Loc.T("ed.lbl_drive_mode"), 14, 25);
            int drvModeX = Math.Max(128, 14 + MeasureTextWidth(lblDriveMode.Text, Font) + 10);

            string rescanText = Loc.T("ed.btn_rescan");
            int rescanW = Math.Max(162, MeasureTextWidth(rescanText, Font) + 20);
            _btnRescanDevices = new ThemedButton
            {
                Text = rescanText,
                Location = new Point(grpW - 14 - rescanW, 20),
                Size = new Size(rescanW, 27)
            };
            _btnRescanDevices.Click += delegate
            {
                LoadHostDevicesAsyncFriendly();
                PopulateDeviceListsFromSnapshot(_source);
            };
            grpDrives.Controls.Add(_btnRescanDevices);

            _cmbDriveMode = new ThemedComboBox
            {
                Location = new Point(drvModeX, 22),
                Size = new Size(Math.Max(160, _btnRescanDevices.Left - 12 - drvModeX), 25),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbDriveMode.Items.AddRange(new object[]
            {
                Loc.T("ed.drv_none"),
                Loc.T("ed.drv_all"),
                Loc.T("ed.drv_sel")
            });
            _cmbDriveMode.SelectedIndexChanged += delegate
            {
                _clbDrives.Enabled = (_cmbDriveMode.SelectedIndex == 2);
            };
            grpDrives.Controls.Add(_cmbDriveMode);

            _clbDrives = new ThemedCheckedListBox
            {
                Location = new Point(14, 54),
                Size = new Size(grpW - 28, 62)
            };
            grpDrives.Controls.Add(_clbDrives);

            _chkDynamicDrives = new ThemedCheckBox
            {
                Text = Loc.T("ed.chk_dyn_drives"),
                Location = new Point(14, 122),
                AutoSize = true
            };
            grpDrives.Controls.Add(_chkDynamicDrives);

            GroupBox grpPeripherals = new ThemedGroupBox
            {
                Text = Loc.T("ed.grp_periph"),
                Font = Font,
                Location = new Point(10, 280),
                Size = new Size(grpW, 266)
            };
            page.Controls.Add(grpPeripherals);

            _chkPrinters = new ThemedCheckBox { Text = Loc.T("ed.chk_printers"), Location = new Point(14, 22), AutoSize = true };
            _chkPorts = new ThemedCheckBox { Text = Loc.T("ed.chk_ports"), AutoSize = true };
            _chkSmartCards = new ThemedCheckBox { Text = Loc.T("ed.chk_smartcards"), AutoSize = true };
            grpPeripherals.Controls.Add(_chkPrinters);
            grpPeripherals.Controls.Add(_chkPorts);
            grpPeripherals.Controls.Add(_chkSmartCards);
            _chkPorts.Location = new Point(Math.Max(150, _chkPrinters.Left + _chkPrinters.GetPreferredSize(Size.Empty).Width + 22), 22);
            _chkSmartCards.Location = new Point(Math.Max(320, _chkPorts.Left + _chkPorts.GetPreferredSize(Size.Empty).Width + 22), 22);

            Label lblCams = AddLabel(grpPeripherals, Loc.T("ed.lbl_cams"), 14, 55);
            Label lblPnp = AddLabel(grpPeripherals, Loc.T("ed.lbl_pnp"), 14, 143);
            int periphModeX = Math.Max(132, 14 + Math.Max(MeasureTextWidth(lblCams.Text, Font), MeasureTextWidth(lblPnp.Text, Font)) + 10);
            int periphModeW = Math.Min(260, grpW - 14 - periphModeX);

            _cmbCameraMode = new ThemedComboBox
            {
                Location = new Point(periphModeX, 52),
                Size = new Size(periphModeW, 25),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbCameraMode.Items.AddRange(new object[]
            {
                Loc.T("ed.cam_none"),
                Loc.T("ed.cam_all"),
                Loc.T("ed.cam_sel")
            });
            _cmbCameraMode.SelectedIndexChanged += delegate
            {
                _clbCameras.Enabled = (_cmbCameraMode.SelectedIndex == 2);
            };
            grpPeripherals.Controls.Add(_cmbCameraMode);

            _clbCameras = new ThemedCheckedListBox
            {
                Location = new Point(14, 82),
                Size = new Size(grpW - 28, 52)
            };
            grpPeripherals.Controls.Add(_clbCameras);

            _cmbDeviceMode = new ThemedComboBox
            {
                Location = new Point(periphModeX, 140),
                Size = new Size(periphModeW, 25),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbDeviceMode.Items.AddRange(new object[]
            {
                Loc.T("ed.pnp_none"),
                Loc.T("ed.pnp_all"),
                Loc.T("ed.pnp_sel")
            });
            _cmbDeviceMode.SelectedIndexChanged += delegate
            {
                _clbDevices.Enabled = (_cmbDeviceMode.SelectedIndex == 2);
            };
            grpPeripherals.Controls.Add(_cmbDeviceMode);

            _clbDevices = new ThemedCheckedListBox
            {
                Location = new Point(14, 170),
                Size = new Size(grpW - 28, 66)
            };
            grpPeripherals.Controls.Add(_clbDevices);

            _chkDynamicDevices = new ThemedCheckBox
            {
                Text = Loc.T("ed.chk_dyn_pnp"),
                Location = new Point(14, 241),
                AutoSize = true
            };
            grpPeripherals.Controls.Add(_chkDynamicDevices);
        }

        private void AddQuickSizeBtn(Control parent, string text, int x, int y, int w, int h)
        {
            Button btn = new ThemedButton
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(62, 25),
                Font = new Font("Segoe UI", 8.2f),
                Padding = new Padding(0)
            };
            _toolTip.SetToolTip(btn, Loc.Tf("ed.quick_size_hint", w, h));
            btn.Click += delegate
            {
                _updatingWinSize = true;
                _numWinW.Value = w;
                _numWinH.Value = h;
                SyncWindowPresetDropdownFromDimensions();
                _updatingWinSize = false;
            };
            parent.Controls.Add(btn);
        }

        private static Label AddLabel(Control parent, string text, int x, int y)
        {
            Label lbl = new Label
            {
                Text = text,
                Location = new Point(x, y),
                AutoSize = true,
                UseMnemonic = false
            };
            parent.Controls.Add(lbl);
            return lbl;
        }

        private static TextBox AddTextBox(Control parent, int x, int y, int width)
        {
            TextBox tb = new TextBox
            {
                Location = new Point(x, y),
                Size = new Size(width, 25),
                BorderStyle = BorderStyle.FixedSingle
            };
            DarkBorderHelper.Attach(tb);
            parent.Controls.Add(tb);
            return tb;
        }

        private void LoadHostDevicesAsyncFriendly()
        {
            try
            {
                Cursor.Current = Cursors.WaitCursor;
                _resources = RdpAxHost.ScanHostResources();
            }
            catch
            {
                _resources = new HostResourcesSnapshot();
            }
            finally
            {
                Cursor.Current = Cursors.Default;
            }
        }

        private void PopulateFromProfile(VmProfile p)
        {
            _txtName.Text = p.Name ?? "";
            _txtGroup.Text = p.Group ?? "";
            _txtHost.Text = p.Host ?? "";
            _numPort.Value = Math.Max(1, Math.Min(65535, p.Port));
            _txtUsername.Text = p.Username ?? "";
            _txtPassword.Text = StorageService.DecryptPassword(p.EncryptedPassword);
            _txtDomain.Text = p.Domain ?? "";
            _chkAutoReconnect.Checked = p.AutoReconnect;
            _chkAdminConsole.Checked = p.ConnectToAdminConsole;

            _updatingHypervisor = true;
            _cmbHypervisor.SelectedIndex = Math.Max(0, Math.Min(3, (int)p.Hypervisor));
            _chkHyperVAutoStart.Checked = p.HyperVAutoStart;
            _chkHyperVAutoIp.Checked = p.HyperVAutoDetectIp;
            UpdateHypervisorControlsState();
            RefreshHypervisorVmList(false);
            _cmbHyperVVmName.Text = p.HyperVVmName ?? "";
            _updatingHypervisor = false;

            _updatingPresets = true;
            _numRemoteW.Value = Math.Max(_numRemoteW.Minimum, Math.Min(_numRemoteW.Maximum, p.RemoteWidth));
            _numRemoteH.Value = Math.Max(_numRemoteH.Minimum, Math.Min(_numRemoteH.Maximum, p.RemoteHeight));
            SyncPresetDropdownFromDimensions();
            _updatingPresets = false;

            _cmbColorDepth.SelectedIndex = p.ColorDepth == 16 ? 2 : (p.ColorDepth == 24 ? 1 : 0);
            _chkSmartSizing.Checked = p.SmartSizing;
            _chkUseMultimon.Checked = p.UseMultimon;

            _updatingWinSize = true;
            SelectAspectRatioByKey(p.WindowAspectRatio);
            _numWinW.Value = Math.Max(_numWinW.Minimum, Math.Min(_numWinW.Maximum, p.WindowWidth));
            _numWinH.Value = Math.Max(_numWinH.Minimum, Math.Min(_numWinH.Maximum, p.WindowHeight));
            SyncWindowPresetDropdownFromDimensions();
            _updatingWinSize = false;

            _chkLockSize.Checked = p.LockWindowSize;
            _chkRememberBounds.Checked = p.RememberWindowBounds;
            _chkTopMost.Checked = p.TopMost;
            _chkBorderless.Checked = p.Borderless;
            _cmbKeyboardHook.SelectedIndex = Math.Max(0, Math.Min(2, p.KeyboardHookMode));
            _chkFontSmoothing.Checked = p.EnableFontSmoothing;
            _chkWallpaper.Checked = p.EnableWallpaper;
            _chkDirectX.Checked = p.RedirectDirectX;
            _chkBgScroll.Checked = p.AllowBackgroundScroll;

            _chkClipboard.Checked = p.RedirectClipboard;
            _cmbAudioMode.SelectedIndex = Math.Max(0, Math.Min(2, p.AudioMode));
            _cmbAudioQuality.SelectedIndex = Math.Max(0, Math.Min(2, p.AudioQuality));
            _chkMicrophone.Checked = p.RedirectMicrophone;

            _cmbDriveMode.SelectedIndex = (int)p.DriveMode;
            _clbDrives.Enabled = (p.DriveMode == ResourceRedirectMode.Selected);
            _chkDynamicDrives.Checked = p.RedirectDynamicDrives;

            _chkPrinters.Checked = p.RedirectPrinters;
            _chkPorts.Checked = p.RedirectPorts;
            _chkSmartCards.Checked = p.RedirectSmartCards;

            _cmbCameraMode.SelectedIndex = (int)p.CameraMode;
            _clbCameras.Enabled = (p.CameraMode == ResourceRedirectMode.Selected);

            _cmbDeviceMode.SelectedIndex = (int)p.DeviceMode;
            _clbDevices.Enabled = (p.DeviceMode == ResourceRedirectMode.Selected);
            _chkDynamicDevices.Checked = p.RedirectDynamicDevices;

            PopulateDeviceListsFromSnapshot(p);
        }

        private void PopulateDeviceListsFromSnapshot(VmProfile p)
        {
            if (_resources == null) _resources = new HostResourcesSnapshot();

            HashSet<string> savedDrives = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (p.SelectedDrives != null)
            {
                foreach (string d in p.SelectedDrives)
                {
                    string n = RdpAxHost.NormalizeDriveLetter(d);
                    if (!string.IsNullOrEmpty(n)) savedDrives.Add(n);
                }
            }

            _clbDrives.Items.Clear();
            foreach (HostDriveInfo drive in _resources.Drives)
            {
                bool check = savedDrives.Contains(drive.Letter);
                _clbDrives.Items.Add(new ListEntry(drive.Letter, drive.DisplayName), check);
            }
            foreach (string extra in savedDrives)
            {
                bool exists = false;
                foreach (HostDriveInfo d in _resources.Drives)
                {
                    if (string.Equals(d.Letter, extra, StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
                }
                if (!exists)
                {
                    _clbDrives.Items.Add(new ListEntry(extra, Loc.Tf("ed.drv_disconnected", extra)), true);
                }
            }

            HashSet<string> savedCameras = new HashSet<string>(p.SelectedCameraIds ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
            _clbCameras.Items.Clear();
            foreach (HostCameraInfo cam in _resources.Cameras)
            {
                _clbCameras.Items.Add(new ListEntry(cam.InstanceId, cam.DisplayName), savedCameras.Contains(cam.InstanceId));
            }
            if (_clbCameras.Items.Count == 0)
            {
                _clbCameras.Items.Add(new ListEntry("", Loc.T("ed.no_cams")), false);
            }

            HashSet<string> savedDevices = new HashSet<string>(p.SelectedDeviceIds ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
            _clbDevices.Items.Clear();
            foreach (HostDeviceInfo dev in _resources.Devices)
            {
                _clbDevices.Items.Add(new ListEntry(dev.InstanceId, dev.DisplayName), savedDevices.Contains(dev.InstanceId));
            }
            if (_clbDevices.Items.Count == 0)
            {
                _clbDevices.Items.Add(new ListEntry("", Loc.T("ed.no_pnp")), false);
            }
        }

        private void OnRemotePresetChanged(object sender, EventArgs e)
        {
            if (_updatingPresets) return;
            _updatingPresets = true;
            switch (_cmbRemotePreset.SelectedIndex)
            {
                case 0: _numRemoteW.Value = 1920; _numRemoteH.Value = 1080; break;
                case 1: _numRemoteW.Value = 2560; _numRemoteH.Value = 1440; break;
                case 2: _numRemoteW.Value = 1600; _numRemoteH.Value = 900; break;
                case 3: _numRemoteW.Value = 1366; _numRemoteH.Value = 768; break;
                case 4: _numRemoteW.Value = 1280; _numRemoteH.Value = 720; break;
            }
            _updatingPresets = false;
        }

        private void OnRemoteDimensionChanged(object sender, EventArgs e)
        {
            if (_updatingPresets) return;
            _updatingPresets = true;
            SyncPresetDropdownFromDimensions();
            _updatingPresets = false;

            if (!_updatingWinSize && string.Equals(GetSelectedAspectRatioKey(), "Auto", StringComparison.OrdinalIgnoreCase))
            {
                RecalculateHeightFromWidth();
            }
        }

        private void OnWindowPresetChanged(object sender, EventArgs e)
        {
            if (_updatingWinSize) return;
            _updatingWinSize = true;
            switch (_cmbWinPreset.SelectedIndex)
            {
                case 0: _numWinW.Value = 320; _numWinH.Value = 180; break;
                case 1: _numWinW.Value = 400; _numWinH.Value = 225; break;
                case 2: _numWinW.Value = 480; _numWinH.Value = 270; break;
                case 3: _numWinW.Value = 640; _numWinH.Value = 360; break;
                case 4: _numWinW.Value = 800; _numWinH.Value = 450; break;
                case 5: _numWinW.Value = 960; _numWinH.Value = 540; break;
                case 6: _numWinW.Value = 1280; _numWinH.Value = 720; break;
                case 7: _numWinW.Value = 1600; _numWinH.Value = 900; break;
                case 8: _numWinW.Value = 1920; _numWinH.Value = 1080; break;
            }
            _updatingWinSize = false;
        }

        private void OnAspectRatioChanged(object sender, EventArgs e)
        {
            if (_updatingWinSize) return;
            RecalculateHeightFromWidth();
        }

        private void OnWindowWidthChanged(object sender, EventArgs e)
        {
            if (_updatingWinSize) return;
            RecalculateHeightFromWidth();
        }

        private void OnWindowHeightChanged(object sender, EventArgs e)
        {
            if (_updatingWinSize) return;
            _updatingWinSize = true;
            double ratio = GetSelectedAspectRatioValue();
            if (ratio > 0.0)
            {
                int w = (int)Math.Round((double)_numWinH.Value * ratio);
                w = Math.Max((int)_numWinW.Minimum, Math.Min((int)_numWinW.Maximum, w));
                _numWinW.Value = w;
            }
            SyncWindowPresetDropdownFromDimensions();
            _updatingWinSize = false;
        }

        private void RecalculateHeightFromWidth()
        {
            _updatingWinSize = true;
            double ratio = GetSelectedAspectRatioValue();
            if (ratio > 0.0)
            {
                int h = (int)Math.Round((double)_numWinW.Value / ratio);
                h = Math.Max((int)_numWinH.Minimum, Math.Min((int)_numWinH.Maximum, h));
                _numWinH.Value = h;
            }
            SyncWindowPresetDropdownFromDimensions();
            _updatingWinSize = false;
        }

        private double GetSelectedAspectRatioValue()
        {
            switch (_cmbAspectRatio.SelectedIndex)
            {
                case 0: // Как у ВМ (авто)
                    return _numRemoteH.Value > 0 ? ((double)_numRemoteW.Value / (double)_numRemoteH.Value) : (16.0 / 9.0);
                case 1: return 16.0 / 9.0;
                case 2: return 16.0 / 10.0;
                case 3: return 4.0 / 3.0;
                case 4: return 21.0 / 9.0;
                default: return 0.0;
            }
        }

        private string GetSelectedAspectRatioKey()
        {
            switch (_cmbAspectRatio.SelectedIndex)
            {
                case 0: return "Auto";
                case 1: return "16:9";
                case 2: return "16:10";
                case 3: return "4:3";
                case 4: return "21:9";
                default: return "Free";
            }
        }

        private void SelectAspectRatioByKey(string key)
        {
            if (string.Equals(key, "16:9", StringComparison.OrdinalIgnoreCase)) _cmbAspectRatio.SelectedIndex = 1;
            else if (string.Equals(key, "16:10", StringComparison.OrdinalIgnoreCase)) _cmbAspectRatio.SelectedIndex = 2;
            else if (string.Equals(key, "4:3", StringComparison.OrdinalIgnoreCase)) _cmbAspectRatio.SelectedIndex = 3;
            else if (string.Equals(key, "21:9", StringComparison.OrdinalIgnoreCase)) _cmbAspectRatio.SelectedIndex = 4;
            else if (string.Equals(key, "Free", StringComparison.OrdinalIgnoreCase)) _cmbAspectRatio.SelectedIndex = 5;
            else _cmbAspectRatio.SelectedIndex = 0;
        }

        private void SyncWindowPresetDropdownFromDimensions()
        {
            int w = (int)_numWinW.Value;
            int h = (int)_numWinH.Value;
            if (w == 320 && h == 180) _cmbWinPreset.SelectedIndex = 0;
            else if (w == 400 && h == 225) _cmbWinPreset.SelectedIndex = 1;
            else if (w == 480 && h == 270) _cmbWinPreset.SelectedIndex = 2;
            else if (w == 640 && h == 360) _cmbWinPreset.SelectedIndex = 3;
            else if (w == 800 && h == 450) _cmbWinPreset.SelectedIndex = 4;
            else if (w == 960 && h == 540) _cmbWinPreset.SelectedIndex = 5;
            else if (w == 1280 && h == 720) _cmbWinPreset.SelectedIndex = 6;
            else if (w == 1600 && h == 900) _cmbWinPreset.SelectedIndex = 7;
            else if (w == 1920 && h == 1080) _cmbWinPreset.SelectedIndex = 8;
            else _cmbWinPreset.SelectedIndex = 9;
        }

        private void SyncPresetDropdownFromDimensions()
        {
            int w = (int)_numRemoteW.Value;
            int h = (int)_numRemoteH.Value;
            if (w == 1920 && h == 1080) _cmbRemotePreset.SelectedIndex = 0;
            else if (w == 2560 && h == 1440) _cmbRemotePreset.SelectedIndex = 1;
            else if (w == 1600 && h == 900) _cmbRemotePreset.SelectedIndex = 2;
            else if (w == 1366 && h == 768) _cmbRemotePreset.SelectedIndex = 3;
            else if (w == 1280 && h == 720) _cmbRemotePreset.SelectedIndex = 4;
            else _cmbRemotePreset.SelectedIndex = 5;
        }

        private void OnExportLrdpClick(object sender, EventArgs e)
        {
            VmProfile built = BuildProfileFromInputs();
            if (built == null) return;
            MainForm.PromptSaveLrdp(this, built);
        }

        private void OnSaveClick(object sender, EventArgs e)
        {
            VmProfile built = BuildProfileFromInputs();
            if (built == null) return;
            ResultProfile = built;
            DialogResult = DialogResult.OK;
            Close();
        }

        private HypervisorType GetSelectedHypervisor()
        {
            int idx = _cmbHypervisor != null ? _cmbHypervisor.SelectedIndex : 0;
            if (idx < 0 || idx > 3) idx = 0;
            return (HypervisorType)idx;
        }

        private void OnHypervisorTypeChanged(object sender, EventArgs e)
        {
            if (_updatingHypervisor) return;
            UpdateHypervisorControlsState();
            RefreshHypervisorVmList(false);
        }

        private void UpdateHypervisorControlsState()
        {
            HypervisorType hv = GetSelectedHypervisor();
            bool enabled = (hv != HypervisorType.None);
            _cmbHyperVVmName.Enabled = enabled;
            _btnRefreshHyperV.Enabled = enabled;
            _chkHyperVAutoStart.Enabled = enabled;
            _chkHyperVAutoIp.Enabled = enabled;
            _btnHyperVAdmins.Visible = (hv == HypervisorType.HyperV);
            _btnBrowseVmx.Visible = (hv == HypervisorType.VMware);

            switch (hv)
            {
                case HypervisorType.HyperV:
                    _lblHvHint.Text = Loc.T("ed.hv_hint_hyperv");
                    break;
                case HypervisorType.VirtualBox:
                    _lblHvHint.Text = Loc.T("ed.hv_hint_vbox");
                    break;
                case HypervisorType.VMware:
                    _lblHvHint.Text = Loc.T("ed.hv_hint_vmware");
                    break;
                default:
                    _lblHvHint.Text = Loc.T("ed.hv_hint_none");
                    break;
            }
        }

        private void OnBrowseVmxClick(object sender, EventArgs e)
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Title = Loc.T("ed.vmx_title");
                ofd.Filter = Loc.T("ed.vmx_filter");
                if (ofd.ShowDialog(this) == DialogResult.OK)
                {
                    _cmbHyperVVmName.Text = ofd.FileName;
                }
            }
        }

        private void RefreshHypervisorVmList(bool notifyOnFailure)
        {
            HypervisorType hv = GetSelectedHypervisor();
            string current = _cmbHyperVVmName.Text;
            _cmbHyperVVmName.Items.Clear();

            if (hv == HypervisorType.None)
            {
                return;
            }

            bool accessDenied;
            bool unavailable;
            List<HypervisorVmItem> items = HypervisorService.ListVms(hv, out accessDenied, out unavailable);
            foreach (HypervisorVmItem item in items)
            {
                _cmbHyperVVmName.Items.Add(item);
            }
            if (!string.IsNullOrEmpty(current))
            {
                _cmbHyperVVmName.Text = current;
            }

            if (notifyOnFailure)
            {
                if (accessDenied && hv == HypervisorType.HyperV)
                {
                    MessageBox.Show(
                        this,
                        Loc.T("ed.hv_list_denied"),
                        "LiteRDP — Hyper-V",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                }
                else if (unavailable)
                {
                    string hint = hv == HypervisorType.HyperV
                        ? Loc.T("ed.hv_unavail_hyperv")
                        : (hv == HypervisorType.VirtualBox
                            ? Loc.T("ed.hv_unavail_vbox")
                            : Loc.T("ed.hv_unavail_vmware"));
                    MessageBox.Show(this, hint, "LiteRDP", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
        }

        private VmProfile BuildProfileFromInputs()
        {
            string host = _txtHost.Text.Trim();
            HypervisorType hvType = GetSelectedHypervisor();
            string hvVmName = (_cmbHyperVVmName.Text ?? "").Trim();
            HypervisorVmItem selectedItem = _cmbHyperVVmName.SelectedItem as HypervisorVmItem;
            if (selectedItem != null && string.Equals(selectedItem.ToString(), hvVmName, StringComparison.Ordinal))
            {
                hvVmName = selectedItem.Id;
            }

            bool hvStart = (hvType != HypervisorType.None) && _chkHyperVAutoStart.Checked;
            bool hvAutoIp = (hvType != HypervisorType.None) && _chkHyperVAutoIp.Checked;

            if ((hvStart || hvAutoIp) && string.IsNullOrEmpty(hvVmName))
            {
                MessageBox.Show(this, Loc.T("ed.val_hv_vm"), "LiteRDP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _cmbHyperVVmName.Focus();
                return null;
            }

            if (string.IsNullOrEmpty(host) && !hvAutoIp)
            {
                MessageBox.Show(this, Loc.T("ed.val_host"), "LiteRDP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _txtHost.Focus();
                return null;
            }

            VmProfile p = new VmProfile();
            p.Id = _source.Id;
            p.Name = !string.IsNullOrWhiteSpace(_txtName.Text)
                ? _txtName.Text.Trim()
                : (!string.IsNullOrEmpty(host) ? host : hvVmName);
            p.Group = _txtGroup.Text.Trim();
            p.Host = host;
            p.Port = (int)_numPort.Value;
            p.Username = _txtUsername.Text.Trim();
            p.Domain = _txtDomain.Text.Trim();
            p.EncryptedPassword = StorageService.EncryptPassword(_txtPassword.Text);
            p.AutoReconnect = _chkAutoReconnect.Checked;
            p.ConnectToAdminConsole = _chkAdminConsole.Checked;

            p.Hypervisor = hvType;
            p.HyperVAutoStart = hvStart;
            p.HyperVAutoDetectIp = hvAutoIp;
            p.HyperVVmName = hvVmName;

            p.RemoteWidth = (int)_numRemoteW.Value;
            p.RemoteHeight = (int)_numRemoteH.Value;
            p.ColorDepth = _cmbColorDepth.SelectedIndex == 2 ? 16 : (_cmbColorDepth.SelectedIndex == 1 ? 24 : 32);
            p.SmartSizing = _chkSmartSizing.Checked;
            p.UseMultimon = _chkUseMultimon.Checked;

            p.WindowWidth = (int)_numWinW.Value;
            p.WindowHeight = (int)_numWinH.Value;
            p.WindowAspectRatio = GetSelectedAspectRatioKey();
            p.LastWindowX = _source.LastWindowX;
            p.LastWindowY = _source.LastWindowY;
            p.LockWindowSize = _chkLockSize.Checked;
            p.RememberWindowBounds = _chkRememberBounds.Checked;
            p.TopMost = _chkTopMost.Checked;
            p.Borderless = _chkBorderless.Checked;
            p.WindowOpacity = _source.WindowOpacity;

            p.KeyboardHookMode = Math.Max(0, _cmbKeyboardHook.SelectedIndex);
            p.EnableFontSmoothing = _chkFontSmoothing.Checked;
            p.EnableWallpaper = _chkWallpaper.Checked;
            p.RedirectDirectX = _chkDirectX.Checked;
            p.AllowBackgroundScroll = _chkBgScroll.Checked;

            p.RedirectClipboard = _chkClipboard.Checked;
            p.AudioMode = Math.Max(0, _cmbAudioMode.SelectedIndex);
            p.AudioQuality = Math.Max(0, _cmbAudioQuality.SelectedIndex);
            p.RedirectMicrophone = _chkMicrophone.Checked;

            p.DriveMode = (ResourceRedirectMode)Math.Max(0, _cmbDriveMode.SelectedIndex);
            p.SelectedDrives = CollectCheckedKeys(_clbDrives);
            p.RedirectDynamicDrives = _chkDynamicDrives.Checked;

            p.RedirectPrinters = _chkPrinters.Checked;
            p.RedirectPorts = _chkPorts.Checked;
            p.RedirectSmartCards = _chkSmartCards.Checked;

            p.CameraMode = (ResourceRedirectMode)Math.Max(0, _cmbCameraMode.SelectedIndex);
            p.SelectedCameraIds = CollectCheckedKeys(_clbCameras);

            p.DeviceMode = (ResourceRedirectMode)Math.Max(0, _cmbDeviceMode.SelectedIndex);
            p.SelectedDeviceIds = CollectCheckedKeys(_clbDevices);
            p.RedirectDynamicDevices = _chkDynamicDevices.Checked;

            p.Normalize();
            return p;
        }

        private static List<string> CollectCheckedKeys(CheckedListBox clb)
        {
            List<string> result = new List<string>();
            foreach (object item in clb.CheckedItems)
            {
                ListEntry entry = item as ListEntry;
                if (entry != null && !string.IsNullOrEmpty(entry.Key))
                {
                    result.Add(entry.Key);
                }
            }
            return result;
        }

        private sealed class ListEntry
        {
            public string Key { get; private set; }
            public string Label { get; private set; }

            public ListEntry(string key, string label)
            {
                Key = key;
                Label = label;
            }

            public override string ToString()
            {
                return Label;
            }
        }
    }
}
