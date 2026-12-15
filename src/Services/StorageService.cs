using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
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
                    throw new InvalidDataException(Loc.T("err.invalid_lrdp"));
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

        [DataContract]
        private sealed class BackupPayload
        {
            [DataMember(Order = 1)]
            public int Version { get; set; }

            [DataMember(Order = 2)]
            public string ExportedUtc { get; set; }

            [DataMember(Order = 3)]
            public List<VmProfile> Profiles { get; set; }
        }

        [DataContract]
        private sealed class EncryptedBackupEnvelope
        {
            [DataMember(Order = 1)]
            public int Version { get; set; }

            [DataMember(Order = 2)]
            public string Salt { get; set; }

            [DataMember(Order = 3)]
            public string Iv { get; set; }

            [DataMember(Order = 4)]
            public string Hmac { get; set; }

            [DataMember(Order = 5)]
            public string Data { get; set; }
        }

        /// <summary>
        /// Экспортирует все профили ВМ (включая пароли) в один файл .lrdpbak,
        /// защищённый мастер-паролем (PBKDF2 100k + AES-256-CBC + HMAC-SHA256).
        /// </summary>
        public static void ExportEncryptedBackup(string filePath, AppConfig config, string masterPassword)
        {
            if (string.IsNullOrWhiteSpace(filePath)) throw new ArgumentNullException("filePath");
            if (config == null) throw new ArgumentNullException("config");
            if (string.IsNullOrEmpty(masterPassword)) throw new ArgumentException(Loc.T("bak.err_empty"));

            BackupPayload payload = new BackupPayload
            {
                Version = 1,
                ExportedUtc = DateTime.UtcNow.ToString("o"),
                Profiles = new List<VmProfile>()
            };

            if (config.Profiles != null)
            {
                foreach (VmProfile p in config.Profiles)
                {
                    if (p == null) continue;
                    VmProfile copy = p.CloneForExport();
                    copy.Normalize();
                    // Внутри зашифрованного контейнера храним открытый пароль, чтобы на новом ПК перешифровать через DPAPI.
                    copy.EncryptedPassword = DecryptPassword(p.EncryptedPassword);
                    payload.Profiles.Add(copy);
                }
            }

            byte[] plainJson;
            DataContractJsonSerializer payloadSer = new DataContractJsonSerializer(typeof(BackupPayload));
            using (MemoryStream ms = new MemoryStream())
            {
                payloadSer.WriteObject(ms, payload);
                plainJson = ms.ToArray();
            }

            byte[] salt = new byte[16];
            byte[] iv = new byte[16];
            using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider())
            {
                rng.GetBytes(salt);
                rng.GetBytes(iv);
            }

            byte[] encKey;
            byte[] macKey;
            DeriveBackupKeys(masterPassword, salt, out encKey, out macKey);

            byte[] cipherBytes;
            using (AesManaged aes = new AesManaged())
            {
                aes.KeySize = 256;
                aes.BlockSize = 128;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                aes.Key = encKey;
                aes.IV = iv;

                using (MemoryStream ms = new MemoryStream())
                using (CryptoStream cs = new CryptoStream(ms, aes.CreateEncryptor(), CryptoStreamMode.Write))
                {
                    cs.Write(plainJson, 0, plainJson.Length);
                    cs.FlushFinalBlock();
                    cipherBytes = ms.ToArray();
                }
            }

            byte[] hmac = ComputeBackupHmac(macKey, salt, iv, cipherBytes);
            EncryptedBackupEnvelope env = new EncryptedBackupEnvelope
            {
                Version = 1,
                Salt = Convert.ToBase64String(salt),
                Iv = Convert.ToBase64String(iv),
                Hmac = Convert.ToBase64String(hmac),
                Data = Convert.ToBase64String(cipherBytes)
            };

            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string tmpPath = filePath + ".tmp";
            try
            {
                DataContractJsonSerializer envSer = new DataContractJsonSerializer(typeof(EncryptedBackupEnvelope));
                using (MemoryStream ms = new MemoryStream())
                using (XmlDictionaryWriter writer = JsonReaderWriterFactory.CreateJsonWriter(ms, Encoding.UTF8, true, true, "  "))
                {
                    envSer.WriteObject(writer, env);
                    writer.Flush();
                    File.WriteAllBytes(tmpPath, ms.ToArray());
                }

                if (File.Exists(filePath))
                {
                    File.Replace(tmpPath, filePath, null);
                }
                else
                {
                    File.Move(tmpPath, filePath);
                }
            }
            catch
            {
                try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
                throw;
            }
        }

        /// <summary>
        /// Импортирует зашифрованный бэкап .lrdpbak, проверяя мастер-пароль через HMAC-SHA256,
        /// и перешифровывает пароли ВМ локальным Windows DPAPI.
        /// </summary>
        public static List<VmProfile> ImportEncryptedBackup(string filePath, string masterPassword)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                throw new FileNotFoundException(Loc.T("bak.err_not_found"), filePath);
            }
            if (string.IsNullOrEmpty(masterPassword))
            {
                throw new InvalidOperationException(Loc.T("bak.err_decrypt"));
            }

            byte[] raw = File.ReadAllBytes(filePath);
            EncryptedBackupEnvelope env;
            try
            {
                DataContractJsonSerializer envSer = new DataContractJsonSerializer(typeof(EncryptedBackupEnvelope));
                using (MemoryStream ms = new MemoryStream(raw))
                {
                    env = envSer.ReadObject(ms) as EncryptedBackupEnvelope;
                }
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(Loc.T("bak.err_decrypt"), ex);
            }
            if (env == null || string.IsNullOrEmpty(env.Salt) || string.IsNullOrEmpty(env.Iv)
                || string.IsNullOrEmpty(env.Hmac) || string.IsNullOrEmpty(env.Data))
            {
                throw new InvalidOperationException(Loc.T("bak.err_decrypt"));
            }

            byte[] salt;
            byte[] iv;
            byte[] expectedHmac;
            byte[] cipherBytes;
            try
            {
                salt = Convert.FromBase64String(env.Salt);
                iv = Convert.FromBase64String(env.Iv);
                expectedHmac = Convert.FromBase64String(env.Hmac);
                cipherBytes = Convert.FromBase64String(env.Data);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(Loc.T("bak.err_decrypt"), ex);
            }

            if (salt.Length != 16 || iv.Length != 16 || expectedHmac.Length != 32 || cipherBytes.Length == 0)
            {
                throw new InvalidOperationException(Loc.T("bak.err_decrypt"));
            }

            byte[] encKey;
            byte[] macKey;
            DeriveBackupKeys(masterPassword, salt, out encKey, out macKey);

            byte[] actualHmac = ComputeBackupHmac(macKey, salt, iv, cipherBytes);
            if (!FixedTimeEquals(expectedHmac, actualHmac))
            {
                throw new InvalidOperationException(Loc.T("bak.err_decrypt"));
            }

            byte[] plainJson;
            try
            {
                using (AesManaged aes = new AesManaged())
                {
                    aes.KeySize = 256;
                    aes.BlockSize = 128;
                    aes.Mode = CipherMode.CBC;
                    aes.Padding = PaddingMode.PKCS7;
                    aes.Key = encKey;
                    aes.IV = iv;

                    using (MemoryStream ms = new MemoryStream())
                    using (CryptoStream cs = new CryptoStream(ms, aes.CreateDecryptor(), CryptoStreamMode.Write))
                    {
                        cs.Write(cipherBytes, 0, cipherBytes.Length);
                        cs.FlushFinalBlock();
                        plainJson = ms.ToArray();
                    }
                }
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(Loc.T("bak.err_decrypt"), ex);
            }

            BackupPayload payload;
            try
            {
                DataContractJsonSerializer payloadSer = new DataContractJsonSerializer(typeof(BackupPayload));
                using (MemoryStream ms = new MemoryStream(plainJson))
                {
                    payload = payloadSer.ReadObject(ms) as BackupPayload;
                }
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(Loc.T("bak.err_decrypt"), ex);
            }
            if (payload == null)
            {
                throw new InvalidOperationException(Loc.T("bak.err_decrypt"));
            }

            List<VmProfile> result = new List<VmProfile>();
            if (payload != null && payload.Profiles != null)
            {
                foreach (VmProfile p in payload.Profiles)
                {
                    if (p == null) continue;
                    string plainPass = p.EncryptedPassword ?? "";
                    p.EncryptedPassword = string.IsNullOrEmpty(plainPass) ? "" : EncryptPassword(plainPass);
                    p.Normalize();
                    result.Add(p);
                }
            }
            return result;
        }

        private static void DeriveBackupKeys(string password, byte[] salt, out byte[] encKey, out byte[] macKey)
        {
            using (Rfc2898DeriveBytes kdf = new Rfc2898DeriveBytes(password, salt, 100000))
            {
                byte[] all = kdf.GetBytes(64);
                encKey = new byte[32];
                macKey = new byte[32];
                Buffer.BlockCopy(all, 0, encKey, 0, 32);
                Buffer.BlockCopy(all, 32, macKey, 0, 32);
            }
        }

        private static byte[] ComputeBackupHmac(byte[] macKey, byte[] salt, byte[] iv, byte[] cipher)
        {
            using (HMACSHA256 hmac = new HMACSHA256(macKey))
            {
                byte[] combined = new byte[salt.Length + iv.Length + cipher.Length];
                Buffer.BlockCopy(salt, 0, combined, 0, salt.Length);
                Buffer.BlockCopy(iv, 0, combined, salt.Length, iv.Length);
                Buffer.BlockCopy(cipher, 0, combined, salt.Length + iv.Length, cipher.Length);
                return hmac.ComputeHash(combined);
            }
        }

        private static bool FixedTimeEquals(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++)
            {
                diff |= a[i] ^ b[i];
            }
            return diff == 0;
        }
    }
}
