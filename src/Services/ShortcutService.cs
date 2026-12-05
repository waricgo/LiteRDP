using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using LiteRDP.Models;

namespace LiteRDP.Services
{
    /// <summary>
    /// Создание нативных ярлыков (.lnk) для меню «Пуск» и панели задач Windows с уникальным AppUserModelID
    /// и привязка отдельной идентичности окна ВМ для закрепления на панели задач.
    /// </summary>
    public static class ShortcutService
    {
        private const ushort VT_LPWSTR = 31;

        private static readonly Guid FmtIdAppUserModel = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3");
        private static readonly PROPERTYKEY PKEY_AppUserModel_RelaunchCommand = new PROPERTYKEY(FmtIdAppUserModel, 2);
        private static readonly PROPERTYKEY PKEY_AppUserModel_RelaunchIconResource = new PROPERTYKEY(FmtIdAppUserModel, 3);
        private static readonly PROPERTYKEY PKEY_AppUserModel_RelaunchDisplayNameResource = new PROPERTYKEY(FmtIdAppUserModel, 4);
        private static readonly PROPERTYKEY PKEY_AppUserModel_ID = new PROPERTYKEY(FmtIdAppUserModel, 5);

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        private struct PROPERTYKEY
        {
            public Guid fmtid;
            public uint pid;

            public PROPERTYKEY(Guid guid, uint id)
            {
                fmtid = guid;
                pid = id;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PROPVARIANT
        {
            public ushort vt;
            public ushort wReserved1;
            public ushort wReserved2;
            public ushort wReserved3;
            public IntPtr p;
            public IntPtr p2;
        }

        [ComImport]
        [Guid("00021401-0000-0000-C000-000000000046")]
        private class ShellLink
        {
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("000214F9-0000-0000-C000-000000000046")]
        private interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, IntPtr pfd, int fFlags);
            void GetIDList(out IntPtr ppidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
            void GetHotkey(out short pwHotkey);
            void SetHotkey(short wHotkey);
            void GetShowCmd(out int piShowCmd);
            void SetShowCmd(int iShowCmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, int dwReserved);
            void Resolve(IntPtr hwnd, int fFlags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
        private interface IPropertyStore
        {
            int GetCount(out uint cProps);
            int GetAt(uint iProp, out PROPERTYKEY pkey);
            int GetValue(ref PROPERTYKEY key, out PROPVARIANT pv);
            int SetValue(ref PROPERTYKEY key, ref PROPVARIANT pv);
            int Commit();
        }

        [DllImport("ole32.dll")]
        private static extern int PropVariantClear(ref PROPVARIANT pvar);

        [DllImport("shell32.dll")]
        private static extern int SHGetPropertyStoreForWindow(IntPtr hwnd, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore ppv);

        public static string GetVmDisplayName(VmProfile profile)
        {
            if (profile == null) return "VM";
            if (!string.IsNullOrWhiteSpace(profile.Name)) return profile.Name.Trim();
            if (!string.IsNullOrWhiteSpace(profile.Host)) return profile.Host.Trim();
            if (!string.IsNullOrWhiteSpace(profile.HyperVVmName)) return profile.HyperVVmName.Trim();
            return "VM";
        }

        public static string SanitizeShortcutName(string name)
        {
            string s = string.IsNullOrWhiteSpace(name) ? "VM" : name.Trim();
            foreach (char ch in Path.GetInvalidFileNameChars())
            {
                s = s.Replace(ch, '_');
            }
            if (s.Length > 80) s = s.Substring(0, 80).Trim();
            return string.IsNullOrEmpty(s) ? "VM" : s;
        }

        public static string GetVmAppUserModelId(VmProfile profile)
        {
            string id = (profile != null && !string.IsNullOrWhiteSpace(profile.Id)) ? profile.Id.Trim() : "default";
            return "LiteRDP.VM." + id;
        }

        public static string GetStartMenuShortcutPath(VmProfile profile)
        {
            string programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            string dir = Path.Combine(programs, "LiteRDP");
            return Path.Combine(dir, SanitizeShortcutName(GetVmDisplayName(profile)) + ".lnk");
        }

        public static string GetTaskbarShortcutPath(VmProfile profile)
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string dir = Path.Combine(Path.Combine(appData, "LiteRDP"), "Shortcuts");
            return Path.Combine(dir, SanitizeShortcutName(GetVmDisplayName(profile)) + ".lnk");
        }

        public static bool IsInStartMenu(VmProfile profile)
        {
            if (profile == null) return false;
            try
            {
                return File.Exists(GetStartMenuShortcutPath(profile));
            }
            catch
            {
                return false;
            }
        }

        public static string CreateStartMenuShortcut(VmProfile profile)
        {
            string path = GetStartMenuShortcutPath(profile);
            CreateVmShortcut(path, profile, null);
            return path;
        }

        public static bool RemoveStartMenuShortcut(VmProfile profile)
        {
            string path = GetStartMenuShortcutPath(profile);
            if (File.Exists(path))
            {
                File.Delete(path);
                return true;
            }
            return false;
        }

        public static string CreateTaskbarShortcut(VmProfile profile)
        {
            string path = GetTaskbarShortcutPath(profile);
            CreateVmShortcut(path, profile, null);
            return path;
        }

        public static void CreateVmShortcut(string lnkPath, VmProfile profile, string customExePath)
        {
            if (string.IsNullOrWhiteSpace(lnkPath)) throw new ArgumentNullException("lnkPath");
            if (profile == null) throw new ArgumentNullException("profile");

            string dir = Path.GetDirectoryName(lnkPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string exePath = string.IsNullOrWhiteSpace(customExePath)
                ? Assembly.GetExecutingAssembly().Location
                : customExePath;
            string workDir = Path.GetDirectoryName(exePath) ?? "";
            string targetId = !string.IsNullOrWhiteSpace(profile.Id) ? profile.Id : GetVmDisplayName(profile);
            string args = string.Format("--connect \"{0}\"", targetId);
            string desc = "LiteRDP — " + GetVmDisplayName(profile);

            IShellLinkW link = (IShellLinkW)new ShellLink();
            try
            {
                link.SetPath(exePath);
                link.SetArguments(args);
                link.SetWorkingDirectory(workDir);
                link.SetDescription(desc);
                link.SetIconLocation(exePath, 0);

                IPropertyStore propStore = link as IPropertyStore;
                if (propStore != null)
                {
                    SetStringProperty(propStore, PKEY_AppUserModel_ID, GetVmAppUserModelId(profile));
                    propStore.Commit();
                }

                IPersistFile persist = (IPersistFile)link;
                persist.Save(lnkPath, false);
            }
            finally
            {
                try { Marshal.FinalReleaseComObject(link); } catch { }
            }
        }

        /// <summary>
        /// Задаёт окну ВМ собственный AppUserModelID и параметры перезапуска, чтобы каждая ВМ
        /// отображалась отдельной иконкой на панели задач и закреплялась через ПКМ → Закрепить.
        /// </summary>
        public static void ApplyWindowTaskbarIdentity(IntPtr hwnd, VmProfile profile)
        {
            if (hwnd == IntPtr.Zero || profile == null) return;
            IPropertyStore store = null;
            try
            {
                Guid iid = new Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99");
                if (SHGetPropertyStoreForWindow(hwnd, ref iid, out store) != 0 || store == null)
                {
                    return;
                }

                string exePath = Assembly.GetExecutingAssembly().Location;
                string targetId = !string.IsNullOrWhiteSpace(profile.Id) ? profile.Id : GetVmDisplayName(profile);
                string relaunchCmd = string.Format("\"{0}\" --connect \"{1}\"", exePath, targetId);

                SetStringProperty(store, PKEY_AppUserModel_ID, GetVmAppUserModelId(profile));
                SetStringProperty(store, PKEY_AppUserModel_RelaunchCommand, relaunchCmd);
                SetStringProperty(store, PKEY_AppUserModel_RelaunchDisplayNameResource, GetVmDisplayName(profile));
                SetStringProperty(store, PKEY_AppUserModel_RelaunchIconResource, exePath + ",0");
                store.Commit();
            }
            catch
            {
            }
            finally
            {
                if (store != null)
                {
                    try { Marshal.FinalReleaseComObject(store); } catch { }
                }
            }
        }

        public static void OpenInExplorerSelected(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath)) return;
            try
            {
                Process.Start("explorer.exe", string.Format("/select,\"{0}\"", filePath));
            }
            catch
            {
            }
        }

        private static void SetStringProperty(IPropertyStore store, PROPERTYKEY key, string value)
        {
            PROPVARIANT pv = new PROPVARIANT
            {
                vt = VT_LPWSTR,
                p = Marshal.StringToCoTaskMemUni(value ?? "")
            };
            try
            {
                store.SetValue(ref key, ref pv);
            }
            finally
            {
                PropVariantClear(ref pv);
            }
        }
    }
}
