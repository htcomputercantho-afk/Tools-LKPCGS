using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using LinhKienPCGiaSi.WindowsInstaller.Core.Common;
using LinhKienPCGiaSi.WindowsInstaller.Core.Enums;
using LinhKienPCGiaSi.WindowsInstaller.Core.Models;
using LinhKienPCGiaSi.WindowsInstaller.Core.Services;
using LinhKienPCGiaSi.WindowsInstaller.Infrastructure.Hardware;
using LinhKienPCGiaSi.WindowsInstaller.Infrastructure.Storage;
using LinhKienPCGiaSi.WindowsInstaller.Infrastructure.Updates;
using LinhKienPCGiaSi.WindowsInstaller.Infrastructure.WindowsSystem;
using LinhKienPCGiaSi.WinPE.Engine;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Win32;

namespace LinhKienPCGiaSi.PeApp;

public sealed partial class PePartitionItem : ObservableObject
{
    private static readonly Brush DeleteStrip = new SolidColorBrush(Color.FromRgb(220, 38, 38));
    private static readonly Brush ProtectStrip = new SolidColorBrush(Color.FromRgb(22, 163, 74));
    private static readonly Brush DeleteTint = new SolidColorBrush(Color.FromArgb(24, 220, 38, 38));
    private static readonly Brush ProtectTint = new SolidColorBrush(Color.FromArgb(24, 22, 163, 74));
    private static readonly Brush DeleteBorder = new SolidColorBrush(Color.FromArgb(120, 220, 38, 38));
    private static readonly Brush ProtectBorder = new SolidColorBrush(Color.FromArgb(120, 22, 163, 74));

    public PePartitionItem(PartitionInfo info)
    {
        Source = info;
        DisplayTitle = string.IsNullOrWhiteSpace(info.DriveLetter)
            ? (info.Label ?? info.PartitionType)
            : $"{info.Label ?? info.PartitionType} ({info.DriveLetter})";
        SizeText = ByteSizeFormatter.Format(info.SizeBytes);
        MarkedForDeletion = info.IsSystem || info.IsHidden;
    }

    public PartitionInfo Source { get; }
    public string DisplayTitle { get; }
    public string SizeText { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    [NotifyPropertyChangedFor(nameof(StripBrush))]
    [NotifyPropertyChangedFor(nameof(TileBackgroundBrush))]
    [NotifyPropertyChangedFor(nameof(TileBorderBrush))]
    public partial bool MarkedForDeletion { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanToggle))]
    public partial bool IsLocked { get; set; }

    public bool CanToggle => !IsLocked;
    public string StatusText => MarkedForDeletion ? "Sẽ xóa khi cài" : "Giữ dữ liệu";
    public Brush StripBrush => MarkedForDeletion ? DeleteStrip : ProtectStrip;
    public Brush TileBackgroundBrush => MarkedForDeletion ? DeleteTint : ProtectTint;
    public Brush TileBorderBrush => MarkedForDeletion ? DeleteBorder : ProtectBorder;
}

public sealed partial class PeDiskItem : ObservableObject
{
    public PeDiskItem(PhysicalDiskInfo disk)
    {
        Source = disk;
        HeaderTitle = $"Disk {disk.Number} · {disk.Model}";
        SpecText = $"{disk.MediaType} · {disk.BusType} · {disk.PartitionStyle} · {disk.Partitions.Count} phân vùng";
        SizeText = ByteSizeFormatter.Format(disk.SizeBytes);
        foreach (var p in disk.Partitions)
        {
            Partitions.Add(new PePartitionItem(p));
        }
    }

    public PhysicalDiskInfo Source { get; }
    public string HeaderTitle { get; }
    public string SpecText { get; }
    public string SizeText { get; }
    public ObservableCollection<PePartitionItem> Partitions { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CardBorderBrush))]
    [NotifyPropertyChangedFor(nameof(CardBackgroundBrush))]
    [NotifyPropertyChangedFor(nameof(SelectedPanelVisibility))]
    public partial bool IsSelected { get; set; }

    [ObservableProperty]
    public partial bool CleanEntireDisk { get; set; }

    partial void OnCleanEntireDiskChanged(bool value)
    {
        foreach (var p in Partitions)
        {
            p.IsLocked = value;
            if (value)
            {
                p.MarkedForDeletion = true;
            }
            else
            {
                p.MarkedForDeletion = p.Source.IsSystem || p.Source.IsHidden;
            }
        }
    }

    public Brush CardBorderBrush => IsSelected
        ? new SolidColorBrush(Color.FromRgb(0, 103, 192))
        : new SolidColorBrush(Color.FromRgb(226, 232, 240));

    public Brush CardBackgroundBrush => IsSelected
        ? new SolidColorBrush(Color.FromArgb(14, 0, 103, 192))
        : Brushes.White;

    public Visibility SelectedPanelVisibility => IsSelected ? Visibility.Visible : Visibility.Collapsed;
}

public sealed partial class PeBasicAppItem : ObservableObject
{
    public PeBasicAppItem(BasicAppDefinition def)
    {
        WingetId = def.WingetId;
        DisplayName = def.DisplayName;
        IsSelected = def.DefaultSelected;
    }

    public string WingetId { get; }
    public string DisplayName { get; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

public sealed record PeOfficeEditionOption(string ProductId, string DisplayName);

public sealed partial class PeOfficeAppItem : ObservableObject
{
    public PeOfficeAppItem(string appId, string displayName, bool isIncluded)
    {
        AppId = appId;
        DisplayName = displayName;
        IsIncluded = isIncluded;
    }

    public string AppId { get; }
    public string DisplayName { get; }

    [ObservableProperty]
    public partial bool IsIncluded { get; set; }
}

public sealed record PeDriveIsoItem(RemoteIsoFile File, string DisplayText);

public sealed record PeEditionItem(WindowsImageEdition Edition, string DisplayText);

public sealed class PeBitLockerItem
{
    public PeBitLockerItem(string driveLetter, bool isEncrypted)
    {
        DriveLetter = driveLetter;
        IsEncrypted = isEncrypted;
    }

    public string DriveLetter { get; }
    public bool IsEncrypted { get; }
    public string Summary => IsEncrypted ? $"{DriveLetter} — Đang bật BitLocker / Mã hóa" : $"{DriveLetter} — Đã tắt";
    public Visibility DisableButtonVisibility => IsEncrypted ? Visibility.Visible : Visibility.Collapsed;
}

public partial class MainWindow : Window
{
    private readonly HardwareService _hardware = new();
    private readonly WindowsImageService _imageService = new();
    private readonly BitLockerService _bitLocker = new(NullLogger<BitLockerService>.Instance);
    private readonly DeploymentPlanService _planService = new();
    private readonly GoogleDriveIsoService _driveService = new(new JsonSettingsService(), NullLogger<GoogleDriveIsoService>.Instance);
    private readonly IsoDownloadService _isoDownloadService = new(NullLogger<IsoDownloadService>.Instance);
    private readonly GitHubAppUpdateService _updateService = new(NullLogger<GitHubAppUpdateService>.Instance);
    private readonly ObservableCollection<PeDiskItem> _disks = [];
    private readonly ObservableCollection<PeBasicAppItem> _apps = [];
    private readonly ObservableCollection<PeOfficeAppItem> _officeApps = [];
    private CancellationTokenSource? _downloadCts;
    private readonly bool _isWinPe;

    public MainWindow()
    {
        InitializeComponent();

        _isWinPe = WinPeDeploymentRunner.IsRunningInWinPe();
        if (_isWinPe)
        {
            EnvBadgeBorder.Background = new SolidColorBrush(Color.FromRgb(220, 252, 231));
            EnvBadgeText.Foreground = new SolidColorBrush(Color.FromRgb(22, 101, 52));
            EnvBadgeText.Text = "Môi trường WinPE (Sẵn sàng cài đặt)";
        }
        else
        {
            EnvBadgeBorder.Background = new SolidColorBrush(Color.FromRgb(219, 234, 254));
            EnvBadgeText.Foreground = new SolidColorBrush(Color.FromRgb(29, 78, 216));
            EnvBadgeText.Text = "Đang chạy trên Windows (Chế độ xem trước)";
            DeployBtn.Content = "Xem trước kịch bản cài đặt";
        }

        foreach (var app in BasicAppCatalog.DefaultApps)
        {
            _apps.Add(new PeBasicAppItem(app));
        }
        BasicAppsList.ItemsSource = _apps;
        DisksList.ItemsSource = _disks;
        DownloadFolderBox.Text = ResolveDefaultDownloadFolder();

        var officeEditions = new PeOfficeEditionOption[]
        {
            new("ProPlus2024Volume", "Office LTSC 2024 Professional Plus"),
            new("ProPlus2021Volume", "Office LTSC 2021 Professional Plus"),
            new("ProPlus2019Volume", "Office Professional Plus 2019"),
            new("ProPlusRetail", "Office Professional Plus 2016 (Click-to-Run)"),
            new("O365ProPlusRetail", "Microsoft 365 Apps for Enterprise"),
        };
        OfficeEditionCombo.ItemsSource = officeEditions;
        OfficeEditionCombo.SelectedIndex = 1;

        foreach (var item in new (string Id, string Name, bool Included)[]
        {
            ("Word", "Word", true),
            ("Excel", "Excel", true),
            ("PowerPoint", "PowerPoint", true),
            ("Outlook", "Outlook", false),
            ("Access", "Access", false),
            ("Publisher", "Publisher", false),
            ("OneNote", "OneNote", false),
            ("OneDrive", "OneDrive", false),
        })
        {
            _officeApps.Add(new PeOfficeAppItem(item.Id, item.Name, item.Included));
        }
        OfficeAppsList.ItemsSource = _officeApps;

        ContentRendered += (_, _) =>
        {
            _ = InitializeAsync();
        };
    }

    private async Task InitializeAsync()
    {
        var t1 = Task.Run(DetectWin11HardwareValue);
        var t2 = RefreshDisksAsync();
        var t3 = RefreshBitLockerAsync();

        var needBypass = await t1;
        BypassWin11Check.IsChecked = needBypass;
        ScanWindowsTargets();
        await Task.WhenAll(t2, t3);
    }

    private static bool DetectWin11HardwareValue()
    {
        var hasSecureBoot = false;
        var hasTpm20 = false;
        try
        {
            using var sbKey = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State");
            hasSecureBoot = sbKey?.GetValue("UEFISecureBootEnabled") is int sbVal && sbVal == 1;
        }
        catch { }

        try
        {
            using var searcher = new ManagementObjectSearcher(
                @"root\CIMV2\Security\MicrosoftTpm",
                "SELECT SpecVersion, IsEnabled_InitialValue, IsActivated_InitialValue FROM Win32_Tpm");
            foreach (var obj in searcher.Get())
            {
                var spec = obj["SpecVersion"]?.ToString() ?? string.Empty;
                var enabled = obj["IsEnabled_InitialValue"] as bool? ?? false;
                var activated = obj["IsActivated_InitialValue"] as bool? ?? false;
                if (enabled && activated && spec.StartsWith("2.0", StringComparison.OrdinalIgnoreCase))
                {
                    hasTpm20 = true;
                    break;
                }
            }
        }
        catch { }

        return !(hasSecureBoot && hasTpm20);
    }

    private async Task RefreshDisksAsync()
    {
        try
        {
            var disks = await Task.Run(() => _hardware.GetPhysicalDisksAsync());
            _disks.Clear();
            foreach (var d in disks)
            {
                _disks.Add(new PeDiskItem(d));
            }
            if (_disks.Count > 0)
            {
                DisksList.SelectedIndex = 0;
            }
        }
        catch (Exception ex)
        {
            AppendLog($"[LOI] Khong quet duoc o cung: {ex.Message}");
        }
    }

    private void OnDisksListPreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
    {
        e.Handled = true;
        MainScrollViewer.ScrollToVerticalOffset(MainScrollViewer.VerticalOffset - e.Delta);
    }

    private void OnDiskSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var selected = DisksList.SelectedItem as PeDiskItem;
        foreach (var d in _disks)
        {
            d.IsSelected = ReferenceEquals(d, selected);
        }
    }

    private void UpdateStepsLockState()
    {
        var unlocked = !string.IsNullOrWhiteSpace(ImagePathBox.Text) && EditionCombo.SelectedItem is PeEditionItem;
        Step1LockBanner.Visibility = unlocked ? Visibility.Collapsed : Visibility.Visible;
        Step2Card.IsEnabled = unlocked;
        Step2Card.Opacity = unlocked ? 1.0 : 0.45;
        Step3Card.IsEnabled = unlocked;
        Step3Card.Opacity = unlocked ? 1.0 : 0.45;
    }

    private void OnOfficeCheckChanged(object sender, RoutedEventArgs e)
    {
        OfficeOptionsPanel.Visibility = OfficeCheck.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void OnRefreshDisksClick(object sender, RoutedEventArgs e) => await RefreshDisksAsync();

    private static string ResolveDefaultDownloadFolder()
    {
        try
        {
            var candidate = DriveInfo.GetDrives()
                .Where(d => d.IsReady && d.DriveType is DriveType.Fixed or DriveType.Removable
                    && !string.Equals(d.Name, "X:\\", StringComparison.OrdinalIgnoreCase)
                    && d.AvailableFreeSpace >= 8L * 1024 * 1024 * 1024)
                .OrderByDescending(d => d.AvailableFreeSpace)
                .FirstOrDefault();
            if (candidate is not null)
            {
                return Path.Combine(candidate.Name, "LinhKienPCGiaSi-ISO");
            }
        }
        catch { }
        return @"D:\LinhKienPCGiaSi-ISO";
    }

    private async void OnIsoSourceModeChanged(object sender, RoutedEventArgs e)
    {
        if (LocalIsoPanel is null || DriveIsoPanel is null)
        {
            return;
        }
        var isDrive = DriveIsoRadio.IsChecked == true;
        LocalIsoPanel.Visibility = isDrive ? Visibility.Collapsed : Visibility.Visible;
        DriveIsoPanel.Visibility = isDrive ? Visibility.Visible : Visibility.Collapsed;
        if (isDrive && DriveIsoCombo.ItemsSource is null)
        {
            await LoadDriveIsoListAsync();
        }
    }

    private async void OnDriveOsFolderChanged(object sender, RoutedEventArgs e)
    {
        if (IsLoaded && DriveIsoRadio.IsChecked == true)
        {
            await LoadDriveIsoListAsync();
        }
    }

    private async void OnRefreshDriveIsoClick(object sender, RoutedEventArgs e) => await LoadDriveIsoListAsync();

    private async Task LoadDriveIsoListAsync()
    {
        var folder = Win10FolderRadio.IsChecked == true ? "10" : "11";
        DriveIsoCombo.ItemsSource = null;
        DriveIsoCombo.IsEnabled = false;
        try
        {
            var files = await Task.Run(() => _driveService.ListIsoFilesAsync(folder));
            var items = files
                .Select(f => new PeDriveIsoItem(f, $"{f.Name} ({ByteSizeFormatter.Format(f.SizeBytes)})"))
                .ToList();
            DriveIsoCombo.ItemsSource = items;
            if (items.Count > 0)
            {
                DriveIsoCombo.SelectedIndex = 0;
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Không tải được danh sách ISO từ Google Drive (kiểm tra kết nối mạng): {ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            DriveIsoCombo.IsEnabled = true;
        }
    }

    private void OnBrowseDownloadFolderClick(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Chọn thư mục lưu tệp ISO" };
        if (dlg.ShowDialog() == true)
        {
            DownloadFolderBox.Text = dlg.FolderName;
        }
    }

    private async void OnDownloadIsoClick(object sender, RoutedEventArgs e)
    {
        if (DriveIsoCombo.SelectedItem is not PeDriveIsoItem selected)
        {
            MessageBox.Show("Vui lòng chọn tệp ISO cần tải.", "Thiếu thông tin", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var folder = string.IsNullOrWhiteSpace(DownloadFolderBox.Text) ? ResolveDefaultDownloadFolder() : DownloadFolderBox.Text.Trim();
        Directory.CreateDirectory(folder);

        _downloadCts?.Cancel();
        _downloadCts?.Dispose();
        _downloadCts = new CancellationTokenSource();

        DownloadIsoBtn.IsEnabled = false;
        CancelDownloadIsoBtn.Visibility = Visibility.Visible;
        CancelDownloadIsoBtn.IsEnabled = true;
        DownloadProgressPanel.Visibility = Visibility.Visible;
        DownloadProgressBar.Value = 0;
        DownloadStatusText.Text = $"Đang tải {selected.File.Name}...";

        try
        {
            var progress = new Progress<IsoDownloadProgress>(p =>
            {
                if (p.TotalBytes is > 0)
                {
                    DownloadProgressBar.Value = Math.Clamp((double)p.BytesReceived / p.TotalBytes.Value * 100.0, 0, 100);
                }
                var speedMb = p.BytesPerSecond / (1024.0 * 1024.0);
                DownloadStatusText.Text = $"Đã tải {ByteSizeFormatter.Format(p.BytesReceived)} / {ByteSizeFormatter.Format(p.TotalBytes ?? 0)} ({speedMb:F1} MB/s)";
            });

            var downloadedPath = await _isoDownloadService.DownloadAsync(selected.File.DownloadUri, folder, selected.File.Name, progress, _downloadCts.Token);
            ImagePathBox.Text = downloadedPath;
            DownloadStatusText.Text = $"Đã tải xong: {downloadedPath}";
            await LoadEditionsFromPathAsync(downloadedPath);
        }
        catch (OperationCanceledException)
        {
            DownloadStatusText.Text = "Đã hủy tải ISO.";
            DownloadProgressBar.Value = 0;
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Lỗi tải ISO: {ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            DownloadIsoBtn.IsEnabled = true;
            CancelDownloadIsoBtn.Visibility = Visibility.Collapsed;
            _downloadCts?.Dispose();
            _downloadCts = null;
        }
    }

    private void OnCancelDownloadIsoClick(object sender, RoutedEventArgs e)
    {
        CancelDownloadIsoBtn.IsEnabled = false;
        DownloadStatusText.Text = "Đang hủy tải...";
        _downloadCts?.Cancel();
    }

    private async void OnBrowseImageClick(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Filter = "Windows Image (*.iso;*.wim;*.esd)|*.iso;*.wim;*.esd|All files (*.*)|*.*",
            Title = "Chọn tệp bộ cài Windows",
        };
        if (dlg.ShowDialog() != true)
        {
            return;
        }

        ImagePathBox.Text = dlg.FileName;
        await LoadEditionsFromPathAsync(dlg.FileName);
    }

    private async Task LoadEditionsFromPathAsync(string imagePath)
    {
        EditionCombo.ItemsSource = null;
        EditionCombo.IsEnabled = false;
        AppendLog($"-> Dang doc danh sach phien ban tu: {imagePath}");
        try
        {
            var editions = await Task.Run(() => _imageService.GetEditionsAsync(imagePath));
            var items = editions
                .Select(ed => new PeEditionItem(
                    ed,
                    $"Index {ed.Index} · {ed.Name} ({ByteSizeFormatter.Format(ed.SizeBytes)})"))
                .ToList();
            EditionCombo.ItemsSource = items;
            if (items.Count > 0)
            {
                EditionCombo.SelectedIndex = 0;
            }
            UpdateStepsLockState();
            AppendLog($"-> Tim thay {items.Count} phien ban Windows.");
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Không đọc được bộ cài: {ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            EditionCombo.IsEnabled = true;
        }
    }

    private async void OnStartDeployClick(object sender, RoutedEventArgs e)
    {
        var imagePath = ImagePathBox.Text;
        var edition = (EditionCombo.SelectedItem as PeEditionItem)?.Edition;
        var disk = DisksList.SelectedItem as PeDiskItem;

        if (string.IsNullOrWhiteSpace(imagePath) || edition is null || disk is null)
        {
            MessageBox.Show("Vui lòng chọn đầy đủ tệp ISO/WIM/ESD, phiên bản Windows và ổ cứng đích.", "Thiếu thông tin", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_isWinPe)
        {
            var confirm = MessageBox.Show(
                $"Xác nhận cài đặt {edition.Name} lên Disk {disk.Source.Number} ({disk.Source.Model})?\nCác phân vùng đánh dấu Đỏ sẽ bị XÓA sạch!",
                "Xác nhận cài đặt Windows",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes)
            {
                return;
            }
        }

        DeployBtn.IsEnabled = false;
        LogBox.Visibility = Visibility.Visible;
        LogBox.Clear();
        string? mountedIsoPath = null;

        try
        {
            var applyImagePath = imagePath;
            if (string.Equals(Path.GetExtension(imagePath), ".iso", StringComparison.OrdinalIgnoreCase) && _isWinPe)
            {
                AppendLog("-> Dang mount tep ISO...");
                var mountedDrive = await MountIsoAsync(imagePath);
                if (string.IsNullOrWhiteSpace(mountedDrive))
                {
                    MessageBox.Show("Không mount được tệp ISO trong WinPE này. Hãy dùng file install.wim/install.esd trực tiếp hoặc mount ISO trước bằng UltraISO/ImDisk.", "Lỗi Mount ISO", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                mountedIsoPath = imagePath;
                var wim = Path.Combine($"{mountedDrive}:\\", "sources", "install.wim");
                var esd = Path.Combine($"{mountedDrive}:\\", "sources", "install.esd");
                applyImagePath = File.Exists(wim) ? wim : File.Exists(esd) ? esd : throw new FileNotFoundException("Không tìm thấy sources\\install.wim hoặc install.esd trong ISO.");
                AppendLog($"-> Da tim thay bo cai: {applyImagePath}");
            }

            var firmware = DetectFirmwareType();
            var plan = new DeploymentPlan(
                PlanId: Guid.NewGuid().ToString("N"),
                CreatedAtUtc: DateTimeOffset.UtcNow,
                HostFirmware: firmware,
                ImageSource: new DeploymentImageSource(applyImagePath, edition.Index, edition.Name, edition.Architecture),
                TargetDisk: new DeploymentDiskFingerprint(
                    disk.Source.Number,
                    disk.Source.UniqueId,
                    disk.Source.SerialNumber,
                    disk.Source.Model,
                    disk.Source.SizeBytes,
                    disk.Source.PartitionStyle),
                CleanEntireDisk: disk.CleanEntireDisk,
                Partitions: disk.Partitions.Select(p => new DeploymentPartitionAction(
                    p.Source.Index,
                    p.Source.PartitionGuid,
                    p.Source.OffsetBytes,
                    p.Source.SizeBytes,
                    p.Source.PartitionType,
                    p.MarkedForDeletion)).ToList(),
                Staging: new DeploymentStagingPlan(StagingStrategy.DirectSource, null, "LinhKienPCGiaSi-Staging", false),
                Drivers: new DeploymentDriverPackage("Drivers", 0, 0),
                BackupAllDrivers: false,
                CheckAndDisableBitLocker: true,
                PostInstallWingetIds: _apps.Where(a => a.IsSelected).Select(a => a.WingetId).ToList(),
                Office: new OfficeInstallPlan(
                    OfficeCheck.IsChecked == true,
                    (OfficeEditionCombo.SelectedItem as PeOfficeEditionOption)?.ProductId ?? "ProPlus2021Volume",
                    _officeApps.Where(a => !a.IsIncluded).Select(a => a.AppId).ToList()),
                UnattendOobe: new UnattendOobePlan(
                    UnattendCheck.IsChecked == true,
                    string.IsNullOrWhiteSpace(AccountNameBox.Text) ? "User" : AccountNameBox.Text.Trim(),
                    true),
                ApplyTechnicianTweaks: TweaksCheck.IsChecked == true,
                RemoveBloatware: DebloatCheck.IsChecked == true,
                BypassWin11Requirements: BypassWin11Check.IsChecked == true);

            var oldOut = Console.Out;
            var oldErr = Console.Error;
            using var writer = new CallbackTextWriter(AppendLog);
            Console.SetOut(writer);
            Console.SetError(writer);

            int code;
            try
            {
                var runner = new WinPeDeploymentRunner(_planService, _hardware);
                code = await Task.Run(() => runner.RunPlanDirectAsync(plan, driverDir: null, execute: _isWinPe, autoReboot: false));
            }
            finally
            {
                Console.SetOut(oldOut);
                Console.SetError(oldErr);
            }

            if (code == 0)
            {
                if (_isWinPe)
                {
                    RebootBtn.Visibility = Visibility.Visible;
                }
                MessageBox.Show(
                    _isWinPe ? "Cài đặt Windows hoàn tất! Bạn có thể bấm 'Khởi động lại vào Windows mới' để tiếp tục." : "Kiểm tra kịch bản cài đặt hợp lệ! (Xem chi tiết ở khung nhật ký bên dưới).",
                    "Hoàn tất",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            else
            {
                MessageBox.Show($"Tiến trình kết thúc với mã {code}. Vui lòng kiểm tra nhật ký.", "Cảnh báo", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        catch (Exception ex)
        {
            AppendLog($"[LOI] {ex.Message}");
            MessageBox.Show(ex.Message, "Lỗi triển khai", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            if (mountedIsoPath is not null)
            {
                await DismountIsoAsync(mountedIsoPath);
            }
            DeployBtn.IsEnabled = true;
        }
    }

    private async void OnCheckUpdateClick(object sender, RoutedEventArgs e)
    {
        UpdateBtn.IsEnabled = false;
        UpdateBtn.Content = "Đang kiểm tra...";
        try
        {
            var info = await _updateService.CheckForUpdateAsync();
            if (!info.IsUpdateAvailable)
            {
                MessageBox.Show($"Bạn đang dùng phiên bản mới nhất (v{info.CurrentVersion}).", "Cập nhật Tools-LKPCGS-PE", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var notes = string.IsNullOrWhiteSpace(info.ReleaseNotes) ? "" : $"\n\nThay đổi:\n{info.ReleaseNotes}";
            var confirm = MessageBox.Show(
                $"Đã có bản mới v{info.LatestVersion} (hiện tại: v{info.CurrentVersion}).{notes}\n\nBạn có muốn tải và cập nhật ngay không?",
                "Có bản cập nhật mới",
                MessageBoxButton.YesNo,
                MessageBoxImage.Information);
            if (confirm != MessageBoxResult.Yes)
            {
                return;
            }

            UpdateBtn.Content = "Đang tải...";
            var progress = new Progress<AppUpdateDownloadProgress>(p =>
            {
                if (p.TotalBytes > 0)
                {
                    var pct = Math.Clamp((int)(p.BytesReceived * 100.0 / p.TotalBytes), 0, 100);
                    UpdateBtn.Content = $"Đang tải {pct}%";
                }
            });
            await _updateService.DownloadAndApplyUpdateAsync(info, progress);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Không kiểm tra/cập nhật được (kiểm tra kết nối mạng): {ex.Message}", "Lỗi cập nhật", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            UpdateBtn.IsEnabled = true;
            UpdateBtn.Content = "Cập nhật";
        }
    }

    private void OnRebootClick(object sender, RoutedEventArgs e)
    {
        Process.Start(new ProcessStartInfo("wpeutil.exe", "reboot") { UseShellExecute = false, CreateNoWindow = true });
    }

    private void ScanWindowsTargets()
    {
        var targets = DriveInfo.GetDrives()
            .Where(d => d.IsReady && d.DriveType == DriveType.Fixed
                && !string.Equals(d.Name, "X:\\", StringComparison.OrdinalIgnoreCase)
                && Directory.Exists(Path.Combine(d.Name, "Windows")))
            .Select(d => d.Name.TrimEnd('\\'))
            .ToList();
        TargetWinCombo.ItemsSource = targets;
        if (targets.Count > 0)
        {
            TargetWinCombo.SelectedIndex = 0;
        }
    }

    private void OnScanWindowsTargetsClick(object sender, RoutedEventArgs e) => ScanWindowsTargets();

    private string? GetSelectedTargetDrive()
    {
        if (TargetWinCombo.SelectedItem is string drive && !string.IsNullOrWhiteSpace(drive))
        {
            return drive;
        }
        UtilityStatusText.Text = "Không tìm thấy phân vùng chứa Windows nào (hoặc hãy bấm Quét lại).";
        return null;
    }

    private async void OnRepairBootClick(object sender, RoutedEventArgs e)
    {
        var drive = GetSelectedTargetDrive();
        if (drive is null)
        {
            return;
        }

        var winDir = Path.Combine(drive + "\\", "Windows");
        UtilityStatusText.Text = $"Đang nạp lại Boot cho {winDir}...";
        try
        {
            var firmware = DetectFirmwareType();
            var fwArg = firmware == FirmwareType.Bios ? "BIOS" : "UEFI";
            var (exit, output) = await RunSimpleToolAsync("bcdboot.exe", $"\"{winDir}\" /f {fwArg}");
            UtilityStatusText.Text = exit == 0
                ? $"[OK] Đã nạp lại Boot ({fwArg}) thành công cho {winDir}.\n{output}"
                : $"[LỖI] bcdboot trả về mã {exit}: {output}";
        }
        catch (Exception ex)
        {
            UtilityStatusText.Text = $"Lỗi sửa Boot: {ex.Message}";
        }
    }

    private async void OnSfcOfflineClick(object sender, RoutedEventArgs e)
    {
        var drive = GetSelectedTargetDrive();
        if (drive is null)
        {
            return;
        }

        var isOnlineTarget = !_isWinPe && string.Equals(drive, Path.GetPathRoot(Environment.SystemDirectory)?.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        UtilityStatusText.Text = isOnlineTarget
            ? $"Đang chạy SFC Online kiểm tra & sửa file hệ thống trên {drive} (vui lòng đợi 1–3 phút)..."
            : $"Đang chạy SFC Offline kiểm tra & sửa file hệ thống trên {drive} (vui lòng đợi 1–3 phút)...";
        try
        {
            var args = isOnlineTarget
                ? "/scannow"
                : $"/scannow /offbootdir={drive}\\ /offwindir={drive}\\Windows";
            var (exit, output) = await RunSimpleToolAsync("sfc.exe", args);
            UtilityStatusText.Text = exit == 0
                ? $"[OK] SFC Offline hoàn tất trên {drive}.\n{output}"
                : $"[CẢNH BÁO] SFC kết thúc với mã {exit}.\n{output}";
        }
        catch (Exception ex)
        {
            UtilityStatusText.Text = $"Lỗi chạy SFC: {ex.Message}";
        }
    }

    private async void OnCleanEmergencyClick(object sender, RoutedEventArgs e)
    {
        var drive = GetSelectedTargetDrive();
        if (drive is null)
        {
            return;
        }

        UtilityStatusText.Text = $"Đang dọn rác khẩn cấp trên {drive}...";
        long freedBytes = await Task.Run(() =>
        {
            long total = 0;
            string[] dirs =
            [
                Path.Combine(drive + "\\", "Windows", "Temp"),
                Path.Combine(drive + "\\", "Windows", "SoftwareDistribution", "Download"),
                Path.Combine(drive + "\\", "$Recycle.Bin"),
            ];

            foreach (var dir in dirs)
            {
                if (!Directory.Exists(dir))
                {
                    continue;
                }

                foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                {
                    try
                    {
                        var len = new FileInfo(file).Length;
                        File.Delete(file);
                        total += len;
                    }
                    catch { }
                }
            }
            return total;
        });

        UtilityStatusText.Text = $"[OK] Đã dọn sạch Temp / Cache Update / Thùng rác trên {drive}, giải phóng {ByteSizeFormatter.Format(freedBytes)}.";
    }

    private async void OnExportDriversOfflineClick(object sender, RoutedEventArgs e)
    {
        var drive = GetSelectedTargetDrive();
        if (drive is null)
        {
            return;
        }

        var dlg = new OpenFolderDialog { Title = "Chọn thư mục lưu Driver sao lưu" };
        if (dlg.ShowDialog() != true)
        {
            return;
        }

        var dest = Path.Combine(dlg.FolderName, "DriversBackup");
        Directory.CreateDirectory(dest);
        var isOnlineTarget = !_isWinPe && string.Equals(drive, Path.GetPathRoot(Environment.SystemDirectory)?.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        UtilityStatusText.Text = $"Đang sao lưu Driver từ {drive} sang {dest}...";
        var dismArgs = isOnlineTarget
            ? $"/Online /Export-Driver /Destination:\"{dest}\""
            : $"/Image:{drive}\\ /Export-Driver /Destination:\"{dest}\"";
        var (exit, output) = await RunSimpleToolAsync("dism.exe", dismArgs);
        UtilityStatusText.Text = exit == 0
            ? $"[OK] Đã sao lưu toàn bộ Driver từ {drive} vào {dest}."
            : $"[LỖI] DISM Export-Driver trả về mã {exit}: {output}";
    }

    private async void OnImportDriversOfflineClick(object sender, RoutedEventArgs e)
    {
        var drive = GetSelectedTargetDrive();
        if (drive is null)
        {
            return;
        }

        var dlg = new OpenFolderDialog { Title = "Chọn thư mục chứa Driver (.inf) cần nạp vào Windows" };
        if (dlg.ShowDialog() != true)
        {
            return;
        }

        var isOnlineTarget = !_isWinPe && string.Equals(drive, Path.GetPathRoot(Environment.SystemDirectory)?.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        UtilityStatusText.Text = $"Đang nạp Driver từ {dlg.FolderName} vào {drive}...";
        var dismArgs = isOnlineTarget
            ? $"/Online /Add-Driver /Driver:\"{dlg.FolderName}\" /Recurse"
            : $"/Image:{drive}\\ /Add-Driver /Driver:\"{dlg.FolderName}\" /Recurse";
        var (exit, output) = await RunSimpleToolAsync("dism.exe", dismArgs);
        UtilityStatusText.Text = exit == 0
            ? $"[OK] Đã nạp Driver vào {drive} thành công."
            : $"[CẢNH BÁO] DISM Add-Driver kết thúc với mã {exit}: {output}";
    }

    private void OnLaunchToolClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string exe)
        {
            try
            {
                Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                UtilityStatusText.Text = $"Không mở được {exe}: {ex.Message}";
            }
        }
    }

    private static async Task<(int ExitCode, string Output)> RunSimpleToolAsync(string fileName, string arguments)
    {
        var psi = new ProcessStartInfo(fileName, arguments)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        using var proc = Process.Start(psi);
        if (proc is null)
        {
            return (-1, string.Empty);
        }
        var outText = await proc.StandardOutput.ReadToEndAsync();
        await proc.WaitForExitAsync();
        return (proc.ExitCode, outText.Trim());
    }

    private async Task RefreshBitLockerAsync()
    {
        try
        {
            var items = await Task.Run(async () =>
            {
                var list = new List<PeBitLockerItem>();
                foreach (var d in DriveInfo.GetDrives().Where(x => x.DriveType == DriveType.Fixed && x.Name.Length >= 2))
                {
                    var drive = d.Name[..2];
                    var encrypted = await _bitLocker.IsEncryptedOrProtectedAsync(drive);
                    list.Add(new PeBitLockerItem(drive, encrypted));
                }
                return list;
            });
            BitLockerList.ItemsSource = items;
        }
        catch (Exception ex)
        {
            AppendLog($"[CANH BAO] Khong quet duoc BitLocker: {ex.Message}");
        }
    }

    private async void OnScanBitLockerClick(object sender, RoutedEventArgs e) => await RefreshBitLockerAsync();

    private async void OnDisableBitLockerClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string drive)
        {
            btn.IsEnabled = false;
            try
            {
                await _bitLocker.DisableAndWaitAsync(drive);
                await RefreshBitLockerAsync();
                MessageBox.Show($"Đã tắt BitLocker hoàn tất trên ổ {drive}.", "Thành công", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Lỗi tắt BitLocker", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFirmwareType(out uint firmwareType);

    private static FirmwareType DetectFirmwareType()
    {
        if (GetFirmwareType(out var ft))
        {
            return ft switch
            {
                1 => FirmwareType.Bios,
                2 => FirmwareType.Uefi,
                _ => FirmwareType.Uefi,
            };
        }
        return FirmwareType.Uefi;
    }

    private static async Task<string?> MountIsoAsync(string isoPath)
    {
        var escaped = isoPath.Replace("'", "''", StringComparison.Ordinal);
        var psi = new ProcessStartInfo(
            "powershell.exe",
            $"-NoProfile -Command \"$img = Mount-DiskImage -ImagePath '{escaped}' -PassThru; ($img | Get-Volume).DriveLetter\"")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            CreateNoWindow = true,
        };
        using var proc = Process.Start(psi);
        if (proc is null)
        {
            return null;
        }
        var output = await proc.StandardOutput.ReadToEndAsync();
        await proc.WaitForExitAsync();
        var letter = output.Trim().Split('\n', StringSplitOptions.RemoveEmptyEntries).LastOrDefault()?.Trim();
        return letter is { Length: 1 } && char.IsLetter(letter[0]) ? letter : null;
    }

    private static async Task DismountIsoAsync(string isoPath)
    {
        var escaped = isoPath.Replace("'", "''", StringComparison.Ordinal);
        var psi = new ProcessStartInfo("powershell.exe", $"-NoProfile -Command \"Dismount-DiskImage -ImagePath '{escaped}'\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using var proc = Process.Start(psi);
        if (proc is not null)
        {
            await proc.WaitForExitAsync();
        }
    }

    private void AppendLog(string text)
    {
        Dispatcher.Invoke(() =>
        {
            LogBox.AppendText(text + Environment.NewLine);
            LogBox.ScrollToEnd();
        });
    }

    private sealed class CallbackTextWriter(Action<string> onLine) : TextWriter
    {
        public override Encoding Encoding => Encoding.UTF8;
        public override void WriteLine(string? value)
        {
            if (value is not null)
            {
                onLine(value);
            }
        }
    }
}
