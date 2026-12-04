using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

namespace LiteRDP.Services
{
    public sealed class LanguageItem
    {
        public string Code { get; private set; }
        public string NativeName { get; private set; }

        public LanguageItem(string code, string nativeName)
        {
            Code = code;
            NativeName = nativeName;
        }

        public override string ToString()
        {
            return NativeName;
        }
    }

    /// <summary>
    /// Встроенная система локализации на 20 языков с автоопределением языка Windows и сменой на лету.
    /// </summary>
    public static class Loc
    {
        private static readonly List<LanguageItem> Supported = new List<LanguageItem>
        {
            new LanguageItem("en", "English"),
            new LanguageItem("ru", "Русский"),
            new LanguageItem("uk", "Українська"),
            new LanguageItem("de", "Deutsch"),
            new LanguageItem("fr", "Français"),
            new LanguageItem("es", "Español"),
            new LanguageItem("pt", "Português"),
            new LanguageItem("it", "Italiano"),
            new LanguageItem("pl", "Polski"),
            new LanguageItem("nl", "Nederlands"),
            new LanguageItem("tr", "Türkçe"),
            new LanguageItem("zh-CN", "中文 (简体)"),
            new LanguageItem("zh-TW", "中文 (繁體)"),
            new LanguageItem("ja", "日本語"),
            new LanguageItem("ko", "한국어"),
            new LanguageItem("cs", "Čeština"),
            new LanguageItem("sv", "Svenska"),
            new LanguageItem("ro", "Română"),
            new LanguageItem("vi", "Tiếng Việt"),
            new LanguageItem("id", "Bahasa Indonesia")
        };

        private static readonly Dictionary<string, Dictionary<string, string>> Tables =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

        private static string _currentCode = "en";

        public static event EventHandler LanguageChanged;

        static Loc()
        {
            LoadEmbeddedStrings();
            _currentCode = DetectSystemLanguage();
        }

        public static string CurrentCode
        {
            get { return _currentCode; }
        }

        public static List<LanguageItem> GetSupportedLanguages()
        {
            return new List<LanguageItem>(Supported);
        }

        public static string DetectSystemLanguage()
        {
            try
            {
                CultureInfo ui = CultureInfo.CurrentUICulture;
                string full = ui.Name ?? "";
                if (full.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
                {
                    if (full.IndexOf("TW", StringComparison.OrdinalIgnoreCase) >= 0
                        || full.IndexOf("HK", StringComparison.OrdinalIgnoreCase) >= 0
                        || full.IndexOf("MO", StringComparison.OrdinalIgnoreCase) >= 0
                        || full.IndexOf("Hant", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return "zh-TW";
                    }
                    return "zh-CN";
                }

                string two = ui.TwoLetterISOLanguageName ?? "";
                foreach (LanguageItem item in Supported)
                {
                    if (string.Equals(item.Code, full, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(item.Code, two, StringComparison.OrdinalIgnoreCase))
                    {
                        return item.Code;
                    }
                }
            }
            catch
            {
            }
            return "en";
        }

        public static void SetLanguage(string code)
        {
            string resolved = ResolveCode(code);
            bool changed = !string.Equals(_currentCode, resolved, StringComparison.OrdinalIgnoreCase);
            _currentCode = resolved;
            if (changed)
            {
                EventHandler h = LanguageChanged;
                if (h != null) h(null, EventArgs.Empty);
            }
        }

        private static string ResolveCode(string code)
        {
            if (string.IsNullOrWhiteSpace(code))
            {
                return DetectSystemLanguage();
            }
            string trimmed = code.Trim();
            foreach (LanguageItem item in Supported)
            {
                if (string.Equals(item.Code, trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    return item.Code;
                }
            }
            return "en";
        }

        public static string T(string key)
        {
            if (string.IsNullOrEmpty(key)) return "";
            Dictionary<string, string> table;
            string val;
            if (Tables.TryGetValue(_currentCode, out table) && table.TryGetValue(key, out val))
            {
                return val;
            }
            if (Tables.TryGetValue("en", out table) && table.TryGetValue(key, out val))
            {
                return val;
            }
            return key;
        }

        public static string Tf(string key, params object[] args)
        {
            string fmt = T(key);
            try
            {
                return string.Format(fmt, args);
            }
            catch
            {
                return fmt;
            }
        }

        public static List<string> AuditCompleteness()
        {
            List<string> missing = new List<string>();
            Dictionary<string, string> enTable;
            if (!Tables.TryGetValue("en", out enTable) || enTable.Count == 0)
            {
                missing.Add("en:<empty>");
                return missing;
            }

            foreach (LanguageItem lang in Supported)
            {
                Dictionary<string, string> t;
                if (!Tables.TryGetValue(lang.Code, out t))
                {
                    missing.Add(lang.Code + ":<missing section>");
                    continue;
                }
                foreach (string key in enTable.Keys)
                {
                    string v;
                    if (!t.TryGetValue(key, out v) || string.IsNullOrEmpty(v))
                    {
                        missing.Add(lang.Code + ":" + key);
                    }
                }
            }
            return missing;
        }

        private static void LoadEmbeddedStrings()
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("strings.txt"))
            {
                if (stream == null) return;
                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                {
                    Dictionary<string, string> current = null;
                    string raw;
                    while ((raw = reader.ReadLine()) != null)
                    {
                        string line = raw.Trim();
                        if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;

                        if (line.Length > 2 && line[0] == '[' && line[line.Length - 1] == ']')
                        {
                            string lang = line.Substring(1, line.Length - 2).Trim();
                            if (!Tables.TryGetValue(lang, out current))
                            {
                                current = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                                Tables[lang] = current;
                            }
                            continue;
                        }

                        if (current == null) continue;
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        string key = line.Substring(0, eq).Trim();
                        string val = line.Substring(eq + 1).Replace("\\n", Environment.NewLine);
                        current[key] = val;
                    }
                }
            }
        }
    }
}
