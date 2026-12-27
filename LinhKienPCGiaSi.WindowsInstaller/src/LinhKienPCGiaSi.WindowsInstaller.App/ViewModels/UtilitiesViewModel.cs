using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LinhKienPCGiaSi.WindowsInstaller.App.Services;
using LinhKienPCGiaSi.WindowsInstaller.Core.Interfaces;
using LinhKienPCGiaSi.WindowsInstaller.Core.Services;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Win32;

namespace LinhKienPCGiaSi.WindowsInstaller.App.ViewModels;

public sealed partial class BitLockerDriveItem : ObservableObject
{
    public BitLockerDriveItem(string driveLetter, string label, bool isEncrypted)
    {
        DriveLetter = driveLetter;
        Label = string.IsNullOrWhiteSpace(label) ? "Local Disk" : label;
        IsEncrypted = isEncrypted;
    }

    public string DriveLetter { get; }
    public string Label { get; }
    public string DisplayTitle => $"{Label} ({DriveLetter})";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EncryptedVisibility))]
    [NotifyPropertyChangedFor(nameof(CleanVisibility))]
    public partial bool IsEncrypted { get; set; }

    public Visibility EncryptedVisibility => IsEncrypted ? Visibility.Visible : Visibility.Collapsed;
    public Visibility CleanVisibility => IsEncrypted ? Visibility.Collapsed : Visibility.Visible;
}

public sealed class ServiceStatusItem
{
    public ServiceStatusItem(string serviceName, string displayName, bool isDisabled)
    {
        ServiceName = serviceName;
        DisplayName = displayName;
        IsDisabled = isDisabled;
    }

    public string ServiceName { get; }
    public string DisplayName { get; }
    public bool IsDisabled { get; }
    public Visibility DisabledBadgeVisibility => IsDisabled ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ActiveBadgeVisibility => IsDisabled ? Visibility.Collapsed : Visibility.Visible;
}

public sealed partial class UtilitiesViewModel : ObservableObject
{
    private readonly IBitLockerService _bitLocker;
    private readonly IHardwareService _hardware;
    private readonly IUiDispatcher _dispatcher;
    private readonly ICompletionNotificationService _completion;
    private readonly ILogger<UtilitiesViewModel> _logger;

    public UtilitiesViewModel(
        IBitLockerService bitLocker,
        IHardwareService hardware,
        IUiDispatcher dispatcher,
        ICompletionNotificationService completion,
        ILogger<UtilitiesViewModel> logger)
    {
        _bitLocker = bitLocker;
        _hardware = hardware;
        _dispatcher = dispatcher;
        _completion = completion;
        _logger = logger;
    }

    public ObservableCollection<BitLockerDriveItem> Drives { get; } = [];

    public ObservableCollection<ServiceStatusItem> Services { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotBusy))]
    [NotifyPropertyChangedFor(nameof(BusyDimOpacity))]
    [NotifyPropertyChangedFor(nameof(CanDisableWindowsUpdate))]
    [NotifyPropertyChangedFor(nameof(CanEnableWindowsUpdate))]
    [NotifyPropertyChangedFor(nameof(CanDisableDefender))]
    [NotifyPropertyChangedFor(nameof(CanEnableDefender))]
    [NotifyPropertyChangedFor(nameof(CanOptimizeServices))]
    [NotifyPropertyChangedFor(nameof(CanRestoreServices))]
    [NotifyPropertyChangedFor(nameof(ProgressVisibility))]
    public partial bool IsBusy { get; set; }

    public bool IsNotBusy => !IsBusy;
    public double BusyDimOpacity => IsBusy ? 0.55 : 1.0;
    public Visibility ProgressVisibility => IsBusy ? Visibility.Visible : Visibility.Collapsed;

    [ObservableProperty]
    public partial string BitLockerSummaryText { get; set; } = "Đang kiểm tra trạng thái BitLocker...";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UpdatePausedVisibility))]
    [NotifyPropertyChangedFor(nameof(UpdateActiveVisibility))]
    [NotifyPropertyChangedFor(nameof(CanDisableWindowsUpdate))]
    [NotifyPropertyChangedFor(nameof(CanEnableWindowsUpdate))]
    public partial bool IsWindowsUpdateDisabled { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDisableWindowsUpdate))]
    public partial bool IsWindowsUpdateBrokenByOtherTool { get; set; }

    public Visibility UpdatePausedVisibility => IsWindowsUpdateDisabled ? Visibility.Visible : Visibility.Collapsed;
    public Visibility UpdateActiveVisibility => IsWindowsUpdateDisabled ? Visibility.Collapsed : Visibility.Visible;
    public bool CanDisableWindowsUpdate => IsNotBusy && (!IsWindowsUpdateDisabled || IsWindowsUpdateBrokenByOtherTool);
    public bool CanEnableWindowsUpdate => IsNotBusy && IsWindowsUpdateDisabled;

    [ObservableProperty]
    public partial string WindowsUpdateStatusText { get; set; } = "Đang kiểm tra...";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DefenderDisabledVisibility))]
    [NotifyPropertyChangedFor(nameof(DefenderActiveVisibility))]
    [NotifyPropertyChangedFor(nameof(CanDisableDefender))]
    [NotifyPropertyChangedFor(nameof(CanEnableDefender))]
    public partial bool IsDefenderDisabled { get; set; }

    public Visibility DefenderDisabledVisibility => IsDefenderDisabled ? Visibility.Visible : Visibility.Collapsed;
    public Visibility DefenderActiveVisibility => IsDefenderDisabled ? Visibility.Collapsed : Visibility.Visible;

    [ObservableProperty]
    public partial string DefenderStatusText { get; set; } = "Đang kiểm tra...";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TamperOnVisibility))]
    [NotifyPropertyChangedFor(nameof(TamperOffVisibility))]
    [NotifyPropertyChangedFor(nameof(CanDisableDefender))]
    public partial bool IsTamperProtectionOn { get; set; }

    public Visibility TamperOnVisibility => IsTamperProtectionOn ? Visibility.Visible : Visibility.Collapsed;
    public Visibility TamperOffVisibility => IsTamperProtectionOn ? Visibility.Collapsed : Visibility.Visible;
    public bool CanDisableDefender => IsNotBusy && !IsTamperProtectionOn && !IsDefenderDisabled;
    public bool CanEnableDefender => IsNotBusy && IsDefenderDisabled;

    [ObservableProperty]
    public partial string TamperStatusText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ServicesOptimizedVisibility))]
    [NotifyPropertyChangedFor(nameof(ServicesDefaultVisibility))]
    [NotifyPropertyChangedFor(nameof(CanOptimizeServices))]
    [NotifyPropertyChangedFor(nameof(CanRestoreServices))]
    public partial bool AreServicesOptimized { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanRestoreServices))]
    public partial bool HasAnyOptimizedService { get; set; }

    public Visibility ServicesOptimizedVisibility => AreServicesOptimized ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ServicesDefaultVisibility => AreServicesOptimized ? Visibility.Collapsed : Visibility.Visible;
    public bool CanOptimizeServices => IsNotBusy && !AreServicesOptimized;
    public bool CanRestoreServices => IsNotBusy && HasAnyOptimizedService;

    [ObservableProperty]
    public partial string ServicesStatusText { get; set; } = "Đang kiểm tra trạng thái các service...";

    [ObservableProperty]
    public partial bool IsNotificationOpen { get; set; }

    [ObservableProperty]
    public partial string NotificationTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NotificationMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial InfoBarSeverity NotificationSeverity { get; set; } = InfoBarSeverity.Success;

    private void ShowNotification(string title, string message, InfoBarSeverity severity = InfoBarSeverity.Success)
    {
        NotificationTitle = title;
        NotificationMessage = message;
        NotificationSeverity = severity;
        IsNotificationOpen = true;
        _ = _completion.ShowCompletionAsync(title, message, severity);
    }

    [RelayCommand]
    public async Task RefreshAllStatusAsync()
    {
        if (IsBusy)
        {
            return;
        }

        await RefreshBitLockerAsync();
        RefreshWindowsUpdateStatus();
        RefreshDefenderStatus();
        RefreshServicesStatus();
    }

    private async Task RefreshBitLockerAsync()
    {
        try
        {
            var volumes = await _hardware.GetVolumesAsync();
            var fixedVols = volumes.Where(v => v.RootPath.Length >= 2 && v.RootPath[1] == ':').ToList();
            Drives.Clear();

            var encryptedCount = 0;
            foreach (var vol in fixedVols)
            {
                var drive = vol.RootPath[..2];
                var encrypted = await _bitLocker.IsEncryptedOrProtectedAsync(drive);
                if (encrypted)
                {
                    encryptedCount++;
                }

                Drives.Add(new BitLockerDriveItem(drive, vol.Label, encrypted));
            }

            BitLockerSummaryText = encryptedCount > 0
                ? $"Phát hiện {encryptedCount} ổ đĩa đang bật BitLocker hoặc mã hóa."
                : "Tất cả ổ đĩa cố định đều đã tắt BitLocker.";
        }
        catch (Exception ex)
        {
            BitLockerSummaryText = $"Không kiểm tra được BitLocker: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task DisableBitLockerForDriveAsync(BitLockerDriveItem? item)
    {
        if (item is null || IsBusy)
        {
            return;
        }

        IsBusy = true;
        IsNotificationOpen = false;
        BitLockerSummaryText = $"Đang tắt BitLocker & giải mã ổ {item.DriveLetter}...";

        try
        {
            var progress = new Progress<string>(msg => _dispatcher.Post(() => BitLockerSummaryText = msg));
            await _bitLocker.DisableAndWaitAsync(item.DriveLetter, progress);
            await RefreshBitLockerAsync();
            ShowNotification("Đã tắt BitLocker", $"Ổ {item.DriveLetter} đã tắt BitLocker và giải mã hoàn tất.", InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không tắt được BitLocker trên ổ {Drive}.", item.DriveLetter);
            ShowNotification("Lỗi tắt BitLocker", ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void RefreshWindowsUpdateStatus()
    {
        try
        {
            var wuauservStart = ReadDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\wuauserv", "Start");
            var usoStart = ReadDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\UsoSvc", "Start");
            var noAuto = ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "NoAutoUpdate");
            var auOptions = ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "AUOptions");
            var disableWuAccess = ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "DisableWindowsUpdateAccess");
            var noInternetWu = ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "DoNotConnectToWindowsUpdateInternetLocations");

            var pauseExpiry = ReadString(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings", "PauseUpdatesExpiryTime")
                ?? ReadString(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings", "PauseQualityUpdatesEndTime");
            var pausedFuture = DateTimeOffset.TryParse(pauseExpiry, out var dt) && dt > DateTimeOffset.UtcNow.AddDays(1);

            var serviceDisabledByOtherTool = wuauservStart == 4;
            var policyOrPauseDisabled =
                noAuto == 1 ||
                auOptions == 1 ||
                usoStart == 4 ||
                disableWuAccess == 1 ||
                noInternetWu == 1 ||
                pausedFuture;

            IsWindowsUpdateBrokenByOtherTool = serviceDisabledByOtherTool || disableWuAccess == 1 || noInternetWu == 1;
            IsWindowsUpdateDisabled = serviceDisabledByOtherTool || policyOrPauseDisabled;
            if (IsWindowsUpdateBrokenByOtherTool)
            {
                WindowsUpdateStatusText = "Đang TẮT hoàn toàn bởi công cụ khác/hệ thống (có thể làm lỗi Microsoft Store — bấm \"Tắt Update (Giữ Store)\" để chuẩn hóa lại hoặc \"Bật lại Update\").";
            }
            else if (policyOrPauseDisabled)
            {
                WindowsUpdateStatusText = "Đang TẮT tự động Windows Update (Microsoft Store vẫn dùng bình thường).";
            }
            else
            {
                WindowsUpdateStatusText = "Đang BẬT Windows Update mặc định.";
            }
        }
        catch
        {
            WindowsUpdateStatusText = "Không đọc được trạng thái Windows Update.";
        }
    }

    [RelayCommand]
    private async Task DisableWindowsUpdateKeepStoreAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await Task.Run(() =>
            {
                // 1. Keep wuauserv at Manual (Demand) so Microsoft Store continues working!
                RunCmd("sc.exe", "config wuauserv start= demand");
                RunCmd("sc.exe", "config bits start= demand");

                // 2. Policy: stop automatic Windows Update checks/downloads/restarts
                using (var au = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU"))
                {
                    au.SetValue("NoAutoUpdate", 1, RegistryValueKind.DWord);
                    au.SetValue("AUOptions", 2, RegistryValueKind.DWord);
                }

                using (var wu = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate"))
                {
                    wu.SetValue("ExcludeWUDriversInQualityUpdate", 1, RegistryValueKind.DWord);
                    // Ensure Store access is NOT blocked.
                    wu.DeleteValue("DoNotConnectToWindowsUpdateInternetLocations", throwOnMissingValue: false);
                    wu.DeleteValue("DisableWindowsUpdateAccess", throwOnMissingValue: false);
                }

                // 3. Pause Quality & Feature updates in UX Settings until 2099
                using var ux = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings");
                var nowIso = DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
                const string farFuture = "2099-12-31T23:59:59Z";
                ux.SetValue("FlightSettingsMaxPauseDays", 30000, RegistryValueKind.DWord);
                ux.SetValue("PauseFeatureUpdatesStartTime", nowIso, RegistryValueKind.String);
                ux.SetValue("PauseQualityUpdatesStartTime", nowIso, RegistryValueKind.String);
                ux.SetValue("PauseUpdatesStartTime", nowIso, RegistryValueKind.String);
                ux.SetValue("PauseFeatureUpdatesEndTime", farFuture, RegistryValueKind.String);
                ux.SetValue("PauseQualityUpdatesEndTime", farFuture, RegistryValueKind.String);
                ux.SetValue("PauseUpdatesExpiryTime", farFuture, RegistryValueKind.String);
            });

            RefreshWindowsUpdateStatus();
            ShowNotification(
                "Đã tắt Windows Update (Giữ Store)",
                "Windows sẽ không tự tải bản cập nhật hệ điều hành nữa, nhưng Microsoft Store vẫn tải app bình thường.",
                InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            ShowNotification("Lỗi", ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task EnableWindowsUpdateAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await Task.Run(() =>
            {
                RunCmd("sc.exe", "config wuauserv start= demand");
                RunCmd("sc.exe", "config bits start= demand");
                RunCmd("sc.exe", "config UsoSvc start= auto");
                RunCmd("sc.exe", "config dosvc start= delayed-auto");

                using (var au = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", writable: true))
                {
                    au?.DeleteValue("NoAutoUpdate", throwOnMissingValue: false);
                    au?.DeleteValue("AUOptions", throwOnMissingValue: false);
                }

                using (var wu = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", writable: true))
                {
                    wu?.DeleteValue("ExcludeWUDriversInQualityUpdate", throwOnMissingValue: false);
                    wu?.DeleteValue("DoNotConnectToWindowsUpdateInternetLocations", throwOnMissingValue: false);
                    wu?.DeleteValue("DisableWindowsUpdateAccess", throwOnMissingValue: false);
                }

                using var ux = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings", writable: true);
                if (ux is not null)
                {
                    foreach (var v in new[]
                    {
                        "FlightSettingsMaxPauseDays",
                        "PauseFeatureUpdatesStartTime",
                        "PauseQualityUpdatesStartTime",
                        "PauseUpdatesStartTime",
                        "PauseFeatureUpdatesEndTime",
                        "PauseQualityUpdatesEndTime",
                        "PauseUpdatesExpiryTime",
                    })
                    {
                        ux.DeleteValue(v, throwOnMissingValue: false);
                    }
                }
            });

            RefreshWindowsUpdateStatus();
            ShowNotification("Đã bật lại Windows Update", "Windows Update đã trở về trạng thái hoạt động bình thường.", InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            ShowNotification("Lỗi", ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void RefreshDefenderStatus()
    {
        try
        {
            var policyDisabled =
                ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender", "DisableAntiSpyware") == 1 ||
                ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender", "DisableAntiVirus") == 1;
            var policyRtDisabled = ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender\Real-Time Protection", "DisableRealtimeMonitoring") == 1;
            var liveDisabled =
                ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows Defender", "DisableAntiSpyware") == 1 ||
                ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows Defender\Real-Time Protection", "DisableRealtimeMonitoring") == 1;
            var winDefendStart = ReadDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\WinDefend", "Start");
            var serviceDisabled = winDefendStart == 4;

            var tamper = ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows Defender\Features", "TamperProtection");
            IsTamperProtectionOn = tamper is 5 or 1;

            TamperStatusText = IsTamperProtectionOn
                ? "Bước 1: Tamper Protection đang BẬT — hãy bấm \"Mở cài đặt Tamper Protection\", gạt tắt rồi bấm \"Kiểm tra lại\" để mở khóa Bước 2."
                : "Bước 1: Tamper Protection đã TẮT — sẵn sàng tắt hoặc bật Windows Defender ở Bước 2.";

            IsDefenderDisabled = policyDisabled || policyRtDisabled || liveDisabled || serviceDisabled;
            DefenderStatusText = IsDefenderDisabled
                ? (serviceDisabled
                    ? "Windows Defender đang TẮT hoàn toàn (chính sách & dịch vụ WinDefend đang ở trạng thái Disabled)."
                    : "Chính sách TẮT Windows Defender đã được áp dụng (nếu vừa tắt, khởi động lại máy để tắt hẳn dịch vụ nền).")
                : "Windows Defender đang BẬT bảo vệ thời gian thực.";
        }
        catch
        {
            DefenderStatusText = "Không đọc được trạng thái Windows Defender.";
        }
    }

    [RelayCommand]
    private void OpenTamperProtectionSettings()
    {
        try
        {
            Process.Start(new ProcessStartInfo("windowsdefender://threatsettings/")
            {
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            ShowNotification("Không mở được Windows Security", ex.Message, InfoBarSeverity.Warning);
        }
    }

    [RelayCommand]
    private void RecheckTamperProtection()
    {
        RefreshDefenderStatus();
    }

    [RelayCommand]
    private async Task DisableDefenderAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var tamperOn = ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows Defender\Features", "TamperProtection") is 5 or 1;

            await Task.Run(() =>
            {
                using (var def = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Policies\Microsoft\Windows Defender"))
                {
                    def.SetValue("DisableAntiSpyware", 1, RegistryValueKind.DWord);
                    def.SetValue("DisableAntiVirus", 1, RegistryValueKind.DWord);
                    def.SetValue("ServiceKeepAlive", 0, RegistryValueKind.DWord);
                    def.SetValue("DisableRoutinelyTakingAction", 1, RegistryValueKind.DWord);
                }

                using (var rtp = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Policies\Microsoft\Windows Defender\Real-Time Protection"))
                {
                    rtp.SetValue("DisableRealtimeMonitoring", 1, RegistryValueKind.DWord);
                    rtp.SetValue("DisableBehaviorMonitoring", 1, RegistryValueKind.DWord);
                    rtp.SetValue("DisableOnAccessProtection", 1, RegistryValueKind.DWord);
                    rtp.SetValue("DisableScanOnRealtimeEnable", 1, RegistryValueKind.DWord);
                    rtp.SetValue("DisableIOAVProtection", 1, RegistryValueKind.DWord);
                }

                using (var spynet = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Policies\Microsoft\Windows Defender\Spynet"))
                {
                    spynet.SetValue("SpynetReporting", 0, RegistryValueKind.DWord);
                    spynet.SetValue("SubmitSamplesConsent", 2, RegistryValueKind.DWord);
                }

                foreach (var taskName in new[]
                {
                    @"\Microsoft\Windows\Windows Defender\Windows Defender Scheduled Scan",
                    @"\Microsoft\Windows\Windows Defender\Windows Defender Cache Maintenance",
                    @"\Microsoft\Windows\Windows Defender\Windows Defender Cleanup",
                    @"\Microsoft\Windows\Windows Defender\Windows Defender Verification",
                })
                {
                    RunCmd("schtasks.exe", $"/Change /TN \"{taskName}\" /DISABLE");
                }
            });

            RefreshDefenderStatus();
            if (tamperOn)
            {
                ShowNotification(
                    "Đã ghi chính sách tắt Defender (Cần tắt Tamper Protection)",
                    "Máy đang bật Tamper Protection nên Windows 11 sẽ tự bật lại Defender. Vào Windows Security → Virus & threat protection → Manage settings → Tắt Tamper Protection rồi bấm lại nút Tắt Defender nhé.",
                    InfoBarSeverity.Warning);
            }
            else
            {
                ShowNotification(
                    "Đã áp dụng chính sách tắt Windows Defender",
                    "Đã ghi Group Policy tắt Defender & vô hiệu hóa tác vụ quét nền. Khởi động lại máy để Windows tắt hẳn dịch vụ Defender.",
                    InfoBarSeverity.Success);
            }
        }
        catch (Exception ex)
        {
            ShowNotification("Lỗi tắt Defender", ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task EnableDefenderAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await Task.Run(() =>
            {
                using (var def = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows Defender", writable: true))
                {
                    def?.DeleteValue("DisableAntiSpyware", throwOnMissingValue: false);
                    def?.DeleteValue("DisableAntiVirus", throwOnMissingValue: false);
                    def?.DeleteValue("ServiceKeepAlive", throwOnMissingValue: false);
                    def?.DeleteValue("DisableRoutinelyTakingAction", throwOnMissingValue: false);
                }

                using (var rtp = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows Defender\Real-Time Protection", writable: true))
                {
                    if (rtp is not null)
                    {
                        foreach (var v in new[]
                        {
                            "DisableRealtimeMonitoring",
                            "DisableBehaviorMonitoring",
                            "DisableOnAccessProtection",
                            "DisableScanOnRealtimeEnable",
                            "DisableIOAVProtection",
                        })
                        {
                            rtp.DeleteValue(v, throwOnMissingValue: false);
                        }
                    }
                }

                using (var spynet = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows Defender\Spynet", writable: true))
                {
                    spynet?.DeleteValue("SpynetReporting", throwOnMissingValue: false);
                    spynet?.DeleteValue("SubmitSamplesConsent", throwOnMissingValue: false);
                }

                foreach (var taskName in new[]
                {
                    @"\Microsoft\Windows\Windows Defender\Windows Defender Scheduled Scan",
                    @"\Microsoft\Windows\Windows Defender\Windows Defender Cache Maintenance",
                    @"\Microsoft\Windows\Windows Defender\Windows Defender Cleanup",
                    @"\Microsoft\Windows\Windows Defender\Windows Defender Verification",
                })
                {
                    RunCmd("schtasks.exe", $"/Change /TN \"{taskName}\" /ENABLE");
                }

                RunCmd("sc.exe", "config WinDefend start= auto");
                RunCmd("sc.exe", "start WinDefend");
                RunCmd("powershell.exe", "-NoProfile -Command \"Set-MpPreference -DisableRealtimeMonitoring $false -DisableBehaviorMonitoring $false -DisableIOAVProtection $false -DisableScriptScanning $false -ErrorAction SilentlyContinue\"");
            });

            RefreshDefenderStatus();
            ShowNotification("Đã bật lại Windows Defender", "Windows Defender đã được khôi phục bảo vệ thời gian thực.", InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            ShowNotification("Lỗi bật Defender", ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void RefreshServicesStatus()
    {
        Services.Clear();
        var total = 0;
        var disabled = 0;
        foreach (var svc in ServiceOptimizationCatalog.SafeServices)
        {
            var start = ReadDword(RegistryHive.LocalMachine, $@"SYSTEM\CurrentControlSet\Services\{svc.ServiceName}", "Start");
            if (start is null)
            {
                continue;
            }

            total++;
            var isOff = start == 4;
            if (isOff)
            {
                disabled++;
            }

            Services.Add(new ServiceStatusItem(svc.ServiceName, svc.DisplayName, isOff));
        }

        HasAnyOptimizedService = disabled > 0;
        AreServicesOptimized = total > 0 && disabled == total;
        ServicesStatusText = total == 0
            ? "Không tìm thấy service nào trong danh sách cần tối ưu."
            : AreServicesOptimized
                ? $"Đã tắt tối ưu toàn bộ {disabled}/{total} service chạy nền không cần thiết."
                : $"Đang hoạt động {total - disabled}/{total} service chạy nền (đã tối ưu {disabled}/{total}).";
    }

    [RelayCommand]
    private async Task OptimizeServicesAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await Task.Run(() =>
            {
                var psScript = ServiceOptimizationCatalog.BuildPowerShellDisableBlock();
                var tempPs1 = Path.Combine(Path.GetTempPath(), $"lkpcgs-svc-{Guid.NewGuid():N}.ps1");
                File.WriteAllText(tempPs1, psScript);
                try
                {
                    RunCmd("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{tempPs1}\"");
                }
                finally
                {
                    if (File.Exists(tempPs1))
                    {
                        File.Delete(tempPs1);
                    }
                }
            });

            RefreshServicesStatus();
            ShowNotification(
                "Đã tối ưu Service chạy nền",
                "Đã tắt các dịch vụ Telemetry, báo cáo lỗi, bản đồ nền, Fax, Remote Registry (và SysMain nếu dùng SSD).",
                InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            ShowNotification("Lỗi tối ưu Service", ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task RestoreDefaultServicesAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await Task.Run(() =>
            {
                foreach (var svc in ServiceOptimizationCatalog.SafeServices)
                {
                    var mode = svc.DefaultStartMode == 2 ? "auto" : "demand";
                    RunCmd("sc.exe", $"config \"{svc.ServiceName}\" start= {mode}");
                    if (svc.DefaultStartMode == 2)
                    {
                        RunCmd("sc.exe", $"start \"{svc.ServiceName}\"");
                    }
                }

                RunCmd("sc.exe", "config \"SysMain\" start= auto");
                RunCmd("sc.exe", "start \"SysMain\"");
            });

            RefreshServicesStatus();
            ShowNotification(
                "Đã khôi phục Service mặc định",
                "Các service đã được đưa về trạng thái khởi động mặc định của Windows.",
                InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            ShowNotification("Lỗi khôi phục Service", ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private static int? ReadDword(RegistryHive hive, string subKey, string valueName)
    {
        using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        using var key = baseKey.OpenSubKey(subKey);
        var val = key?.GetValue(valueName);
        return val is int i ? i : null;
    }

    private static string? ReadString(RegistryHive hive, string subKey, string valueName)
    {
        using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        using var key = baseKey.OpenSubKey(subKey);
        return key?.GetValue(valueName) as string;
    }

    private static void RunCmd(string fileName, string arguments)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            using var proc = Process.Start(psi);
            proc?.WaitForExit(15_000);
        }
        catch
        {
            // Best-effort execution.
        }
    }
}
