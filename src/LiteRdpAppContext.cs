using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using LiteRDP.Forms;
using LiteRDP.Models;
using LiteRDP.Services;

namespace LiteRDP
{
    /// <summary>
    /// Управляет жизненным циклом приложения: иконкой в трее, главным окном
    /// и независимыми окнами виртуальных машин.
    /// </summary>
    public sealed class LiteRdpAppContext : ApplicationContext
    {
        private readonly StorageService _storage;
        private readonly AppConfig _config;
        private readonly Dictionary<string, SessionForm> _openSessions = new Dictionary<string, SessionForm>(StringComparer.OrdinalIgnoreCase);
        private readonly bool _useTray;

        private NotifyIcon _trayIcon;
        private ContextMenuStrip _trayMenu;
        private Font _trayMenuBoldFont;
        private MainForm _mainForm;
        private bool _exitingAll;
        private bool _exited;
        private bool _trayHintShown;

        public StorageService Storage
        {
            get { return _storage; }
        }

        public AppConfig Config
        {
            get { return _config; }
        }

        public int OpenSessionCount
        {
            get { return _openSessions.Count; }
        }

        public MainForm ManagerForm
        {
            get { return _mainForm; }
        }

        public LiteRdpAppContext(bool useTray)
            : this(new StorageService(), useTray)
        {
        }

        public LiteRdpAppContext(StorageService storage, bool useTray)
        {
            _storage = storage;
            _config = _storage.Load();
            Loc.SetLanguage(_config.Language);
            ThemeService.SetTheme(_config.Theme);
            _useTray = useTray;
            if (_useTray)
            {
                InitializeTray();
            }
        }

        public static LiteRdpAppContext CreateForManager()
        {
            LiteRdpAppContext ctx = new LiteRdpAppContext(true);
            ctx.ShowMainForm();
            return ctx;
        }

        public static LiteRdpAppContext CreateForProfileId(string targetId)
        {
            LiteRdpAppContext ctx = new LiteRdpAppContext(true);
            VmProfile match = null;
            foreach (VmProfile p in ctx._config.Profiles)
            {
                if (string.Equals(p.Id, targetId, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(p.Name, targetId, StringComparison.OrdinalIgnoreCase))
                {
                    match = p;
                    break;
                }
            }

            if (match == null)
            {
                MessageBox.Show(Loc.Tf("err.profile_not_found", targetId), "LiteRDP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                ctx.ShowMainForm();
                return ctx;
            }

            ctx.OpenOrFocusSession(match, null, true);
            return ctx;
        }

        public static LiteRdpAppContext CreateForFile(string filePath)
        {
            LiteRdpAppContext ctx = new LiteRdpAppContext(true);
            try
            {
                string ext = Path.GetExtension(filePath) ?? "";
                bool isLrdp = string.Equals(ext, ".lrdp", StringComparison.OrdinalIgnoreCase);
                VmProfile profile = isLrdp
                    ? StorageService.LoadLrdpFile(filePath)
                    : StorageService.ImportRdpFile(filePath);

                string fullPath = Path.GetFullPath(filePath);
                Action<VmProfile> saveAction = null;
                if (isLrdp)
                {
                    bool wasPortable = StorageService.IsPortablePassword(profile.EncryptedPassword);
                    saveAction = delegate(VmProfile updated)
                    {
                        try
                        {
                            bool portable = wasPortable || StorageService.IsPortablePassword(updated.EncryptedPassword);
                            StorageService.SaveLrdpFile(fullPath, updated, portable);
                        }
                        catch
                        {
                        }
                    };
                }

                // Открываем сразу окно виртуалки без показа главного окна менеджера.
                ctx.OpenOrFocusSessionInternal("file:" + fullPath, profile, saveAction, true);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    Loc.Tf("err.file_open", ex.Message),
                    "LiteRDP",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                ctx.ShowMainForm();
            }
            return ctx;
        }

        private void InitializeTray()
        {
            _trayMenu = new ContextMenuStrip();
            _trayMenu.Opening += delegate { RebuildTrayMenu(); };

            _trayIcon = new NotifyIcon
            {
                Icon = Program.GetAppIcon() ?? SystemIcons.Application,
                Text = "LiteRDP",
                ContextMenuStrip = _trayMenu,
                Visible = true
            };
            _trayIcon.DoubleClick += delegate { ShowMainForm(); };
            _trayIcon.MouseClick += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
                    ShowMainForm();
                }
            };
        }

        private void RebuildTrayMenu()
        {
            if (_trayMenu == null) return;
            while (_trayMenu.Items.Count > 0)
            {
                ToolStripItem oldItem = _trayMenu.Items[0];
                _trayMenu.Items.RemoveAt(0);
                oldItem.Dispose();
            }

            if (_trayMenuBoldFont != null)
            {
                _trayMenuBoldFont.Dispose();
                _trayMenuBoldFont = null;
            }
            _trayMenuBoldFont = new Font(_trayMenu.Font, FontStyle.Bold);

            bool managerVisible = (_mainForm != null && !_mainForm.IsDisposed && _mainForm.Visible);
            ToolStripMenuItem openMgr = new ToolStripMenuItem(managerVisible ? Loc.T("tray.show_list") : Loc.T("tray.open_list"));
            openMgr.Font = _trayMenuBoldFont;
            openMgr.Click += delegate { ShowMainForm(); };
            _trayMenu.Items.Add(openMgr);

            if (_openSessions.Count > 0)
            {
                _trayMenu.Items.Add(new ToolStripSeparator());
                foreach (SessionForm sf in _openSessions.Values)
                {
                    if (sf == null || sf.IsDisposed) continue;
                    SessionForm captured = sf;
                    string title = string.IsNullOrWhiteSpace(captured.Profile.Name)
                        ? captured.Profile.Host
                        : captured.Profile.Name;
                    ToolStripMenuItem vmItem = new ToolStripMenuItem(Loc.Tf("tray.vm_window", title));
                    vmItem.Click += delegate
                    {
                        if (captured.WindowState == FormWindowState.Minimized)
                        {
                            captured.WindowState = FormWindowState.Normal;
                        }
                        captured.Activate();
                    };
                    _trayMenu.Items.Add(vmItem);
                }

                ToolStripMenuItem tileItem = new ToolStripMenuItem(Loc.T("tray.tile"));
                tileItem.Click += delegate { TileOpenWindows(Screen.PrimaryScreen); };
                _trayMenu.Items.Add(tileItem);
            }

            _trayMenu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem exitItem = new ToolStripMenuItem(Loc.T("tray.exit"));
            exitItem.Click += delegate { ExitAll(); };
            _trayMenu.Items.Add(exitItem);
            ThemeService.ApplyToContextMenu(_trayMenu);
        }

        public MainForm ShowMainForm()
        {
            if (_mainForm == null || _mainForm.IsDisposed)
            {
                _mainForm = new MainForm(this);
                _mainForm.FormClosing += OnMainFormClosing;
                _mainForm.FormClosed += OnMainFormClosed;
            }

            if (!_mainForm.Visible)
            {
                _mainForm.Show();
            }
            if (_mainForm.WindowState == FormWindowState.Minimized)
            {
                _mainForm.WindowState = FormWindowState.Normal;
            }
            _mainForm.Activate();
            _mainForm.RefreshProfilesView();
            return _mainForm;
        }

        public void MinimizeMainFormToTray()
        {
            if (_mainForm != null && !_mainForm.IsDisposed)
            {
                _mainForm.Hide();
            }
        }

        public bool IsProfileOpen(string profileId)
        {
            if (string.IsNullOrEmpty(profileId)) return false;
            SessionForm sf;
            return _openSessions.TryGetValue(profileId, out sf) && sf != null && !sf.IsDisposed;
        }

        public SessionForm OpenOrFocusSession(VmProfile profile, Action<VmProfile> customSaveCallback, bool autoConnect)
        {
            return OpenOrFocusSessionInternal(profile.Id, profile, customSaveCallback, autoConnect);
        }

        private SessionForm OpenOrFocusSessionInternal(string sessionKey, VmProfile profile, Action<VmProfile> customSaveCallback, bool autoConnect)
        {
            SessionForm existing;
            if (_openSessions.TryGetValue(sessionKey, out existing) && !existing.IsDisposed)
            {
                if (existing.WindowState == FormWindowState.Minimized)
                {
                    existing.WindowState = FormWindowState.Normal;
                }
                existing.Activate();
                return existing;
            }

            Action<VmProfile> saveAction = customSaveCallback ?? delegate(VmProfile updated)
            {
                try
                {
                    _storage.Save(_config);
                    if (_mainForm != null && !_mainForm.IsDisposed && _mainForm.Visible)
                    {
                        if (_mainForm.InvokeRequired)
                            _mainForm.BeginInvoke(new Action(_mainForm.RefreshProfilesView));
                        else
                            _mainForm.RefreshProfilesView();
                    }
                }
                catch
                {
                }
            };

            SessionForm session = new SessionForm(profile, saveAction, autoConnect);
            _openSessions[sessionKey] = session;
            session.FormClosed += delegate
            {
                _openSessions.Remove(sessionKey);
                if (_mainForm != null && !_mainForm.IsDisposed)
                {
                    _mainForm.RefreshProfilesView();
                }
                CheckIfShouldExit();
            };

            session.Show();
            if (_mainForm != null && !_mainForm.IsDisposed)
            {
                _mainForm.RefreshProfilesView();
            }
            return session;
        }

        public void TileOpenWindows(Screen targetScreen)
        {
            List<SessionForm> active = new List<SessionForm>();
            foreach (SessionForm sf in _openSessions.Values)
            {
                if (sf != null && !sf.IsDisposed)
                {
                    active.Add(sf);
                }
            }
            if (active.Count == 0) return;

            Rectangle area = (targetScreen ?? Screen.PrimaryScreen).WorkingArea;
            int n = active.Count;
            int cols = (int)Math.Ceiling(Math.Sqrt(n));
            int rows = (int)Math.Ceiling((double)n / cols);

            int cellW = area.Width / cols;
            int cellH = area.Height / rows;

            for (int i = 0; i < n; i++)
            {
                SessionForm sf = active[i];
                int r = i / cols;
                int c = i % cols;
                int x = area.Left + c * cellW;
                int y = area.Top + r * cellH;
                int w = (c == cols - 1) ? (area.Right - x) : cellW;
                int h = (r == rows - 1) ? (area.Bottom - y) : cellH;

                if (sf.WindowState != FormWindowState.Normal)
                {
                    sf.WindowState = FormWindowState.Normal;
                }
                sf.Bounds = new Rectangle(x, y, w, h);
                sf.BringToFront();
            }
        }

        private void OnMainFormClosing(object sender, FormClosingEventArgs e)
        {
            if (_mainForm == null) return;

            if (_mainForm.WindowState == FormWindowState.Normal)
            {
                _config.MainWindowWidth = _mainForm.ClientSize.Width;
                _config.MainWindowHeight = _mainForm.ClientSize.Height;
            }
            try
            {
                _storage.Save(_config);
            }
            catch
            {
            }

            // Если открыта хотя бы одна ВМ — не закрываем её, а прячем главное окно в трей.
            if (!_exitingAll && e.CloseReason == CloseReason.UserClosing && _openSessions.Count > 0)
            {
                e.Cancel = true;
                _mainForm.Hide();
                if (_useTray && _trayIcon != null && !_trayHintShown)
                {
                    _trayHintShown = true;
                    _trayIcon.ShowBalloonTip(
                        2500,
                        Loc.T("tray.balloon_title"),
                        Loc.T("tray.balloon_body"),
                        ToolTipIcon.Info);
                }
            }
        }

        private void OnMainFormClosed(object sender, FormClosedEventArgs e)
        {
            CheckIfShouldExit();
        }

        public void ExitAll()
        {
            _exitingAll = true;
            List<SessionForm> toClose = new List<SessionForm>(_openSessions.Values);
            foreach (SessionForm sf in toClose)
            {
                if (sf != null && !sf.IsDisposed)
                {
                    sf.Close();
                }
            }
            if (_mainForm != null && !_mainForm.IsDisposed)
            {
                _mainForm.Close();
            }
            CleanupAndExit();
        }

        private void CheckIfShouldExit()
        {
            if (_exitingAll) return;
            bool mainAliveAndVisible = (_mainForm != null && !_mainForm.IsDisposed && _mainForm.Visible);
            if (_openSessions.Count == 0 && !mainAliveAndVisible)
            {
                CleanupAndExit();
            }
        }

        private void CleanupAndExit()
        {
            if (_exited) return;
            _exited = true;

            DisposeTrayResources();
            ExitThread();
        }

        private void DisposeTrayResources()
        {
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }
            if (_trayMenu != null)
            {
                _trayMenu.Dispose();
                _trayMenu = null;
            }
            if (_trayMenuBoldFont != null)
            {
                _trayMenuBoldFont.Dispose();
                _trayMenuBoldFont = null;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DisposeTrayResources();
            }
            base.Dispose(disposing);
        }
    }
}
