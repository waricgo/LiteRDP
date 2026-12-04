using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using LiteRDP.Services;

namespace LiteRDP.Models
{
    /// <summary>
    /// Способ перенаправления локальных ресурсов (дисков, USB-устройств, камер) в удалённую сессию.
    /// </summary>
    public enum ResourceRedirectMode
    {
        None = 0,
        All = 1,
        Selected = 2
    }

    /// <summary>
    /// Тип локального гипервизора для автозапуска ВМ и автоопределения IP.
    /// </summary>
    public enum HypervisorType
    {
        None = 0,
        HyperV = 1,
        VirtualBox = 2,
        VMware = 3
    }

    /// <summary>
    /// Профиль подключения к удалённой виртуальной машине с параметрами окна, экрана и устройств.
    /// </summary>
    [DataContract]
    public sealed class VmProfile
    {
        [DataMember(Order = 1)]
        public string Id { get; set; }

        [DataMember(Order = 2)]
        public string Name { get; set; }

        [DataMember(Order = 3)]
        public string Group { get; set; }

        [DataMember(Order = 4)]
        public string Host { get; set; }

        [DataMember(Order = 5)]
        public int Port { get; set; }

        [DataMember(Order = 6)]
        public string Username { get; set; }

        [DataMember(Order = 7)]
        public string Domain { get; set; }

        [DataMember(Order = 8)]
        public string EncryptedPassword { get; set; }

        // --- Экран внутри виртуалки (фиксированное разрешение + Умный автомасштаб) ---

        [DataMember(Order = 20)]
        public int RemoteWidth { get; set; }

        [DataMember(Order = 21)]
        public int RemoteHeight { get; set; }

        [DataMember(Order = 22)]
        public int ColorDepth { get; set; }

        [DataMember(Order = 23)]
        public bool SmartSizing { get; set; }

        [DataMember(Order = 24)]
        public bool UseMultimon { get; set; }

        // --- Локальное окно на мониторе ---

        [DataMember(Order = 30)]
        public int WindowWidth { get; set; }

        [DataMember(Order = 31)]
        public int WindowHeight { get; set; }

        [DataMember(Order = 32)]
        public int? LastWindowX { get; set; }

        [DataMember(Order = 33)]
        public int? LastWindowY { get; set; }

        [DataMember(Order = 34)]
        public bool RememberWindowBounds { get; set; }

        [DataMember(Order = 35)]
        public bool LockWindowSize { get; set; }

        [DataMember(Order = 36)]
        public bool TopMost { get; set; }

        [DataMember(Order = 37)]
        public string WindowAspectRatio { get; set; }

        [DataMember(Order = 38)]
        public bool Borderless { get; set; }

        [DataMember(Order = 39)]
        public int WindowOpacity { get; set; }

        // --- Гибкий проброс устройств и ресурсов ---

        [DataMember(Order = 40)]
        public bool RedirectClipboard { get; set; }

        /// <summary>0 = воспроизводить на этом ПК, 1 = оставить на виртуалке, 2 = отключить.</summary>
        [DataMember(Order = 41)]
        public int AudioMode { get; set; }

        /// <summary>0 = динамическое, 1 = среднее, 2 = высокое (без сжатия).</summary>
        [DataMember(Order = 42)]
        public int AudioQuality { get; set; }

        [DataMember(Order = 43)]
        public bool RedirectMicrophone { get; set; }

        [DataMember(Order = 44)]
        public ResourceRedirectMode DriveMode { get; set; }

        [DataMember(Order = 45)]
        public List<string> SelectedDrives { get; set; }

        [DataMember(Order = 46)]
        public bool RedirectDynamicDrives { get; set; }

        [DataMember(Order = 47)]
        public bool RedirectPrinters { get; set; }

        [DataMember(Order = 48)]
        public bool RedirectPorts { get; set; }

        [DataMember(Order = 49)]
        public bool RedirectSmartCards { get; set; }

        [DataMember(Order = 50)]
        public ResourceRedirectMode DeviceMode { get; set; }

        [DataMember(Order = 51)]
        public List<string> SelectedDeviceIds { get; set; }

        [DataMember(Order = 52)]
        public bool RedirectDynamicDevices { get; set; }

        [DataMember(Order = 53)]
        public ResourceRedirectMode CameraMode { get; set; }

        [DataMember(Order = 54)]
        public List<string> SelectedCameraIds { get; set; }

        // --- Ввод, сеть и производительность ---

        /// <summary>0 = на локальном ПК, 1 = в активном окне виртуалки, 2 = только в полном экране.</summary>
        [DataMember(Order = 60)]
        public int KeyboardHookMode { get; set; }

        [DataMember(Order = 61)]
        public bool AutoReconnect { get; set; }

        [DataMember(Order = 62)]
        public bool EnableWallpaper { get; set; }

        [DataMember(Order = 63)]
        public bool EnableFontSmoothing { get; set; }

        [DataMember(Order = 64)]
        public bool RedirectDirectX { get; set; }

        [DataMember(Order = 65)]
        public bool ConnectToAdminConsole { get; set; }

        [DataMember(Order = 66)]
        public bool AllowBackgroundScroll { get; set; }

        // --- Интеграция с Hyper-V ---

        [DataMember(Order = 70)]
        public bool HyperVAutoStart { get; set; }

        [DataMember(Order = 71)]
        public bool HyperVAutoDetectIp { get; set; }

        [DataMember(Order = 72)]
        public string HyperVVmName { get; set; }

        [DataMember(Order = 73)]
        public HypervisorType Hypervisor { get; set; }

        public VmProfile()
        {
            ApplyDefaults();
        }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            ApplyDefaults();
        }

        private void ApplyDefaults()
        {
            Id = Guid.NewGuid().ToString("N");
            Name = "";
            Group = "";
            Host = "";
            Port = 3389;
            Username = "";
            Domain = "";
            EncryptedPassword = "";

            RemoteWidth = 1920;
            RemoteHeight = 1080;
            ColorDepth = 32;
            SmartSizing = true;
            UseMultimon = false;

            WindowWidth = 1280;
            WindowHeight = 720;
            LastWindowX = null;
            LastWindowY = null;
            RememberWindowBounds = true;
            LockWindowSize = false;
            TopMost = false;
            WindowAspectRatio = "Auto";
            Borderless = false;
            WindowOpacity = 100;

            RedirectClipboard = true;
            AudioMode = 0;
            AudioQuality = 0;
            RedirectMicrophone = true;
            DriveMode = ResourceRedirectMode.None;
            SelectedDrives = new List<string>();
            RedirectDynamicDrives = true;
            RedirectPrinters = false;
            RedirectPorts = false;
            RedirectSmartCards = false;
            DeviceMode = ResourceRedirectMode.None;
            SelectedDeviceIds = new List<string>();
            RedirectDynamicDevices = false;
            CameraMode = ResourceRedirectMode.None;
            SelectedCameraIds = new List<string>();

            KeyboardHookMode = 2;
            AutoReconnect = true;
            EnableWallpaper = true;
            EnableFontSmoothing = true;
            RedirectDirectX = true;
            ConnectToAdminConsole = false;
            AllowBackgroundScroll = true;

            HyperVAutoStart = false;
            HyperVAutoDetectIp = false;
            HyperVVmName = "";
            Hypervisor = HypervisorType.None;
        }

        /// <summary>
        /// Нормализует поля после десериализации или импорта.
        /// </summary>
        public void Normalize()
        {
            if (string.IsNullOrEmpty(Id)) Id = Guid.NewGuid().ToString("N");
            if (Name == null) Name = "";
            if (Group == null) Group = "";
            if (Host == null) Host = "";
            if (Port <= 0 || Port > 65535) Port = 3389;
            if (Username == null) Username = "";
            if (Domain == null) Domain = "";
            if (EncryptedPassword == null) EncryptedPassword = "";
            if (HyperVVmName == null) HyperVVmName = "";

            if (RemoteWidth < 640) RemoteWidth = 1920;
            if (RemoteHeight < 480) RemoteHeight = 1080;
            if (ColorDepth != 15 && ColorDepth != 16 && ColorDepth != 24 && ColorDepth != 32) ColorDepth = 32;

            if (WindowWidth < 160) WindowWidth = 1280;
            if (WindowHeight < 90) WindowHeight = 720;
            if (string.IsNullOrWhiteSpace(WindowAspectRatio)) WindowAspectRatio = "Auto";
            if (WindowOpacity <= 0) WindowOpacity = 100;
            if (WindowOpacity < 30) WindowOpacity = 30;
            if (WindowOpacity > 100) WindowOpacity = 100;

            if (AudioMode < 0 || AudioMode > 2) AudioMode = 0;
            if (AudioQuality < 0 || AudioQuality > 2) AudioQuality = 0;
            if (KeyboardHookMode < 0 || KeyboardHookMode > 2) KeyboardHookMode = 2;

            if (SelectedDrives == null) SelectedDrives = new List<string>();
            if (SelectedDeviceIds == null) SelectedDeviceIds = new List<string>();
            if (SelectedCameraIds == null) SelectedCameraIds = new List<string>();

            if (Hypervisor == HypervisorType.None && (HyperVAutoStart || HyperVAutoDetectIp) && !string.IsNullOrWhiteSpace(HyperVVmName))
            {
                Hypervisor = HypervisorType.HyperV;
            }
        }

        public string GetHypervisorDisplayName()
        {
            switch (Hypervisor)
            {
                case HypervisorType.HyperV: return "Hyper-V";
                case HypervisorType.VirtualBox: return "VirtualBox";
                case HypervisorType.VMware: return "VMware";
                default: return "";
            }
        }

        /// <summary>
        /// Создаёт точную независимую копию профиля без изменения имени и координат (для экспорта в .lrdp).
        /// </summary>
        public VmProfile CloneForExport()
        {
            VmProfile copy = (VmProfile)MemberwiseClone();
            copy.SelectedDrives = SelectedDrives != null ? new List<string>(SelectedDrives) : new List<string>();
            copy.SelectedDeviceIds = SelectedDeviceIds != null ? new List<string>(SelectedDeviceIds) : new List<string>();
            copy.SelectedCameraIds = SelectedCameraIds != null ? new List<string>(SelectedCameraIds) : new List<string>();
            return copy;
        }

        /// <summary>
        /// Создаёт независимую копию профиля для быстрого клонирования настроек.
        /// </summary>
        public VmProfile CloneForDuplicate()
        {
            VmProfile copy = (VmProfile)MemberwiseClone();
            copy.Id = Guid.NewGuid().ToString("N");
            copy.Name = string.IsNullOrWhiteSpace(Name) ? "VM" + Loc.T("profile.copy_suffix") : Name + Loc.T("profile.copy_suffix");
            copy.SelectedDrives = SelectedDrives != null ? new List<string>(SelectedDrives) : new List<string>();
            copy.SelectedDeviceIds = SelectedDeviceIds != null ? new List<string>(SelectedDeviceIds) : new List<string>();
            copy.SelectedCameraIds = SelectedCameraIds != null ? new List<string>(SelectedCameraIds) : new List<string>();
            if (copy.LastWindowX.HasValue) copy.LastWindowX = copy.LastWindowX.Value + 30;
            if (copy.LastWindowY.HasValue) copy.LastWindowY = copy.LastWindowY.Value + 30;
            return copy;
        }

        /// <summary>
        /// Возвращает краткую сводку включённых ресурсов для отображения в списке.
        /// </summary>
        public string FormatResourcesSummary()
        {
            List<string> tags = new List<string>();
            if (RedirectClipboard) tags.Add(Loc.T("res.clipboard"));
            if (AudioMode == 0) tags.Add(Loc.T("res.audio"));
            if (RedirectMicrophone) tags.Add(Loc.T("res.mic"));
            if (DriveMode == ResourceRedirectMode.All)
            {
                tags.Add(Loc.T("res.all_drives"));
            }
            else if (DriveMode == ResourceRedirectMode.Selected && SelectedDrives != null && SelectedDrives.Count > 0)
            {
                tags.Add(Loc.T("res.drives") + string.Join("", SelectedDrives.ToArray()).Replace("\\", ""));
            }
            if (RedirectDynamicDrives) tags.Add(Loc.T("res.usb_drives"));
            if (RedirectPrinters) tags.Add(Loc.T("res.printers"));
            if (RedirectPorts) tags.Add("COM");
            if (RedirectSmartCards) tags.Add(Loc.T("res.smartcards"));
            if (DeviceMode != ResourceRedirectMode.None || RedirectDynamicDevices) tags.Add("USB/PnP");
            if (CameraMode != ResourceRedirectMode.None) tags.Add(Loc.T("res.camera"));
            if (UseMultimon) tags.Add(Loc.T("res.multimon"));
            if (Hypervisor != HypervisorType.None && (HyperVAutoStart || HyperVAutoDetectIp) && !string.IsNullOrWhiteSpace(HyperVVmName))
            {
                tags.Add(GetHypervisorDisplayName());
            }
            return tags.Count > 0 ? string.Join(", ", tags.ToArray()) : Loc.T("res.screen_only");
        }
    }

    /// <summary>
    /// Корневой объект конфигурации, сохраняемый в connections.json.
    /// </summary>
    [DataContract]
    public sealed class AppConfig
    {
        [DataMember(Order = 1)]
        public int Version { get; set; }

        [DataMember(Order = 2)]
        public int MainWindowWidth { get; set; }

        [DataMember(Order = 3)]
        public int MainWindowHeight { get; set; }

        [DataMember(Order = 4)]
        public List<VmProfile> Profiles { get; set; }

        [DataMember(Order = 5)]
        public string Language { get; set; }

        [DataMember(Order = 6)]
        public string Theme { get; set; }

        [DataMember(Order = 7)]
        public bool ShowGroups { get; set; }

        public AppConfig()
        {
            ApplyDefaults();
        }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            ApplyDefaults();
        }

        private void ApplyDefaults()
        {
            Version = 1;
            MainWindowWidth = 1100;
            MainWindowHeight = 580;
            Profiles = new List<VmProfile>();
            Language = "";
            Theme = "System";
            ShowGroups = true;
        }
    }
}
