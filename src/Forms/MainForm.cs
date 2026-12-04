using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using LiteRDP.Models;
using LiteRDP.Services;

namespace LiteRDP.Forms
{
    /// <summary>
    /// Компактный менеджер виртуальных машин: список, поиск, экспорт/импорт .lrdp и .rdp, раскладка окон плиткой.
    /// </summary>
    public sealed class MainForm : Form
    {
        private readonly LiteRdpAppContext _context;
        private readonly StorageService _storage;
        private readonly AppConfig _config;

        private TextBox _txtSearch;
        private Label _lblSearchCaption;
        private ComboBox _cmbLanguage;
        private Label _lblLangCaption;
        private bool _suppressLangChange;
        private ListView _listView;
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

        public MainForm(LiteRdpAppContext context)
        {
            if (context == null) throw new ArgumentNullException("context");
            _context = context;
            _storage = context.Storage;
            _config = context.Config;
            InitializeUi();
            ApplyLocalization();
        }

        private void InitializeUi()
        {
            Text = Loc.T("app.title");
            Icon = Program.GetAppIcon();
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleMode = AutoScaleMode.Font;
            MinimumSize = new Size(1060, 460);
            ClientSize = new Size(
                Math.Max(1100, _config.MainWindowWidth),
                Math.Max(480, _config.MainWindowHeight));
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(245, 247, 250);
            AllowDrop = true;

            _toolTip = new ToolTip
            {
                InitialDelay = 200,
                AutoPopDelay = 12000,
                ReshowDelay = 100,
                ShowAlways = true
            };

            DragEnter += OnFilesDragEnter;
            DragDrop += OnFilesDragDrop;

            Panel topBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 64,
                Padding = new Padding(10, 8, 10, 4),
                BackColor = Color.White
            };

            FlowLayoutPanel buttonsFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Left,
                AutoSize = true,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight
            };

            _btnConnect = AddToolbarAction(buttonsFlow, "btn.connect", "btn.connect.cap", Color.FromArgb(25, 118, 210), Color.White, 110, "btn.connect.hint", out _lblConnectCap);
            _btnAdd = AddToolbarAction(buttonsFlow, "btn.add", "btn.add.cap", Color.FromArgb(236, 240, 245), Color.FromArgb(30, 35, 42), 92, "btn.add.hint", out _lblAddCap);
            _btnEdit = AddToolbarAction(buttonsFlow, "btn.edit", "btn.edit.cap", Color.FromArgb(236, 240, 245), Color.FromArgb(30, 35, 42), 84, "btn.edit.hint", out _lblEditCap);
            _btnDuplicate = AddToolbarAction(buttonsFlow, "btn.copy", "btn.copy.cap", Color.FromArgb(236, 240, 245), Color.FromArgb(30, 35, 42), 72, "btn.copy.hint", out _lblDuplicateCap);
            _btnDelete = AddToolbarAction(buttonsFlow, "btn.delete", "btn.delete.cap", Color.FromArgb(236, 240, 245), Color.FromArgb(180, 40, 40), 76, "btn.delete.hint", out _lblDeleteCap);
            _btnSaveLrdp = AddToolbarAction(buttonsFlow, "btn.lrdp", "btn.lrdp.cap", Color.FromArgb(236, 240, 245), Color.FromArgb(30, 35, 42), 116, "btn.lrdp.hint", out _lblSaveLrdpCap);
            _btnImport = AddToolbarAction(buttonsFlow, "btn.import", "btn.import.cap", Color.FromArgb(236, 240, 245), Color.FromArgb(30, 35, 42), 78, "btn.import.hint", out _lblImportCap);
            _btnTileWindows = AddToolbarAction(buttonsFlow, "btn.tile", "btn.tile.cap", Color.FromArgb(230, 242, 255), Color.FromArgb(13, 71, 161), 108, "btn.tile.hint", out _lblTileCap);

            _btnConnect.Click += delegate { ConnectSelected(); };
            _btnAdd.Click += delegate { AddProfile(); };
            _btnEdit.Click += delegate { EditSelected(); };
            _btnDuplicate.Click += delegate { DuplicateSelected(); };
            _btnDelete.Click += delegate { DeleteSelected(); };
            _btnSaveLrdp.Click += delegate { ExportSelectedLrdp(); };
            _btnImport.Click += delegate { ImportFile(); };
            _btnTileWindows.Click += delegate { _context.TileOpenWindows(Screen.FromControl(this)); };

            Panel searchHost = new Panel
            {
                Dock = DockStyle.Right,
                Width = 172,
                Padding = new Padding(8, 3, 0, 2)
            };
            _txtSearch = new TextBox
            {
                Dock = DockStyle.Top
            };
            _txtSearch.TextChanged += delegate { RefreshProfilesView(); };
            _txtSearch.HandleCreated += delegate { UpdateSearchPlaceholder(); };
            BindHintEvents(_txtSearch, "main.search.hint");
            _lblSearchCaption = new Label
            {
                Dock = DockStyle.Top,
                Height = 18,
                Text = Loc.T("main.search.cap"),
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI", 7.8f),
                ForeColor = Color.FromArgb(100, 112, 128)
            };
            searchHost.Controls.Add(_lblSearchCaption);
            searchHost.Controls.Add(_txtSearch);

            Panel langHost = new Panel
            {
                Dock = DockStyle.Right,
                Width = 128,
                Padding = new Padding(8, 3, 0, 2)
            };
            _cmbLanguage = new ComboBox
            {
                Dock = DockStyle.Top,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _suppressLangChange = true;
            IList<LanguageItem> langs = Loc.GetSupportedLanguages();
            int selLangIdx = 0;
            for (int i = 0; i < langs.Count; i++)
            {
                _cmbLanguage.Items.Add(langs[i]);
                if (string.Equals(langs[i].Code, Loc.CurrentCode, StringComparison.OrdinalIgnoreCase))
                {
                    selLangIdx = i;
                }
            }
            if (_cmbLanguage.Items.Count > 0) _cmbLanguage.SelectedIndex = selLangIdx;
            _suppressLangChange = false;
            _cmbLanguage.SelectedIndexChanged += OnLanguageSelected;
            BindHintEvents(_cmbLanguage, "main.lang.hint");

            _lblLangCaption = new Label
            {
                Dock = DockStyle.Top,
                Height = 18,
                Text = Loc.T("main.lang.cap"),
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI", 7.8f),
                ForeColor = Color.FromArgb(100, 112, 128)
            };
            BindHintEvents(_lblLangCaption, "main.lang.hint");
            langHost.Controls.Add(_lblLangCaption);
            langHost.Controls.Add(_cmbLanguage);

            topBar.Controls.Add(buttonsFlow);
            topBar.Controls.Add(searchHost);
            topBar.Controls.Add(langHost);

            Panel hintBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 26,
                BackColor = Color.FromArgb(237, 243, 252)
            };
            _lblActionHint = new Label
            {
                Dock = DockStyle.Fill,
                Text = Loc.T("main.default_hint"),
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(12, 0, 12, 0),
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = Color.FromArgb(40, 62, 95)
            };
            hintBar.Controls.Add(_lblActionHint);

            _listView = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = true,
                MultiSelect = true,
                HideSelection = false,
                BorderStyle = BorderStyle.None,
                BackColor = Color.White
            };
            EnableDoubleBuffering(_listView);

            _listView.Columns.Add(Loc.T("col.name"), 160);
            _listView.Columns.Add(Loc.T("col.group"), 95);
            _listView.Columns.Add(Loc.T("col.address"), 145);
            _listView.Columns.Add(Loc.T("col.login"), 115);
            _listView.Columns.Add(Loc.T("col.vm_screen"), 95);
            _listView.Columns.Add(Loc.T("col.window"), 105);
            _listView.Columns.Add(Loc.T("col.resources"), 175);
            _listView.Columns.Add(Loc.T("col.status"), 85);

            _listView.DoubleClick += delegate { ConnectSelected(); };
            _listView.SelectedIndexChanged += delegate { UpdateButtonsState(); };
            _listView.KeyDown += OnListKeyDown;
            _listView.ContextMenuStrip = BuildContextMenu();

            _statusStrip = new StatusStrip
            {
                BackColor = Color.FromArgb(238, 242, 247)
            };
            _lblStatus = new ToolStripStatusLabel { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
            _lblRam = new ToolStripStatusLabel { TextAlign = ContentAlignment.MiddleRight };
            _statusStrip.Items.Add(_lblStatus);
            _statusStrip.Items.Add(_lblRam);

            Controls.Add(_listView);
            Controls.Add(hintBar);
            Controls.Add(topBar);
            Controls.Add(_statusStrip);

            _ramTimer = new Timer { Interval = 2500 };
            _ramTimer.Tick += delegate { UpdateStatusBar(); };
            _ramTimer.Start();

            FormClosing += OnMainClosing;
            UpdateButtonsState();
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

            _lblSearchCaption.Text = Loc.T("main.search.cap");
            _lblLangCaption.Text = Loc.T("main.lang.cap");
            UpdateSearchPlaceholder();
            _lblActionHint.Text = Loc.T("main.default_hint");

            foreach (KeyValuePair<Control, string> kv in _hintKeys)
            {
                _toolTip.SetToolTip(kv.Key, Loc.T(kv.Value));
            }

            if (_listView.Columns.Count >= 8)
            {
                _listView.Columns[0].Text = Loc.T("col.name");
                _listView.Columns[1].Text = Loc.T("col.group");
                _listView.Columns[2].Text = Loc.T("col.address");
                _listView.Columns[3].Text = Loc.T("col.login");
                _listView.Columns[4].Text = Loc.T("col.vm_screen");
                _listView.Columns[5].Text = Loc.T("col.window");
                _listView.Columns[6].Text = Loc.T("col.resources");
                _listView.Columns[7].Text = Loc.T("col.status");
            }

            ContextMenuStrip oldMenu = _listView.ContextMenuStrip;
            _listView.ContextMenuStrip = BuildContextMenu();
            if (oldMenu != null) oldMenu.Dispose();

            RefreshProfilesView();
            UpdateStatusBar();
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
            menu.Items.Add(Loc.T("ctx.save_lrdp"), null, delegate { ExportSelectedLrdp(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(Loc.T("ctx.add"), null, delegate { AddProfile(); });
            menu.Items.Add(Loc.T("ctx.edit"), null, delegate { EditSelected(); });
            menu.Items.Add(Loc.T("ctx.duplicate"), null, delegate { DuplicateSelected(); });
            menu.Items.Add(Loc.T("ctx.delete"), null, delegate { DeleteSelected(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(Loc.T("ctx.tile"), null, delegate { _context.TileOpenWindows(Screen.FromControl(this)); });
            menu.Items.Add(Loc.T("ctx.hide_tray"), null, delegate { _context.MinimizeMainFormToTray(); });
            return menu;
        }

        private Button AddToolbarAction(FlowLayoutPanel host, string textKey, string capKey, Color back, Color fore, int width, string hintKey, out Label captionLabel)
        {
            Panel cell = new Panel
            {
                Width = width,
                Height = 50,
                Margin = new Padding(0, 0, 6, 0)
            };

            Button btn = new Button
            {
                Text = Loc.T(textKey),
                Width = width,
                Height = 30,
                Location = new Point(0, 0),
                FlatStyle = FlatStyle.Flat,
                BackColor = back,
                ForeColor = fore,
                Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderColor = Color.FromArgb(215, 220, 228);
            btn.FlatAppearance.BorderSize = back.R < 50 ? 0 : 1;

            Label lbl = new Label
            {
                Text = Loc.T(capKey),
                Width = width,
                Height = 18,
                Location = new Point(0, 31),
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI", 7.8f),
                ForeColor = Color.FromArgb(100, 112, 128)
            };

            BindHintEvents(btn, hintKey);
            BindHintEvents(lbl, hintKey);

            cell.Controls.Add(btn);
            cell.Controls.Add(lbl);
            host.Controls.Add(cell);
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

            string query = (_txtSearch.Text ?? "").Trim();
            HashSet<string> prevSelectedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ListViewItem item in _listView.SelectedItems)
            {
                VmProfile p = item.Tag as VmProfile;
                if (p != null) prevSelectedIds.Add(p.Id);
            }

            _listView.BeginUpdate();
            _listView.Items.Clear();

            foreach (VmProfile p in _config.Profiles)
            {
                if (!MatchesQuery(p, query)) continue;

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
                bool isOpen = _context.IsProfileOpen(p.Id);
                string status = isOpen ? Loc.T("status.open") : Loc.T("status.offline");

                string displayName = !string.IsNullOrWhiteSpace(p.Name)
                    ? p.Name
                    : (!string.IsNullOrWhiteSpace(p.Host) ? p.Host : p.HyperVVmName);
                ListViewItem row = new ListViewItem(displayName);
                row.SubItems.Add(p.Group ?? "");
                row.SubItems.Add(addr);
                row.SubItems.Add(login);
                row.SubItems.Add(vmScreen);
                row.SubItems.Add(winInfo);
                row.SubItems.Add(p.FormatResourcesSummary());
                row.SubItems.Add(status);
                row.Tag = p;

                if (isOpen)
                {
                    row.ForeColor = Color.FromArgb(13, 71, 161);
                    row.Font = new Font(_listView.Font, FontStyle.Bold);
                }

                if (prevSelectedIds.Contains(p.Id))
                {
                    row.Selected = true;
                }

                _listView.Items.Add(row);
            }

            _listView.EndUpdate();
            UpdateButtonsState();
            UpdateStatusBar();
        }

        private static bool MatchesQuery(VmProfile p, string query)
        {
            if (string.IsNullOrEmpty(query)) return true;
            return (p.Name != null && p.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                || (p.Group != null && p.Group.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                || (p.Host != null && p.Host.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                || (p.Username != null && p.Username.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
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
        }

        private void UpdateStatusBar()
        {
            if (IsDisposed) return;
            long mb = Process.GetCurrentProcess().WorkingSet64 / (1024 * 1024);
            _lblStatus.Text = Loc.Tf("status.bar",
                _config.Profiles.Count,
                _context.OpenSessionCount);
            _lblRam.Text = Loc.Tf("status.ram", mb);
        }

        private void OnMainClosing(object sender, FormClosingEventArgs e)
        {
            if (!e.Cancel && _ramTimer != null)
            {
                // Не останавливаем таймер, если окно просто сворачивается в трей контекстом (e.Cancel == true).
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _ramTimer != null)
            {
                _ramTimer.Stop();
                _ramTimer.Dispose();
                _ramTimer = null;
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
    }
}
