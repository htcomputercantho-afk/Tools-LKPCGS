using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LinhKienPCGiaSi.WindowsInstaller.App.Services;
using LinhKienPCGiaSi.WindowsInstaller.Core.Common;
using LinhKienPCGiaSi.WindowsInstaller.Core.Interfaces;
using LinhKienPCGiaSi.WindowsInstaller.Core.Models;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace LinhKienPCGiaSi.WindowsInstaller.App.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly ISettingsService _settingsService;
    private readonly IAuthService _authService;
    private readonly IAppUpdateService _updateService;
    private readonly IUiDispatcher _dispatcher;
    private readonly ILogger<SettingsViewModel> _logger;
    private AppUpdateInfo? _pendingUpdate;

    public SettingsViewModel(
        ISettingsService settingsService,
        IAuthService authService,
        IAppUpdateService updateService,
        IUiDispatcher dispatcher,
        ILogger<SettingsViewModel> logger)
    {
        _settingsService = settingsService;
        _authService = authService;
        _updateService = updateService;
        _dispatcher = dispatcher;
        _logger = logger;

        GitHubRepoInput = _updateService.GetConfiguredRepository();
        RefreshWinPeCacheStatus();
        RefreshAccountInfo();
    }

    public string ProductName => ProductInfo.Name;

    public string Version { get; } =
        typeof(SettingsViewModel).Assembly.GetName().Version is { } v
            ? $"{v.Major}.{v.Minor}.{v.Build}"
            : "0.1.0";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AdvancedDriveConfigVisibility))]
    public partial bool ShowAdvancedDriveConfig { get; set; }

    public Visibility AdvancedDriveConfigVisibility =>
        ShowAdvancedDriveConfig ? Visibility.Visible : Visibility.Collapsed;

    [ObservableProperty]
    public partial string DriveFolderInput { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DriveApiKey { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SaveStatusText { get; set; } = "Đang sử dụng kho ISO mặc định nội bộ (tự động nhận trên mọi máy).";

    [ObservableProperty]
    public partial string WinPeCacheStatusText { get; set; } = "Đang kiểm tra...";

    [ObservableProperty]
    public partial string MaintenanceStatusText { get; set; } = "Sẵn sàng dọn dẹp bộ nhớ đệm và tệp tạm cài đặt.";

    [ObservableProperty]
    public partial string CurrentAccountText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SessionStatusText { get; set; } = "Phiên đăng nhập đang hoạt động.";

    [ObservableProperty]
    public partial bool IsNotificationOpen { get; set; }

    [ObservableProperty]
    public partial string NotificationTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NotificationMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial InfoBarSeverity NotificationSeverity { get; set; } = InfoBarSeverity.Success;

    [ObservableProperty]
    public partial string GitHubRepoInput { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string UpdateStatusText { get; set; } = "Nhập GitHub Repository (VD: ten-cua-ban/Tools-LKPCGS) rồi bấm Kiểm tra cập nhật.";

    [ObservableProperty]
    public partial string UpdateReleaseNotesText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotCheckingOrUpdating))]
    public partial bool IsCheckingOrUpdating { get; set; }

    public bool IsNotCheckingOrUpdating => !IsCheckingOrUpdating;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UpdateAvailableVisibility))]
    public partial bool IsUpdateAvailable { get; set; }

    public Visibility UpdateAvailableVisibility => IsUpdateAvailable ? Visibility.Visible : Visibility.Collapsed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UpdateDownloadProgressVisibility))]
    public partial bool IsDownloadingUpdate { get; set; }

    public Visibility UpdateDownloadProgressVisibility => IsDownloadingUpdate ? Visibility.Visible : Visibility.Collapsed;

    [ObservableProperty]
    public partial double UpdateDownloadPercent { get; set; }

    private void ShowNotification(string title, string message, InfoBarSeverity severity = InfoBarSeverity.Success)
    {
        NotificationTitle = title;
        NotificationMessage = message;
        NotificationSeverity = severity;
        IsNotificationOpen = true;
    }

    private static string GetWinPeCacheFilePath()
    {
        var exeDir = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
        return Path.Combine(exeDir, "WinPE", "winpe.wim");
    }

    private void RefreshWinPeCacheStatus()
    {
        var path = GetWinPeCacheFilePath();
        if (File.Exists(path))
        {
            var sizeMb = new FileInfo(path).Length / (1024d * 1024d);
            WinPeCacheStatusText = $"Đã lưu sẵn ({sizeMb:F1} MB) — boot WinPE không cần tải lại.";
        }
        else
        {
            WinPeCacheStatusText = "Chưa tải sẵn (sẽ tự động tải từ Google Drive khi cài Windows).";
        }
    }

    private void RefreshAccountInfo()
    {
        var user = _authService.CurrentUser;
        if (user is null)
        {
            CurrentAccountText = "Chưa đăng nhập";
            return;
        }

        var displayName = string.Equals(user.DisplayName, "Kỹ thuật viên nội bộ", StringComparison.OrdinalIgnoreCase)
            ? "Kỹ thuật viên"
            : user.DisplayName;
        var roleLabel = string.Equals(user.Username, "admin", StringComparison.OrdinalIgnoreCase)
            ? "Administrator"
            : user.Username;

        CurrentAccountText = $"{displayName} ({roleLabel}) · Gói {user.Tier}";
    }

    [RelayCommand]
    private void SaveGoogleDriveSettings()
    {
        if (string.IsNullOrWhiteSpace(DriveFolderInput) || string.IsNullOrWhiteSpace(DriveApiKey))
        {
            SaveStatusText = "Vui lòng nhập đầy đủ cả Link/Folder ID và API Key nếu muốn dùng kho riêng.";
            ShowNotification("Thiếu thông tin", SaveStatusText, InfoBarSeverity.Warning);
            return;
        }

        _settingsService.SaveGoogleDriveSettings(new GoogleDriveSettings(DriveFolderInput, DriveApiKey));
        DriveFolderInput = string.Empty;
        DriveApiKey = string.Empty;
        ShowAdvancedDriveConfig = false;
        SaveStatusText = "Đã lưu cấu hình kho Google Drive riêng thành công (đã ẩn thông tin khóa).";
        _logger.LogInformation("Đã cập nhật cấu hình kho Google Drive riêng.");
        ShowNotification("Đã lưu kho Google Drive", SaveStatusText, InfoBarSeverity.Success);
    }

    [RelayCommand]
    private void ResetDefaultDriveSettings()
    {
        _settingsService.SaveGoogleDriveSettings(new GoogleDriveSettings(string.Empty, string.Empty));
        DriveFolderInput = string.Empty;
        DriveApiKey = string.Empty;
        ShowAdvancedDriveConfig = false;
        SaveStatusText = "Đã khôi phục về kho ISO mặc định nội bộ.";
        _logger.LogInformation("Đã khôi phục kho Google Drive về mặc định nội bộ.");
        ShowNotification("Đã khôi phục mặc định", SaveStatusText, InfoBarSeverity.Informational);
    }

    [RelayCommand]
    private void ClearWinPeCache()
    {
        var path = GetWinPeCacheFilePath();
        if (!File.Exists(path))
        {
            MaintenanceStatusText = "Không có tệp cache winpe.wim để xóa.";
            RefreshWinPeCacheStatus();
            ShowNotification("Thông báo", MaintenanceStatusText, InfoBarSeverity.Informational);
            return;
        }

        try
        {
            File.Delete(path);
            RefreshWinPeCacheStatus();
            MaintenanceStatusText = "Đã xóa cache winpe.wim thành công.";
            _logger.LogInformation("Đã xóa tệp cache winpe.wim.");
            ShowNotification("Đã xóa cache WinPE", MaintenanceStatusText, InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            MaintenanceStatusText = $"Không thể xóa cache WinPE: {ex.Message}";
            _logger.LogWarning("{Message}", MaintenanceStatusText);
            ShowNotification("Lỗi xóa cache", MaintenanceStatusText, InfoBarSeverity.Error);
        }
    }

    [RelayCommand]
    private void CleanLeftoverStaging()
    {
        var cleanedFolders = 0;
        var cleanedPartitions = 0;
        var errors = new List<string>();
        var stageVolumeLetters = new List<char>();

        foreach (var drive in DriveInfo.GetDrives())
        {
            if (drive.DriveType != DriveType.Fixed || !drive.IsReady)
            {
                continue;
            }

            if (string.Equals(drive.VolumeLabel?.Trim(), "LKPCGS-STAGE", StringComparison.OrdinalIgnoreCase)
                && drive.Name.Length >= 1)
            {
                stageVolumeLetters.Add(char.ToUpperInvariant(drive.Name[0]));
            }

            var stagingDir = Path.Combine(drive.RootDirectory.FullName, "LinhKienPCGiaSi-Staging");
            if (!Directory.Exists(stagingDir))
            {
                continue;
            }

            try
            {
                Directory.Delete(stagingDir, recursive: true);
                cleanedFolders++;
            }
            catch (Exception ex)
            {
                errors.Add($"{drive.Name}: {ex.Message}");
            }
        }

        if (stageVolumeLetters.Count > 0)
        {
            var scriptPath = Path.Combine(Path.GetTempPath(), $"lkpcgs-clean-stage-{Guid.NewGuid():N}.txt");
            try
            {
                var lines = new List<string>();
                foreach (var letter in stageVolumeLetters)
                {
                    lines.Add($"select volume {letter}");
                    lines.Add("delete partition override");
                }

                // Reclaim contiguous unallocated space back into C: if adjacent.
                lines.Add("select volume C");
                lines.Add("extend");
                lines.Add("exit");

                File.WriteAllLines(scriptPath, lines);

                var diskpartExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "diskpart.exe");
                var psi = new ProcessStartInfo
                {
                    FileName = File.Exists(diskpartExe) ? diskpartExe : "diskpart.exe",
                    Arguments = $"/s \"{scriptPath}\"",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                };

                using var proc = Process.Start(psi);
                proc?.WaitForExit(20_000);
                if (proc is not null && proc.ExitCode == 0)
                {
                    cleanedPartitions = stageVolumeLetters.Count;
                }
                else
                {
                    errors.Add("DiskPart không xóa được phân vùng LKPCGS-STAGE.");
                }
            }
            catch (Exception ex)
            {
                errors.Add($"DiskPart: {ex.Message}");
            }
            finally
            {
                try
                {
                    if (File.Exists(scriptPath))
                    {
                        File.Delete(scriptPath);
                    }
                }
                catch
                {
                    // Best-effort cleanup.
                }
            }
        }

        if ((cleanedFolders > 0 || cleanedPartitions > 0) && errors.Count == 0)
        {
            MaintenanceStatusText = cleanedPartitions > 0
                ? $"Đã dọn {cleanedFolders} thư mục Staging và xóa {cleanedPartitions} phân vùng LKPCGS-STAGE (đã gộp lại dung lượng trống)."
                : $"Đã dọn sạch {cleanedFolders} thư mục LinhKienPCGiaSi-Staging sót lại.";
            _logger.LogInformation("{Message}", MaintenanceStatusText);
            ShowNotification("Dọn dẹp hoàn tất", MaintenanceStatusText, InfoBarSeverity.Success);
        }
        else if (cleanedFolders == 0 && cleanedPartitions == 0 && errors.Count == 0)
        {
            MaintenanceStatusText = "Không tìm thấy thư mục hay phân vùng Staging nào sót lại trên các ổ đĩa.";
            ShowNotification("Hệ thống sạch sẽ", MaintenanceStatusText, InfoBarSeverity.Informational);
        }
        else
        {
            MaintenanceStatusText = $"Đã dọn {cleanedFolders} thư mục, {cleanedPartitions} phân vùng; có {errors.Count} lỗi ({errors[0]}).";
            _logger.LogWarning("{Message}", MaintenanceStatusText);
            ShowNotification("Dọn dẹp có cảnh báo", MaintenanceStatusText, InfoBarSeverity.Warning);
        }
    }

    [RelayCommand]
    private void OpenAppDataFolder()
    {
        try
        {
            var appDataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "LinhKienPCGiaSi.WindowsInstaller");
            Directory.CreateDirectory(appDataDir);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{appDataDir}\"") { UseShellExecute = true });
            MaintenanceStatusText = $"Đã mở thư mục dữ liệu: {appDataDir}";
        }
        catch (Exception ex)
        {
            MaintenanceStatusText = $"Không thể mở thư mục cấu hình: {ex.Message}";
        }
    }

    [RelayCommand]
    private void ClearRememberedSession()
    {
        _settingsService.SaveRememberedAccount(null);
        SessionStatusText = "Đã xóa thông tin ghi nhớ đăng nhập. Lần mở app tiếp theo sẽ yêu cầu nhập lại tài khoản.";
        _logger.LogInformation("Đã xóa phiên ghi nhớ đăng nhập.");
        ShowNotification("Đã xóa ghi nhớ đăng nhập", SessionStatusText, InfoBarSeverity.Success);
    }

    [RelayCommand]
    private void SaveUpdateRepo()
    {
        _updateService.SaveRepository(GitHubRepoInput);
        GitHubRepoInput = _updateService.GetConfiguredRepository();
        UpdateStatusText = string.IsNullOrWhiteSpace(GitHubRepoInput)
            ? "Đã xóa cấu hình GitHub Repository."
            : $"Đã lưu nguồn cập nhật: {GitHubRepoInput}";
        ShowNotification("Đã lưu nguồn cập nhật", UpdateStatusText, InfoBarSeverity.Success);
    }

    [RelayCommand]
    private async Task CheckForUpdatesAsync()
    {
        if (IsCheckingOrUpdating)
        {
            return;
        }

        IsCheckingOrUpdating = true;
        IsUpdateAvailable = false;
        _pendingUpdate = null;
        UpdateReleaseNotesText = string.Empty;
        UpdateStatusText = "Đang kiểm tra phiên bản mới trên GitHub Releases...";

        try
        {
            _updateService.SaveRepository(GitHubRepoInput);
            var info = await _updateService.CheckForUpdateAsync(GitHubRepoInput);
            if (info.IsUpdateAvailable)
            {
                _pendingUpdate = info;
                IsUpdateAvailable = true;
                var sizeMb = info.AssetSizeBytes > 0 ? $" ({info.AssetSizeBytes / (1024d * 1024d):F1} MB)" : string.Empty;
                UpdateStatusText = $"Có bản cập nhật mới: v{info.LatestVersion}{sizeMb} (đang dùng v{info.CurrentVersion}).";
                UpdateReleaseNotesText = string.IsNullOrWhiteSpace(info.ReleaseNotes)
                    ? "Bản phát hành mới đã sẵn sàng tải về và tự động cài đặt."
                    : info.ReleaseNotes;
                ShowNotification("Có bản cập nhật mới", UpdateStatusText, InfoBarSeverity.Informational);
            }
            else
            {
                UpdateStatusText = $"Bạn đang dùng phiên bản mới nhất (v{info.CurrentVersion}).";
                ShowNotification("Đã là bản mới nhất", UpdateStatusText, InfoBarSeverity.Success);
            }
        }
        catch (Exception ex)
        {
            UpdateStatusText = $"Không kiểm tra được cập nhật: {ex.Message}";
            _logger.LogWarning(ex, "Kiểm tra cập nhật online thất bại.");
            ShowNotification("Lỗi kiểm tra cập nhật", ex.Message, InfoBarSeverity.Warning);
        }
        finally
        {
            IsCheckingOrUpdating = false;
        }
    }

    [RelayCommand]
    private async Task ApplyUpdateAsync()
    {
        if (_pendingUpdate is null || IsCheckingOrUpdating)
        {
            return;
        }

        IsCheckingOrUpdating = true;
        IsDownloadingUpdate = true;
        UpdateDownloadPercent = 0;
        UpdateStatusText = $"Đang tải bản v{_pendingUpdate.LatestVersion}...";

        try
        {
            var progress = new Progress<double>(pct =>
                _dispatcher.Post(() =>
                {
                    UpdateDownloadPercent = pct;
                    UpdateStatusText = $"Đang tải bản v{_pendingUpdate.LatestVersion}: {pct:0}%";
                }));

            await _updateService.DownloadAndApplyUpdateAsync(_pendingUpdate, progress);
        }
        catch (Exception ex)
        {
            UpdateStatusText = $"Cập nhật thất bại: {ex.Message}";
            _logger.LogError(ex, "Tải hoặc áp dụng bản cập nhật thất bại.");
            ShowNotification("Lỗi cập nhật", ex.Message, InfoBarSeverity.Error);
            IsDownloadingUpdate = false;
            IsCheckingOrUpdating = false;
        }
    }
}
