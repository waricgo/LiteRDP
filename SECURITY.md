# Security & Privacy Policy / Политика безопасности и приватности

## English

### Privacy & Telemetry
- **100% local execution:** LiteRDP does not collect telemetry, analytics, crash reports, or usage metrics.
- **No external network connections:** The application only opens network connections to the RDP hosts you explicitly configure (and local WMI / hypervisor CLI tools when hypervisor integration is enabled).

### Credential Storage
- **Local profiles (`connections.json` & local `.lrdp` files):** Passwords are encrypted using the native **Windows DPAPI** (`System.Security.Cryptography.ProtectedData`, `DataProtectionScope.CurrentUser`). Only your Windows user account on that specific machine can decrypt them.
- **Portable `.lrdp` files (`PORTABLE:` prefix):** When you explicitly export a profile using the *Portable* filter so it can be moved to another PC, LiteRDP encrypts the password with AES-256 and a random 16-byte IV using a key derived from an open-source constant in `StorageService.cs`. Because LiteRDP is open source, **portable `.lrdp` files protect only against casual plaintext viewing, not determined offline decryption**. Never publish `.lrdp` files containing real passwords or share them in untrusted public places.

### Permissions & Hyper-V Elevation
- `LiteRDP.exe` intentionally runs **without administrator privileges** so host global hotkeys (e.g., `Alt+S`, mouse macros) and Explorer Drag & Drop continue to work normally.
- For Hyper-V VM auto-start and IP lookup, LiteRDP either uses standard membership in the built-in `Hyper-V Administrators` group (`S-1-5-32-578`) or prompts via Windows UAC when necessary.

### Reporting a Vulnerability
If you discover a security issue, please report it via [GitHub Security Advisories](https://github.com/waricgo/LiteRDP/security/advisories) or open an issue on [waricgo/LiteRDP](https://github.com/waricgo/LiteRDP/issues) (without posting any real credentials).

---

## Русский

### Приватность и телеметрия
- **Полностью локальная работа:** LiteRDP не собирает телеметрию, аналитику, статистику использования или отчёты о сбоях.
- **Никаких лишних сетевых запросов:** программа подключается только к тем RDP-адресам, которые вы указали сами.

### Хранение паролей
- **Локальный `connections.json` и обычные `.lrdp` файлы:** пароли шифруются встроенным криптопровайдером **Windows DPAPI** (`ProtectedData`, `DataProtectionScope.CurrentUser`) с привязкой к вашей учётной записи Windows на конкретном ПК.
- **Переносные `.lrdp` файлы (префикс `PORTABLE:`):** при выборе формата *«Переносной файл — для другого ПК»* пароль шифруется алгоритмом AES-256 со случайным 16-байтным IV и ключом из открытого кода `StorageService.cs`. Поскольку исходный код открыт, **переносной `.lrdp` защищает только от случайного прочтения текста, но не от расшифровки при наличии самого файла и исходников**. Не выкладывайте `.lrdp` файлы с реальными паролями в открытый доступ.

### Права доступа и Hyper-V
- `LiteRDP.exe` намеренно запускается **без прав администратора**, чтобы на основном ПК продолжали работать глобальные горячие клавиши (например `Alt+S`, макросы мыши) и перетаскивание файлов.
- Для автозапуска ВМ Hyper-V и получения их IP используется либо стандартная группа Windows *«Администраторы Hyper-V»* (`S-1-5-32-578`), либо разовый системный запрос UAC.

### Сообщить об уязвимости
Если вы нашли проблему безопасности, пожалуйста, сообщите о ней через [GitHub Security Advisories](https://github.com/waricgo/LiteRDP/security/advisories) или [Issues](https://github.com/waricgo/LiteRDP/issues) (не прикладывайте реальные пароли и `connections.json`).
