using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LinhKienPCGiaSi.WindowsInstaller.App.Navigation;
using LinhKienPCGiaSi.WindowsInstaller.App.Services;
using LinhKienPCGiaSi.WindowsInstaller.Core.Common;
using LinhKienPCGiaSi.WindowsInstaller.Core.Interfaces;
using LinhKienPCGiaSi.WindowsInstaller.Core.Models;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;

namespace LinhKienPCGiaSi.WindowsInstaller.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private const double ExpandedWidth = 264;
    private const double CompactWidth = 68;

    private readonly INavigationService _navigation;
    private readonly ISystemStatusService _systemStatus;
    private readonly IAuthService _authService;
    private readonly IAppUpdateService _updateService;
    private readonly ICompletionNotificationService _completionService;
    private readonly WindowsInstallerViewModel _installerViewModel;
    private readonly AppInstallerViewModel _appInstallerViewModel;
    private readonly DebloatViewModel _debloatViewModel;
    private readonly UtilitiesViewModel _utilitiesViewModel;
    private readonly ILogger<MainViewModel> _logger;
    private bool _isElevated = true;
    private string? _activeTaskPageKey;
    private AppUpdateInfo? _availableUpdate;
    private bool _hasPromptedUpdate;

    public MainViewModel(
        INavigationService navigation,
        ISystemStatusService systemStatus,
        IAuthService authService,
        IAppUpdateService updateService,
        ICompletionNotificationService completionService,
        WindowsInstallerViewModel installerViewModel,
        AppInstallerViewModel appInstallerViewModel,
        DebloatViewModel debloatViewModel,
        UtilitiesViewModel utilitiesViewModel,
        ILogger<MainViewModel> logger)
    {
        _navigation = navigation;
        _systemStatus = systemStatus;
        _authService = authService;
        _updateService = updateService;
        _completionService = completionService;
        _installerViewModel = installerViewModel;
        _appInstallerViewModel = appInstallerViewModel;
        _debloatViewModel = debloatViewModel;
        _utilitiesViewModel = utilitiesViewModel;
        _logger = logger;

        _navigation.Navigated += OnNavigated;
        _installerViewModel.PropertyChanged += OnInstallerPropertyChanged;
        _appInstallerViewModel.PropertyChanged += OnFeatureBusyChanged;
        _debloatViewModel.PropertyChanged += OnFeatureBusyChanged;
        _utilitiesViewModel.PropertyChanged += OnFeatureBusyChanged;

        var version = typeof(MainViewModel).Assembly.GetName().Version;
        AppVersion = version is null ? "0.1.0" : $"{version.Major}.{version.Minor}.{version.Build}";
    }

    public string ProductName => ProductInfo.Name;

    public string BrandTitle => "Linh Kiện PC Giá Sỉ";

    public string BrandSubtitle => "Windows Installer";

    public string AppVersion { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LoginVisibility))]
    [NotifyPropertyChangedFor(nameof(ShellVisibility))]
    public partial bool IsAuthenticated { get; set; }

    [ObservableProperty]
    public partial string CurrentAccountName { get; set; } = "Kỹ thuật viên";

    [ObservableProperty]
    public partial string CurrentAccountUsername { get; set; } = "Administrator";

    [ObservableProperty]
    public partial string CurrentAccountTier { get; set; } = "PRO";

    [ObservableProperty]
    public partial string CurrentSectionTitle { get; set; } = "TỔNG QUAN";

    [ObservableProperty]
    public partial string CurrentPageTitle { get; set; } = "Tổng quan";

    [ObservableProperty]
    public partial string FirmwareBadgeText { get; set; } = "—";

    [ObservableProperty]
    public partial string PrivilegeBadgeText { get; set; } = "—";

    [ObservableProperty]
    public partial string FooterStatusText { get; set; } = "Hệ thống sẵn sàng";

    [ObservableProperty]
    public partial Visibility FooterReadyVisibility { get; set; } = Visibility.Visible;

    [ObservableProperty]
    public partial Visibility FooterBusyVisibility { get; set; } = Visibility.Collapsed;

    [ObservableProperty]
    public partial Visibility FooterWarningVisibility { get; set; } = Visibility.Collapsed;

    [ObservableProperty]
    public partial string ActiveTaskText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial Visibility ActiveTaskVisibility { get; set; } = Visibility.Collapsed;

    [ObservableProperty]
    public partial string UpdateAvailableBadgeText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial Visibility UpdateAvailableBadgeVisibility { get; set; } = Visibility.Collapsed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SidebarWidth))]
    [NotifyPropertyChangedFor(nameof(ExpandedVisibility))]
    [NotifyPropertyChangedFor(nameof(CompactVisibility))]
    [NotifyPropertyChangedFor(nameof(TogglePaneTooltip))]
    public partial bool IsPaneOpen { get; set; } = true;

    public Visibility LoginVisibility => IsAuthenticated ? Visibility.Collapsed : Visibility.Visible;

    public Visibility ShellVisibility => IsAuthenticated ? Visibility.Visible : Visibility.Collapsed;

    public double SidebarWidth => IsPaneOpen ? ExpandedWidth : CompactWidth;

    public Visibility ExpandedVisibility => IsPaneOpen ? Visibility.Visible : Visibility.Collapsed;

    public Visibility CompactVisibility => IsPaneOpen ? Visibility.Collapsed : Visibility.Visible;

    public string TogglePaneTooltip => IsPaneOpen ? "Thu gọn thanh điều hướng" : "Mở rộng thanh điều hướng";

    public UserAccount? RestoredAccount => _authService.CurrentUser;

    public void CompleteSignIn(UserAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);
        CurrentAccountName = string.Equals(account.DisplayName, "Kỹ thuật viên nội bộ", StringComparison.OrdinalIgnoreCase)
            ? "Kỹ thuật viên"
            : account.DisplayName;
        CurrentAccountUsername = string.Equals(account.Username, "admin", StringComparison.OrdinalIgnoreCase)
            ? "Administrator"
            : account.Username;
        CurrentAccountTier = account.Tier;
        IsAuthenticated = true;
    }

    public void NavigateTo(string pageKey) => _navigation.NavigateTo(pageKey);

    [RelayCommand]
    private void TogglePane() => IsPaneOpen = !IsPaneOpen;

    [RelayCommand]
    private void SignOut()
    {
        _authService.SignOut();
        IsAuthenticated = false;
    }

    [RelayCommand]
    public Task CheckUpdateOnStartupAsync() => CheckUpdateInBackgroundAsync();

    [RelayCommand]
    private async Task LoadStatusAsync()
    {
        try
        {
            var status = await _systemStatus.GetStatusAsync();
            _isElevated = status.IsElevated;
            FirmwareBadgeText = status.FirmwareType.ToString().ToUpperInvariant();
            PrivilegeBadgeText = status.IsElevated ? "Quyền Admin" : "Chưa có quyền Admin";
            RefreshFooterStatus();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không đọc được trạng thái hệ thống cho thanh tiêu đề.");
        }
    }

    private async Task CheckUpdateInBackgroundAsync()
    {
        try
        {
            if (Environment.GetCommandLineArgs().Any(a => string.Equals(a, "--preview-update", StringComparison.OrdinalIgnoreCase)))
            {
                var sample = new AppUpdateInfo(
                    AppVersion,
                    "0.2.0",
                    true,
                    "• Bổ sung tính năng tự động cập nhật Online qua GitHub Releases.\n• Nâng cấp giao diện bảng thông báo cập nhật & tiến trình tải.\n• Tối ưu hiển thị xung nhịp CPU thời gian thực và sửa lỗi bộ gõ tiếng Việt.",
                    string.Empty,
                    134L * 1024 * 1024,
                    DateTimeOffset.Now,
                    string.Empty);
                _availableUpdate = sample;
                UpdateAvailableBadgeText = $"Có bản mới v{sample.LatestVersion}";
                UpdateAvailableBadgeVisibility = Visibility.Visible;
                await Task.Delay(700);
                await _completionService.ShowUpdateDialogAsync(sample, _updateService);
                return;
            }

            var repo = _updateService.GetConfiguredRepository();
            if (string.IsNullOrWhiteSpace(repo))
            {
                return;
            }

            var info = await _updateService.CheckForUpdateAsync(repo);
            if (info.IsUpdateAvailable)
            {
                _availableUpdate = info;
                UpdateAvailableBadgeText = $"Có bản mới v{info.LatestVersion}";
                UpdateAvailableBadgeVisibility = Visibility.Visible;

                if (!_hasPromptedUpdate)
                {
                    _hasPromptedUpdate = true;
                    await Task.Delay(700);
                    await _completionService.ShowUpdateDialogAsync(info, _updateService);
                }
            }
        }
        catch
        {
            // Ignore silent background update check errors.
        }
    }

    [RelayCommand]
    private async Task NavigateToUpdateSettingsAsync()
    {
        if (_availableUpdate is not null)
        {
            await _completionService.ShowUpdateDialogAsync(_availableUpdate, _updateService);
            return;
        }

        _navigation.NavigateTo(PageKeys.Settings);
    }

    [RelayCommand]
    private void NavigateToActiveTask()
    {
        if (!string.IsNullOrWhiteSpace(_activeTaskPageKey))
        {
            _navigation.NavigateTo(_activeTaskPageKey);
        }
    }

    private void OnFeatureBusyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(AppInstallerViewModel.IsInstalling)
            or nameof(DebloatViewModel.IsCleaning)
            or nameof(UtilitiesViewModel.IsBusy))
        {
            RefreshFooterStatus();
        }
    }

    private void OnInstallerPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(WindowsInstallerViewModel.IsDownloading)
            or nameof(WindowsInstallerViewModel.IsRunningStagingDryRun)
            or nameof(WindowsInstallerViewModel.StagingDryRunStatusText))
        {
            RefreshFooterStatus();
        }
    }

    private void RefreshFooterStatus()
    {
        if (_installerViewModel.IsRunningStagingDryRun)
        {
            _activeTaskPageKey = PageKeys.WindowsInstaller;
            ActiveTaskText = "Cài đặt Windows • Đang chuẩn bị WinPE...";
            ActiveTaskVisibility = Visibility.Visible;
            FooterStatusText = "Đang chuẩn bị WinPE...";
            SetFooterVisualState(ready: false, busy: true, warning: false);
        }
        else if (_installerViewModel.IsDownloading)
        {
            _activeTaskPageKey = PageKeys.WindowsInstaller;
            ActiveTaskText = "Cài đặt Windows • Đang tải bộ cài ISO...";
            ActiveTaskVisibility = Visibility.Visible;
            FooterStatusText = "Đang tải ISO từ Drive...";
            SetFooterVisualState(ready: false, busy: true, warning: false);
        }
        else if (_appInstallerViewModel.IsInstalling)
        {
            _activeTaskPageKey = PageKeys.BasicApps;
            ActiveTaskText = "Cài ứng dụng • Đang cài đặt phần mềm...";
            ActiveTaskVisibility = Visibility.Visible;
            FooterStatusText = "Đang cài đặt ứng dụng...";
            SetFooterVisualState(ready: false, busy: true, warning: false);
        }
        else if (_debloatViewModel.IsCleaning)
        {
            _activeTaskPageKey = PageKeys.Debloat;
            ActiveTaskText = "Dọn app rác • Đang gỡ app & tối ưu...";
            ActiveTaskVisibility = Visibility.Visible;
            FooterStatusText = "Đang dọn app rác...";
            SetFooterVisualState(ready: false, busy: true, warning: false);
        }
        else if (_utilitiesViewModel.IsBusy)
        {
            _activeTaskPageKey = PageKeys.Utilities;
            ActiveTaskText = "Tiện ích • Đang xử lý hệ thống...";
            ActiveTaskVisibility = Visibility.Visible;
            FooterStatusText = "Đang chạy tiện ích...";
            SetFooterVisualState(ready: false, busy: true, warning: false);
        }
        else if (_installerViewModel.StagingDryRunStatusText.Contains("Sẵn sàng khởi động lại", StringComparison.OrdinalIgnoreCase))
        {
            _activeTaskPageKey = null;
            ActiveTaskText = string.Empty;
            ActiveTaskVisibility = Visibility.Collapsed;
            FooterStatusText = "Chờ khởi động lại WinPE";
            SetFooterVisualState(ready: true, busy: false, warning: false);
        }
        else if (!_isElevated)
        {
            _activeTaskPageKey = null;
            ActiveTaskText = string.Empty;
            ActiveTaskVisibility = Visibility.Collapsed;
            FooterStatusText = "Cần quyền Admin";
            SetFooterVisualState(ready: false, busy: false, warning: true);
        }
        else
        {
            _activeTaskPageKey = null;
            ActiveTaskText = string.Empty;
            ActiveTaskVisibility = Visibility.Collapsed;
            FooterStatusText = "Hệ thống sẵn sàng";
            SetFooterVisualState(ready: true, busy: false, warning: false);
        }
    }

    private void SetFooterVisualState(bool ready, bool busy, bool warning)
    {
        FooterReadyVisibility = ready ? Visibility.Visible : Visibility.Collapsed;
        FooterBusyVisibility = busy ? Visibility.Visible : Visibility.Collapsed;
        FooterWarningVisibility = warning ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnNavigated(object? sender, NavigationItemDescriptor descriptor)
    {
        CurrentSectionTitle = descriptor.Section;
        CurrentPageTitle = descriptor.Title;
    }
}
