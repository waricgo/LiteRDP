using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using LiteRDP.Models;

namespace LiteRDP.Services
{
    /// <summary>
    /// Загружает и сохраняет профили в connections.json с шифрованием паролей через Windows DPAPI.
    /// </summary>
    public sealed class StorageService
    {
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("LiteRDP-DPAPI-v1-Salt-2026");
        private static readonly byte[] PortableSalt = Encoding.UTF8.GetBytes("LiteRDP-Portable-Salt-v1-2026");
        private const string PortablePrefix = "PORTABLE:";
        private const string DpapiPrefix = "DPAPI:";
        private readonly string _configPath;

        public string ConfigPath
        {
            get { return _configPath; }
        }

        public StorageService()
            : this(ResolveDefaultConfigPath())
        {
        }

        public StorageService(string customConfigPath)
        {
            _configPath = customConfigPath;
        }

        private static string ResolveDefaultConfigPath()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string portablePath = Path.Combine(baseDir, "connections.json");
            try
            {
                if (File.Exists(portablePath))
                {
                    using (FileStream fs = new FileStream(portablePath, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
                    {
                        return portablePath;
                    }
                }
                string probe = Path.Combine(baseDir, ".literdp_write_test.tmp");
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                return portablePath;
            }
            catch
            {
                string appData = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "LiteRDP");
                Directory.CreateDirectory(appData);
                return Path.Combine(appData, "connections.json");
            }
        }

        public AppConfig Load()
        {
            if (!File.Exists(_configPath))
            {
                return new AppConfig();
            }

            try
            {
                byte[] bytes = File.ReadAllBytes(_configPath);
                if (bytes.Length == 0)
                {
                    return new AppConfig();
                }

                DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(AppConfig));
                using (MemoryStream ms = new MemoryStream(bytes))
                {
                    AppConfig cfg = serializer.ReadObject(ms) as AppConfig;
                    if (cfg == null)
                    {
                        return new AppConfig();
                    }
                    if (cfg.Profiles == null)
                    {
                        cfg.Profiles = new List<VmProfile>();
                    }
                    foreach (VmProfile profile in cfg.Profiles)
                    {
                        profile.Normalize();
                    }
                    return cfg;
                }
            }
            catch
            {
                return new AppConfig();
            }
        }

        public void Save(AppConfig config)
        {
            if (config == null) throw new ArgumentNullException("config");
            if (config.Profiles == null) config.Profiles = new List<VmProfile>();
            foreach (VmProfile profile in config.Profiles)
            {
                profile.Normalize();
            }

            string dir = Path.GetDirectoryName(_configPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(AppConfig));
            string tmpPath = _configPath + ".tmp";
            using (MemoryStream ms = new MemoryStream())
            using (XmlDictionaryWriter writer = JsonReaderWriterFactory.CreateJsonWriter(ms, Encoding.UTF8, true, true, "  "))
            {
                serializer.WriteObject(writer, config);
                writer.Flush();
                File.WriteAllBytes(tmpPath, ms.ToArray());
            }

            if (File.Exists(_configPath))
            {
                File.Replace(tmpPath, _configPath, null);
            }
            else
            {
                File.Move(tmpPath, _configPath);
            }
        }

        public static bool IsPortablePassword(string encrypted)
        {
            return encrypted != null && encrypted.StartsWith(PortablePrefix, StringComparison.Ordinal);
        }

        public static string EncryptPassword(string plainText)
        {
            if (string.IsNullOrEmpty(plainText))
            {
                return "";
            }
            byte[] plainBytes = Encoding.UTF8.GetBytes(plainText);
            byte[] encrypted = ProtectedData.Protect(plainBytes, Entropy, DataProtectionScope.CurrentUser);
            return Convert.ToBase64String(encrypted);
        }

        public static string EncryptPasswordPortable(string plainText)
        {
            if (string.IsNullOrEmpty(plainText))
            {
                return "";
            }

            byte[] plainBytes = Encoding.UTF8.GetBytes(plainText);
            using (Rfc2898DeriveBytes kdf = new Rfc2898DeriveBytes("LiteRDP-Portable-Key-v1", PortableSalt, 10000))
            using (AesManaged aes = new AesManaged())
            {
                aes.KeySize = 256;
                aes.BlockSize = 128;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                aes.Key = kdf.GetBytes(32);

                byte[] iv = new byte[16];
                using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider())
                {
                    rng.GetBytes(iv);
                }
                aes.IV = iv;

                using (MemoryStream ms = new MemoryStream())
                {
                    ms.Write(iv, 0, iv.Length);
                    using (CryptoStream cs = new CryptoStream(ms, aes.CreateEncryptor(), CryptoStreamMode.Write))
                    {
                        cs.Write(plainBytes, 0, plainBytes.Length);
                        cs.FlushFinalBlock();
                    }
                    return PortablePrefix + Convert.ToBase64String(ms.ToArray());
                }
            }
        }

        public static string DecryptPassword(string encryptedText)
        {
            if (string.IsNullOrEmpty(encryptedText))
            {
                return "";
            }
            try
            {
                if (encryptedText.StartsWith(PortablePrefix, StringComparison.Ordinal))
                {
                    byte[] payload = Convert.FromBase64String(encryptedText.Substring(PortablePrefix.Length));
                    if (payload.Length <= 16) return "";

                    byte[] iv = new byte[16];
                    Buffer.BlockCopy(payload, 0, iv, 0, 16);

                    using (Rfc2898DeriveBytes kdf = new Rfc2898DeriveBytes("LiteRDP-Portable-Key-v1", PortableSalt, 10000))
                    using (AesManaged aes = new AesManaged())
                    {
                        aes.KeySize = 256;
                        aes.BlockSize = 128;
                        aes.Mode = CipherMode.CBC;
                        aes.Padding = PaddingMode.PKCS7;
                        aes.Key = kdf.GetBytes(32);
                        aes.IV = iv;

                        using (MemoryStream ms = new MemoryStream())
                        using (CryptoStream cs = new CryptoStream(ms, aes.CreateDecryptor(), CryptoStreamMode.Write))
                        {
                            cs.Write(payload, 16, payload.Length - 16);
                            cs.FlushFinalBlock();
                            return Encoding.UTF8.GetString(ms.ToArray());
                        }
                    }
                }

                string rawBase64 = encryptedText.StartsWith(DpapiPrefix, StringComparison.Ordinal)
                    ? encryptedText.Substring(DpapiPrefix.Length)
                    : encryptedText;
                byte[] encrypted = Convert.FromBase64String(rawBase64);
                byte[] plainBytes = ProtectedData.Unprotect(encrypted, Entropy, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(plainBytes);
            }
            catch
            {
                return "";
            }
        }

        /// <summary>
        /// Сохраняет профиль одной ВМ в отдельный файл быстрого запуска .lrdp.
        /// </summary>
        public static void SaveLrdpFile(string path, VmProfile profile, bool portablePassword)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentNullException("path");
            if (profile == null) throw new ArgumentNullException("profile");

            VmProfile copy = profile.CloneForExport();
            copy.Normalize();
            string plain = DecryptPassword(profile.EncryptedPassword);
            copy.EncryptedPassword = string.IsNullOrEmpty(plain)
                ? ""
                : (portablePassword ? EncryptPasswordPortable(plain) : EncryptPassword(plain));

            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(VmProfile));
            string tmpPath = path + ".tmp";
            using (MemoryStream ms = new MemoryStream())
            using (XmlDictionaryWriter writer = JsonReaderWriterFactory.CreateJsonWriter(ms, Encoding.UTF8, true, true, "  "))
            {
                serializer.WriteObject(writer, copy);
                writer.Flush();
                File.WriteAllBytes(tmpPath, ms.ToArray());
            }

            if (File.Exists(path))
            {
                File.Replace(tmpPath, path, null);
            }
            else
            {
                File.Move(tmpPath, path);
            }
        }

        /// <summary>
        /// Загружает профиль одной ВМ из отдельного файла .lrdp.
        /// </summary>
        public static VmProfile LoadLrdpFile(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(VmProfile));
            using (MemoryStream ms = new MemoryStream(bytes))
            {
                VmProfile profile = serializer.ReadObject(ms) as VmProfile;
                if (profile == null)
                {
                    throw new InvalidDataException("Файл не содержит корректный профиль LiteRDP.");
                }
                profile.Normalize();
                return profile;
            }
        }

        /// <summary>
        /// Импортирует параметры стандартного .rdp файла в профиль LiteRDP.
        /// </summary>
        public static VmProfile ImportRdpFile(string path)
        {
            VmProfile p = new VmProfile();
            p.Name = Path.GetFileNameWithoutExtension(path);

            string[] lines = File.ReadAllLines(path);
            foreach (string rawLine in lines)
            {
                string line = rawLine.Trim();
                if (string.IsNullOrEmpty(line)) continue;

                int firstColon = line.IndexOf(':');
                if (firstColon <= 0) continue;
                int secondColon = line.IndexOf(':', firstColon + 1);
                if (secondColon <= firstColon) continue;

                string key = line.Substring(0, firstColon).Trim().ToLowerInvariant();
                string value = line.Substring(secondColon + 1).Trim();

                switch (key)
                {
                    case "full address":
                        ParseHostAndPort(value, p);
                        break;
                    case "server port":
                        int port;
                        if (int.TryParse(value, out port) && port > 0 && port <= 65535)
                            p.Port = port;
                        break;
                    case "username":
                        p.Username = value;
                        break;
                    case "domain":
                        p.Domain = value;
                        break;
                    case "desktopwidth":
                        int rw;
                        if (int.TryParse(value, out rw) && rw >= 640)
                            p.RemoteWidth = rw;
                        break;
                    case "desktopheight":
                        int rh;
                        if (int.TryParse(value, out rh) && rh >= 480)
                            p.RemoteHeight = rh;
                        break;
                    case "smart sizing":
                        p.SmartSizing = value != "0";
                        break;
                    case "redirectclipboard":
                        p.RedirectClipboard = value != "0";
                        break;
                    case "audiomode":
                        int am;
                        if (int.TryParse(value, out am) && am >= 0 && am <= 2)
                            p.AudioMode = am;
                        break;
                    case "audiocapturemode":
                        p.RedirectMicrophone = value == "1";
                        break;
                    case "redirectprinters":
                        p.RedirectPrinters = value == "1";
                        break;
                    case "redirectcomports":
                        p.RedirectPorts = value == "1";
                        break;
                    case "redirectsmartcards":
                        p.RedirectSmartCards = value == "1";
                        break;
                    case "drivestoredirect":
                        ParseDrivesRedirect(value, p);
                        break;
                }
            }

            if (string.IsNullOrWhiteSpace(p.Name) && !string.IsNullOrWhiteSpace(p.Host))
            {
                p.Name = p.Host;
            }
            p.Normalize();
            return p;
        }

        private static void ParseHostAndPort(string address, VmProfile p)
        {
            if (string.IsNullOrWhiteSpace(address)) return;
            int lastColon = address.LastIndexOf(':');
            if (lastColon > 0 && address.IndexOf(']') < lastColon)
            {
                string portPart = address.Substring(lastColon + 1);
                int parsedPort;
                if (int.TryParse(portPart, out parsedPort) && parsedPort > 0 && parsedPort <= 65535)
                {
                    p.Host = address.Substring(0, lastColon).Trim();
                    p.Port = parsedPort;
                    return;
                }
            }
            p.Host = address.Trim();
        }

        private static void ParseDrivesRedirect(string value, VmProfile p)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                p.DriveMode = ResourceRedirectMode.None;
                return;
            }
            if (value == "*")
            {
                p.DriveMode = ResourceRedirectMode.All;
                return;
            }

            string[] tokens = value.Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            p.SelectedDrives.Clear();
            foreach (string token in tokens)
            {
                string t = token.Trim();
                if (t.Equals("DynamicDrives", StringComparison.OrdinalIgnoreCase))
                {
                    p.RedirectDynamicDrives = true;
                }
                else if (t.Length >= 1 && char.IsLetter(t[0]))
                {
                    string letter = char.ToUpperInvariant(t[0]) + ":";
                    if (!p.SelectedDrives.Contains(letter))
                    {
                        p.SelectedDrives.Add(letter);
                    }
                }
            }
            p.DriveMode = p.SelectedDrives.Count > 0 ? ResourceRedirectMode.Selected : ResourceRedirectMode.None;
        }
    }
}
