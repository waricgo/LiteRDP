using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace LiteRDP.Services
{
    /// <summary>
    /// Регистрирует ассоциацию расширения .lrdp на уровне текущего пользователя (HKCU, без прав администратора),
    /// чтобы двойной клик по .lrdp сразу запускал нужное подключение без открытия главного окна.
    /// </summary>
    public static class FileAssociationService
    {
        private const string ExtensionKey = @"Software\Classes\.lrdp";
        private const string ProgId = "LiteRDP.Connection";
        private const string ProgIdKey = @"Software\Classes\LiteRDP.Connection";

        [DllImport("shell32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern void SHChangeNotify(uint wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

        public static void EnsureLrdpAssociationRegistered()
        {
            try
            {
                string exePath = Application.ExecutablePath;
                if (string.IsNullOrEmpty(exePath)) return;

                string expectedCommand = "\"" + exePath + "\" \"%1\"";
                string expectedIcon = "\"" + exePath + "\",0";
                bool changed = false;

                using (RegistryKey ext = Registry.CurrentUser.CreateSubKey(ExtensionKey))
                {
                    if (ext != null)
                    {
                        string cur = ext.GetValue("") as string;
                        if (!string.Equals(cur, ProgId, StringComparison.Ordinal))
                        {
                            ext.SetValue("", ProgId, RegistryValueKind.String);
                            changed = true;
                        }
                    }
                }

                using (RegistryKey prog = Registry.CurrentUser.CreateSubKey(ProgIdKey))
                {
                    if (prog != null)
                    {
                        string curDesc = prog.GetValue("") as string;
                        string desc = "Подключение к виртуальной машине LiteRDP";
                        if (!string.Equals(curDesc, desc, StringComparison.Ordinal))
                        {
                            prog.SetValue("", desc, RegistryValueKind.String);
                            changed = true;
                        }

                        using (RegistryKey iconKey = prog.CreateSubKey("DefaultIcon"))
                        {
                            if (iconKey != null)
                            {
                                string curIcon = iconKey.GetValue("") as string;
                                if (!string.Equals(curIcon, expectedIcon, StringComparison.OrdinalIgnoreCase))
                                {
                                    iconKey.SetValue("", expectedIcon, RegistryValueKind.String);
                                    changed = true;
                                }
                            }
                        }

                        using (RegistryKey cmdKey = prog.CreateSubKey(@"shell\open\command"))
                        {
                            if (cmdKey != null)
                            {
                                string curCmd = cmdKey.GetValue("") as string;
                                if (!string.Equals(curCmd, expectedCommand, StringComparison.OrdinalIgnoreCase))
                                {
                                    cmdKey.SetValue("", expectedCommand, RegistryValueKind.String);
                                    changed = true;
                                }
                            }
                        }
                    }
                }

                if (changed)
                {
                    // SHCNE_ASSOCCHANGED = 0x08000000, SHCNF_IDLIST = 0x0000
                    SHChangeNotify(0x08000000u, 0x0000u, IntPtr.Zero, IntPtr.Zero);
                }
            }
            catch
            {
            }
        }
    }
}
