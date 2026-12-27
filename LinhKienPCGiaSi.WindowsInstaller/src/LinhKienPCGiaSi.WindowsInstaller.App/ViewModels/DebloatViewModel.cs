using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LinhKienPCGiaSi.WindowsInstaller.App.Services;
using LinhKienPCGiaSi.WindowsInstaller.Core.Services;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Management.Deployment;

namespace LinhKienPCGiaSi.WindowsInstaller.App.ViewModels;

public sealed partial class SelectableDebloatItem : ObservableObject
{
    private readonly Action _onChanged;

    public SelectableDebloatItem(DebloatAppDefinition def, Action onChanged)
    {
        _onChanged = onChanged;
        PackagePattern = def.PackagePattern;
        DisplayName = def.DisplayName;
        Category = def.Category;
    }

    public string PackagePattern { get; }
    public string DisplayName { get; }
    public string Category { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSelect))]
    [NotifyPropertyChangedFor(nameof(CardOpacity))]
    [NotifyPropertyChangedFor(nameof(PresentBadgeVisibility))]
    [NotifyPropertyChangedFor(nameof(CleanBadgeVisibility))]
    public partial bool IsPresentOnMachine { get; set; }

    public bool CanSelect => IsPresentOnMachine;

    public double CardOpacity => IsPresentOnMachine ? 1.0 : 0.55;

    public Visibility PresentBadgeVisibility => IsPresentOnMachine ? Visibility.Visible : Visibility.Collapsed;

    public Visibility CleanBadgeVisibility => IsPresentOnMachine ? Visibility.Collapsed : Visibility.Visible;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    partial void OnIsSelectedChanged(bool value) => _onChanged();
}

public sealed partial class DebloatViewModel : ObservableObject
{
    private readonly IUiDispatcher _dispatcher;
    private readonly ICompletionNotificationService _completion;
    private readonly ILogger<DebloatViewModel> _logger;
    private bool _hasScannedOnce;

    public DebloatViewModel(
        IUiDispatcher dispatcher,
        ICompletionNotificationService completion,
        ILogger<DebloatViewModel> logger)
    {
        _dispatcher = dispatcher;
        _completion = completion;
        _logger = logger;

        foreach (var def in WindowsDebloatCatalog.DefaultBloatware)
        {
            Items.Add(new SelectableDebloatItem(def, NotifySelectionChanged));
        }
    }

    public ObservableCollection<SelectableDebloatItem> Items { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanClean))]
    public partial bool DisableBackgroundAds { get; set; } = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotBusy))]
    [NotifyPropertyChangedFor(nameof(BusyDimOpacity))]
    [NotifyPropertyChangedFor(nameof(CanClean))]
    [NotifyPropertyChangedFor(nameof(ProgressVisibility))]
    public partial bool IsCleaning { get; set; }

    public bool IsNotBusy => !IsCleaning;
    public double BusyDimOpacity => IsCleaning ? 0.55 : 1.0;

    public Visibility ProgressVisibility => IsCleaning ? Visibility.Visible : Visibility.Collapsed;

    [ObservableProperty]
    public partial string StatusText { get; set; } = "Đang kiểm tra các app rác / quảng cáo trên máy...";

    [ObservableProperty]
    public partial string PresentCountText { get; set; } = "0 app rác";

    [ObservableProperty]
    public partial bool IsNotificationOpen { get; set; }

    [ObservableProperty]
    public partial string NotificationTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NotificationMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial InfoBarSeverity NotificationSeverity { get; set; } = InfoBarSeverity.Success;

    public bool CanClean =>
        !IsCleaning && (Items.Any(i => i.IsSelected && i.IsPresentOnMachine) || DisableBackgroundAds);

    private void NotifySelectionChanged() => OnPropertyChanged(nameof(CanClean));

    public async Task EnsureScannedAsync()
    {
        if (_hasScannedOnce || IsCleaning)
        {
            return;
        }

        await ScanBloatwareCoreAsync();
    }

    [RelayCommand]
    public async Task ScanBloatwareAsync()
    {
        if (IsCleaning)
        {
            return;
        }

        await ScanBloatwareCoreAsync();
    }

    private async Task ScanBloatwareCoreAsync()
    {
        _hasScannedOnce = true;

        StatusText = "Đang quét danh sách app rác / quảng cáo đang cài trên Windows...";
        var presentNames = await Task.Run(() =>
        {
            try
            {
                var pm = new PackageManager();
                return pm.FindPackagesForUser(string.Empty)
                    .Select(p => p.Id.Name)
                    .ToList();
            }
            catch
            {
                return new List<string>();
            }
        });

        var presentCount = 0;
        foreach (var item in Items)
        {
            var isPresent = presentNames.Any(n => n.Contains(item.PackagePattern, StringComparison.OrdinalIgnoreCase));
            item.IsPresentOnMachine = isPresent;
            item.IsSelected = isPresent;
            if (isPresent)
            {
                presentCount++;
            }
        }

        PresentCountText = $"{presentCount} app rác đang có";
        StatusText = presentCount > 0
            ? $"Phát hiện {presentCount} app rác / quảng cáo đang chiếm dung lượng & chạy nền trên máy."
            : "Máy hiện tại khá sạch — không phát hiện app rác nào trong danh sách.";
        OnPropertyChanged(nameof(CanClean));
    }

    [RelayCommand]
    private void SelectAllPresent()
    {
        foreach (var item in Items.Where(i => i.IsPresentOnMachine))
        {
            item.IsSelected = true;
        }
    }

    [RelayCommand]
    private void ClearSelection()
    {
        foreach (var item in Items)
        {
            item.IsSelected = false;
        }
    }

    [RelayCommand]
    private async Task CleanSelectedAsync()
    {
        if (!CanClean)
        {
            return;
        }

        var selectedPatterns = Items
            .Where(i => i.IsSelected && i.IsPresentOnMachine)
            .Select(i => i.PackagePattern)
            .ToList();
        var disableAds = DisableBackgroundAds;

        IsCleaning = true;
        IsNotificationOpen = false;
        StatusText = $"Đang gỡ bỏ {selectedPatterns.Count} app rác & tối ưu chạy nền...";

        try
        {
            var script = WindowsDebloatCatalog.BuildDebloatPowerShellBlock(selectedPatterns, disableAds);
            var tempPs1 = Path.Combine(Path.GetTempPath(), $"lkpcgs-debloat-{Guid.NewGuid():N}.ps1");
            await File.WriteAllTextAsync(tempPs1, script);

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = $"-NoProfile -ExecutionPolicy Bypass -File \"{tempPs1}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                };
                using var proc = Process.Start(psi);
                if (proc is not null)
                {
                    await proc.WaitForExitAsync();
                }
            }
            finally
            {
                if (File.Exists(tempPs1))
                {
                    File.Delete(tempPs1);
                }
            }

            await Task.Delay(500);
            await ScanBloatwareCoreAsync();
            NotificationTitle = "Dọn dẹp hoàn tất";
            NotificationMessage = $"Đã gỡ {selectedPatterns.Count} app rác được chọn{(disableAds ? " và tắt tự tải app quảng cáo nền" : string.Empty)}.";
            NotificationSeverity = InfoBarSeverity.Success;
            IsNotificationOpen = true;
            StatusText = NotificationMessage;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Quá trình dọn app rác gặp lỗi.");
            NotificationTitle = "Lỗi dọn dẹp";
            NotificationMessage = ex.Message;
            NotificationSeverity = InfoBarSeverity.Error;
            IsNotificationOpen = true;
            StatusText = $"Lỗi: {ex.Message}";
        }
        finally
        {
            IsCleaning = false;
        }

        if (IsNotificationOpen)
        {
            await _completion.ShowCompletionAsync(NotificationTitle, NotificationMessage, NotificationSeverity);
        }
    }
}
