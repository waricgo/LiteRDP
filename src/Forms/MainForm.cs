using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using LiteRDP.Controls;
using LiteRDP.Models;
using LiteRDP.Services;

namespace LiteRDP.Forms
{
    /// <summary>
    /// Компактный менеджер виртуальных машин: список с группировкой, живой пинг, тёмная/светлая тема,
    /// 20 языков, зашифрованный бэкап (.lrdpbak), проверка обновлений, экспорт/импорт .lrdp и .rdp.
    /// </summary>
    public sealed class MainForm : Form
    {
        private readonly LiteRdpAppContext _context;
        private readonly StorageService _storage;
        private readonly AppConfig _config;

        private Panel _topBar;
        private FlowLayoutPanel _buttonsFlow;
        private Panel _themeHost;
        private Panel _langHost;
        private Panel _filterBar;
        private FlowLayoutPanel _leftFilters;
        private FlowLayoutPanel _rightTools;
        private Panel _hintBar;
        private TextBox _txtSearch;
        private ThemedComboBox _cmbGroupFilter;
        private Button _btnOpenGroup;
        private ThemedCheckBox _chkGroupView;
        private Button _btnPing;
        private Button _btnBackup;
        private Button _btnUpdates;
        private ThemedComboBox _cmbTheme;
        private Label _lblThemeCaption;
        private ThemedComboBox _cmbLanguage;
        private Label _lblLangCaption;
        private bool _suppressLangChange;
        private bool _suppressThemeChange;
        private bool _suppressGroupChange;

        private ListView _listView;
        private DarkListHeaderPainter _headerPainter;
        private Font _listBoldFont;
        private readonly List<ToolbarCellInfo> _toolbarCells = new List<ToolbarCellInfo>();
        private Button _btnConnect;
        private Button _btnAdd;
        private Button _btnEdit;
        private Button _btnDuplicate;
        private Button _btnDelete;
        private Button _btnSaveLrdp;
        private Button _btnImport;
        private Button _btnTileWindows;
        private Label _lblConnectCap;
        private Label _lblAddCap;
        private Label _lblEditCap;
        private Label _lblDuplicateCap;
        private Label _lblDeleteCap;
        private Label _lblSaveLrdpCap;
        private Label _lblImportCap;
        private Label _lblTileCap;
        private Label _lblActionHint;
        private ToolTip _toolTip;
        private readonly Dictionary<Control, string> _hintKeys = new Dictionary<Control, string>();
        private StatusStrip _statusStrip;
        private ToolStripStatusLabel _lblStatus;
        private ToolStripStatusLabel _lblRam;
        private Timer _ramTimer;
        private Timer _autoPingTimer;

        private readonly Dictionary<string, ReachabilityResult> _reachability =
            new Dictionary<string, ReachabilityResult>(StringComparer.OrdinalIgnoreCase);
        private HashSet<string> _demoOpenIds;
        private bool _isProbing;
        private int _reachabilityGen;
        private bool _resizingColumns;
        private bool _suppressAutoPing;
        private int _hoveredPinIndex = -1;
        private int _hoveredPinBtn = 0; // 0 = none, 1 = Start, 2 = Taskbar
        private Font _pinBtnFont;

        private static readonly int[] BaseColumnWidths = new int[] { 150, 82, 136, 98, 132, 130, 166, 128, 146 };
        private static readonly int[] MinColumnWidths = new int[] { 110, 65, 105, 76, 105, 105, 120, 96, 124 };

        private sealed class ToolbarCellInfo
        {
            public Panel Cell;
            public Button Button;
            public Label Caption;
            public int BaseWidth;
        }

        private const int LVM_SETGROUPMETRICS = 0x109B;
        private const uint LVGMF_TEXTCOLOR = 0x00000004;

        [StructLayout(LayoutKind.Sequential)]
        private struct LVGROUPMETRICS
        {
            public uint cbSize;
            public uint mask;
            public uint Left;
            public uint Top;
            public uint Right;
            public uint Bottom;
            public int crLeft;
            public int crTop;
            public int crRight;
            public int crBottom;
            public int crHeader;
            public int crFooter;
        }

        public bool SuppressAutoPing
        {
            get { return _suppressAutoPing; }
            set { _suppressAutoPing = value; }
        }

        public MainForm(LiteRdpAppContext context)
        {
            if (context == null) throw new ArgumentNullException("context");
            _context = context;
            _storage = context.Storage;
            _config = context.Config;
            InitializeUi();
            ApplyLocalization();
            ApplyTheme();
            ThemeService.ThemeChanged += OnThemeChanged;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ThemeService.ApplyDarkTitleBar(Handle, ThemeService.IsDark);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ScaleColumnsProportionally();
            if (!_suppressAutoPing && _config.Profiles.Count > 0)
            {
                _autoPingTimer = new Timer { Interval = 250 };
                _autoPingTimer.Tick += delegate
                {
                    if (_autoPingTimer != null)
                    {
                        _autoPingTimer.Stop();
                        _autoPingTimer.Dispose();
                        _autoPingTimer = null;
                    }
                    RunReachabilityScan();
                };
                _autoPingTimer.Start();
            }
        }

        public void InjectDemoReachability(Dictionary<string, ReachabilityResult> demoMap, HashSet<string> demoOpenIds)
        {
            _suppressAutoPing = true;
            _reachability.Clear();
            if (demoMap != null)
            {
                foreach (KeyValuePair<string, ReachabilityResult> kv in demoMap)
                {
                    _reachability[kv.Key] = kv.Value;
                }
            }
            _demoOpenIds = demoOpenIds;
            RefreshProfilesView();
            if (_listView.Items.Count > 0)
            {
                _listView.Items[0].Selected = true;
            }
        }

        public void SyncLanguageDropdown()
        {
            if (_cmbLanguage == null) return;
            _suppressLangChange = true;
            for (int i = 0; i < _cmbLanguage.Items.Count; i++)
            {
                LanguageItem li = _cmbLanguage.Items[i] as LanguageItem;
                if (li != null && string.Equals(li.Code, Loc.CurrentCode, StringComparison.OrdinalIgnoreCase))
                {
                    _cmbLanguage.SelectedIndex = i;
                    break;
                }
            }
            _suppressLangChange = false;
        }

        public void SyncThemeDropdown()
        {
            if (_cmbTheme == null) return;
            _suppressThemeChange = true;
            string mode = ThemeService.CurrentMode;
            if (string.Equals(mode, "Light", StringComparison.OrdinalIgnoreCase)) _cmbTheme.SelectedIndex = 1;
            else if (string.Equals(mode, "Dark", StringComparison.OrdinalIgnoreCase)) _cmbTheme.SelectedIndex = 2;
            else _cmbTheme.SelectedIndex = 0;
            _suppressThemeChange = false;
        }

        private void InitializeUi()
        {
            Text = Loc.T("app.title");
            Icon = Program.GetAppIcon();
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleMode = AutoScaleMode.Font;
            Rectangle wa = Screen.FromControl(this).WorkingArea;
            MinimumSize = new Size(Math.Min(1100, wa.Width), Math.Min(480, wa.Height));
            int initW = Math.Min(Math.Max(16, wa.Width - 16), Math.Max(MinimumSize.Width, _config.MainWindowWidth));
            int initH = Math.Min(Math.Max(16, wa.Height - 40), Math.Max(MinimumSize.Height, _config.MainWindowHeight));
            ClientSize = new Size(initW, initH);
            StartPosition = FormStartPosition.CenterScreen;
            AllowDrop = true;
            _pinBtnFont = new Font("Segoe UI", 8.0f);

            _toolTip = new ToolTip
            {
                InitialDelay = 200,
                AutoPopDelay = 12000,
                ReshowDelay = 100,
                ShowAlways = true
            };

            DragEnter += OnFilesDragEnter;
            DragDrop += OnFilesDragDrop;

            // === Row 1: Primary toolbar + Theme + Language ===
            _topBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 64,
                Padding = new Padding(10, 8, 10, 4)
            };

            _buttonsFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Left,
                AutoSize = true,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight
            };

            _btnConnect = AddToolbarAction(_buttonsFlow, "btn.connect", "btn.connect.cap", 110, "btn.connect.hint", out _lblConnectCap);
            _btnAdd = AddToolbarAction(_buttonsFlow, "btn.add", "btn.add.cap", 90, "btn.add.hint", out _lblAddCap);
            _btnEdit = AddToolbarAction(_buttonsFlow, "btn.edit", "btn.edit.cap", 82, "btn.edit.hint", out _lblEditCap);
            _btnDuplicate = AddToolbarAction(_buttonsFlow, "btn.copy", "btn.copy.cap", 72, "btn.copy.hint", out _lblDuplicateCap);
            _btnDelete = AddToolbarAction(_buttonsFlow, "btn.delete", "btn.delete.cap", 76, "btn.delete.hint", out _lblDeleteCap);
            _btnSaveLrdp = AddToolbarAction(_buttonsFlow, "btn.lrdp", "btn.lrdp.cap", 112, "btn.lrdp.hint", out _lblSaveLrdpCap);
            _btnImport = AddToolbarAction(_buttonsFlow, "btn.import", "btn.import.cap", 78, "btn.import.hint", out _lblImportCap);
            _btnTileWindows = AddToolbarAction(_buttonsFlow, "btn.tile", "btn.tile.cap", 104, "btn.tile.hint", out _lblTileCap);

            _btnConnect.Click += delegate { ConnectSelected(); };
            _btnAdd.Click += delegate { AddProfile(); };
            _btnEdit.Click += delegate { EditSelected(); };
            _btnDuplicate.Click += delegate { DuplicateSelected(); };
            _btnDelete.Click += delegate { DeleteSelected(); };
            _btnSaveLrdp.Click += delegate { ExportSelectedLrdp(); };
            _btnImport.Click += delegate { ImportFile(); };
            _btnTileWindows.Click += delegate { _context.TileOpenWindows(Screen.FromControl(this)); };

            _themeHost = new Panel
            {
                Dock = DockStyle.Right,
                Width = 104,
                Padding = new Padding(6, 3, 0, 2)
            };
            _cmbTheme = new ThemedComboBox
            {
                Dock = DockStyle.Top,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbTheme.SelectedIndexChanged += OnThemeSelected;
            BindHintEvents(_cmbTheme, "theme.hint");
            _lblThemeCaption = new Label
            {
                Dock = DockStyle.Top,
                Height = 18,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI", 7.8f)
            };
            BindHintEvents(_lblThemeCaption, "theme.hint");
            _themeHost.Controls.Add(_lblThemeCaption);
            _themeHost.Controls.Add(_cmbTheme);

            _langHost = new Panel
            {
                Dock = DockStyle.Right,
                Width = 124,
                Padding = new Padding(8, 3, 0, 2)
            };
            _cmbLanguage = new ThemedComboBox
            {
                Dock = DockStyle.Top,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _suppressLangChange = true;
            IList<LanguageItem> langs = Loc.GetSupportedLanguages();
            for (int i = 0; i < langs.Count; i++)
            {
                _cmbLanguage.Items.Add(langs[i]);
            }
            _suppressLangChange = false;
            SyncLanguageDropdown();
            _cmbLanguage.SelectedIndexChanged += OnLanguageSelected;
            BindHintEvents(_cmbLanguage, "main.lang.hint");

            _lblLangCaption = new Label
            {
                Dock = DockStyle.Top,
                Height = 18,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI", 7.8f)
            };
            BindHintEvents(_lblLangCaption, "main.lang.hint");
            _langHost.Controls.Add(_lblLangCaption);
            _langHost.Controls.Add(_cmbLanguage);

            _topBar.Controls.Add(_buttonsFlow);
            _topBar.Controls.Add(_themeHost);
            _topBar.Controls.Add(_langHost);

            // === Row 2: Filter bar (Group filter + Open Group + Group view + Search | Ping + Backup + Updates) ===
            _filterBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 36,
                Padding = new Padding(10, 5, 10, 5)
            };

            _leftFilters = new FlowLayoutPanel
            {
                Dock = DockStyle.Left,
                AutoSize = true,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight
            };

            _cmbGroupFilter = new ThemedComboBox
            {
                Width = 148,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Margin = new Padding(0, 1, 6, 0)
            };
            _cmbGroupFilter.SelectedIndexChanged += delegate
            {
                if (!_suppressGroupChange) RefreshProfilesView();
            };

            _btnOpenGroup = new ThemedButton
            {
                Width = 152,
                Height = 25,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 0, 10, 0)
            };
            _btnOpenGroup.Click += delegate { OpenCurrentGroup(); };
            BindHintEvents(_btnOpenGroup, "main.btn_open_group.hint");

            _chkGroupView = new ThemedCheckBox
            {
                AutoSize = true,
                Checked = _config.ShowGroups,
                Margin = new Padding(0, 3, 12, 0)
            };
            _chkGroupView.CheckedChanged += delegate
            {
                _config.ShowGroups = _chkGroupView.Checked;
                try { _storage.Save(_config); } catch { }
                RefreshProfilesView();
            };

            _txtSearch = new TextBox
            {
                Width = 195,
                Height = 25,
                AutoSize = false,
                BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(0, 0, 0, 0)
            };
            DarkBorderHelper.Attach(_txtSearch);
            _txtSearch.TextChanged += delegate { RefreshProfilesView(); };
            _txtSearch.HandleCreated += delegate { UpdateSearchPlaceholder(); };
            BindHintEvents(_txtSearch, "main.search.hint");

            _leftFilters.Controls.Add(_cmbGroupFilter);
            _leftFilters.Controls.Add(_btnOpenGroup);
            _leftFilters.Controls.Add(_chkGroupView);
            _leftFilters.Controls.Add(_txtSearch);

            _rightTools = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight
            };

            _btnPing = new ThemedButton
            {
                Width = 84,
                Height = 25,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 0, 6, 0)
            };
            _btnPing.Click += delegate { RunReachabilityScan(); };
            BindHintEvents(_btnPing, "main.btn_ping.hint");

            _btnBackup = new ThemedButton
            {
                Width = 92,
                Height = 25,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 0, 6, 0)
            };
            _btnBackup.Click += OnBackupButtonClick;
            BindHintEvents(_btnBackup, "main.btn_backup.hint");

            _btnUpdates = new ThemedButton
            {
                Width = 104,
                Height = 25,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 0, 0, 0)
            };
            _btnUpdates.Click += OnCheckUpdatesClick;
            BindHintEvents(_btnUpdates, "main.btn_updates.hint");

            _rightTools.Controls.Add(_btnPing);
            _rightTools.Controls.Add(_btnBackup);
            _rightTools.Controls.Add(_btnUpdates);

            _filterBar.Controls.Add(_leftFilters);
            _filterBar.Controls.Add(_rightTools);

            // === Row 3: Hint bar ===
            _hintBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 24
            };
            _lblActionHint = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(12, 0, 12, 0),
                Font = new Font("Segoe UI", 8.5f)
            };
            _hintBar.Controls.Add(_lblActionHint);

            // === ListView ===
            _listView = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = false,
                MultiSelect = true,
                HideSelection = false,
                BorderStyle = BorderStyle.None,
                OwnerDraw = true
            };
            EnableDoubleBuffering(_listView);
            _listBoldFont = new Font(_listView.Font, FontStyle.Bold);
            _headerPainter = new DarkListHeaderPainter(_listView);
            _listView.HandleCreated += delegate
            {
                ThemeService.ApplyNativeControlTheme(_listView.Handle, ThemeService.IsDark, "DarkMode_Explorer");
                ApplyListViewGroupHeaderColor();
                if (_headerPainter != null) _headerPainter.AttachToHeader();
            };

            _listView.Columns.Add(Loc.T("col.name"), BaseColumnWidths[0]);
            _listView.Columns.Add(Loc.T("col.group"), BaseColumnWidths[1]);
            _listView.Columns.Add(Loc.T("col.address"), BaseColumnWidths[2]);
            _listView.Columns.Add(Loc.T("col.login"), BaseColumnWidths[3]);
            _listView.Columns.Add(Loc.T("col.vm_screen"), BaseColumnWidths[4]);
            _listView.Columns.Add(Loc.T("col.window"), BaseColumnWidths[5]);
            _listView.Columns.Add(Loc.T("col.resources"), BaseColumnWidths[6]);
            _listView.Columns.Add(Loc.T("col.status"), BaseColumnWidths[7]);
            _listView.Columns.Add(Loc.T("col.pin"), BaseColumnWidths[8]);

            _listView.Resize += delegate { ScaleColumnsProportionally(); };
            _listView.DrawColumnHeader += OnListDrawColumnHeader;
            _listView.DrawItem += OnListDrawItem;
            _listView.DrawSubItem += OnListDrawSubItem;
            _listView.MouseMove += OnListMouseMove;
            _listView.MouseLeave += OnListMouseLeave;
            _listView.MouseUp += OnListMouseUp;
            _listView.DoubleClick += OnListDoubleClick;
            _listView.SelectedIndexChanged += delegate { UpdateButtonsState(); };
            _listView.KeyDown += OnListKeyDown;
            _listView.ContextMenuStrip = BuildContextMenu();

            // === StatusStrip ===
            _statusStrip = new StatusStrip();
            _lblStatus = new ToolStripStatusLabel { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
            _lblRam = new ToolStripStatusLabel { TextAlign = ContentAlignment.MiddleRight };
            _statusStrip.Items.Add(_lblStatus);
            _statusStrip.Items.Add(_lblRam);

            Controls.Add(_listView);
            Controls.Add(_hintBar);
            Controls.Add(_filterBar);
            Controls.Add(_topBar);
            Controls.Add(_statusStrip);

            _ramTimer = new Timer { Interval = 2500 };
            _ramTimer.Tick += delegate { UpdateStatusBar(); };
            _ramTimer.Start();

            FormClosing += OnMainClosing;
            UpdateButtonsState();
        }

        private void OnThemeChanged(object sender, EventArgs e)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                try { BeginInvoke(new Action(ApplyTheme)); } catch { }
            }
            else
            {
                ApplyTheme();
            }
        }

        private void OnThemeSelected(object sender, EventArgs e)
        {
            if (_suppressThemeChange) return;
            string mode = "System";
            if (_cmbTheme.SelectedIndex == 1) mode = "Light";
            else if (_cmbTheme.SelectedIndex == 2) mode = "Dark";

            _config.Theme = mode;
            try { _storage.Save(_config); } catch { }
            ThemeService.SetTheme(mode);
            ApplyTheme();
        }

        private void OnLanguageSelected(object sender, EventArgs e)
        {
            if (_suppressLangChange) return;
            LanguageItem sel = _cmbLanguage.SelectedItem as LanguageItem;
            if (sel == null) return;

            Loc.SetLanguage(sel.Code);
            _config.Language = sel.Code;
            try
            {
                _storage.Save(_config);
            }
            catch
            {
            }
            ApplyLocalization();
        }

        public void ApplyTheme()
        {
            if (IsDisposed) return;
            ThemePalette p = ThemeService.Palette;

            BackColor = p.WindowBg;
            ForeColor = p.TextPrimary;
            if (IsHandleCreated)
            {
                ThemeService.ApplyDarkTitleBar(Handle, p.IsDark);
            }

            _topBar.BackColor = p.ToolbarBg;
            _filterBar.BackColor = p.FilterBarBg;
            _hintBar.BackColor = p.HintBg;
            _lblActionHint.ForeColor = p.HintFg;

            StyleButton(_btnConnect, p.PrimaryBg, p.PrimaryFg, p.PrimaryBg, 0);
            StyleButton(_btnAdd, p.ButtonBg, p.ButtonFg, p.ButtonBorder, 1);
            StyleButton(_btnEdit, p.ButtonBg, p.ButtonFg, p.ButtonBorder, 1);
            StyleButton(_btnDuplicate, p.ButtonBg, p.ButtonFg, p.ButtonBorder, 1);
            StyleButton(_btnDelete, p.ButtonBg, p.DangerFg, p.ButtonBorder, 1);
            StyleButton(_btnSaveLrdp, p.ButtonBg, p.ButtonFg, p.ButtonBorder, 1);
            StyleButton(_btnImport, p.ButtonBg, p.ButtonFg, p.ButtonBorder, 1);
            StyleButton(_btnTileWindows, p.TileBg, p.TileFg, p.ButtonBorder, 1);

            StyleButton(_btnOpenGroup, p.TileBg, p.TileFg, p.ButtonBorder, 1);
            StyleButton(_btnPing, p.ButtonBg, p.ButtonFg, p.ButtonBorder, 1);
            StyleButton(_btnBackup, p.ButtonBg, p.ButtonFg, p.ButtonBorder, 1);
            StyleButton(_btnUpdates, p.ButtonBg, p.ButtonFg, p.ButtonBorder, 1);

            Label[] caps = new Label[]
            {
                _lblConnectCap, _lblAddCap, _lblEditCap, _lblDuplicateCap,
                _lblDeleteCap, _lblSaveLrdpCap, _lblImportCap, _lblTileCap,
                _lblThemeCaption, _lblLangCaption
            };
            foreach (Label lbl in caps)
            {
                if (lbl != null) lbl.ForeColor = p.TextMuted;
            }

            _chkGroupView.ForeColor = p.TextPrimary;
            _txtSearch.BackColor = p.InputBg;
            _txtSearch.ForeColor = p.InputFg;
            _cmbGroupFilter.BackColor = p.InputBg;
            _cmbGroupFilter.ForeColor = p.InputFg;
            _cmbGroupFilter.RefreshTheme();
            _cmbTheme.BackColor = p.InputBg;
            _cmbTheme.ForeColor = p.InputFg;
            _cmbTheme.RefreshTheme();
            _cmbLanguage.BackColor = p.InputBg;
            _cmbLanguage.ForeColor = p.InputFg;
            _cmbLanguage.RefreshTheme();

            _listView.BackColor = p.ListBg;
            _listView.ForeColor = p.ListFg;
            if (_listView.IsHandleCreated)
            {
                ThemeService.ApplyNativeControlTheme(_listView.Handle, p.IsDark, "DarkMode_Explorer");
                ApplyListViewGroupHeaderColor();
            }
            if (_headerPainter != null)
            {
                _headerPainter.RefreshHeader();
            }

            ThemeService.ApplyToStatusStrip(_statusStrip);
            if (_listView.ContextMenuStrip != null)
            {
                ThemeService.ApplyToContextMenu(_listView.ContextMenuStrip);
            }

            _txtSearch.Invalidate(true);
            _listView.Invalidate(true);
            RefreshProfilesView();
        }

        private static void StyleButton(Button btn, Color bg, Color fg, Color border, int borderSize)
        {
            if (btn == null) return;
            btn.BackColor = bg;
            btn.ForeColor = fg;
            btn.FlatAppearance.BorderColor = border;
            btn.FlatAppearance.BorderSize = borderSize;
        }

        public void ApplyLocalization()
        {
            if (IsDisposed) return;

            Text = Loc.T("app.title");

            _btnConnect.Text = Loc.T("btn.connect");
            _lblConnectCap.Text = Loc.T("btn.connect.cap");
            _btnAdd.Text = Loc.T("btn.add");
            _lblAddCap.Text = Loc.T("btn.add.cap");
            _btnEdit.Text = Loc.T("btn.edit");
            _lblEditCap.Text = Loc.T("btn.edit.cap");
            _btnDuplicate.Text = Loc.T("btn.copy");
            _lblDuplicateCap.Text = Loc.T("btn.copy.cap");
            _btnDelete.Text = Loc.T("btn.delete");
            _lblDeleteCap.Text = Loc.T("btn.delete.cap");
            _btnSaveLrdp.Text = Loc.T("btn.lrdp");
            _lblSaveLrdpCap.Text = Loc.T("btn.lrdp.cap");
            _btnImport.Text = Loc.T("btn.import");
            _lblImportCap.Text = Loc.T("btn.import.cap");
            _btnTileWindows.Text = Loc.T("btn.tile");
            _lblTileCap.Text = Loc.T("btn.tile.cap");

            _lblThemeCaption.Text = Loc.T("theme.cap");
            _suppressThemeChange = true;
            _cmbTheme.Items.Clear();
            _cmbTheme.Items.Add(Loc.T("theme.system"));
            _cmbTheme.Items.Add(Loc.T("theme.light"));
            _cmbTheme.Items.Add(Loc.T("theme.dark"));
            _suppressThemeChange = false;
            SyncThemeDropdown();

            _lblLangCaption.Text = Loc.T("main.lang.cap");
            SyncLanguageDropdown();

            _btnOpenGroup.Text = Loc.T("main.btn_open_group");
            _chkGroupView.Text = Loc.T("main.chk_groups");
            _btnPing.Text = _isProbing ? Loc.T("status.checking") : Loc.T("main.btn_ping");
            _btnBackup.Text = Loc.T("main.btn_backup");
            _btnUpdates.Text = Loc.T("main.btn_updates");

            UpdateSearchPlaceholder();
            _lblActionHint.Text = Loc.T("main.default_hint");

            foreach (KeyValuePair<Control, string> kv in _hintKeys)
            {
                _toolTip.SetToolTip(kv.Key, Loc.T(kv.Value));
            }

            if (_listView.Columns.Count >= 9)
            {
                _listView.Columns[0].Text = Loc.T("col.name");
                _listView.Columns[1].Text = Loc.T("col.group");
                _listView.Columns[2].Text = Loc.T("col.address");
                _listView.Columns[3].Text = Loc.T("col.login");
                _listView.Columns[4].Text = Loc.T("col.vm_screen");
                _listView.Columns[5].Text = Loc.T("col.window");
                _listView.Columns[6].Text = Loc.T("col.resources");
                _listView.Columns[7].Text = Loc.T("col.status");
                _listView.Columns[8].Text = Loc.T("col.pin");
            }

            ContextMenuStrip oldMenu = _listView.ContextMenuStrip;
            _listView.ContextMenuStrip = BuildContextMenu();
            if (oldMenu != null) oldMenu.Dispose();

            RebuildGroupFilterItems();
            AdjustToolbarWidths();
            RefreshProfilesView();
            UpdateStatusBar();
            ScaleColumnsProportionally();
        }

        private int MeasureSingleLineWidth(string text, Font font)
        {
            return TextRenderer.MeasureText(
                text ?? "",
                font ?? Font,
                new Size(int.MaxValue, 40),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
        }

        private void AdjustToolbarWidths()
        {
            if (IsDisposed || _topBar == null || _filterBar == null) return;

            float dpiScale = 1.0f;
            using (Graphics g = CreateGraphics())
            {
                if (g.DpiX > 0) dpiScale = Math.Max(1.0f, g.DpiX / 96f);
            }

            int cellMarginRight = (int)Math.Round(6 * dpiScale);
            int topCellsWidth = 0;
            foreach (ToolbarCellInfo tc in _toolbarCells)
            {
                int baseW = (int)Math.Round(tc.BaseWidth * dpiScale);
                int btnW = MeasureSingleLineWidth(tc.Button.Text, tc.Button.Font) + (int)Math.Round(18 * dpiScale);
                int capW = MeasureSingleLineWidth(tc.Caption.Text, tc.Caption.Font) + (int)Math.Round(6 * dpiScale);
                int w = Math.Max(baseW, Math.Max(btnW, capW));
                tc.Cell.Width = w;
                tc.Button.Width = w;
                tc.Caption.Width = w;
                tc.Cell.Margin = new Padding(0, 0, cellMarginRight, 0);
                topCellsWidth += w + cellMarginRight;
            }

            if (_themeHost != null && _langHost != null)
            {
                int themeBase = (int)Math.Round(104 * dpiScale);
                int themeCapW = MeasureSingleLineWidth(_lblThemeCaption.Text, _lblThemeCaption.Font) + (int)Math.Round(10 * dpiScale);
                int themeMaxItem = themeBase;
                foreach (object item in _cmbTheme.Items)
                {
                    string itemText = item != null ? item.ToString() : "";
                    themeMaxItem = Math.Max(themeMaxItem, MeasureSingleLineWidth(itemText, _cmbTheme.Font) + (int)Math.Round(30 * dpiScale));
                }
                _themeHost.Width = Math.Max(themeBase, Math.Max(themeCapW, themeMaxItem));

                int langBase = (int)Math.Round(124 * dpiScale);
                int langCapW = MeasureSingleLineWidth(_lblLangCaption.Text, _lblLangCaption.Font) + (int)Math.Round(10 * dpiScale);
                _langHost.Width = Math.Max(langBase, langCapW);
            }

            int topRightWidth = (_themeHost != null ? _themeHost.Width : 0) + (_langHost != null ? _langHost.Width : 0);

            int cmbGroupW = Math.Max(
                (int)Math.Round(148 * dpiScale),
                MeasureSingleLineWidth(Loc.T("main.group_all"), _cmbGroupFilter.Font) + (int)Math.Round(28 * dpiScale));
            _cmbGroupFilter.Width = cmbGroupW;

            int openGroupW = Math.Max(
                (int)Math.Round(152 * dpiScale),
                MeasureSingleLineWidth(_btnOpenGroup.Text, _btnOpenGroup.Font) + (int)Math.Round(18 * dpiScale));
            _btnOpenGroup.Width = openGroupW;

            int searchDefaultW = (int)Math.Round(195 * dpiScale);
            int searchMinW = (int)Math.Round(120 * dpiScale);
            _txtSearch.Width = searchDefaultW;
            _txtSearch.Height = (int)Math.Round(25 * dpiScale);

            int pingW = Math.Max(
                (int)Math.Round(84 * dpiScale),
                Math.Max(
                    MeasureSingleLineWidth(Loc.T("main.btn_ping"), _btnPing.Font),
                    MeasureSingleLineWidth(Loc.T("status.checking"), _btnPing.Font)) + (int)Math.Round(18 * dpiScale));
            _btnPing.Width = pingW;

            int backupW = Math.Max(
                (int)Math.Round(92 * dpiScale),
                MeasureSingleLineWidth(_btnBackup.Text, _btnBackup.Font) + (int)Math.Round(18 * dpiScale));
            _btnBackup.Width = backupW;

            int updatesW = Math.Max(
                (int)Math.Round(104 * dpiScale),
                Math.Max(
                    MeasureSingleLineWidth(Loc.T("main.btn_updates"), _btnUpdates.Font),
                    MeasureSingleLineWidth(Loc.T("upd.checking"), _btnUpdates.Font)) + (int)Math.Round(18 * dpiScale));
            _btnUpdates.Width = updatesW;

            int rowH = Math.Max(25, _btnOpenGroup.Height);
            int cmbTop = Math.Max(0, (rowH - _cmbGroupFilter.Height) / 2);
            int chkTop = Math.Max(0, (rowH - _chkGroupView.PreferredSize.Height) / 2);
            int txtTop = Math.Max(0, (rowH - _txtSearch.Height) / 2);

            int mGroup = (int)Math.Round(6 * dpiScale);
            int mOpen = (int)Math.Round(10 * dpiScale);
            int mChk = (int)Math.Round(12 * dpiScale);
            int mRight = (int)Math.Round(6 * dpiScale);

            _cmbGroupFilter.Margin = new Padding(0, cmbTop, mGroup, 0);
            _btnOpenGroup.Margin = new Padding(0, 0, mOpen, 0);
            _chkGroupView.Margin = new Padding(0, chkTop, mChk, 0);
            _txtSearch.Margin = new Padding(0, txtTop, 0, 0);
            _btnPing.Margin = new Padding(0, 0, mRight, 0);
            _btnBackup.Margin = new Padding(0, 0, mRight, 0);
            _btnUpdates.Margin = new Padding(0, 0, 0, 0);

            int availTop = Math.Max(0, ClientSize.Width - _topBar.Padding.Horizontal);
            if (topCellsWidth + topRightWidth > availTop && _toolbarCells.Count > 0)
            {
                int tightMargin = (int)Math.Round(3 * dpiScale);
                topCellsWidth = 0;
                foreach (ToolbarCellInfo tc in _toolbarCells)
                {
                    tc.Cell.Margin = new Padding(0, 0, tightMargin, 0);
                    topCellsWidth += tc.Cell.Width + tightMargin;
                }
            }
            int topNeeded = topCellsWidth + topRightWidth + _topBar.Padding.Horizontal + 4;

            int chkW = _chkGroupView.PreferredSize.Width;
            int filterLeftW = _cmbGroupFilter.Width + mGroup + _btnOpenGroup.Width + mOpen + chkW + mChk + _txtSearch.Width;
            int filterRightW = _btnPing.Width + mRight + _btnBackup.Width + mRight + _btnUpdates.Width;
            int availFilter = Math.Max(0, ClientSize.Width - _filterBar.Padding.Horizontal - 8);

            if (filterLeftW + filterRightW > availFilter)
            {
                int excess = (filterLeftW + filterRightW) - availFilter;
                int shrink = Math.Min(excess, Math.Max(0, _txtSearch.Width - searchMinW));
                _txtSearch.Width -= shrink;
                filterLeftW -= shrink;

                if (filterLeftW + filterRightW > availFilter)
                {
                    mGroup = (int)Math.Round(3 * dpiScale);
                    mOpen = (int)Math.Round(4 * dpiScale);
                    mChk = (int)Math.Round(6 * dpiScale);
                    mRight = (int)Math.Round(3 * dpiScale);
                    _cmbGroupFilter.Margin = new Padding(0, cmbTop, mGroup, 0);
                    _btnOpenGroup.Margin = new Padding(0, 0, mOpen, 0);
                    _chkGroupView.Margin = new Padding(0, chkTop, mChk, 0);
                    _btnPing.Margin = new Padding(0, 0, mRight, 0);
                    _btnBackup.Margin = new Padding(0, 0, mRight, 0);
                    filterLeftW = _cmbGroupFilter.Width + mGroup + _btnOpenGroup.Width + mOpen + chkW + mChk + _txtSearch.Width;
                    filterRightW = _btnPing.Width + mRight + _btnBackup.Width + mRight + _btnUpdates.Width;
                }
            }
            int filterNeeded = filterLeftW + filterRightW + _filterBar.Padding.Horizontal + 8;

            int requiredClientW = Math.Max(topNeeded, filterNeeded);
            Rectangle wa = Screen.FromControl(this).WorkingArea;
            int frameW = IsHandleCreated ? Math.Max(0, Width - ClientSize.Width) : 16;
            int baseMinOuterW = Math.Min(wa.Width, (int)Math.Round(1100 * dpiScale));
            int neededOuterW = Math.Min(wa.Width, Math.Max(baseMinOuterW, requiredClientW + frameW));

            if (MinimumSize.Width != neededOuterW)
            {
                MinimumSize = new Size(neededOuterW, MinimumSize.Height);
            }

            int maxClientW = Math.Max(ClientSize.Width, wa.Width - frameW);
            int targetClientW = Math.Min(maxClientW, requiredClientW);
            if (targetClientW > ClientSize.Width)
            {
                ClientSize = new Size(targetClientW, ClientSize.Height);
            }
        }

        private void ScaleColumnsProportionally()
        {
            if (_resizingColumns || IsDisposed || _listView == null || _listView.Columns.Count < 9) return;
            if (WindowState == FormWindowState.Minimized || _listView.ClientSize.Width <= 100) return;

            _resizingColumns = true;
            try
            {
                int avail = _listView.ClientSize.Width - 2;
                if (avail <= 100) return;

                float dpiScale = 1.0f;
                using (Graphics g = CreateGraphics())
                {
                    if (g.DpiX > 0) dpiScale = Math.Max(1.0f, g.DpiX / 96f);
                }

                int baseSum = 0;
                for (int i = 0; i < BaseColumnWidths.Length; i++) baseSum += BaseColumnWidths[i];

                int[] widths = new int[9];
                int sum = 0;
                for (int i = 0; i < 9; i++)
                {
                    int minW = (int)Math.Round(MinColumnWidths[i] * dpiScale);
                    int scaled = (int)Math.Round((double)avail * BaseColumnWidths[i] / baseSum);
                    widths[i] = Math.Max(minW, scaled);
                    sum += widths[i];
                }

                int diff = avail - sum;
                if (diff > 0)
                {
                    int[] flexOrder = new int[] { 0, 6, 2, 4, 5, 7, 8, 3, 1 };
                    int idx = 0;
                    while (diff > 0)
                    {
                        widths[flexOrder[idx % flexOrder.Length]]++;
                        diff--;
                        idx++;
                    }
                }
                else if (diff < 0)
                {
                    int[] flexOrder = new int[] { 6, 0, 2, 4, 5, 7, 3, 8, 1 };
                    int guard = 0;
                    while (diff < 0 && guard < 200)
                    {
                        bool trimmed = false;
                        for (int k = 0; k < flexOrder.Length && diff < 0; k++)
                        {
                            int col = flexOrder[k];
                            int minW = (int)Math.Round(MinColumnWidths[col] * dpiScale);
                            if (widths[col] > minW)
                            {
                                widths[col]--;
                                diff++;
                                trimmed = true;
                            }
                        }
                        if (!trimmed) break;
                        guard++;
                    }
                }

                _listView.BeginUpdate();
                try
                {
                    for (int i = 0; i < 9; i++)
                    {
                        if (_listView.Columns[i].Width != widths[i])
                        {
                            _listView.Columns[i].Width = widths[i];
                        }
                    }
                }
                finally
                {
                    _listView.EndUpdate();
                }
            }
            finally
            {
                _resizingColumns = false;
            }
        }

        private void ApplyListViewGroupHeaderColor()
        {
            if (_listView == null || !_listView.IsHandleCreated) return;
            ThemePalette pal = ThemeService.Palette;
            LVGROUPMETRICS gm = new LVGROUPMETRICS();
            gm.cbSize = (uint)Marshal.SizeOf(typeof(LVGROUPMETRICS));
            gm.mask = LVGMF_TEXTCOLOR;
            gm.crHeader = ColorTranslator.ToWin32(pal.IsDark ? pal.OpenRowFg : pal.TileFg);
            SendMessage(_listView.Handle, LVM_SETGROUPMETRICS, IntPtr.Zero, ref gm);
        }

        private void RebuildGroupFilterItems()
        {
            if (_cmbGroupFilter == null) return;
            string prevSelectedGroup = GetSelectedGroupFilter();

            SortedSet<string> groups = new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase);
            foreach (VmProfile p in _config.Profiles)
            {
                if (!string.IsNullOrWhiteSpace(p.Group))
                {
                    groups.Add(p.Group.Trim());
                }
            }

            _suppressGroupChange = true;
            _cmbGroupFilter.Items.Clear();
            _cmbGroupFilter.Items.Add(Loc.T("main.group_all"));
            int targetIdx = 0;
            int idx = 1;
            foreach (string g in groups)
            {
                _cmbGroupFilter.Items.Add(g);
                if (!string.IsNullOrEmpty(prevSelectedGroup) && string.Equals(g, prevSelectedGroup, StringComparison.CurrentCultureIgnoreCase))
                {
                    targetIdx = idx;
                }
                idx++;
            }
            _cmbGroupFilter.SelectedIndex = targetIdx;
            _suppressGroupChange = false;
        }

        private string GetSelectedGroupFilter()
        {
            if (_cmbGroupFilter == null || _cmbGroupFilter.SelectedIndex <= 0) return "";
            return _cmbGroupFilter.SelectedItem as string ?? "";
        }

        private void UpdateSearchPlaceholder()
        {
            if (_txtSearch != null && _txtSearch.IsHandleCreated)
            {
                SendMessage(_txtSearch.Handle, 0x1501, 0, Loc.T("main.search.placeholder")); // EM_SETCUEBANNER
            }
        }

        private ContextMenuStrip BuildContextMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add(Loc.T("ctx.connect"), null, delegate { ConnectSelected(); });
            menu.Items.Add(Loc.T("ctx.open_group"), null, delegate { OpenSelectedProfileGroup(); });
            menu.Items.Add(Loc.T("ctx.save_lrdp"), null, delegate { ExportSelectedLrdp(); });
            menu.Items.Add(Loc.T("ctx.pin_start"), null, delegate { HandlePinToStart(GetSingleSelectedProfile()); });
            menu.Items.Add(Loc.T("ctx.pin_taskbar"), null, delegate { HandlePinToTaskbar(GetSingleSelectedProfile()); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(Loc.T("ctx.add"), null, delegate { AddProfile(); });
            menu.Items.Add(Loc.T("ctx.edit"), null, delegate { EditSelected(); });
            menu.Items.Add(Loc.T("ctx.duplicate"), null, delegate { DuplicateSelected(); });
            menu.Items.Add(Loc.T("ctx.delete"), null, delegate { DeleteSelected(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(Loc.T("ctx.tile"), null, delegate { _context.TileOpenWindows(Screen.FromControl(this)); });
            menu.Items.Add(Loc.T("ctx.hide_tray"), null, delegate { _context.MinimizeMainFormToTray(); });
            ThemeService.ApplyToContextMenu(menu);
            return menu;
        }

        private Button AddToolbarAction(FlowLayoutPanel host, string textKey, string capKey, int width, string hintKey, out Label captionLabel)
        {
            Panel cell = new Panel
            {
                Width = width,
                Height = 50,
                Margin = new Padding(0, 0, 6, 0)
            };

            Button btn = new ThemedButton
            {
                Text = Loc.T(textKey),
                Width = width,
                Height = 30,
                Location = new Point(0, 0),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };

            Label lbl = new Label
            {
                Text = Loc.T(capKey),
                Width = width,
                Height = 18,
                Location = new Point(0, 31),
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI", 7.8f)
            };

            BindHintEvents(btn, hintKey);
            BindHintEvents(lbl, hintKey);

            cell.Controls.Add(btn);
            cell.Controls.Add(lbl);
            host.Controls.Add(cell);
            _toolbarCells.Add(new ToolbarCellInfo
            {
                Cell = cell,
                Button = btn,
                Caption = lbl,
                BaseWidth = width
            });
            captionLabel = lbl;
            return btn;
        }

        private void BindHintEvents(Control ctrl, string hintKey)
        {
            _hintKeys[ctrl] = hintKey;
            _toolTip.SetToolTip(ctrl, Loc.T(hintKey));
            ctrl.MouseEnter += delegate { if (_lblActionHint != null) _lblActionHint.Text = Loc.T(hintKey); };
            ctrl.Enter += delegate { if (_lblActionHint != null) _lblActionHint.Text = Loc.T(hintKey); };
            ctrl.MouseLeave += delegate { if (_lblActionHint != null) _lblActionHint.Text = Loc.T("main.default_hint"); };
        }

        public void RefreshProfilesView()
        {
            if (IsDisposed) return;

            ThemePalette pal = ThemeService.Palette;
            string query = (_txtSearch.Text ?? "").Trim();
            string groupFilter = GetSelectedGroupFilter();

            HashSet<string> prevSelectedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ListViewItem item in _listView.SelectedItems)
            {
                VmProfile p = item.Tag as VmProfile;
                if (p != null) prevSelectedIds.Add(p.Id);
            }

            _listView.BeginUpdate();
            _listView.Items.Clear();
            _listView.Groups.Clear();
            _listView.ShowGroups = _config.ShowGroups;

            Dictionary<string, ListViewGroup> groupMap = new Dictionary<string, ListViewGroup>(StringComparer.CurrentCultureIgnoreCase);

            foreach (VmProfile p in _config.Profiles)
            {
                if (!MatchesQuery(p, query)) continue;
                if (!string.IsNullOrEmpty(groupFilter)
                    && !string.Equals((p.Group ?? "").Trim(), groupFilter, StringComparison.CurrentCultureIgnoreCase))
                {
                    continue;
                }

                string hvLabel = p.GetHypervisorDisplayName();
                string hostDisplay = !string.IsNullOrWhiteSpace(p.Host)
                    ? p.Host
                    : (p.HyperVAutoDetectIp && !string.IsNullOrEmpty(hvLabel) ? Loc.Tf("profile.auto_hv", hvLabel) : "");
                string addr = p.Port == 3389 || string.IsNullOrWhiteSpace(p.Host)
                    ? hostDisplay
                    : string.Format("{0}:{1}", hostDisplay, p.Port);
                string login = string.IsNullOrWhiteSpace(p.Domain) ? p.Username : string.Format("{0}\\{1}", p.Domain, p.Username);
                string vmScreen = string.Format("{0}x{1}{2}", p.RemoteWidth, p.RemoteHeight, p.SmartSizing ? " " + Loc.T("tag.auto") : "");
                string winInfo = string.Format("{0}x{1}{2}", p.WindowWidth, p.WindowHeight, p.LockWindowSize ? " " + Loc.T("tag.lock") : "");

                bool isOpen = _context.IsProfileOpen(p.Id) || (_demoOpenIds != null && _demoOpenIds.Contains(p.Id));
                string statusText;
                Color statusColor;
                Font statusFont = _listView.Font;

                if (isOpen)
                {
                    statusText = "● " + Loc.T("status.open");
                    statusColor = pal.OpenRowFg;
                    statusFont = _listBoldFont ?? _listView.Font;
                }
                else
                {
                    ReachabilityResult probe;
                    if (_reachability.TryGetValue(p.Id, out probe) && probe != null && probe.Checked)
                    {
                        if (probe.IsOnline)
                        {
                            statusText = "● " + Loc.Tf("status.online_ms", probe.LatencyMs);
                            statusColor = pal.OnlineFg;
                            statusFont = _listBoldFont ?? _listView.Font;
                        }
                        else
                        {
                            statusText = "○ " + Loc.T("status.offline");
                            statusColor = pal.OfflineFg;
                        }
                    }
                    else if (_isProbing && !string.IsNullOrWhiteSpace(p.Host))
                    {
                        statusText = "…";
                        statusColor = pal.TextMuted;
                    }
                    else
                    {
                        statusText = "○ " + Loc.T("status.offline");
                        statusColor = pal.OfflineFg;
                    }
                }

                string displayName = !string.IsNullOrWhiteSpace(p.Name)
                    ? p.Name
                    : (!string.IsNullOrWhiteSpace(p.Host) ? p.Host : p.HyperVVmName);

                ListViewItem row = new ListViewItem(displayName);
                row.UseItemStyleForSubItems = false;
                row.BackColor = pal.ListBg;
                row.ForeColor = isOpen ? pal.OpenRowFg : pal.ListFg;
                if (isOpen)
                {
                    row.Font = _listBoldFont ?? _listView.Font;
                }

                AddSub(row, p.Group ?? "", pal.ListBg, pal.ListFg, row.Font);
                AddSub(row, addr, pal.ListBg, pal.ListFg, row.Font);
                AddSub(row, login, pal.ListBg, pal.ListFg, row.Font);
                AddSub(row, vmScreen, pal.ListBg, pal.ListFg, row.Font);
                AddSub(row, winInfo, pal.ListBg, pal.ListFg, row.Font);
                AddSub(row, p.FormatResourcesSummary(), pal.ListBg, pal.TextMuted, _listView.Font);
                AddSub(row, statusText, pal.ListBg, statusColor, statusFont);
                AddSub(row, "", pal.ListBg, pal.ListFg, _listView.Font);
                row.Tag = p;

                if (_config.ShowGroups)
                {
                    string gName = string.IsNullOrWhiteSpace(p.Group) ? Loc.T("main.group_none") : p.Group.Trim();
                    ListViewGroup lvg;
                    if (!groupMap.TryGetValue(gName, out lvg))
                    {
                        lvg = new ListViewGroup(gName, HorizontalAlignment.Left);
                        groupMap[gName] = lvg;
                        _listView.Groups.Add(lvg);
                    }
                    row.Group = lvg;
                }

                if (prevSelectedIds.Contains(p.Id))
                {
                    row.Selected = true;
                }

                _listView.Items.Add(row);
            }

            _listView.EndUpdate();
            ApplyListViewGroupHeaderColor();
            UpdateButtonsState();
            UpdateStatusBar();
        }

        private static void AddSub(ListViewItem row, string text, Color bg, Color fg, Font font)
        {
            ListViewItem.ListViewSubItem sub = new ListViewItem.ListViewSubItem(row, text);
            sub.BackColor = bg;
            sub.ForeColor = fg;
            sub.Font = font;
            row.SubItems.Add(sub);
        }

        private static void GetPinButtonRects(Rectangle cellBounds, out Rectangle startRect, out Rectangle taskbarRect)
        {
            int padX = 4;
            int padY = 2;
            int gap = 4;
            int availW = Math.Max(40, cellBounds.Width - padX * 2 - gap);
            int halfW = availW / 2;
            int h = Math.Max(14, cellBounds.Height - padY * 2);
            startRect = new Rectangle(cellBounds.Left + padX, cellBounds.Top + padY, halfW, h);
            taskbarRect = new Rectangle(startRect.Right + gap, cellBounds.Top + padY, availW - halfW, h);
        }

        private void OnListDrawColumnHeader(object sender, DrawListViewColumnHeaderEventArgs e)
        {
            ThemePalette pal = ThemeService.Palette;
            using (SolidBrush bg = new SolidBrush(pal.HeaderBg))
            {
                e.Graphics.FillRectangle(bg, e.Bounds);
            }
            using (Pen borderPen = new Pen(pal.BorderColor))
            {
                e.Graphics.DrawLine(borderPen, e.Bounds.Right - 1, e.Bounds.Top + 3, e.Bounds.Right - 1, e.Bounds.Bottom - 4);
                e.Graphics.DrawLine(borderPen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            }
            Rectangle textRect = new Rectangle(e.Bounds.Left + 6, e.Bounds.Top, Math.Max(0, e.Bounds.Width - 10), e.Bounds.Height);
            TextRenderer.DrawText(
                e.Graphics,
                e.Header.Text,
                _listView.Font,
                textRect,
                pal.HeaderFg,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        private void OnListDrawItem(object sender, DrawListViewItemEventArgs e)
        {
            e.DrawDefault = false;
        }

        private void OnListDrawSubItem(object sender, DrawListViewSubItemEventArgs e)
        {
            ThemePalette pal = ThemeService.Palette;
            bool selected = e.Item.Selected;
            Color rowBg = selected ? pal.PrimaryBg : pal.ListBg;

            using (SolidBrush bgBrush = new SolidBrush(rowBg))
            {
                e.Graphics.FillRectangle(bgBrush, e.Bounds);
            }
            if (!selected)
            {
                using (Pen divPen = new Pen(pal.RowDivider))
                {
                    e.Graphics.DrawLine(divPen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                }
            }

            if (e.ColumnIndex == 8)
            {
                VmProfile profile = e.Item.Tag as VmProfile;
                bool inStart = profile != null && ShortcutService.IsInStartMenu(profile);
                Rectangle startRect;
                Rectangle taskbarRect;
                GetPinButtonRects(e.Bounds, out startRect, out taskbarRect);

                bool hoverStart = (_hoveredPinIndex == e.ItemIndex && _hoveredPinBtn == 1);
                bool hoverTaskbar = (_hoveredPinIndex == e.ItemIndex && _hoveredPinBtn == 2);

                string startLabel = (inStart ? "✓ " : "") + Loc.T("pin.start");
                string taskbarLabel = Loc.T("pin.taskbar");

                DrawMiniRowButton(e.Graphics, startRect, startLabel, pal, inStart, hoverStart, selected);
                DrawMiniRowButton(e.Graphics, taskbarRect, taskbarLabel, pal, false, hoverTaskbar, selected);
                return;
            }

            Color textColor = selected ? Color.White : e.SubItem.ForeColor;
            Rectangle textRect = new Rectangle(e.Bounds.Left + 5, e.Bounds.Top, Math.Max(0, e.Bounds.Width - 8), e.Bounds.Height);
            TextRenderer.DrawText(
                e.Graphics,
                e.SubItem.Text,
                e.SubItem.Font,
                textRect,
                textColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        private void DrawMiniRowButton(Graphics g, Rectangle rect, string text, ThemePalette pal, bool activeAccent, bool hovered, bool rowSelected)
        {
            Color bg;
            Color fg;
            Color border;

            if (activeAccent)
            {
                bg = hovered ? pal.PrimaryBg : pal.TileBg;
                fg = hovered ? pal.PrimaryFg : pal.TileFg;
                border = pal.PrimaryBg;
            }
            else if (hovered)
            {
                bg = pal.PrimaryBg;
                fg = pal.PrimaryFg;
                border = pal.PrimaryBg;
            }
            else if (rowSelected)
            {
                bg = Color.FromArgb(24, 96, 176);
                fg = Color.White;
                border = Color.FromArgb(120, 180, 245);
            }
            else
            {
                bg = pal.ButtonBg;
                fg = pal.ButtonFg;
                border = pal.ButtonBorder;
            }

            using (SolidBrush br = new SolidBrush(bg))
            using (Pen pen = new Pen(border))
            {
                g.FillRectangle(br, rect);
                g.DrawRectangle(pen, rect.X, rect.Y, Math.Max(0, rect.Width - 1), Math.Max(0, rect.Height - 1));
            }

            TextRenderer.DrawText(
                g,
                text,
                _pinBtnFont ?? _listView.Font,
                rect,
                fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        private int HitTestPinButton(Point pt, out ListViewItem hitItem)
        {
            hitItem = null;
            ListViewHitTestInfo hit = _listView.HitTest(pt);
            if (hit.Item == null || hit.SubItem == null) return 0;
            int colIdx = hit.Item.SubItems.IndexOf(hit.SubItem);
            if (colIdx != 8) return 0;

            hitItem = hit.Item;
            Rectangle startRect;
            Rectangle taskbarRect;
            GetPinButtonRects(hit.SubItem.Bounds, out startRect, out taskbarRect);
            if (startRect.Contains(pt)) return 1;
            if (taskbarRect.Contains(pt)) return 2;
            return 0;
        }

        private void OnListMouseMove(object sender, MouseEventArgs e)
        {
            ListViewItem item;
            int btn = HitTestPinButton(e.Location, out item);
            int newIdx = (btn > 0 && item != null) ? item.Index : -1;

            if (newIdx != _hoveredPinIndex || btn != _hoveredPinBtn)
            {
                int prevIdx = _hoveredPinIndex;
                _hoveredPinIndex = newIdx;
                _hoveredPinBtn = btn;

                if (prevIdx >= 0 && prevIdx < _listView.Items.Count)
                {
                    _listView.Invalidate(_listView.Items[prevIdx].Bounds);
                }
                if (newIdx >= 0 && newIdx < _listView.Items.Count)
                {
                    _listView.Invalidate(_listView.Items[newIdx].Bounds);
                }

                _listView.Cursor = (btn > 0) ? Cursors.Hand : Cursors.Default;
                if (_lblActionHint != null)
                {
                    if (btn == 1) _lblActionHint.Text = Loc.T("pin.start.hint");
                    else if (btn == 2) _lblActionHint.Text = Loc.T("pin.taskbar.hint");
                    else _lblActionHint.Text = Loc.T("main.default_hint");
                }
            }
        }

        private void OnListMouseLeave(object sender, EventArgs e)
        {
            if (_hoveredPinIndex >= 0)
            {
                int prev = _hoveredPinIndex;
                _hoveredPinIndex = -1;
                _hoveredPinBtn = 0;
                if (prev < _listView.Items.Count)
                {
                    _listView.Invalidate(_listView.Items[prev].Bounds);
                }
                _listView.Cursor = Cursors.Default;
                if (_lblActionHint != null) _lblActionHint.Text = Loc.T("main.default_hint");
            }
        }

        private void OnListMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            ListViewItem item;
            int btn = HitTestPinButton(e.Location, out item);
            if (btn == 0 || item == null) return;

            VmProfile profile = item.Tag as VmProfile;
            if (profile == null) return;

            if (btn == 1)
            {
                HandlePinToStart(profile);
            }
            else if (btn == 2)
            {
                HandlePinToTaskbar(profile);
            }
        }

        private void OnListDoubleClick(object sender, EventArgs e)
        {
            Point pt = _listView.PointToClient(Cursor.Position);
            ListViewItem item;
            if (HitTestPinButton(pt, out item) != 0)
            {
                return;
            }
            ConnectSelected();
        }

        private void HandlePinToStart(VmProfile profile)
        {
            if (profile == null) return;
            string name = ShortcutService.GetVmDisplayName(profile);
            try
            {
                if (ShortcutService.IsInStartMenu(profile))
                {
                    DialogResult rem = MessageBox.Show(
                        this,
                        Loc.Tf("pin.start_remove_confirm", name),
                        "LiteRDP",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question);
                    if (rem == DialogResult.Yes)
                    {
                        ShortcutService.RemoveStartMenuShortcut(profile);
                        _listView.Invalidate();
                        MessageBox.Show(this, Loc.Tf("pin.start_removed", name), "LiteRDP", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    return;
                }

                string lnkPath = ShortcutService.CreateStartMenuShortcut(profile);
                _listView.Invalidate();
                DialogResult openDir = MessageBox.Show(
                    this,
                    Loc.Tf("pin.start_created", lnkPath),
                    "LiteRDP",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Information);
                if (openDir == DialogResult.Yes)
                {
                    ShortcutService.OpenInExplorerSelected(lnkPath);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, Loc.Tf("pin.err", ex.Message), "LiteRDP", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void HandlePinToTaskbar(VmProfile profile)
        {
            if (profile == null) return;
            string name = ShortcutService.GetVmDisplayName(profile);
            try
            {
                string lnkPath = ShortcutService.CreateTaskbarShortcut(profile);
                ShortcutService.OpenInExplorerSelected(lnkPath);
                MessageBox.Show(
                    this,
                    Loc.Tf("pin.taskbar_ready", name, lnkPath),
                    "LiteRDP",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, Loc.Tf("pin.err", ex.Message), "LiteRDP", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static bool MatchesQuery(VmProfile p, string query)
        {
            if (string.IsNullOrEmpty(query)) return true;
            return (p.Name != null && p.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                || (p.Group != null && p.Group.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                || (p.Host != null && p.Host.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                || (p.Username != null && p.Username.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        public void RunReachabilityScan()
        {
            if (IsDisposed || _isProbing) return;
            int gen = ++_reachabilityGen;
            _isProbing = true;
            _btnPing.Enabled = false;
            _btnPing.Text = Loc.T("status.checking");
            _reachability.Clear();
            RefreshProfilesView();

            ReachabilityService.ProbeAllAsync(
                _config.Profiles,
                400,
                delegate(string id, ReachabilityResult res)
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    try
                    {
                        BeginInvoke(new Action(delegate
                        {
                            if (IsDisposed || gen != _reachabilityGen) return;
                            _reachability[id] = res;
                            UpdateProfileRowReachability(id, res);
                        }));
                    }
                    catch
                    {
                    }
                },
                delegate
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    try
                    {
                        BeginInvoke(new Action(delegate
                        {
                            if (IsDisposed || gen != _reachabilityGen) return;
                            _isProbing = false;
                            _btnPing.Enabled = true;
                            _btnPing.Text = Loc.T("main.btn_ping");
                            RefreshProfilesView();
                        }));
                    }
                    catch
                    {
                    }
                });
        }

        private void UpdateProfileRowReachability(string profileId, ReachabilityResult res)
        {
            if (IsDisposed || _listView == null || string.IsNullOrEmpty(profileId)) return;
            ThemePalette pal = ThemeService.Palette;

            foreach (ListViewItem row in _listView.Items)
            {
                VmProfile p = row.Tag as VmProfile;
                if (p == null || !string.Equals(p.Id, profileId, StringComparison.OrdinalIgnoreCase)) continue;
                if (row.SubItems.Count <= 7) continue;

                bool isOpen = _context.IsProfileOpen(p.Id) || (_demoOpenIds != null && _demoOpenIds.Contains(p.Id));
                string statusText;
                Color statusColor;
                Font statusFont = _listView.Font;

                if (isOpen)
                {
                    statusText = "● " + Loc.T("status.open");
                    statusColor = pal.OpenRowFg;
                    statusFont = _listBoldFont ?? _listView.Font;
                }
                else if (res != null && res.Checked)
                {
                    if (res.IsOnline)
                    {
                        statusText = "● " + Loc.Tf("status.online_ms", res.LatencyMs);
                        statusColor = pal.OnlineFg;
                        statusFont = _listBoldFont ?? _listView.Font;
                    }
                    else
                    {
                        statusText = "○ " + Loc.T("status.offline");
                        statusColor = pal.OfflineFg;
                    }
                }
                else if (_isProbing && !string.IsNullOrWhiteSpace(p.Host))
                {
                    statusText = "…";
                    statusColor = pal.TextMuted;
                }
                else
                {
                    statusText = "○ " + Loc.T("status.offline");
                    statusColor = pal.OfflineFg;
                }

                ListViewItem.ListViewSubItem sub = row.SubItems[7];
                sub.Text = statusText;
                sub.ForeColor = statusColor;
                sub.Font = statusFont;
                if (!sub.Bounds.IsEmpty)
                {
                    _listView.Invalidate(sub.Bounds);
                }
                else if (!row.Bounds.IsEmpty)
                {
                    _listView.Invalidate(row.Bounds);
                }
            }
        }

        private void OpenCurrentGroup()
        {
            if (_listView.Items.Count == 0) return;
            foreach (ListViewItem item in _listView.Items)
            {
                VmProfile profile = item.Tag as VmProfile;
                if (profile != null)
                {
                    _context.OpenOrFocusSession(profile, null, true);
                }
            }
            RefreshProfilesView();
        }

        private void OpenSelectedProfileGroup()
        {
            VmProfile selected = GetSingleSelectedProfile();
            if (selected == null) return;
            string grp = (selected.Group ?? "").Trim();
            foreach (VmProfile p in _config.Profiles)
            {
                if (string.Equals((p.Group ?? "").Trim(), grp, StringComparison.CurrentCultureIgnoreCase))
                {
                    _context.OpenOrFocusSession(p, null, true);
                }
            }
            RefreshProfilesView();
        }

        private void OnBackupButtonClick(object sender, EventArgs e)
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add(Loc.T("bak.export"), null, delegate { ExportEncryptedBackupUi(); });
            menu.Items.Add(Loc.T("bak.import"), null, delegate { ImportEncryptedBackupUi(); });
            ThemeService.ApplyToContextMenu(menu);
            menu.Closed += delegate
            {
                try
                {
                    if (!IsDisposed && IsHandleCreated)
                    {
                        BeginInvoke(new Action(delegate { menu.Dispose(); }));
                    }
                    else
                    {
                        menu.Dispose();
                    }
                }
                catch
                {
                }
            };
            menu.Show(_btnBackup, new Point(0, _btnBackup.Height));
        }

        private void ExportEncryptedBackupUi()
        {
            using (BackupPasswordDialog pwdDlg = new BackupPasswordDialog(true))
            {
                if (pwdDlg.ShowDialog(this) != DialogResult.OK) return;
                using (SaveFileDialog sfd = new SaveFileDialog())
                {
                    sfd.Title = Loc.T("bak.export_title");
                    sfd.Filter = Loc.T("bak.filter");
                    sfd.DefaultExt = "lrdpbak";
                    sfd.FileName = string.Format("LiteRDP_backup_{0:yyyy-MM-dd}.lrdpbak", DateTime.Now);
                    if (sfd.ShowDialog(this) != DialogResult.OK) return;

                    try
                    {
                        StorageService.ExportEncryptedBackup(sfd.FileName, _config, pwdDlg.MasterPassword);
                        MessageBox.Show(
                            this,
                            Loc.Tf("bak.export_done", _config.Profiles.Count, sfd.FileName),
                            "LiteRDP",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, Loc.Tf("dlg.save_err", ex.Message), "LiteRDP", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
        }

        private void ImportEncryptedBackupUi()
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Title = Loc.T("bak.import_title");
                ofd.Filter = Loc.T("bak.filter");
                if (ofd.ShowDialog(this) != DialogResult.OK) return;

                using (BackupPasswordDialog pwdDlg = new BackupPasswordDialog(false))
                {
                    if (pwdDlg.ShowDialog(this) != DialogResult.OK) return;
                    try
                    {
                        List<VmProfile> imported = StorageService.ImportEncryptedBackup(ofd.FileName, pwdDlg.MasterPassword);
                        HashSet<string> existingIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (VmProfile p in _config.Profiles) existingIds.Add(p.Id);

                        int added = 0;
                        foreach (VmProfile p in imported)
                        {
                            if (existingIds.Contains(p.Id))
                            {
                                p.Id = Guid.NewGuid().ToString("N");
                            }
                            existingIds.Add(p.Id);
                            _config.Profiles.Add(p);
                            added++;
                        }

                        if (added > 0)
                        {
                            _storage.Save(_config);
                            RebuildGroupFilterItems();
                            RefreshProfilesView();
                        }
                        MessageBox.Show(
                            this,
                            Loc.Tf("bak.import_done", added),
                            "LiteRDP",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, ex.Message, "LiteRDP", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
        }

        private void OnCheckUpdatesClick(object sender, EventArgs e)
        {
            _btnUpdates.Enabled = false;
            _btnUpdates.Text = Loc.T("upd.checking");

            UpdateService.CheckLatestReleaseAsync(delegate(UpdateCheckResult result, Exception err)
            {
                if (IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (IsDisposed) return;
                        _btnUpdates.Enabled = true;
                        _btnUpdates.Text = Loc.T("main.btn_updates");

                        if (err != null)
                        {
                            MessageBox.Show(this, Loc.Tf("upd.error", err.Message), "LiteRDP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }

                        if (!result.UpdateAvailable)
                        {
                            MessageBox.Show(this, Loc.Tf("upd.latest", result.CurrentVersion), "LiteRDP", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                        else
                        {
                            DialogResult ans = MessageBox.Show(
                                this,
                                Loc.Tf("upd.available", result.LatestTag, result.CurrentVersion),
                                "LiteRDP",
                                MessageBoxButtons.YesNo,
                                MessageBoxIcon.Information);
                            if (ans == DialogResult.Yes && UpdateService.IsSafeReleaseUrl(result.ReleaseUrl))
                            {
                                try { Process.Start(result.ReleaseUrl); } catch { }
                            }
                        }
                    }));
                }
                catch
                {
                }
            });
        }

        private void ConnectSelected()
        {
            if (_listView.SelectedItems.Count == 0) return;

            foreach (ListViewItem item in _listView.SelectedItems)
            {
                VmProfile profile = item.Tag as VmProfile;
                if (profile != null)
                {
                    _context.OpenOrFocusSession(profile, null, true);
                }
            }
            RefreshProfilesView();
        }

        private void AddProfile()
        {
            using (ProfileEditorForm dlg = new ProfileEditorForm(new VmProfile()))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && dlg.ResultProfile != null)
                {
                    _config.Profiles.Add(dlg.ResultProfile);
                    _storage.Save(_config);
                    RebuildGroupFilterItems();
                    RefreshProfilesView();
                }
            }
        }

        private void EditSelected()
        {
            VmProfile selected = GetSingleSelectedProfile();
            if (selected == null) return;

            using (ProfileEditorForm dlg = new ProfileEditorForm(selected))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && dlg.ResultProfile != null)
                {
                    int idx = _config.Profiles.IndexOf(selected);
                    if (idx >= 0)
                    {
                        _config.Profiles[idx] = dlg.ResultProfile;
                        _storage.Save(_config);
                        RebuildGroupFilterItems();
                        RefreshProfilesView();
                    }
                }
            }
        }

        private void DuplicateSelected()
        {
            VmProfile selected = GetSingleSelectedProfile();
            if (selected == null) return;

            VmProfile clone = selected.CloneForDuplicate();
            _config.Profiles.Add(clone);
            _storage.Save(_config);
            RebuildGroupFilterItems();
            RefreshProfilesView();
        }

        private void DeleteSelected()
        {
            if (_listView.SelectedItems.Count == 0) return;

            string msg = _listView.SelectedItems.Count == 1
                ? Loc.T("dlg.delete_one")
                : Loc.Tf("dlg.delete_many", _listView.SelectedItems.Count);

            if (MessageBox.Show(this, msg, "LiteRDP", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }

            foreach (ListViewItem item in _listView.SelectedItems)
            {
                VmProfile p = item.Tag as VmProfile;
                if (p != null)
                {
                    _config.Profiles.Remove(p);
                }
            }
            _storage.Save(_config);
            RebuildGroupFilterItems();
            RefreshProfilesView();
        }

        private void ExportSelectedLrdp()
        {
            VmProfile selected = GetSingleSelectedProfile();
            if (selected == null) return;
            PromptSaveLrdp(this, selected);
        }

        public static void PromptSaveLrdp(IWin32Window owner, VmProfile profile)
        {
            if (profile == null) return;
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                string rawName = string.IsNullOrWhiteSpace(profile.Name) ? profile.Host : profile.Name;
                sfd.Title = Loc.T("dlg.lrdp_title");
                sfd.FileName = SanitizeFileName(rawName) + ".lrdp";
                sfd.DefaultExt = "lrdp";
                sfd.Filter = Loc.T("dlg.lrdp_filter");
                if (sfd.ShowDialog(owner) != DialogResult.OK) return;

                try
                {
                    bool portable = (sfd.FilterIndex == 2);
                    StorageService.SaveLrdpFile(sfd.FileName, profile, portable);
                    FileAssociationService.EnsureLrdpAssociationRegistered();
                    MessageBox.Show(
                        owner,
                        Loc.Tf("dlg.lrdp_saved", sfd.FileName),
                        "LiteRDP",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(owner, Loc.Tf("dlg.save_err", ex.Message), "LiteRDP", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private static string SanitizeFileName(string name)
        {
            string s = string.IsNullOrWhiteSpace(name) ? "vm" : name.Trim();
            foreach (char ch in Path.GetInvalidFileNameChars())
            {
                s = s.Replace(ch, '_');
            }
            return s;
        }

        private void ImportFile()
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Title = Loc.T("dlg.import_title");
                ofd.Filter = Loc.T("dlg.import_filter");
                ofd.Multiselect = true;
                if (ofd.ShowDialog(this) != DialogResult.OK) return;

                ImportPaths(ofd.FileNames);
            }
        }

        private void ImportPaths(string[] paths)
        {
            if (paths == null || paths.Length == 0) return;

            HashSet<string> existingIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (VmProfile p in _config.Profiles)
            {
                existingIds.Add(p.Id);
            }

            int count = 0;
            foreach (string file in paths)
            {
                try
                {
                    string ext = Path.GetExtension(file) ?? "";
                    VmProfile imported = string.Equals(ext, ".lrdp", StringComparison.OrdinalIgnoreCase)
                        ? StorageService.LoadLrdpFile(file)
                        : StorageService.ImportRdpFile(file);

                    if (existingIds.Contains(imported.Id))
                    {
                        imported.Id = Guid.NewGuid().ToString("N");
                    }
                    existingIds.Add(imported.Id);
                    _config.Profiles.Add(imported);
                    count++;
                }
                catch
                {
                }
            }

            if (count > 0)
            {
                _storage.Save(_config);
                RebuildGroupFilterItems();
                RefreshProfilesView();
            }
        }

        private void OnFilesDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effect = DragDropEffects.Copy;
            }
        }

        private void OnFilesDragDrop(object sender, DragEventArgs e)
        {
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files != null)
            {
                ImportPaths(files);
            }
        }

        private VmProfile GetSingleSelectedProfile()
        {
            if (_listView.SelectedItems.Count != 1) return null;
            return _listView.SelectedItems[0].Tag as VmProfile;
        }

        private void OnListKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                ConnectSelected();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Delete)
            {
                DeleteSelected();
                e.Handled = true;
            }
        }

        private void UpdateButtonsState()
        {
            int sel = _listView.SelectedItems.Count;
            _btnConnect.Enabled = sel >= 1;
            _btnEdit.Enabled = sel == 1;
            _btnDuplicate.Enabled = sel == 1;
            _btnSaveLrdp.Enabled = sel == 1;
            _btnDelete.Enabled = sel >= 1;
            _btnTileWindows.Enabled = _context.OpenSessionCount > 0;
            _btnOpenGroup.Enabled = _listView.Items.Count > 0;
        }

        private void UpdateStatusBar()
        {
            if (IsDisposed) return;
            long mb = Process.GetCurrentProcess().WorkingSet64 / (1024 * 1024);
            int openCount = _context.OpenSessionCount + (_demoOpenIds != null ? _demoOpenIds.Count : 0);
            _lblStatus.Text = Loc.Tf("status.bar",
                _config.Profiles.Count,
                openCount);
            _lblRam.Text = Loc.Tf("status.ram", mb);
        }

        private void OnMainClosing(object sender, FormClosingEventArgs e)
        {
            if (!e.Cancel && _ramTimer != null)
            {
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ThemeService.ThemeChanged -= OnThemeChanged;
                if (_ramTimer != null)
                {
                    _ramTimer.Stop();
                    _ramTimer.Dispose();
                    _ramTimer = null;
                }
                if (_autoPingTimer != null)
                {
                    _autoPingTimer.Stop();
                    _autoPingTimer.Dispose();
                    _autoPingTimer = null;
                }
                if (_pinBtnFont != null)
                {
                    _pinBtnFont.Dispose();
                    _pinBtnFont = null;
                }
                if (_listBoldFont != null)
                {
                    _listBoldFont.Dispose();
                    _listBoldFont = null;
                }
            }
            base.Dispose(disposing);
        }

        private static void EnableDoubleBuffering(Control ctrl)
        {
            PropertyInfo prop = typeof(Control).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic);
            if (prop != null)
            {
                prop.SetValue(ctrl, true, null);
            }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, string lParam);

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref LVGROUPMETRICS lParam);
    }
}
