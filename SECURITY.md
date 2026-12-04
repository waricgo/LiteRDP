# Security & Privacy Policy / Политика безопасности и приватности

## English

### Privacy & Telemetry
- **100% local execution:** LiteRDP does not collect telemetry, analytics, crash reports, or usage metrics.
- **No background network connections:** The application only opens network connections to the RDP hosts you explicitly configure (including optional TCP reachability checks to those hosts), local WMI / hypervisor CLI tools when enabled, and `api.github.com` **only** when you explicitly click the **Updates** button.

### Credential Storage
- **Local profiles (`connections.json` & local `.lrdp` files):** Passwords are encrypted using the native **Windows DPAPI** (`System.Security.Cryptography.ProtectedData`, `DataProtectionScope.CurrentUser`). Only your Windows user account on that specific machine can decrypt them.
- **Encrypted Vault Backups (`.lrdpbak`):** Protected with your chosen master password using **PBKDF2-SHA1 (100,000 iterations)**, **AES-256-CBC** with a random 16-byte salt & IV, and **HMAC-SHA256** integrity verification. On import, credentials are immediately re-encrypted with local Windows DPAPI.
- **Portable `.lrdp` files (`PORTABLE:` prefix):** When you explicitly export a profile using the *Portable* filter so it can be moved to another PC, LiteRDP encrypts the password with AES-256 and a random 16-byte IV using a key derived from an open-source constant in `StorageService.cs`. Because LiteRDP is open source, **portable `.lrdp` files protect only against casual plaintext viewing, not determined offline decryption**. Never publish `.lrdp` files containing real passwords or share them in untrusted public places.

### Permissions & Hyper-V Elevation
- `LiteRDP.exe` intentionally runs **without administrator privileges** so host global hotkeys (e.g., `Alt+S`, mouse macros) and Explorer Drag & Drop continue to work normally.
- For Hyper-V VM auto-start and IP lookup, LiteRDP either uses standard membership in the built-in `Hyper-V Administrators` group (`S-1-5-32-578`) or prompts via Windows UAC when necessary.

### Antivirus / VirusTotal False Positives
- Because `LiteRDP.exe` is an unsigned open-source single-file `.NET` executable that loads its embedded `MSTSCLib.dll` COM interop wrapper (`mstscax.dll`), encrypts credentials with Windows DPAPI, and registers `.lrdp` in `HKCU`, 1–4 aggressive heuristic or ML engines on VirusTotal may occasionally report false positives.
- All source code is open and compiles cleanly in seconds with zero external dependencies using Windows' built-in `csc.exe`: run `powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1` if you prefer to build `LiteRDP.exe` locally from source.

### Reporting a Vulnerability
If you discover a security issue, please report it via [GitHub Security Advisories](https://github.com/waricgo/LiteRDP/security/advisories) or open an issue on [waricgo/LiteRDP](https://github.com/waricgo/LiteRDP/issues) (without posting any real credentials).

---

## Русский

### Приватность и телеметрия
- **Полностью локальная работа:** LiteRDP не собирает телеметрию, аналитику, статистику использования или отчёты о сбоях.
- **Никаких фоновых сетевых запросов:** программа подключается только к указанным вами RDP-адресам (включая проверку доступности их порта), локальным инструментам гипервизора и обращается к `api.github.com` **исключительно** при явном нажатии кнопки **«Обновления»**.

### Хранение паролей
- **Локальный `connections.json` и обычные `.lrdp` файлы:** пароли шифруются встроенным криптопровайдером **Windows DPAPI** (`ProtectedData`, `DataProtectionScope.CurrentUser`) с привязкой к вашей учётной записи Windows на конкретном ПК.
- **Зашифрованный бэкап (`.lrdpbak`):** защищается заданным вами мастер-паролем по схеме **PBKDF2-SHA1 (100 000 итераций)** + **AES-256-CBC** (случайные соль и IV 16 байт) + **HMAC-SHA256** для проверки целостности. При импорте на другом ПК пароли сразу перешифровываются локальным Windows DPAPI.
- **Переносные `.lrdp` файлы (префикс `PORTABLE:`):** при выборе формата *«Переносной файл — для другого ПК»* пароль шифруется алгоритмом AES-256 со случайным 16-байтным IV и ключом из открытого кода `StorageService.cs`. Поскольку исходный код открыт, **переносной `.lrdp` защищает только от случайного прочтения текста, но не от расшифровки при наличии самого файла и исходников**. Не выкладывайте `.lrdp` файлы с реальными паролями в открытый доступ.

### Права доступа и Hyper-V
- `LiteRDP.exe` намеренно запускается **без прав администратора**, чтобы на основном ПК продолжали работать глобальные горячие клавиши (например `Alt+S`, макросы мыши) и перетаскивание файлов.
- Для автозапуска ВМ Hyper-V и получения их IP используется либо стандартная группа Windows *«Администраторы Hyper-V»* (`S-1-5-32-578`), либо разовый системный запрос UAC.

### Ложные срабатывания антивирусов / VirusTotal
- Поскольку `LiteRDP.exe` — неподписанный платным сертификатом открытый однофайловый `.NET`-бинарник со встроенной COM-обёрткой `MSTSCLib.dll` (`mstscax.dll`), шифрованием паролей через Windows DPAPI и регистрацией `.lrdp` в `HKCU`, 1–4 агрессивных эвристических или ML-движка на VirusTotal могут выдавать ложные срабатывания.
- Весь исходный код открыт и собирается за несколько секунд встроенным компилятором Windows (`csc.exe`) без сторонних зависимостей: при желании вы всегда можете проверить код и собрать `LiteRDP.exe` самостоятельно командой `powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1`.

### Сообщить об уязвимости
Если вы нашли проблему безопасности, пожалуйста, сообщите о ней через [GitHub Security Advisories](https://github.com/waricgo/LiteRDP/security/advisories) или [Issues](https://github.com/waricgo/LiteRDP/issues) (не прикладывайте реальные пароли и `connections.json`).
