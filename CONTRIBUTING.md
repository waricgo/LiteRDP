# Contributing to LiteRDP / Участие в разработке

## English

Thank you for your interest in **LiteRDP**!

### Prerequisites
- Windows 10 or Windows 11 (64-bit).
- **Zero external SDKs required:** `build.ps1` uses the built-in .NET Framework 4.x 64-bit compiler (`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`) and generates `MSTSCLib.dll` directly from `C:\Windows\System32\mstscax.dll`.

### Build & Self-Test
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
.\new\LiteRDP.exe --selftest "$env:TEMP\literdp_selftest.txt"
Get-Content "$env:TEMP\literdp_selftest.txt"
```

### Code Guidelines
- Keep C# syntax compatible with **C# 5** (`/langversion:5` in `build.ps1`) so the project continues to compile out of the box on any clean Windows 10/11 system without installing Visual Studio or .NET SDKs.
- Keep external dependencies at zero.
- Never commit `connections.json`, `.lrdp`, `.rdp`, or compiled binaries.

---

## Русский

Спасибо за интерес к **LiteRDP**!

### Что нужно для сборки
- Windows 10 или Windows 11 (64 бита).
- **Никаких сторонних SDK или Visual Studio не нужно:** `build.ps1` использует встроенный 64-битный компилятор Windows (`csc.exe`) и автоматически собирает COM-обёртку `MSTSCLib.dll` из системного `mstscax.dll`.

### Сборка и автопроверка
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
.\new\LiteRDP.exe --selftest "$env:TEMP\literdp_selftest.txt"
Get-Content "$env:TEMP\literdp_selftest.txt"
```

### Правила кода
- Сохраняйте совместимость со стандартом **C# 5** (`/langversion:5`), чтобы проект продолжал собираться на любой чистой Windows 10/11 без установки дополнительных инструментов.
- Не добавляйте внешние библиотеки и зависимости.
- Никогда не коммитьте `connections.json`, файлы `.lrdp`/`.rdp` и скомпилированные `.exe`.
