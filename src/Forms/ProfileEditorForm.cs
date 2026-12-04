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
        private CheckBox _chkShowPassword;
        private TextBox _txtDomain;
        private CheckBox _chkAutoReconnect;
        private CheckBox _chkAdminConsole;
        private ComboBox _cmbHypervisor;
        private CheckBox _chkHyperVAutoStart;
        private CheckBox _chkHyperVAutoIp;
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
        private CheckBox _chkSmartSizing;
        private ComboBox _cmbWinPreset;
        private ComboBox _cmbAspectRatio;
        private NumericUpDown _numWinW;
        private NumericUpDown _numWinH;
        private CheckBox _chkLockSize;
        private CheckBox _chkRememberBounds;
        private CheckBox _chkTopMost;
        private ComboBox _cmbKeyboardHook;
        private CheckBox _chkFontSmoothing;
        private CheckBox _chkWallpaper;
        private CheckBox _chkDirectX;
        private CheckBox _chkBgScroll;

        // Вкладка 3: Устройства и Ресурсы
        private CheckBox _chkClipboard;
        private ComboBox _cmbAudioMode;
        private ComboBox _cmbAudioQuality;
        private CheckBox _chkMicrophone;
        private ComboBox _cmbDriveMode;
        private CheckedListBox _clbDrives;
        private CheckBox _chkDynamicDrives;
        private CheckBox _chkPrinters;
        private CheckBox _chkPorts;
        private CheckBox _chkSmartCards;
        private ComboBox _cmbCameraMode;
        private CheckedListBox _clbCameras;
        private ComboBox _cmbDeviceMode;
        private CheckedListBox _clbDevices;
        private CheckBox _chkDynamicDevices;
        private Button _btnRescanDevices;

        public VmProfile ResultProfile { get; private set; }

        public ProfileEditorForm(VmProfile existing)
        {
            _source = existing != null ? existing : new VmProfile();
            InitializeUi();
            LoadHostDevicesAsyncFriendly();
            PopulateFromProfile(_source);
        }

        private void InitializeUi()
        {
            Text = string.IsNullOrWhiteSpace(_source.Host) && string.IsNullOrWhiteSpace(_source.Name)
                ? "Новая виртуальная машина"
                : "Настройки: " + (string.IsNullOrWhiteSpace(_source.Name) ? _source.Host : _source.Name);

            Icon = Program.GetAppIcon();
            Font = new Font("Segoe UI", 9.5f);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(710, 625);

            _toolTip = new ToolTip
            {
                InitialDelay = 200,
                AutoPopDelay = 12000,
                ReshowDelay = 100,
                ShowAlways = true
            };

            TabControl tabs = new TabControl
            {
                Location = new Point(12, 12),
                Size = new Size(686, 554),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
            };

            TabPage tabConn = new TabPage("Подключение") { Padding = new Padding(14), AutoScroll = true };
            TabPage tabDisplay = new TabPage("Экран и Окно") { Padding = new Padding(14) };
            TabPage tabDevices = new TabPage("Устройства и Ресурсы") { Padding = new Padding(10), AutoScroll = true };

            BuildConnectionTab(tabConn);
            BuildDisplayTab(tabDisplay);
            BuildDevicesTab(tabDevices);

            tabs.TabPages.Add(tabConn);
            tabs.TabPages.Add(tabDisplay);
            tabs.TabPages.Add(tabDevices);
            Controls.Add(tabs);

            Button btnExportLrdp = new Button
            {
                Text = "Сохранить в .lrdp...",
                Size = new Size(155, 32),
                Location = new Point(12, 578),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left
            };
            btnExportLrdp.Click += OnExportLrdpClick;
            _toolTip.SetToolTip(btnExportLrdp, "Сохранить конфигурацию этой ВМ в отдельный файл .lrdp: двойной клик сразу запустит виртуалку без главного окна.");

            Button btnSave = new Button
            {
                Text = "Сохранить",
                Size = new Size(120, 32),
                Location = new Point(446, 578),
                BackColor = Color.FromArgb(25, 118, 210),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right
            };
            btnSave.FlatAppearance.BorderSize = 0;
            btnSave.Click += OnSaveClick;
            _toolTip.SetToolTip(btnSave, "Сохранить изменения профиля в общий список.");

            Button btnCancel = new Button
            {
                Text = "Отмена",
                Size = new Size(120, 32),
                Location = new Point(578, 578),
                DialogResult = DialogResult.Cancel,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right
            };
            _toolTip.SetToolTip(btnCancel, "Закрыть окно настроек без сохранения изменений.");

            Controls.Add(btnExportLrdp);
            Controls.Add(btnSave);
            Controls.Add(btnCancel);
            AcceptButton = btnSave;
            CancelButton = btnCancel;
        }

        private void BuildConnectionTab(TabPage page)
        {
            int y = 10;
            int lblX = 16;
            int inpX = 180;
            int inpW = 466;

            AddLabel(page, "Название (имя ВМ):", lblX, y + 3);
            _txtName = AddTextBox(page, inpX, y, inpW);
            y += 34;

            AddLabel(page, "Группа / папка:", lblX, y + 3);
            _txtGroup = AddTextBox(page, inpX, y, inpW);
            y += 34;

            AddLabel(page, "Адрес (IP или хост):", lblX, y + 3);
            _txtHost = AddTextBox(page, inpX, y, 344);
            _toolTip.SetToolTip(_txtHost, "IP-адрес или имя ВМ. При включённом автоопределении IP из Hyper-V можно оставить пустым.");
            AddLabel(page, "Порт:", 535, y + 3);
            _numPort = new NumericUpDown
            {
                Location = new Point(582, y),
                Size = new Size(64, 25),
                Minimum = 1,
                Maximum = 65535,
                Value = 3389
            };
            page.Controls.Add(_numPort);
            y += 34;

            AddLabel(page, "Логин (Пользователь):", lblX, y + 3);
            _txtUsername = AddTextBox(page, inpX, y, inpW);
            y += 34;

            AddLabel(page, "Пароль:", lblX, y + 3);
            _txtPassword = AddTextBox(page, inpX, y, 360);
            _txtPassword.UseSystemPasswordChar = true;
            _chkShowPassword = new CheckBox
            {
                Text = "Показать",
                Location = new Point(552, y + 2),
                AutoSize = true
            };
            _chkShowPassword.CheckedChanged += delegate
            {
                _txtPassword.UseSystemPasswordChar = !_chkShowPassword.Checked;
            };
            page.Controls.Add(_chkShowPassword);
            y += 34;

            AddLabel(page, "Домен (если нужен):", lblX, y + 3);
            _txtDomain = AddTextBox(page, inpX, y, inpW);
            y += 36;

            Label lblSecInfo = new Label
            {
                Text = "Пароль шифруется встроенным модулем Windows DPAPI и привязывается к текущему пользователю Windows.",
                ForeColor = Color.FromArgb(95, 105, 120),
                Location = new Point(inpX, y),
                Size = new Size(inpW, 24)
            };
            page.Controls.Add(lblSecInfo);
            y += 28;

            _chkAutoReconnect = new CheckBox
            {
                Text = "Автоматически переподключаться при кратковременном обрыве сети",
                Location = new Point(inpX, y),
                AutoSize = true
            };
            page.Controls.Add(_chkAutoReconnect);
            y += 26;

            _chkAdminConsole = new CheckBox
            {
                Text = "Подключаться к консольной сессии администратора (/admin)",
                Location = new Point(inpX, y),
                AutoSize = true
            };
            page.Controls.Add(_chkAdminConsole);
            y += 32;

            GroupBox grpHv = new GroupBox
            {
                Text = "Интеграция с гипервизором (автозапуск и авто-IP)",
                Location = new Point(12, y),
                Size = new Size(652, 174)
            };

            AddLabel(grpHv, "Гипервизор:", 14, 27);
            _cmbHypervisor = new ComboBox
            {
                Location = new Point(168, 24),
                Size = new Size(268, 25),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbHypervisor.Items.AddRange(new object[]
            {
                "Отключено (только RDP)",
                "Hyper-V (встроенный в Windows)",
                "Oracle VirtualBox",
                "VMware Workstation / Player"
            });
            _cmbHypervisor.SelectedIndexChanged += OnHypervisorTypeChanged;
            _toolTip.SetToolTip(_cmbHypervisor, "Выберите программу, в которой создана ваша виртуальная машина, для её автозапуска и определения IP.");
            grpHv.Controls.Add(_cmbHypervisor);

            _btnHyperVAdmins = new Button
            {
                Text = "Права без UAC",
                Location = new Point(444, 23),
                Size = new Size(194, 27),
                Visible = false
            };
            _toolTip.SetToolTip(_btnHyperVAdmins, "Добавить вашу учётку в группу «Администраторы Hyper-V», чтобы ВМ запускались без окон подтверждения UAC.");
            _btnHyperVAdmins.Click += delegate { HyperVService.AddCurrentUserToHyperVAdmins(this); };
            grpHv.Controls.Add(_btnHyperVAdmins);

            _btnBrowseVmx = new Button
            {
                Text = "Выбрать .vmx...",
                Location = new Point(444, 23),
                Size = new Size(194, 27),
                Visible = false
            };
            _toolTip.SetToolTip(_btnBrowseVmx, "Указать файл конфигурации виртуальной машины VMware (.vmx) вручную.");
            _btnBrowseVmx.Click += OnBrowseVmxClick;
            grpHv.Controls.Add(_btnBrowseVmx);

            AddLabel(grpHv, "ВМ (имя / .vmx):", 14, 60);
            _cmbHyperVVmName = new ComboBox
            {
                Location = new Point(168, 57),
                Size = new Size(364, 25),
                DropDownStyle = ComboBoxStyle.DropDown
            };
            _toolTip.SetToolTip(_cmbHyperVVmName, "Выберите ВМ из списка или введите точное имя (для VMware можно указать путь к .vmx).");
            grpHv.Controls.Add(_cmbHyperVVmName);

            _btnRefreshHyperV = new Button
            {
                Text = "Обновить",
                Location = new Point(538, 56),
                Size = new Size(100, 27)
            };
            _toolTip.SetToolTip(_btnRefreshHyperV, "Считать список ВМ для выбранного гипервизора на этом ПК.");
            _btnRefreshHyperV.Click += delegate { RefreshHypervisorVmList(true); };
            grpHv.Controls.Add(_btnRefreshHyperV);

            _chkHyperVAutoStart = new CheckBox
            {
                Text = "Автоматически запускать ВМ при подключении",
                Font = new Font(Font, FontStyle.Bold),
                Location = new Point(14, 93),
                AutoSize = true
            };
            _toolTip.SetToolTip(_chkHyperVAutoStart, "Если ВМ выключена, сохранена или на паузе — LiteRDP сам запустит её в фоне и дождётся готовности RDP.");
            grpHv.Controls.Add(_chkHyperVAutoStart);

            _chkHyperVAutoIp = new CheckBox
            {
                Text = "Авто-IP из гипервизора",
                Location = new Point(405, 93),
                AutoSize = true
            };
            _toolTip.SetToolTip(_chkHyperVAutoIp, "При каждом подключении автоматически берёт актуальный IPv4-адрес ВМ прямо из гипервизора.");
            grpHv.Controls.Add(_chkHyperVAutoIp);

            _lblHvHint = new Label
            {
                Text = "",
                ForeColor = Color.FromArgb(90, 100, 115),
                Location = new Point(14, 124),
                Size = new Size(624, 38)
            };
            grpHv.Controls.Add(_lblHvHint);

            page.Controls.Add(grpHv);
        }

        private void BuildDisplayTab(TabPage page)
        {
            GroupBox grpRemote = new GroupBox
            {
                Text = "Разрешение внутри виртуалки (фиксированное)",
                Location = new Point(12, 10),
                Size = new Size(652, 165)
            };

            AddLabel(grpRemote, "Пресет экрана ВМ:", 16, 30);
            _cmbRemotePreset = new ComboBox
            {
                Location = new Point(180, 27),
                Size = new Size(240, 25),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbRemotePreset.Items.AddRange(new object[]
            {
                "1920 x 1080 (Full HD)",
                "2560 x 1440 (2K)",
                "1600 x 900",
                "1366 x 768",
                "1280 x 720 (HD)",
                "Произвольное"
            });
            _cmbRemotePreset.SelectedIndexChanged += OnRemotePresetChanged;
            _toolTip.SetToolTip(_cmbRemotePreset, "Фиксированное разрешение рабочего стола внутри самой виртуальной машины.");
            grpRemote.Controls.Add(_cmbRemotePreset);

            AddLabel(grpRemote, "Глубина цвета:", 442, 30);
            _cmbColorDepth = new ComboBox
            {
                Location = new Point(552, 27),
                Size = new Size(84, 25),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbColorDepth.Items.AddRange(new object[] { "32 бита", "24 бита", "16 бит" });
            grpRemote.Controls.Add(_cmbColorDepth);

            AddLabel(grpRemote, "Ширина x Высота:", 16, 66);
            _numRemoteW = new NumericUpDown { Location = new Point(180, 63), Size = new Size(85, 25), Minimum = 640, Maximum = 7680, Value = 1920 };
            Label lblX = new Label { Text = "x", Location = new Point(272, 66), AutoSize = true };
            _numRemoteH = new NumericUpDown { Location = new Point(288, 63), Size = new Size(85, 25), Minimum = 480, Maximum = 4320, Value = 1080 };
            _numRemoteW.ValueChanged += OnRemoteDimensionChanged;
            _numRemoteH.ValueChanged += OnRemoteDimensionChanged;
            grpRemote.Controls.Add(_numRemoteW);
            grpRemote.Controls.Add(lblX);
            grpRemote.Controls.Add(_numRemoteH);

            _chkSmartSizing = new CheckBox
            {
                Text = "Умный автомасштаб — всегда растягивать экран ВМ ровно на всё окно",
                Font = new Font(Font, FontStyle.Bold),
                Location = new Point(16, 102),
                AutoSize = true
            };
            _toolTip.SetToolTip(_chkSmartSizing, "Как бы вы ни меняли размер окна, внутри ВМ всегда остаётся выбранное разрешение, вписанное ровно в окно.");
            grpRemote.Controls.Add(_chkSmartSizing);

            Label lblHint = new Label
            {
                Text = "Как бы вы ни тянули окно, внутри виртуалки сохраняется выбранное разрешение (например 1920x1080).",
                ForeColor = Color.FromArgb(90, 100, 115),
                Location = new Point(36, 128),
                Size = new Size(600, 26)
            };
            grpRemote.Controls.Add(lblHint);
            page.Controls.Add(grpRemote);

            GroupBox grpWin = new GroupBox
            {
                Text = "Окно на локальном мониторе (перед запуском и по умолчанию)",
                Location = new Point(12, 182),
                Size = new Size(652, 195)
            };

            AddLabel(grpWin, "Пресет размера окна:", 16, 30);
            _cmbWinPreset = new ComboBox
            {
                Location = new Point(180, 27),
                Size = new Size(194, 25),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbWinPreset.Items.AddRange(new object[]
            {
                "Мини 320 x 180",
                "Мини 400 x 225",
                "Мини 480 x 270 (25%)",
                "Компакт 640 x 360 (33%)",
                "800 x 450",
                "960 x 540 (50%)",
                "1280 x 720 (67%)",
                "1600 x 900",
                "1920 x 1080 (100%)",
                "Произвольный"
            });
            _cmbWinPreset.SelectedIndexChanged += OnWindowPresetChanged;
            _toolTip.SetToolTip(_cmbWinPreset, "Быстрый выбор размера окна перед запуском, включая минимальные компактные варианты.");
            grpWin.Controls.Add(_cmbWinPreset);

            AddLabel(grpWin, "Пропорции:", 388, 30);
            _cmbAspectRatio = new ComboBox
            {
                Location = new Point(474, 27),
                Size = new Size(162, 25),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbAspectRatio.Items.AddRange(new object[]
            {
                "Как у ВМ (авто)",
                "16:9",
                "16:10",
                "4:3",
                "21:9",
                "Свободно"
            });
            _cmbAspectRatio.SelectedIndexChanged += OnAspectRatioChanged;
            _toolTip.SetToolTip(_cmbAspectRatio, "При изменении ширины или высоты окна вторая сторона автоматически пересчитается по выбранному соотношению сторон.");
            grpWin.Controls.Add(_cmbAspectRatio);

            AddLabel(grpWin, "Ширина x Высота:", 16, 66);
            _numWinW = new NumericUpDown { Location = new Point(180, 63), Size = new Size(85, 25), Minimum = 160, Maximum = 7680, Value = 1280 };
            Label lblX2 = new Label { Text = "x", Location = new Point(272, 66), AutoSize = true };
            _numWinH = new NumericUpDown { Location = new Point(288, 63), Size = new Size(85, 25), Minimum = 90, Maximum = 4320, Value = 720 };
            _numWinW.ValueChanged += OnWindowWidthChanged;
            _numWinH.ValueChanged += OnWindowHeightChanged;
            _toolTip.SetToolTip(_numWinW, "Ширина области экрана ВМ на вашем мониторе (от 160 пикселей).");
            _toolTip.SetToolTip(_numWinH, "Высота области экрана ВМ на вашем мониторе (от 90 пикселей).");
            grpWin.Controls.Add(_numWinW);
            grpWin.Controls.Add(lblX2);
            grpWin.Controls.Add(_numWinH);

            AddQuickSizeBtn(grpWin, "320x180", 388, 62, 320, 180);
            AddQuickSizeBtn(grpWin, "480x270", 453, 62, 480, 270);
            AddQuickSizeBtn(grpWin, "640x360", 518, 62, 640, 360);
            AddQuickSizeBtn(grpWin, "960x540", 583, 62, 960, 540);

            _chkLockSize = new CheckBox
            {
                Text = "Зафиксировать размер окна (запретить растягивание рамки мышью)",
                Location = new Point(16, 102),
                AutoSize = true
            };
            _toolTip.SetToolTip(_chkLockSize, "Блокирует изменение размера окна мышью и кнопку разворачивания (можно переключать и через ПКМ по заголовку окна).");
            _chkRememberBounds = new CheckBox
            {
                Text = "Запоминать последнюю позицию и размер окна при закрытии",
                Location = new Point(16, 130),
                AutoSize = true
            };
            _toolTip.SetToolTip(_chkRememberBounds, "При следующем запуске окно откроется там же и в том же размере.");
            _chkTopMost = new CheckBox
            {
                Text = "Закрепить окно поверх всех остальных окон",
                Location = new Point(16, 158),
                AutoSize = true
            };
            _toolTip.SetToolTip(_chkTopMost, "Окно виртуалки всегда остаётся поверх других программ.");

            grpWin.Controls.Add(_chkLockSize);
            grpWin.Controls.Add(_chkRememberBounds);
            grpWin.Controls.Add(_chkTopMost);
            page.Controls.Add(grpWin);

            GroupBox grpInput = new GroupBox
            {
                Text = "Клавиатура, горячие клавиши и графика",
                Location = new Point(12, 384),
                Size = new Size(652, 125)
            };

            AddLabel(grpInput, "Клавиши и хоткеи:", 16, 28);
            _cmbKeyboardHook = new ComboBox
            {
                Location = new Point(180, 25),
                Size = new Size(456, 25),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbKeyboardHook.Items.AddRange(new object[]
            {
                "На локальном ПК (все хоткеи и мышь всегда на основном ПК)",
                "В окне ВМ (перехватывает Alt+Tab, Win и хоткеи внутри ВМ)",
                "Только в полном экране (как в Royal TS — Alt+S работает на основном ПК)"
            });
            _toolTip.SetToolTip(_cmbKeyboardHook, "Выберите «Только в полном экране» или «На локальном ПК», чтобы макросы мыши и хоткеи вроде Alt+S срабатывали на основном компьютере.");
            grpInput.Controls.Add(_cmbKeyboardHook);

            _chkFontSmoothing = new CheckBox { Text = "Сглаживание шрифтов (ClearType)", Location = new Point(16, 62), AutoSize = true };
            _chkWallpaper = new CheckBox { Text = "Обои рабочего стола", Location = new Point(285, 62), AutoSize = true };
            _chkDirectX = new CheckBox { Text = "Аппаратное ускорение DirectX / GPU", Location = new Point(16, 90), AutoSize = true };
            _chkBgScroll = new CheckBox { Text = "Скролл без клика по окну (в фоне)", Location = new Point(285, 90), AutoSize = true };
            _toolTip.SetToolTip(_chkBgScroll, "Позволяет прокручивать колесом мыши внутри неактивного окна ВМ при наведении, не переключая фокус с основного ПК.");

            grpInput.Controls.Add(_chkFontSmoothing);
            grpInput.Controls.Add(_chkWallpaper);
            grpInput.Controls.Add(_chkDirectX);
            grpInput.Controls.Add(_chkBgScroll);
            page.Controls.Add(grpInput);
        }

        private void BuildDevicesTab(TabPage page)
        {
            GroupBox grpAudio = new GroupBox
            {
                Text = "Буфер обмена, звук и микрофон",
                Location = new Point(10, 8),
                Size = new Size(632, 126)
            };

            _chkClipboard = new CheckBox
            {
                Text = "Общий буфер обмена (текст, скриншоты и копирование файлов)",
                Location = new Point(14, 24),
                AutoSize = true
            };
            grpAudio.Controls.Add(_chkClipboard);

            AddLabel(grpAudio, "Вывод звука:", 14, 56);
            _cmbAudioMode = new ComboBox
            {
                Location = new Point(112, 53),
                Size = new Size(215, 25),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbAudioMode.Items.AddRange(new object[]
            {
                "Воспроизводить на этом ПК",
                "Оставить на виртуалке",
                "Не воспроизводить (выкл)"
            });
            grpAudio.Controls.Add(_cmbAudioMode);

            AddLabel(grpAudio, "Качество:", 342, 56);
            _cmbAudioQuality = new ComboBox
            {
                Location = new Point(415, 53),
                Size = new Size(195, 25),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbAudioQuality.Items.AddRange(new object[]
            {
                "Динамическое (рекомендуется)",
                "Среднее (сжатие)",
                "Высокое (без сжатия)"
            });
            grpAudio.Controls.Add(_cmbAudioQuality);

            _chkMicrophone = new CheckBox
            {
                Text = "Пробрасывать микрофон (запись голоса внутри виртуалки)",
                Location = new Point(14, 90),
                AutoSize = true
            };
            grpAudio.Controls.Add(_chkMicrophone);
            page.Controls.Add(grpAudio);

            GroupBox grpDrives = new GroupBox
            {
                Text = "Диски и флешки",
                Location = new Point(10, 142),
                Size = new Size(632, 168)
            };

            AddLabel(grpDrives, "Режим дисков:", 14, 28);
            _cmbDriveMode = new ComboBox
            {
                Location = new Point(128, 25),
                Size = new Size(245, 25),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbDriveMode.Items.AddRange(new object[]
            {
                "Не пробрасывать диски",
                "Все локальные диски",
                "Только выбранные диски:"
            });
            _cmbDriveMode.SelectedIndexChanged += delegate
            {
                _clbDrives.Enabled = (_cmbDriveMode.SelectedIndex == 2);
            };
            grpDrives.Controls.Add(_cmbDriveMode);

            _btnRescanDevices = new Button
            {
                Text = "Обновить устройства",
                Location = new Point(452, 23),
                Size = new Size(162, 27)
            };
            _toolTip.SetToolTip(_btnRescanDevices, "Заново просканировать подключённые к ПК диски, флешки, камеры и USB-устройства.");
            _btnRescanDevices.Click += delegate
            {
                LoadHostDevicesAsyncFriendly();
                PopulateDeviceListsFromSnapshot(_source);
            };
            grpDrives.Controls.Add(_btnRescanDevices);

            _clbDrives = new CheckedListBox
            {
                Location = new Point(14, 58),
                Size = new Size(600, 72),
                CheckOnClick = true
            };
            grpDrives.Controls.Add(_clbDrives);

            _chkDynamicDrives = new CheckBox
            {
                Text = "Автоматически подключать флешки и внешние диски, вставленные во время работы",
                Location = new Point(14, 136),
                AutoSize = true
            };
            grpDrives.Controls.Add(_chkDynamicDrives);
            page.Controls.Add(grpDrives);

            GroupBox grpPeripherals = new GroupBox
            {
                Text = "Принтеры, порты, веб-камеры и USB / Plug & Play устройства",
                Location = new Point(10, 318),
                Size = new Size(632, 310)
            };

            _chkPrinters = new CheckBox { Text = "Принтеры", Location = new Point(14, 26), AutoSize = true };
            _chkPorts = new CheckBox { Text = "COM / LPT порты", Location = new Point(145, 26), AutoSize = true };
            _chkSmartCards = new CheckBox { Text = "Смарт-карты / токены", Location = new Point(315, 26), AutoSize = true };
            grpPeripherals.Controls.Add(_chkPrinters);
            grpPeripherals.Controls.Add(_chkPorts);
            grpPeripherals.Controls.Add(_chkSmartCards);

            AddLabel(grpPeripherals, "Веб-камеры:", 14, 60);
            _cmbCameraMode = new ComboBox
            {
                Location = new Point(128, 57),
                Size = new Size(245, 25),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbCameraMode.Items.AddRange(new object[]
            {
                "Не пробрасывать камеры",
                "Все камеры",
                "Только выбранные камеры:"
            });
            _cmbCameraMode.SelectedIndexChanged += delegate
            {
                _clbCameras.Enabled = (_cmbCameraMode.SelectedIndex == 2);
            };
            grpPeripherals.Controls.Add(_cmbCameraMode);

            _clbCameras = new CheckedListBox
            {
                Location = new Point(14, 88),
                Size = new Size(600, 56),
                CheckOnClick = true
            };
            grpPeripherals.Controls.Add(_clbCameras);

            AddLabel(grpPeripherals, "PnP / USB:", 14, 154);
            _cmbDeviceMode = new ComboBox
            {
                Location = new Point(128, 151),
                Size = new Size(245, 25),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbDeviceMode.Items.AddRange(new object[]
            {
                "Не пробрасывать устройства",
                "Все поддерживаемые устройства",
                "Только выбранные устройства:"
            });
            _cmbDeviceMode.SelectedIndexChanged += delegate
            {
                _clbDevices.Enabled = (_cmbDeviceMode.SelectedIndex == 2);
            };
            grpPeripherals.Controls.Add(_cmbDeviceMode);

            _clbDevices = new CheckedListBox
            {
                Location = new Point(14, 182),
                Size = new Size(600, 88),
                CheckOnClick = true
            };
            grpPeripherals.Controls.Add(_clbDevices);

            _chkDynamicDevices = new CheckBox
            {
                Text = "Автоматически подключать новые USB / PnP устройства на лету",
                Location = new Point(14, 276),
                AutoSize = true
            };
            grpPeripherals.Controls.Add(_chkDynamicDevices);
            page.Controls.Add(grpPeripherals);
        }

        private void AddQuickSizeBtn(Control parent, string text, int x, int y, int w, int h)
        {
            Button btn = new Button
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(61, 25)
            };
            _toolTip.SetToolTip(btn, string.Format("Установить размер окна {0}x{1} пикселей.", w, h));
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
                AutoSize = true
            };
            parent.Controls.Add(lbl);
            return lbl;
        }

        private static TextBox AddTextBox(Control parent, int x, int y, int width)
        {
            TextBox tb = new TextBox
            {
                Location = new Point(x, y),
                Size = new Size(width, 25)
            };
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

            _updatingWinSize = true;
            SelectAspectRatioByKey(p.WindowAspectRatio);
            _numWinW.Value = Math.Max(_numWinW.Minimum, Math.Min(_numWinW.Maximum, p.WindowWidth));
            _numWinH.Value = Math.Max(_numWinH.Minimum, Math.Min(_numWinH.Maximum, p.WindowHeight));
            SyncWindowPresetDropdownFromDimensions();
            _updatingWinSize = false;

            _chkLockSize.Checked = p.LockWindowSize;
            _chkRememberBounds.Checked = p.RememberWindowBounds;
            _chkTopMost.Checked = p.TopMost;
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
                    _clbDrives.Items.Add(new ListEntry(extra, extra + "\\  [Сейчас не подключён]"), true);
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
                _clbCameras.Items.Add(new ListEntry("", "(Камеры не обнаружены на этом ПК)"), false);
            }

            HashSet<string> savedDevices = new HashSet<string>(p.SelectedDeviceIds ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
            _clbDevices.Items.Clear();
            foreach (HostDeviceInfo dev in _resources.Devices)
            {
                _clbDevices.Items.Add(new ListEntry(dev.InstanceId, dev.DisplayName), savedDevices.Contains(dev.InstanceId));
            }
            if (_clbDevices.Items.Count == 0)
            {
                _clbDevices.Items.Add(new ListEntry("", "(Поддерживаемые PnP-устройства не найдены)"), false);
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
                    _lblHvHint.Text = "Совет для Hyper-V: чтобы запуск и авто-IP работали без запросов UAC, один раз нажмите «Права без UAC» и перезайдите в Windows.";
                    break;
                case HypervisorType.VirtualBox:
                    _lblHvHint.Text = "VirtualBox: работает без прав администратора через VBoxManage. Для авто-IP внутри ВМ должны быть установлены Guest Additions.";
                    break;
                case HypervisorType.VMware:
                    _lblHvHint.Text = "VMware: запускает ВМ в фоне через vmrun (nogui). Выберите ВМ из списка или укажите .vmx файл; для авто-IP нужны VMware Tools.";
                    break;
                default:
                    _lblHvHint.Text = "Подключение напрямую по указанному адресу и порту RDP (подходит для любых ВМ и удалённых серверов).";
                    break;
            }
        }

        private void OnBrowseVmxClick(object sender, EventArgs e)
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Title = "Выбор файла виртуальной машины VMware";
                ofd.Filter = "Виртуальные машины VMware (*.vmx)|*.vmx|Все файлы (*.*)|*.*";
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
                        "Нет прав чтения списка ВМ Hyper-V без UAC.\n\nВы можете ввести имя ВМ вручную или нажать «Права без UAC».",
                        "LiteRDP — Hyper-V",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                }
                else if (unavailable)
                {
                    string hint = hv == HypervisorType.HyperV
                        ? "Служба Hyper-V не найдена на этом ПК."
                        : (hv == HypervisorType.VirtualBox
                            ? "Oracle VirtualBox (VBoxManage.exe) не найден на этом ПК."
                            : "VMware (vmrun.exe) не найден на этом ПК — вы можете указать путь к .vmx вручную.");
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
                MessageBox.Show(this, "Укажите имя виртуальной машины (или путь к .vmx) в блоке гипервизора.", "LiteRDP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _cmbHyperVVmName.Focus();
                return null;
            }

            if (string.IsNullOrEmpty(host) && !hvAutoIp)
            {
                MessageBox.Show(this, "Укажите IP-адрес / хост виртуалки или включите авто-IP из гипервизора.", "LiteRDP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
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

            p.WindowWidth = (int)_numWinW.Value;
            p.WindowHeight = (int)_numWinH.Value;
            p.WindowAspectRatio = GetSelectedAspectRatioKey();
            p.LastWindowX = _source.LastWindowX;
            p.LastWindowY = _source.LastWindowY;
            p.LockWindowSize = _chkLockSize.Checked;
            p.RememberWindowBounds = _chkRememberBounds.Checked;
            p.TopMost = _chkTopMost.Checked;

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
