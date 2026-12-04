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
        private ListView _listView;
        private Button _btnConnect;
        private Button _btnAdd;
        private Button _btnEdit;
        private Button _btnDuplicate;
        private Button _btnDelete;
        private Button _btnSaveLrdp;
        private Button _btnImport;
        private Button _btnTileWindows;
        private Label _lblActionHint;
        private ToolTip _toolTip;
        private StatusStrip _statusStrip;
        private ToolStripStatusLabel _lblStatus;
        private ToolStripStatusLabel _lblRam;
        private Timer _ramTimer;

        private const string DefaultHintText = "Наведите курсор на любую кнопку для подробной подсказки  •  Двойной клик по ВМ — подключиться";

        public MainForm(LiteRdpAppContext context)
        {
            if (context == null) throw new ArgumentNullException("context");
            _context = context;
            _storage = context.Storage;
            _config = context.Config;
            InitializeUi();
            RefreshProfilesView();
            UpdateStatusBar();
        }

        private void InitializeUi()
        {
            Text = "LiteRDP — Лёгкий менеджер виртуалок";
            Icon = Program.GetAppIcon();
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleMode = AutoScaleMode.Font;
            MinimumSize = new Size(960, 460);
            ClientSize = new Size(
                Math.Max(1020, _config.MainWindowWidth),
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

            _btnConnect = AddToolbarAction(buttonsFlow, "▶ Подключить", "Открыть ВМ", Color.FromArgb(25, 118, 210), Color.White, 110,
                "Открывает выбранные виртуалки в отдельных окнах (или активирует уже открытое окно).");
            _btnAdd = AddToolbarAction(buttonsFlow, "+ Добавить", "Новая ВМ", Color.FromArgb(236, 240, 245), Color.FromArgb(30, 35, 42), 92,
                "Создаёт новую виртуалку: логин/пароль, фиксированное разрешение ВМ, размер/пропорции окна и проброс устройств.");
            _btnEdit = AddToolbarAction(buttonsFlow, "Изменить", "Настройки", Color.FromArgb(236, 240, 245), Color.FromArgb(30, 35, 42), 84,
                "Открывает параметры выбранной виртуалки (экран, размер окна, диски, флешки, звук, микрофон, хоткеи).");
            _btnDuplicate = AddToolbarAction(buttonsFlow, "Копия", "Клон ВМ", Color.FromArgb(236, 240, 245), Color.FromArgb(30, 35, 42), 72,
                "Создаёт копию выбранной виртуалки со всеми настройками экрана, окна и устройств.");
            _btnDelete = AddToolbarAction(buttonsFlow, "Удалить", "Убрать ВМ", Color.FromArgb(236, 240, 245), Color.FromArgb(180, 40, 40), 76,
                "Удаляет выбранную виртуалку (или несколько выделенных) из вашего списка.");
            _btnSaveLrdp = AddToolbarAction(buttonsFlow, "Сохранить .lrdp", "Файл-ярлык", Color.FromArgb(236, 240, 245), Color.FromArgb(30, 35, 42), 116,
                "Сохраняет ВМ в отдельный файл .lrdp: двойной клик сразу запустит виртуалку без главного окна.");
            _btnImport = AddToolbarAction(buttonsFlow, "Импорт", ".lrdp / .rdp", Color.FromArgb(236, 240, 245), Color.FromArgb(30, 35, 42), 78,
                "Добавляет готовые файлы .lrdp или стандартные .rdp в список (файлы также можно перетащить в окно).");
            _btnTileWindows = AddToolbarAction(buttonsFlow, "Окна плиткой", "Сетка окон", Color.FromArgb(230, 242, 255), Color.FromArgb(13, 71, 161), 108,
                "Аккуратно расставляет все открытые сейчас окна виртуалок ровной сеткой по экрану монитора.");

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
                Width = 185,
                Padding = new Padding(8, 3, 0, 2)
            };
            _txtSearch = new TextBox
            {
                Dock = DockStyle.Top
            };
            _txtSearch.TextChanged += delegate { RefreshProfilesView(); };
            SetPlaceholder(_txtSearch, "Поиск по имени или IP...");
            BindHintEvents(_txtSearch, "Поиск — мгновенно фильтрует список виртуалок по названию, группе, IP-адресу или логину.");
            Label lblSearchCaption = new Label
            {
                Dock = DockStyle.Top,
                Height = 18,
                Text = "Быстрый фильтр",
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI", 7.8f),
                ForeColor = Color.FromArgb(100, 112, 128)
            };
            searchHost.Controls.Add(lblSearchCaption);
            searchHost.Controls.Add(_txtSearch);

            topBar.Controls.Add(buttonsFlow);
            topBar.Controls.Add(searchHost);

            Panel hintBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 26,
                BackColor = Color.FromArgb(237, 243, 252)
            };
            _lblActionHint = new Label
            {
                Dock = DockStyle.Fill,
                Text = DefaultHintText,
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

            _listView.Columns.Add("Имя", 160);
            _listView.Columns.Add("Группа", 95);
            _listView.Columns.Add("Адрес", 145);
            _listView.Columns.Add("Логин", 115);
            _listView.Columns.Add("Экран ВМ", 95);
            _listView.Columns.Add("Окно", 105);
            _listView.Columns.Add("Ресурсы", 175);
            _listView.Columns.Add("Статус", 85);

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

        private ContextMenuStrip BuildContextMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("Подключить в отдельном окне", null, delegate { ConnectSelected(); });
            menu.Items.Add("Сохранить в файл быстрого запуска (.lrdp)...", null, delegate { ExportSelectedLrdp(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Добавить виртуалку...", null, delegate { AddProfile(); });
            menu.Items.Add("Изменить настройки...", null, delegate { EditSelected(); });
            menu.Items.Add("Дублировать профиль", null, delegate { DuplicateSelected(); });
            menu.Items.Add("Удалить", null, delegate { DeleteSelected(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Разложить открытые окна плиткой", null, delegate { _context.TileOpenWindows(Screen.FromControl(this)); });
            menu.Items.Add("Свернуть список в трей", null, delegate { _context.MinimizeMainFormToTray(); });
            return menu;
        }

        private Button AddToolbarAction(FlowLayoutPanel host, string text, string caption, Color back, Color fore, int width, string hint)
        {
            Panel cell = new Panel
            {
                Width = width,
                Height = 50,
                Margin = new Padding(0, 0, 6, 0)
            };

            Button btn = new Button
            {
                Text = text,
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
                Text = caption,
                Width = width,
                Height = 18,
                Location = new Point(0, 31),
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI", 7.8f),
                ForeColor = Color.FromArgb(100, 112, 128)
            };

            BindHintEvents(btn, hint);
            BindHintEvents(lbl, hint);

            cell.Controls.Add(btn);
            cell.Controls.Add(lbl);
            host.Controls.Add(cell);
            return btn;
        }

        private void BindHintEvents(Control ctrl, string hint)
        {
            _toolTip.SetToolTip(ctrl, hint);
            ctrl.MouseEnter += delegate { if (_lblActionHint != null) _lblActionHint.Text = hint; };
            ctrl.Enter += delegate { if (_lblActionHint != null) _lblActionHint.Text = hint; };
            ctrl.MouseLeave += delegate { if (_lblActionHint != null) _lblActionHint.Text = DefaultHintText; };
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
                    : (p.HyperVAutoDetectIp && !string.IsNullOrEmpty(hvLabel) ? "Авто (" + hvLabel + ")" : "");
                string addr = p.Port == 3389 || string.IsNullOrWhiteSpace(p.Host)
                    ? hostDisplay
                    : string.Format("{0}:{1}", hostDisplay, p.Port);
                string login = string.IsNullOrWhiteSpace(p.Domain) ? p.Username : string.Format("{0}\\{1}", p.Domain, p.Username);
                string vmScreen = string.Format("{0}x{1}{2}", p.RemoteWidth, p.RemoteHeight, p.SmartSizing ? " (авто)" : "");
                string winInfo = string.Format("{0}x{1}{2}", p.WindowWidth, p.WindowHeight, p.LockWindowSize ? " [Фикс]" : "");
                bool isOpen = _context.IsProfileOpen(p.Id);
                string status = isOpen ? "Открыто" : "Офлайн";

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
                ? "Удалить выбранную виртуалку?"
                : string.Format("Удалить выбранные виртуалки ({0} шт.)?", _listView.SelectedItems.Count);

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
                sfd.Title = "Сохранить подключение в файл быстрого запуска .lrdp";
                sfd.FileName = SanitizeFileName(rawName) + ".lrdp";
                sfd.DefaultExt = "lrdp";
                sfd.Filter = "Файл быстрого запуска LiteRDP — для этого ПК (*.lrdp)|*.lrdp|Переносной файл LiteRDP — для другого ПК (*.lrdp)|*.lrdp";
                if (sfd.ShowDialog(owner) != DialogResult.OK) return;

                try
                {
                    bool portable = (sfd.FilterIndex == 2);
                    StorageService.SaveLrdpFile(sfd.FileName, profile, portable);
                    FileAssociationService.EnsureLrdpAssociationRegistered();
                    MessageBox.Show(
                        owner,
                        "Файл сохранён:\n" + sfd.FileName + "\n\nДвойной клик по нему сразу подключит вас к виртуалке без открытия списка.",
                        "LiteRDP",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(owner, "Ошибка сохранения файла:\n" + ex.Message, "LiteRDP", MessageBoxButtons.OK, MessageBoxIcon.Error);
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
                ofd.Title = "Импорт файла подключения (.lrdp или .rdp)";
                ofd.Filter = "Файлы подключений (*.lrdp;*.rdp)|*.lrdp;*.rdp|Файлы LiteRDP (*.lrdp)|*.lrdp|Файлы RDP (*.rdp)|*.rdp|Все файлы (*.*)|*.*";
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
            _lblStatus.Text = string.Format("Виртуалок: {0}   |   Открыто окон: {1}   |   Закрытие этого окна при открытой ВМ свернёт его в трей",
                _config.Profiles.Count,
                _context.OpenSessionCount);
            _lblRam.Text = string.Format("ОЗУ: ~{0} МБ", mb);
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

        private static void SetPlaceholder(TextBox tb, string hint)
        {
            tb.HandleCreated += delegate
            {
                SendMessage(tb.Handle, 0x1501, 0, hint); // EM_SETCUEBANNER
            };
        }
    }
}
