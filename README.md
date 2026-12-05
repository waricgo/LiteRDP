<div align="center">

# LiteRDP

**Ultra-lightweight, single-file portable Windows 10/11 (x64) native RDP client with Smart Sizing, Dark/Light themes, folder groups, live Ping status, borderless/mini/locked windows, 1-click screenshots, multi-monitor full screen, encrypted `.lrdpbak` vault backup, Hyper-V / VirtualBox / VMware auto-start, and 20 UI languages.**

🇬🇧 **English** | 🇷🇺 **[Русский (README.ru.md)](README.ru.md)**

[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![Platform: Windows 10/11 x64](https://img.shields.io/badge/Platform-Windows%2010%2F11%20x64-0078D6.svg)](#download--quick-start)
[![Release](https://img.shields.io/github/v/release/waricgo/LiteRDP)](https://github.com/waricgo/LiteRDP/releases/latest)

Created by **[waricgo](https://github.com/waricgo)**

</div>

---

## Screenshots

<p align="center">
  <img src="docs/screenshots/main-dark.png" alt="LiteRDP Dark Mode — Manager with Folder Groups & Live Ping" width="90%" />
</p>
<p align="center">
  <img src="docs/screenshots/settings-dark.png" alt="LiteRDP Dark Mode — Display & Window Settings" width="62%" />
</p>

---

## Why LiteRDP?

Heavy remote desktop managers consume hundreds of megabytes of RAM and slow down when juggling multiple VMs. **LiteRDP** strips away everything unnecessary while keeping the features power users actually rely on:

- **Single portable `.exe` (~1.25 MB):** Zero installation, zero external runtimes, instant launch, and ~25–45 MB RAM footprint.
- **Fixed VM Resolution + Smart Sizing:** Keep your VM locked at `1920×1080` (or any custom resolution) while stretching it cleanly across any window size or aspect ratio — even tiny `320×180` / `480×270` monitor tiles!
- **Independent VM Windows & Window Size Lock:** Each VM opens in its own clean, toolbar-free window. Lock window borders against accidental resizing with one click, and hide the manager to the system tray without closing running VMs.

---

## Key Features

- **Smart Sizing & Fixed Internal Resolution**
  - Sets `DesktopWidth × DesktopHeight` (default `1920×1080`) + `SmartSizing = true` directly on Windows' hardware-accelerated `mstscax.dll` (`MsRdpClient11NotSafeForScripting` with `10 → 9 → 8` fallback).
  - Never forces dynamic server-side resolution changes when dragging window borders.
- **Flexible Window Sizing, Mini Presets & Aspect Ratio Lock**
  - Supports client window sizes down to **`160×90`**, with built-in presets (`320×180`, `400×225`, `480×270`, `640×360`, `800×450`, `960×540`, `1280×720`, `1600×900`, `1920×1080`).
  - Automatic aspect-ratio calculator before launch (`Auto`, `16:9`, `16:10`, `4:3`, `21:9`, `Free`).
  - Right-click the VM window titlebar for instant actions: **Lock Window Size**, **Always on Top**, **Smart Sizing**, **Borderless Window**, **Window Opacity (100% / 85% / 70%)**, **Screenshot (Clipboard / PNG)**, **Quick Window Sizes**, **Fullscreen**, **Send Ctrl+Alt+Del**, **Host Hotkeys in Window**, and **Reconnect**.
  - **Multi-Monitor Full Screen (`UseMultimon`):** optional 1-checkbox support for spanning a full-screen RDP session across all connected monitors.
  - **Tile Open Windows** button in the manager arranges all active VM windows into a neat grid.
- **Dark / Light / System Theme, Folder Groups & Live Ping**
  - Switch between **System**, **Light**, and **Dark** themes on the fly (including native Windows 10/11 dark titlebars via `DwmSetWindowAttribute`).
  - Organize VMs into collapsible **Folder Groups**, filter by group, and launch every VM in a folder at once via **▶ Open Group**.
  - **Live Reachability & Ping:** non-blocking background TCP probe shows `● Online (X ms)` / `○ Offline` right in the VM list.
- **Encrypted Vault Backup (`.lrdpbak`) & On-Demand Update Check**
  - Export or import all VM profiles and passwords in a single password-protected `.lrdpbak` file (PBKDF2 100k + AES-256-CBC + HMAC-SHA256) for instant migration to another PC.
  - **Updates** button checks GitHub Releases strictly when clicked (zero background network calls).
- **System Tray, Per-VM Start/Taskbar Pinning & Standalone `.lrdp` Quick-Launch Files**
  - Closing the manager while VMs are open minimizes it to the system tray; VMs keep running independently.
  - **Per-VM `[ Start ]` & `[ Taskbar ]` buttons** right on every row of the VM list create native `.lnk` shortcuts with a unique per-VM Windows `AppUserModelID`, so each VM appears in Windows Start Menu & Search and can be pinned to the Taskbar with its own independent icon (running VM windows also support native right-click → *Pin to taskbar*).
  - Export any VM to a standalone `.lrdp` file (automatically associated per-user in `HKCU` with no admin rights required). Double-clicking a `.lrdp` file launches **only that VM window immediately**, saving window size/position back to the file.
  - Import standard `.rdp` and `.lrdp` files via dialog or Drag & Drop.
- **Flexible Device & Resource Redirection**
  - Shared clipboard (text, images, and file copy/paste).
  - Audio output redirection + quality selector (`Dynamic`, `Medium`, `High`) and **microphone capture**.
  - Per-drive-letter disk redirection (`None` / `All` / `Selected`) + **hot-plug USB flash drives** during an active session (`WM_DEVICECHANGE` → `NotifyRedirectDeviceChange`).
  - Printers, COM/LPT ports, smart cards, webcams (`CameraRedirConfigCollection`), and PnP/USB devices (`DeviceCollection`).
- **Multi-Hypervisor Auto-Start & Auto-IP Detection**
  - **Hyper-V:** checks VM state via WMI `root\virtualization\v2`, starts Off/Saved/Paused VMs automatically, waits for RDP port readiness, and auto-detects IPv4. Includes a 1-click **No-UAC Rights** button to add your account to `Hyper-V Administrators` (`S-1-5-32-578`).
  - **Oracle VirtualBox:** background launch (`VBoxManage startvm --type headless`) and IPv4 lookup via Guest Additions (no admin rights required).
  - **VMware Workstation / Player:** background launch (`vmrun start ... nogui`) and IPv4 lookup via VMware Tools.
- **Host Hotkeys, Background Scroll & Keyboard Language Switching**
  - Default `KeyboardHookMode = 2` lets host global hotkeys and gaming-mouse macros (such as `Alt+S` screenshot shortcuts) work on your host PC in windowed mode, while `AcceleratorPassthrough = 1` and `WM_INPUTLANGCHANGE` forwarding keep `Alt+Shift`, `Ctrl+Shift`, and `Win+Space` language switching working cleanly.
  - **Inactive-window mouse wheel scrolling:** hover over an unfocused VM window and scroll (`WM_MOUSEWHEEL` / `WM_MOUSEHWHEEL` + `allowBackgroundInput`) without switching focus from your active host app.
- **20 Built-In UI Languages (Live Switching)**
  - Auto-detects your Windows UI language on first launch and lets you switch languages on the fly without restarting (updates manager, tray menu, open VM windows, Win32 titlebar menu, and dialogs immediately): `English`, `Русский`, `Українська`, `Deutsch`, `Français`, `Español`, `Português`, `Italiano`, `Polski`, `Nederlands`, `Türkçe`, `中文 (简体)`, `中文 (繁體)`, `日本語`, `한국어`, `Čeština`, `Svenska`, `Română`, `Tiếng Việt`, `Bahasa Indonesia`.

---

## Tech Stack

- **Language & Runtime:** C# 5 on .NET Framework 4.x (compiled with the built-in Windows 64-bit `csc.exe /platform:x64`).
- **UI Framework:** Windows Forms with `PerMonitorV2` High-DPI awareness.
- **RDP Engine:** Native COM ActiveX `C:\Windows\System32\mstscax.dll` (`MSTSCLib.dll` generated via `TypeLibConverter` and embedded inside `LiteRDP.exe`).
- **Security:** Windows DPAPI (`ProtectedData`, `DataProtectionScope.CurrentUser`) for local profiles; optional portable AES-256 export for `.lrdp` files.

---

## Download & Quick Start

1. Download **`LiteRDP.exe`** from **[GitHub Releases](https://github.com/waricgo/LiteRDP/releases/latest)**.
2. Put `LiteRDP.exe` in any folder (no installer needed) and run it.
3. Click **`+ Add`**, enter VM name, IP/host (or select your hypervisor + VM name for auto-start & auto-IP), username, and password.
4. On the **Display & Window** tab, choose the fixed internal VM resolution (`1920×1080`), your preferred window size & aspect ratio, and optionally check **Lock window size**.
5. On the **Devices & Resources** tab, enable clipboard, sound, microphone, drives, hot-plug flash drives, printers, cameras, or USB devices.
6. Double-click the VM to connect, or save it as a `.lrdp` file for instant 1-click launch from your Desktop.

### CLI Flags
- `LiteRDP.exe "C:\path\to\vm.lrdp"` — open and connect directly to a `.lrdp` (or `.rdp`) file without showing the manager window.
- `LiteRDP.exe --connect "<ProfileNameOrId>"` — launch a saved profile directly from a shortcut.
- `LiteRDP.exe --selftest [reportPath]` — run the built-in automated diagnostics suite.

---

## Build from Source

No Visual Studio or .NET SDK installation is needed — Windows 10/11 x64 already includes everything required:

```powershell
git clone https://github.com/waricgo/LiteRDP.git
cd LiteRDP
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

The standalone binary is produced at `new\LiteRDP.exe`.

---

## License & Security

- Licensed under the [MIT License](LICENSE).
- Read [SECURITY.md](SECURITY.md) for privacy, DPAPI credential storage, and portable `.lrdp` details.
- Contributions welcome — see [CONTRIBUTING.md](CONTRIBUTING.md).
