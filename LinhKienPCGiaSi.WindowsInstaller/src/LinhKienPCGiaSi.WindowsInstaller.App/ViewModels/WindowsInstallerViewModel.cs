using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LinhKienPCGiaSi.WindowsInstaller.App.Navigation;
using LinhKienPCGiaSi.WindowsInstaller.App.Services;
using LinhKienPCGiaSi.WindowsInstaller.Core.Common;
using LinhKienPCGiaSi.WindowsInstaller.Core.Enums;
using LinhKienPCGiaSi.WindowsInstaller.Core.Interfaces;
using LinhKienPCGiaSi.WindowsInstaller.Core.Models;
using LinhKienPCGiaSi.WindowsInstaller.Core.Services;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;

namespace LinhKienPCGiaSi.WindowsInstaller.App.ViewModels;

public sealed record DriveIsoDisplayItem(
    string FileId,
    string Name,
    string DisplayText,
    Uri DownloadUri);

public sealed partial class SelectableBasicAppItem : ObservableObject
{
    public SelectableBasicAppItem(BasicAppDefinition def)
    {
        WingetId = def.WingetId;
        DisplayName = def.DisplayName;
        Category = def.Category;
        IsSelected = def.DefaultSelected;
        IconGlyph = def.IconGlyph;
        IconBrush = StandaloneAppItem.ParseHexBrush(def.IconColorHex);
    }

    public string WingetId { get; }

    public string DisplayName { get; }

    public string Category { get; }

    public string IconGlyph { get; }

    public Microsoft.UI.Xaml.Media.SolidColorBrush IconBrush { get; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

public sealed record OfficeEditionOption(string ProductId, string DisplayName);

public sealed partial class SelectableOfficeAppItem : ObservableObject
{
    public SelectableOfficeAppItem(string appId, string displayName, bool defaultIncluded)
    {
        AppId = appId;
        DisplayName = displayName;
        IsIncluded = defaultIncluded;
    }

    public string AppId { get; }

    public string DisplayName { get; }

    [ObservableProperty]
    public partial bool IsIncluded { get; set; }
}

public sealed partial class InstallerPartitionItem : ObservableObject
{
    private readonly Action _onStateChanged;

    private static readonly Microsoft.UI.Xaml.Media.SolidColorBrush DeleteStripBrush =
        new(Windows.UI.Color.FromArgb(255, 220, 38, 38));
    private static readonly Microsoft.UI.Xaml.Media.SolidColorBrush ProtectStripBrush =
        new(Windows.UI.Color.FromArgb(255, 22, 163, 74));
    private static readonly Microsoft.UI.Xaml.Media.SolidColorBrush DeleteTintBrush =
        new(Windows.UI.Color.FromArgb(22, 220, 38, 38));
    private static readonly Microsoft.UI.Xaml.Media.SolidColorBrush ProtectTintBrush =
        new(Windows.UI.Color.FromArgb(22, 22, 163, 74));
    private static readonly Microsoft.UI.Xaml.Media.SolidColorBrush DeleteBorderBrush =
        new(Windows.UI.Color.FromArgb(110, 220, 38, 38));
    private static readonly Microsoft.UI.Xaml.Media.SolidColorBrush ProtectBorderBrush =
        new(Windows.UI.Color.FromArgb(110, 22, 163, 74));

    public InstallerPartitionItem(PartitionInfo info, double visualWidth, Action onStateChanged)
    {
        _onStateChanged = onStateChanged;
        VisualWidth = visualWidth;
        SourcePartition = info;
        SizeBytes = info.SizeBytes;
        Index = info.Index;
        DriveLetter = info.DriveLetter;
        Label = info.Label ?? info.PartitionType;
        FileSystem = string.IsNullOrWhiteSpace(info.FileSystem) ? "—" : info.FileSystem;
        SizeText = ByteSizeFormatter.Format(info.SizeBytes);
        PartitionType = info.PartitionType;
        IsHidden = info.IsHidden;
        IsSystem = info.IsSystem;
        IsBitLockerEncrypted = info.IsBitLockerEncrypted;
        OffsetText = $"Vị trí bắt đầu: {ByteSizeFormatter.Format(info.OffsetBytes)}";

        var shortGuid = !string.IsNullOrWhiteSpace(info.PartitionGuid) && info.PartitionGuid.Length > 10
            ? info.PartitionGuid.Trim('{', '}')[..8].ToUpperInvariant()
            : null;
        var isTempStaging = string.Equals(info.Label?.Trim(), "LKPCGS-STAGE", StringComparison.OrdinalIgnoreCase);
        var roleText = isTempStaging
            ? "Phân vùng tạm Staging"
            : info.IsSystem
                ? "Phân vùng Hệ điều hành"
                : info.IsHidden
                    ? "Phân vùng Ẩn hệ thống"
                    : "Phân vùng Dữ liệu";
        RoleAndGuidText = shortGuid is null ? roleText : $"{roleText} · ID: {shortGuid}…";

        BitLockerShortText = string.IsNullOrWhiteSpace(info.DriveLetter)
            ? "Phân vùng ẩn"
            : info.IsBitLockerEncrypted ? "BitLocker: Đang bật" : "BitLocker: Tắt";

        // Smart safe default: wipe OS, hidden system partitions, and any leftover LKPCGS-STAGE partition.
        MarkedForDeletion = info.IsSystem || info.IsHidden || isTempStaging;
    }

    public PartitionInfo SourcePartition { get; }

    public int Index { get; }

    public string? DriveLetter { get; }

    public string Label { get; }

    public string FileSystem { get; }

    public string SizeText { get; }

    public string OffsetText { get; }

    public string RoleAndGuidText { get; }

    public string BitLockerShortText { get; }

    public long SizeBytes { get; }

    public double VisualWidth { get; }

    [ObservableProperty]
    public partial double ProportionalBarWidth { get; set; } = 80;

    public string PartitionType { get; }

    public bool IsHidden { get; }

    public bool IsSystem { get; }

    public bool IsBitLockerEncrypted { get; }

    public Visibility BitLockerOnVisibility => IsBitLockerEncrypted ? Visibility.Visible : Visibility.Collapsed;

    public string DisplayTitle =>
        string.IsNullOrWhiteSpace(DriveLetter) ? Label : $"{Label} ({DriveLetter})";

    public string MetaLine => $"Partition {Index} · {PartitionType} · {FileSystem}";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ActionBadgeText))]
    [NotifyPropertyChangedFor(nameof(ActionShortText))]
    [NotifyPropertyChangedFor(nameof(DeleteBadgeVisibility))]
    [NotifyPropertyChangedFor(nameof(ProtectBadgeVisibility))]
    [NotifyPropertyChangedFor(nameof(HeaderStripBrush))]
    [NotifyPropertyChangedFor(nameof(TileBackgroundBrush))]
    [NotifyPropertyChangedFor(nameof(TileBorderBrush))]
    public partial bool MarkedForDeletion { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanToggleIndividually))]
    public partial bool IsLockedByCleanAll { get; set; }

    public bool CanToggleIndividually => !IsLockedByCleanAll;

    public string ActionBadgeText => MarkedForDeletion ? "Sẽ xóa khi cài" : "Bảo vệ dữ liệu";

    public string ActionShortText => MarkedForDeletion ? "Sẽ xóa" : "Giữ lại";

    public Microsoft.UI.Xaml.Media.SolidColorBrush HeaderStripBrush => MarkedForDeletion ? DeleteStripBrush : ProtectStripBrush;

    public Microsoft.UI.Xaml.Media.SolidColorBrush TileBackgroundBrush => MarkedForDeletion ? DeleteTintBrush : ProtectTintBrush;

    public Microsoft.UI.Xaml.Media.SolidColorBrush TileBorderBrush => MarkedForDeletion ? DeleteBorderBrush : ProtectBorderBrush;

    public Visibility DeleteBadgeVisibility => MarkedForDeletion ? Visibility.Visible : Visibility.Collapsed;

    public Visibility ProtectBadgeVisibility => MarkedForDeletion ? Visibility.Collapsed : Visibility.Visible;

    partial void OnMarkedForDeletionChanged(bool value) => _onStateChanged();
}

public sealed partial class InstallerDiskItem : ObservableObject
{
    private readonly Action _onPlanChanged;

    public InstallerDiskItem(PhysicalDiskInfo disk, Action onPlanChanged)
    {
        _onPlanChanged = onPlanChanged;
        SourceDisk = disk;
        DiskNumber = disk.Number;
        Model = disk.Model;
        SizeText = ByteSizeFormatter.Format(disk.SizeBytes);
        HealthStatus = disk.HealthStatus;

        var media = disk.MediaType switch
        {
            DiskMediaType.Ssd => "SSD",
            DiskMediaType.Hdd => "HDD",
            DiskMediaType.Removable => "Di động",
            _ => "Ổ đĩa",
        };
        var style = disk.PartitionStyle == PartitionStyle.Unknown
            ? string.Empty
            : $" · {disk.PartitionStyle.ToString().ToUpperInvariant()}";
        var serialPart = string.IsNullOrWhiteSpace(disk.SerialNumber) ? string.Empty : $" · SN: {disk.SerialNumber}";
        SpecText = $"Disk {disk.Number} · {media} · {disk.BusType}{style}{serialPart}";

        var smartParts = new List<string>();
        if (disk.HealthPercent is not null)
        {
            smartParts.Add($"Tuổi thọ: {disk.HealthPercent}%");
        }

        if (disk.TemperatureCelsius is not null)
        {
            smartParts.Add($"Nhiệt độ: {disk.TemperatureCelsius}°C");
        }

        SmartSummaryLine = smartParts.Count > 0 ? string.Join(" · ", smartParts) : $"Sức khỏe: {disk.HealthStatus}";

        var usageParts = new List<string>();
        if (disk.PowerOnHours is not null)
        {
            usageParts.Add($"Đã chạy: {disk.PowerOnHours.Value:N0} giờ");
        }

        if (disk.TotalWrittenBytes is > 0)
        {
            usageParts.Add($"Tổng ghi: {ByteSizeFormatter.Format(disk.TotalWrittenBytes.Value)}");
        }

        UsageSummaryLine = usageParts.Count > 0 ? string.Join(" · ", usageParts) : "Sẵn sàng triển khai";

        var maxPartBytes = Math.Max(1.0, disk.Partitions.Count > 0 ? disk.Partitions.Max(p => (double)p.SizeBytes) : 1.0);
        foreach (var p in disk.Partitions)
        {
            var ratio = Math.Sqrt(Math.Max(0.0, p.SizeBytes) / maxPartBytes);
            var visualWidth = Math.Round(165.0 + ratio * 145.0);
            Partitions.Add(new InstallerPartitionItem(p, visualWidth, onPlanChanged));
        }

        PartitionSummaryText = $"{Partitions.Count} phân vùng (gồm {Partitions.Count(p => p.IsHidden)} phân vùng ẩn)";
    }

    public bool HasBitLocker => Partitions.Any(p => p.IsBitLockerEncrypted);

    public Visibility BitLockerOnVisibility => HasBitLocker ? Visibility.Visible : Visibility.Collapsed;

    public Visibility BitLockerOffVisibility => HasBitLocker ? Visibility.Collapsed : Visibility.Visible;

    public PhysicalDiskInfo SourceDisk { get; }

    public int DiskNumber { get; }

    public string Model { get; }

    public string SpecText { get; }

    public string SmartSummaryLine { get; }

    public string UsageSummaryLine { get; }

    public string SizeText { get; }

    public string HealthStatus { get; }

    public string PartitionSummaryText { get; }

    public ObservableCollection<InstallerPartitionItem> Partitions { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedVisibility))]
    [NotifyPropertyChangedFor(nameof(UnselectedVisibility))]
    public partial bool IsSelected { get; set; }

    public Visibility SelectedVisibility => IsSelected ? Visibility.Visible : Visibility.Collapsed;

    public Visibility UnselectedVisibility => IsSelected ? Visibility.Collapsed : Visibility.Visible;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CleanAllWarningVisibility))]
    public partial bool CleanEntireDisk { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CleanAllBlockedVisibility))]
    public partial bool CanCleanEntireDisk { get; set; } = true;

    [ObservableProperty]
    public partial string CleanAllBlockedReason { get; set; } = string.Empty;

    public Visibility CleanAllWarningVisibility => CleanEntireDisk ? Visibility.Visible : Visibility.Collapsed;

    public Visibility CleanAllBlockedVisibility => CanCleanEntireDisk ? Visibility.Collapsed : Visibility.Visible;

    partial void OnCleanEntireDiskChanged(bool value)
    {
        foreach (var p in Partitions)
        {
            p.IsLockedByCleanAll = value;
            p.MarkedForDeletion = value || p.IsSystem || p.IsHidden;
        }

        _onPlanChanged();
    }
}

public sealed partial class WindowsInstallerViewModel : ObservableObject
{
    private readonly IHardwareService _hardware;
    private readonly IWindowsImageService _imageService;
    private readonly IIsoDownloadService _isoDownloadService;
    private readonly IGoogleDriveIsoService _googleDriveIsoService;
    private readonly IStagingService _stagingService;
    private readonly IDeploymentOrchestrator _orchestrator;
    private readonly IStorageDriverService _storageDriverService;
    private readonly INavigationService _navigation;
    private readonly IUiDispatcher _dispatcher;
    private readonly ILogger<WindowsInstallerViewModel> _logger;
    private CancellationTokenSource? _downloadCts;
    private CancellationTokenSource? _shaCts;
    private CancellationTokenSource? _driveListCts;
    private CancellationTokenSource? _deployCts;
    private FirmwareType _hostFirmware = FirmwareType.Unknown;
    private IReadOnlyList<VolumeInfo> _volumes = Array.Empty<VolumeInfo>();
    private StagingStrategy _lastStagingStrategy = StagingStrategy.None;
    private string? _lastStagingTargetDrive;
    private bool _isRefreshingSummary;

    public WindowsInstallerViewModel(
        IHardwareService hardware,
        IWindowsImageService imageService,
        IIsoDownloadService isoDownloadService,
        IGoogleDriveIsoService googleDriveIsoService,
        IStagingService stagingService,
        IDeploymentOrchestrator orchestrator,
        IStorageDriverService storageDriverService,
        INavigationService navigation,
        IUiDispatcher dispatcher,
        ILogger<WindowsInstallerViewModel> logger)
    {
        _hardware = hardware;
        _imageService = imageService;
        _isoDownloadService = isoDownloadService;
        _googleDriveIsoService = googleDriveIsoService;
        _stagingService = stagingService;
        _orchestrator = orchestrator;
        _storageDriverService = storageDriverService;
        _navigation = navigation;
        _dispatcher = dispatcher;
        _logger = logger;

        DownloadFolder = ResolveDefaultDownloadFolder();
        foreach (var app in BasicAppCatalog.DefaultApps)
        {
            BasicApps.Add(new SelectableBasicAppItem(app));
        }

        OfficeEditions = new OfficeEditionOption[]
        {
            new("ProPlus2024Volume", "Office LTSC 2024 Professional Plus"),
            new("ProPlus2021Volume", "Office LTSC 2021 Professional Plus"),
            new("ProPlus2019Volume", "Office Professional Plus 2019"),
            new("ProPlusRetail", "Office Professional Plus 2016 (Click-to-Run)"),
            new("O365ProPlusRetail", "Microsoft 365 Apps for Enterprise"),
        };
        SelectedOfficeEdition = OfficeEditions[1];
        _ = Task.Run(DetectWin11HardwareCompatibilityAsync);
    }

    private static string ResolveDefaultDownloadFolder()
    {
        const long minDataDriveFreeBytes = 15L * 1024 * 1024 * 1024;
        var systemRoot = Path.GetPathRoot(Environment.SystemDirectory);

        try
        {
            var dataDrive = DriveInfo.GetDrives()
                .Where(d => d.DriveType == DriveType.Fixed
                    && !string.Equals(d.Name, systemRoot, StringComparison.OrdinalIgnoreCase))
                .Select(d =>
                {
                    try
                    {
                        return d.IsReady ? (Drive: d, Free: d.AvailableFreeSpace) : (Drive: d, Free: -1L);
                    }
                    catch
                    {
                        return (Drive: d, Free: -1L);
                    }
                })
                .Where(x => x.Free >= minDataDriveFreeBytes)
                .OrderByDescending(x => x.Free)
                .Select(x => x.Drive.Name)
                .FirstOrDefault();

            if (!string.IsNullOrWhiteSpace(dataDrive))
            {
                return Path.Combine(dataDrive, "LinhKienPCGiaSi-ISO");
            }
        }
        catch
        {
            // Fall back to user Downloads folder if enumerating drives fails.
        }

        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Downloads",
            "LinhKienPCGiaSi-ISO");
    }

    public ObservableCollection<DriveIsoDisplayItem> DriveIsoFiles { get; } = [];

    public ObservableCollection<string> DeleteSummaryChips { get; } = [];

    public ObservableCollection<string> ProtectSummaryChips { get; } = [];

    public ObservableCollection<WindowsImageEdition> Editions { get; } = [];

    public ObservableCollection<InstallerDiskItem> Disks { get; } = [];

    public ObservableCollection<SelectableBasicAppItem> BasicApps { get; } = [];

    public IReadOnlyList<OfficeEditionOption> OfficeEditions { get; }

    public ObservableCollection<SelectableOfficeAppItem> OfficeApps { get; } =
    [
        new("Word", "Word", true),
        new("Excel", "Excel", true),
        new("PowerPoint", "PowerPoint", true),
        new("Outlook", "Outlook", false),
        new("Access", "Access", false),
        new("Publisher", "Publisher", false),
        new("OneNote", "OneNote", false),
        new("Teams", "Teams", false),
        new("OneDrive", "OneDrive", false),
    ];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OfficeOptionsVisibility))]
    public partial bool InstallOffice { get; set; }

    [ObservableProperty]
    public partial bool IsOfficeExpanded { get; set; }

    partial void OnInstallOfficeChanged(bool value) => IsOfficeExpanded = value;

    public Visibility OfficeOptionsVisibility => InstallOffice ? Visibility.Visible : Visibility.Collapsed;

    [ObservableProperty]
    public partial OfficeEditionOption? SelectedOfficeEdition { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UnattendOptionsVisibility))]
    public partial bool EnableUnattendOobe { get; set; } = true;

    [ObservableProperty]
    public partial bool IsUnattendExpanded { get; set; } = true;

    partial void OnEnableUnattendOobeChanged(bool value) => IsUnattendExpanded = value;

    public Visibility UnattendOptionsVisibility => EnableUnattendOobe ? Visibility.Visible : Visibility.Collapsed;

    [ObservableProperty]
    public partial string WindowsAccountName { get; set; } = "User";

    [ObservableProperty]
    public partial bool AutoLogonFirstBoot { get; set; } = true;

    [ObservableProperty]
    public partial bool ApplyTechnicianTweaks { get; set; } = true;

    // ===== Step 1: Image Source =====
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LocalSourceVisibility))]
    [NotifyPropertyChangedFor(nameof(DownloadSourceVisibility))]
    public partial bool UseLocalImage { get; set; } = true;

    public Visibility LocalSourceVisibility => UseLocalImage ? Visibility.Visible : Visibility.Collapsed;

    public Visibility DownloadSourceVisibility => UseLocalImage ? Visibility.Collapsed : Visibility.Visible;

    // Google Drive OS folder selection: "11" (Windows 11) or "10" (Windows 10)
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedDriveFolderLabel))]
    public partial bool IsWin11Selected { get; set; } = true;

    public string SelectedOsFolderName => IsWin11Selected ? "11" : "10";

    public string SelectedDriveFolderLabel =>
        IsWin11Selected ? "Danh sách bản ISO trong thư mục Windows 11 (folder 11)" : "Danh sách bản ISO trong thư mục Windows 10 (folder 10)";

    [ObservableProperty]
    public partial bool IsLoadingDriveFiles { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDownloadSelectedDriveFile))]
    public partial DriveIsoDisplayItem? SelectedDriveIso { get; set; }

    [ObservableProperty]
    public partial string DownloadFolder { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DownloadProgressVisibility))]
    [NotifyPropertyChangedFor(nameof(IsNotDownloading))]
    [NotifyPropertyChangedFor(nameof(CanDownloadSelectedDriveFile))]
    [NotifyPropertyChangedFor(nameof(IsStep1Completed))]
    [NotifyPropertyChangedFor(nameof(StepsAfterImageOpacity))]
    [NotifyPropertyChangedFor(nameof(Step1LockedVisibility))]
    public partial bool IsDownloading { get; set; }

    [ObservableProperty]
    public partial double DownloadProgressPercent { get; set; }

    [ObservableProperty]
    public partial bool IsDownloadIndeterminate { get; set; }

    [ObservableProperty]
    public partial string DownloadStatusText { get; set; } = "Chọn Windows 10 hoặc Windows 11 để tải danh sách file ISO từ Google Drive.";

    public Visibility DownloadProgressVisibility => IsDownloading ? Visibility.Visible : Visibility.Collapsed;

    public bool IsNotDownloading => !IsDownloading;

    public bool CanDownloadSelectedDriveFile => !IsDownloading && SelectedDriveIso is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedImageFile))]
    [NotifyPropertyChangedFor(nameof(IsStep1Completed))]
    [NotifyPropertyChangedFor(nameof(StepsAfterImageOpacity))]
    [NotifyPropertyChangedFor(nameof(Step1LockedVisibility))]
    public partial string SelectedImagePath { get; set; } = string.Empty;

    public Visibility HasSelectedImageFile =>
        !string.IsNullOrWhiteSpace(SelectedImagePath) ? Visibility.Visible : Visibility.Collapsed;

    [ObservableProperty]
    public partial string SelectedImageSizeText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ImageStatusText { get; set; } = "Chưa chọn tệp ảnh Windows (.iso, .wim hoặc .esd).";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStep1Completed))]
    [NotifyPropertyChangedFor(nameof(StepsAfterImageOpacity))]
    [NotifyPropertyChangedFor(nameof(Step1LockedVisibility))]
    public partial bool IsInspectingImage { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSha256Result))]
    public partial string Sha256Hash { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsComputingSha256 { get; set; }

    public Visibility HasSha256Result =>
        !string.IsNullOrWhiteSpace(Sha256Hash) ? Visibility.Visible : Visibility.Collapsed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedEditionDetails))]
    [NotifyPropertyChangedFor(nameof(IsStep1Completed))]
    [NotifyPropertyChangedFor(nameof(StepsAfterImageOpacity))]
    [NotifyPropertyChangedFor(nameof(Step1LockedVisibility))]
    public partial WindowsImageEdition? SelectedEdition { get; set; }

    public bool IsStep1Completed =>
        !IsDownloading
        && !IsInspectingImage
        && !string.IsNullOrWhiteSpace(SelectedImagePath)
        && SelectedEdition is not null;

    partial void OnIsDownloadingChanged(bool value) => OnPropertyChanged(nameof(CanProceedToPreview));

    partial void OnIsInspectingImageChanged(bool value) => OnPropertyChanged(nameof(CanProceedToPreview));

    partial void OnSelectedImagePathChanged(string value) => OnPropertyChanged(nameof(CanProceedToPreview));

    public double StepsAfterImageOpacity => IsStep1Completed ? 1.0 : 0.45;

    public Visibility Step1LockedVisibility => IsStep1Completed ? Visibility.Collapsed : Visibility.Visible;

    public Visibility HasSelectedEditionDetails =>
        SelectedEdition is not null ? Visibility.Visible : Visibility.Collapsed;

    [ObservableProperty]
    public partial string SelectedEditionArchText { get; set; } = "—";

    [ObservableProperty]
    public partial string SelectedEditionVersionText { get; set; } = "—";

    [ObservableProperty]
    public partial string SelectedEditionLanguageText { get; set; } = "—";

    [ObservableProperty]
    public partial string SelectedEditionSizeText { get; set; } = "—";

    // ===== Step 2 & 3: Target Disk & Partitions =====
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedDisk))]
    public partial InstallerDiskItem? SelectedDisk { get; set; }

    public Visibility HasSelectedDisk => SelectedDisk is not null ? Visibility.Visible : Visibility.Collapsed;

    // ===== Step 4: Plan Summary =====
    [ObservableProperty]
    public partial string SummaryImageText { get; set; } = "Chưa chọn ảnh Windows";

    [ObservableProperty]
    public partial string SummaryDiskText { get; set; } = "Chưa chọn ổ cứng đích";

    [ObservableProperty]
    public partial string SummaryDeleteText { get; set; } = "—";

    [ObservableProperty]
    public partial string SummaryProtectText { get; set; } = "—";

    [ObservableProperty]
    public partial string SummaryModeText { get; set; } = "—";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanProceedToPreview))]
    public partial bool HasValidationBlockingError { get; set; }

    [ObservableProperty]
    public partial string ValidationBannerMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial Visibility ValidationErrorVisibility { get; set; } = Visibility.Collapsed;

    [ObservableProperty]
    public partial Visibility ValidationWarningVisibility { get; set; } = Visibility.Collapsed;

    [ObservableProperty]
    public partial Visibility ValidationSuccessVisibility { get; set; } = Visibility.Collapsed;

    [ObservableProperty]
    public partial string FirmwareAlignmentBadgeText { get; set; } = "Đang kiểm tra";

    [ObservableProperty]
    public partial string SummaryStagingText { get; set; } = "—";

    [ObservableProperty]
    public partial bool AutoBackupAndRestoreDrivers { get; set; } = false;

    [ObservableProperty]
    public partial string EstimatedDriverBackupSizeText { get; set; } = "Đang ước tính dung lượng...";

    [ObservableProperty]
    public partial bool AutoDisableBitLocker { get; set; } = true;

    [ObservableProperty]
    public partial bool RemoveBloatware { get; set; } = true;

    [ObservableProperty]
    public partial bool BypassWin11Requirements { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Win11CheckingVisibility))]
    [NotifyPropertyChangedFor(nameof(Win11SupportedVisibility))]
    [NotifyPropertyChangedFor(nameof(Win11UnsupportedVisibility))]
    public partial bool IsCheckingWin11Hardware { get; set; } = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Win11CheckingVisibility))]
    [NotifyPropertyChangedFor(nameof(Win11SupportedVisibility))]
    [NotifyPropertyChangedFor(nameof(Win11UnsupportedVisibility))]
    public partial bool IsWin11HardwareSupported { get; set; }

    public Visibility Win11CheckingVisibility =>
        IsCheckingWin11Hardware ? Visibility.Visible : Visibility.Collapsed;

    public Visibility Win11SupportedVisibility =>
        !IsCheckingWin11Hardware && IsWin11HardwareSupported ? Visibility.Visible : Visibility.Collapsed;

    public Visibility Win11UnsupportedVisibility =>
        !IsCheckingWin11Hardware && !IsWin11HardwareSupported ? Visibility.Visible : Visibility.Collapsed;

    [ObservableProperty]
    public partial string Win11HardwareCheckBadgeText { get; set; } = "Đang kiểm tra TPM 2.0 & Secure Boot...";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanProceedToPreview))]
    [NotifyPropertyChangedFor(nameof(IsNotPreparing))]
    [NotifyPropertyChangedFor(nameof(PreparingDimOpacity))]
    public partial bool IsRunningStagingDryRun { get; set; }

    public bool IsNotPreparing => !IsRunningStagingDryRun;

    public double PreparingDimOpacity => IsRunningStagingDryRun ? 0.55 : 1.0;

    [ObservableProperty]
    public partial string StagingDryRunStatusText { get; set; } = string.Empty;

    public bool CanProceedToPreview =>
        IsStep1Completed
        && SelectedDisk is not null
        && !HasValidationBlockingError
        && !IsRunningStagingDryRun;

    partial void OnSelectedEditionChanged(WindowsImageEdition? value)
    {
        if (value is null)
        {
            SelectedEditionArchText = "—";
            SelectedEditionVersionText = "—";
            SelectedEditionLanguageText = "—";
            SelectedEditionSizeText = "—";
        }
        else
        {
            SelectedEditionArchText = string.IsNullOrWhiteSpace(value.Architecture) ? "—" : value.Architecture;
            SelectedEditionVersionText = string.IsNullOrWhiteSpace(value.Version) ? "—" : value.Version;
            SelectedEditionLanguageText = string.IsNullOrWhiteSpace(value.Languages) ? "—" : value.Languages;
            SelectedEditionSizeText = value.SizeBytes > 0 ? ByteSizeFormatter.Format(value.SizeBytes) : "—";
        }

        RefreshPlanSummary();
    }

    partial void OnSelectedDiskChanged(InstallerDiskItem? value)
    {
        foreach (var disk in Disks)
        {
            disk.IsSelected = ReferenceEquals(disk, value);
        }

        RefreshPlanSummary();
    }

    partial void OnUseLocalImageChanged(bool value)
    {
        if (!value && DriveIsoFiles.Count == 0 && !IsLoadingDriveFiles)
        {
            _ = LoadDriveFilesAsync();
        }

        RefreshPlanSummary();
    }

    partial void OnIsWin11SelectedChanged(bool value)
    {
        if (!UseLocalImage)
        {
            _ = LoadDriveFilesAsync();
        }
    }

    partial void OnSelectedDriveIsoChanged(DriveIsoDisplayItem? value) => RefreshPlanSummary();

    public void CancelPendingOperations()
    {
        _downloadCts?.Cancel();
        _shaCts?.Cancel();
        _driveListCts?.Cancel();
    }

    [RelayCommand]
    private void OpenDriveSettings() => _navigation.NavigateTo(PageKeys.Settings);

    [RelayCommand]
    private async Task LoadDriveFilesAsync()
    {
        _driveListCts?.Cancel();
        _driveListCts?.Dispose();
        _driveListCts = new CancellationTokenSource();
        var ct = _driveListCts.Token;

        IsLoadingDriveFiles = true;
        DriveIsoFiles.Clear();
        SelectedDriveIso = null;
        DownloadStatusText = $"Đang quét thư mục '{SelectedOsFolderName}' trên Google Drive...";

        try
        {
            var files = await _googleDriveIsoService.ListIsoFilesAsync(SelectedOsFolderName, ct);
            foreach (var f in files)
            {
                var sizeStr = f.SizeBytes > 0 ? ByteSizeFormatter.Format(f.SizeBytes) : "Không rõ dung lượng";
                DriveIsoFiles.Add(new DriveIsoDisplayItem(f.FileId, f.Name, $"{f.Name}  ({sizeStr})", f.DownloadUri));
            }

            if (DriveIsoFiles.Count > 0)
            {
                SelectedDriveIso = DriveIsoFiles[0];
                DownloadStatusText = $"Tìm thấy {DriveIsoFiles.Count} tệp ISO trong thư mục '{SelectedOsFolderName}'. Chọn 1 bản rồi bấm Tải về.";
            }
            else
            {
                DownloadStatusText = $"Thư mục '{SelectedOsFolderName}' trên Google Drive hiện chưa có tệp .iso / .wim / .esd nào.";
            }
        }
        catch (OperationCanceledException)
        {
            // Switched OS folder quickly.
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Không lấy được danh sách tệp trong thư mục Google Drive '{Folder}'.", SelectedOsFolderName);
            DownloadStatusText = ex.Message;
        }
        finally
        {
            IsLoadingDriveFiles = false;
            RefreshPlanSummary();
        }
    }

    [RelayCommand]
    private async Task DownloadSelectedDriveIsoAsync()
    {
        if (IsDownloading || SelectedDriveIso is null)
        {
            return;
        }

        _downloadCts?.Cancel();
        _downloadCts?.Dispose();
        var cts = new CancellationTokenSource();
        _downloadCts = cts;

        IsDownloading = true;
        DownloadProgressPercent = 0;
        IsDownloadIndeterminate = true;
        DownloadStatusText = $"Đang bắt đầu tải '{SelectedDriveIso.Name}' từ Google Drive...";

        var progress = new Progress<IsoDownloadProgress>(p =>
        {
            _dispatcher.Post(() =>
            {
                if (cts.IsCancellationRequested)
                {
                    return;
                }

                if (p.TotalBytes is > 0)
                {
                    IsDownloadIndeterminate = false;
                    var pct = Math.Clamp((double)p.BytesReceived / p.TotalBytes.Value * 100.0, 0, 100);
                    DownloadProgressPercent = pct;
                    var speed = $"{ByteSizeFormatter.Format((long)p.BytesPerSecond)}/s";
                    var eta = p.EstimatedRemaining.HasValue
                        ? $" · Còn {FormatEta(p.EstimatedRemaining.Value)}"
                        : string.Empty;
                    DownloadStatusText =
                        $"Đang tải: {ByteSizeFormatter.Format(p.BytesReceived)} / {ByteSizeFormatter.Format(p.TotalBytes.Value)} ({pct.ToString("0.0", CultureInfo.InvariantCulture)}%) · {speed}{eta}";
                }
                else
                {
                    IsDownloadIndeterminate = true;
                    var speed = $"{ByteSizeFormatter.Format((long)p.BytesPerSecond)}/s";
                    DownloadStatusText = $"Đang tải: {ByteSizeFormatter.Format(p.BytesReceived)} · {speed}";
                }
            });
        });

        try
        {
            var downloadedPath = await _isoDownloadService.DownloadAsync(
                SelectedDriveIso.DownloadUri,
                DownloadFolder,
                SelectedDriveIso.Name,
                progress,
                cts.Token);

            DownloadProgressPercent = 100;
            IsDownloadIndeterminate = false;
            DownloadStatusText = $"Tải hoàn tất: {Path.GetFileName(downloadedPath)}";

            // Automatically switch to local image view & inspect editions inside the downloaded ISO.
            UseLocalImage = true;
            await LoadImageFileAsync(downloadedPath);
        }
        catch (OperationCanceledException)
        {
            DownloadProgressPercent = 0;
            DownloadStatusText = "Đã hủy tải tệp ISO và dọn sạch tệp tạm (.part).";
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Tải ISO từ Google Drive thất bại.");
            DownloadProgressPercent = 0;
            DownloadStatusText = $"Lỗi tải tệp: {ex.Message}";
        }
        finally
        {
            IsDownloading = false;
            IsDownloadIndeterminate = false;
            RefreshPlanSummary();
        }
    }

    [RelayCommand]
    private void CancelDownload()
    {
        if (!IsDownloading)
        {
            return;
        }

        DownloadStatusText = "Đang hủy tải và dọn dẹp tệp tạm...";
        IsDownloadIndeterminate = true;
        _downloadCts?.Cancel();
    }

    [RelayCommand]
    private async Task ComputeSha256Async()
    {
        if (string.IsNullOrWhiteSpace(SelectedImagePath) || IsComputingSha256)
        {
            return;
        }

        _shaCts?.Cancel();
        _shaCts?.Dispose();
        _shaCts = new CancellationTokenSource();

        IsComputingSha256 = true;
        Sha256Hash = "Đang tính mã kiểm tra SHA-256...";
        try
        {
            var hash = await _imageService.ComputeSha256Async(SelectedImagePath, _shaCts.Token);
            Sha256Hash = $"SHA-256: {hash}";
        }
        catch (OperationCanceledException)
        {
            Sha256Hash = string.Empty;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Tính mã kiểm tra SHA-256 thất bại.");
            Sha256Hash = $"Không tính được SHA-256: {ex.Message}";
        }
        finally
        {
            IsComputingSha256 = false;
        }
    }

    [RelayCommand]
    private async Task LoadDisksAsync()
    {
        try
        {
            var biosTask = _hardware.GetBiosInfoAsync();
            var disksTask = _hardware.GetPhysicalDisksAsync();
            var volumesTask = _hardware.GetVolumesAsync();
            var driverSizeTask = _storageDriverService.EstimateHostDriversBackupSizeBytesAsync();
            await Task.WhenAll(biosTask, disksTask, volumesTask, driverSizeTask);

            var driverBytes = driverSizeTask.Result;
            EstimatedDriverBackupSizeText = driverBytes > 0
                ? $"Ước tính: ~{ByteSizeFormatter.Format(driverBytes)}"
                : "Ước tính: Không có driver OEM ngoài";

            _hostFirmware = biosTask.Result.FirmwareType;
            _volumes = volumesTask.Result;
            var disks = disksTask.Result;

            Disks.Clear();
            foreach (var d in disks)
            {
                Disks.Add(new InstallerDiskItem(d, RefreshPlanSummary));
            }

            SelectedDisk = Disks.FirstOrDefault(d => d.Partitions.Any(p => p.IsSystem))
                ?? Disks.FirstOrDefault();
            RefreshPlanSummary();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không đọc được danh sách ổ cứng vật lý.");
        }
    }

    public async Task LoadImageFileAsync(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return;
        }

        _shaCts?.Cancel();
        Sha256Hash = string.Empty;
        SelectedImagePath = filePath;
        SelectedImageSizeText = File.Exists(filePath)
            ? $"Dung lượng: {ByteSizeFormatter.Format(new FileInfo(filePath).Length)}"
            : string.Empty;

        Editions.Clear();
        SelectedEdition = null;
        IsInspectingImage = true;
        ImageStatusText = "Đang đọc danh sách phiên bản Windows bên trong tệp ảnh...";

        try
        {
            var editions = await _imageService.GetEditionsAsync(filePath);
            foreach (var ed in editions)
            {
                Editions.Add(ed);
            }

            if (Editions.Count > 0)
            {
                SelectedEdition = Editions.FirstOrDefault(e => e.Name.Contains("Pro", StringComparison.OrdinalIgnoreCase))
                    ?? Editions[0];
                ImageStatusText = $"Đã đọc thành công {Editions.Count} phiên bản Windows từ tệp ảnh.";
            }
            else
            {
                ImageStatusText = "Không tìm thấy danh sách phiên bản (install.wim/esd) trong tệp đã chọn.";
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Không kiểm tra được tệp bộ cài '{Path}'.", filePath);
            ImageStatusText = $"Không thể đọc tệp ảnh: {ex.Message}";
        }
        finally
        {
            IsInspectingImage = false;
            RefreshPlanSummary();
        }
    }

    private static string FormatEta(TimeSpan eta)
    {
        if (eta.TotalHours >= 1)
        {
            return $"~{(int)eta.TotalHours} giờ {eta.Minutes} phút";
        }

        if (eta.TotalMinutes >= 1)
        {
            return $"~{eta.Minutes} phút {eta.Seconds} giây";
        }

        return $"~{Math.Max(1, eta.Seconds)} giây";
    }

    public string BuildPreviewDialogText() =>
        $"Nguồn Windows: {SummaryImageText}\n"
        + $"Ổ cứng vật lý đích: {SummaryDiskText}\n"
        + $"Chuẩn Boot / Phân vùng: {FirmwareAlignmentBadgeText}\n"
        + $"Phương án Staging: {SummaryStagingText}\n"
        + $"Chế độ dọn ổ: {SummaryModeText}\n"
        + $"Phân vùng sẽ xóa: {SummaryDeleteText}\n"
        + $"Phân vùng được bảo vệ: {SummaryProtectText}\n"
        + $"Kiểm tra an toàn: {ValidationBannerMessage}\n\n"
        + "Lưu ý: Hiện đang ở bước chuẩn bị kịch bản (chưa thực thi xóa phân vùng hay nạp WinPE). Phần thực thi cài đặt thật qua WinPE sẽ được triển khai ở bước tiếp theo.";

    private void UpdateDiskCleanSafetyLock()
    {
        if (SelectedDisk is null)
        {
            return;
        }

        var imageRoot = !string.IsNullOrWhiteSpace(SelectedImagePath)
            ? Path.GetPathRoot(SelectedImagePath)?.TrimEnd('\\').ToUpperInvariant()
            : null;
        var imageOnSelectedDisk = !string.IsNullOrEmpty(imageRoot) && SelectedDisk.Partitions.Any(p =>
            !string.IsNullOrWhiteSpace(p.DriveLetter) &&
            string.Equals($"{p.DriveLetter.TrimEnd(':')}:", imageRoot, StringComparison.OrdinalIgnoreCase));

        var otherDiskHasSpace = Disks.Any(d =>
            d.DiskNumber != SelectedDisk.DiskNumber &&
            d.Partitions.Any(p => !string.IsNullOrWhiteSpace(p.DriveLetter) && GetFreeBytes(p.DriveLetter) >= 15L * 1024 * 1024 * 1024));

        if (Disks.Count <= 1)
        {
            SelectedDisk.CanCleanEntireDisk = false;
            SelectedDisk.CleanAllBlockedReason =
                "Không thể bật Làm sạch toàn bộ ổ đĩa: Máy chỉ có 1 ổ cứng vật lý duy nhất nên phân vùng tạm chứa bộ cài (LKPCGS-STAGE) buộc phải nằm trên chính ổ này. Nếu xóa sạch toàn ổ, máy sẽ mất cả Windows cũ lẫn bộ cài trong WinPE.";
            if (SelectedDisk.CleanEntireDisk)
            {
                SelectedDisk.CleanEntireDisk = false;
            }
        }
        else if (imageOnSelectedDisk && !otherDiskHasSpace)
        {
            SelectedDisk.CanCleanEntireDisk = false;
            SelectedDisk.CleanAllBlockedReason =
                "Không thể bật Làm sạch toàn bộ ổ đĩa: Tệp bộ cài (ISO/WIM) đang nằm trên chính ổ cứng này và các ổ khác không đủ 15 GB trống cho Staging. Hãy chép ISO sang ổ khác hoặc giữ lại phân vùng chứa bộ cài.";
            if (SelectedDisk.CleanEntireDisk)
            {
                SelectedDisk.CleanEntireDisk = false;
            }
        }
        else
        {
            SelectedDisk.CanCleanEntireDisk = true;
            SelectedDisk.CleanAllBlockedReason = string.Empty;
        }
    }

    private static long GetFreeBytes(string driveLetter)
    {
        try
        {
            var root = $"{driveLetter.TrimEnd(':')}:\\";
            var di = new DriveInfo(root);
            return di.IsReady ? di.AvailableFreeSpace : 0L;
        }
        catch
        {
            return 0L;
        }
    }

    private void RefreshPlanSummary()
    {
        if (_isRefreshingSummary)
        {
            return;
        }

        _isRefreshingSummary = true;
        try
        {
            UpdateDiskCleanSafetyLock();
            if (UseLocalImage)
            {
                SummaryImageText = SelectedEdition is not null
                    ? $"{SelectedEdition.Name} (Index {SelectedEdition.Index}) — {Path.GetFileName(SelectedImagePath)}"
                    : string.IsNullOrWhiteSpace(SelectedImagePath)
                        ? "Chưa chọn tệp ISO / WIM / ESD"
                        : Path.GetFileName(SelectedImagePath);
            }
            else
            {
                SummaryImageText = SelectedDriveIso is not null
                    ? $"Google Drive (folder {SelectedOsFolderName}): {SelectedDriveIso.Name}"
                    : $"Chưa chọn tệp ISO trong thư mục '{SelectedOsFolderName}' trên Google Drive";
            }

            if (SelectedDisk is null)
            {
                SummaryDiskText = "Chưa chọn ổ cứng vật lý";
                SummaryModeText = "—";
                SummaryDeleteText = "—";
                SummaryProtectText = "—";
                DeleteSummaryChips.Clear();
                ProtectSummaryChips.Clear();
                SummaryStagingText = "—";
                FirmwareAlignmentBadgeText = "Chưa chọn ổ";
                HasValidationBlockingError = true;
                ValidationBannerMessage = "Vui lòng chọn ổ cứng vật lý đích ở Bước 2.";
                ValidationErrorVisibility = Visibility.Collapsed;
                ValidationWarningVisibility = Visibility.Collapsed;
                ValidationSuccessVisibility = Visibility.Collapsed;
                OnPropertyChanged(nameof(CanProceedToPreview));
                return;
            }

            SummaryDiskText = $"{SelectedDisk.Model} ({SelectedDisk.SpecText} · {SelectedDisk.SizeText})";
            SummaryModeText = SelectedDisk.CleanEntireDisk
                ? $"LÀM SẠCH TOÀN BỘ Disk {SelectedDisk.DiskNumber} ({SelectedDisk.Model}) — Các ổ cứng khác giữ nguyên"
                : $"Cài sạch hệ điều hành trên Disk {SelectedDisk.DiskNumber} & Bảo vệ phân vùng dữ liệu";

            var toDelete = SelectedDisk.Partitions.Where(p => p.MarkedForDeletion).Select(p => p.DisplayTitle).ToList();
            var toProtect = SelectedDisk.Partitions.Where(p => !p.MarkedForDeletion).Select(p => p.DisplayTitle).ToList();

            SummaryDeleteText = toDelete.Count > 0 ? string.Join(", ", toDelete) : "Không có phân vùng nào được đánh dấu xóa";
            SummaryProtectText = toProtect.Count > 0
                ? string.Join(", ", toProtect)
                : $"Không giữ phân vùng nào trên Disk {SelectedDisk.DiskNumber} (các ổ cứng vật lý khác vẫn giữ nguyên)";

            DeleteSummaryChips.Clear();
            foreach (var item in SelectedDisk.Partitions.Where(p => p.MarkedForDeletion))
            {
                DeleteSummaryChips.Add($"{item.DisplayTitle} ({item.SizeText})");
            }
            if (DeleteSummaryChips.Count == 0)
            {
                DeleteSummaryChips.Add("Không xóa phân vùng nào");
            }

            ProtectSummaryChips.Clear();
            foreach (var item in SelectedDisk.Partitions.Where(p => !p.MarkedForDeletion))
            {
                ProtectSummaryChips.Add($"{item.DisplayTitle} ({item.SizeText})");
            }
            if (ProtectSummaryChips.Count == 0)
            {
                ProtectSummaryChips.Add("Giữ nguyên các ổ cứng khác");
            }

            var deleteIndexes = SelectedDisk.Partitions
                .Where(p => p.MarkedForDeletion)
                .Select(p => p.Index)
                .ToList();

            var validation = DeploymentPlanValidator.Validate(new DeploymentValidationRequest(
                SelectedImagePath,
                SelectedEdition,
                SelectedDisk.SourceDisk,
                SelectedDisk.CleanEntireDisk,
                deleteIndexes,
                _hostFirmware,
                _volumes));

            HasValidationBlockingError = validation.HasBlockingError;
            _lastStagingStrategy = validation.StagingStrategy;
            _lastStagingTargetDrive = validation.StagingTargetDriveLetter;
            FirmwareAlignmentBadgeText = validation.FirmwareCompatibilityText;
            SummaryStagingText = validation.StagingPlanText;
            ValidationBannerMessage = validation.SummaryMessage;
            ValidationErrorVisibility = validation.HasBlockingError ? Visibility.Visible : Visibility.Collapsed;
            ValidationWarningVisibility = !validation.HasBlockingError && validation.HasWarning
                ? Visibility.Visible
                : Visibility.Collapsed;
            ValidationSuccessVisibility = !validation.HasBlockingError && !validation.HasWarning
                ? Visibility.Visible
                : Visibility.Collapsed;
            OnPropertyChanged(nameof(CanProceedToPreview));
        }
        finally
        {
            _isRefreshingSummary = false;
        }
    }

    public async Task<StagingPreparationResult> RunStagingDryRunAsync()
    {
        var plan = BuildCurrentDeploymentPlan();
        IsRunningStagingDryRun = true;
        StagingDryRunStatusText = "Đang chuẩn bị gói Staging & chạy kiểm tra Dry-Run...";

        try
        {
            var dryRunFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "LinhKienPCGiaSi.WindowsInstaller",
                "StagingDryRun");

            var progress = new Progress<string>(msg => _dispatcher.Post(() => StagingDryRunStatusText = msg));
            var result = await _stagingService.PrepareAndVerifyDryRunAsync(plan, dryRunFolder, progress);

            StagingDryRunStatusText = result.DryRunExitCode == 0
                ? $"Dry-Run thành công! Đã gom {result.ExportedHostDriverCount} driver máy + {result.BundledDriverCount} gói Intel VMD/AMD RAID."
                : $"Dry-Run kết thúc với mã {result.DryRunExitCode}.";

            return result;
        }
        finally
        {
            IsRunningStagingDryRun = false;
        }
    }

    public async Task<PreparedWinPeDeployment?> PrepareWinPeDeploymentAsync()
    {
        var plan = BuildCurrentDeploymentPlan();
        _deployCts?.Cancel();
        _deployCts?.Dispose();
        _deployCts = new CancellationTokenSource();

        IsRunningStagingDryRun = true;
        StagingDryRunStatusText = "Đang chuẩn bị dữ liệu cài đặt & đóng gói WinPE...";

        try
        {
            var progress = new Progress<string>(msg => _dispatcher.Post(() => StagingDryRunStatusText = msg));
            var prepared = await _orchestrator.PrepareBootToWinPeAsync(plan, progress, _deployCts.Token);
            StagingDryRunStatusText = "Đã chuẩn bị xong bộ cài & WinPE. Sẵn sàng khởi động lại!";
            return prepared;
        }
        catch (OperationCanceledException)
        {
            StagingDryRunStatusText = "Đã hủy quá trình chuẩn bị và dọn sạch thư mục Staging.";
            return null;
        }
        finally
        {
            IsRunningStagingDryRun = false;
        }
    }

    [RelayCommand]
    private void CancelPrepareWinPe()
    {
        if (!IsRunningStagingDryRun)
        {
            return;
        }

        StagingDryRunStatusText = "Đang hủy quá trình chuẩn bị & dọn dẹp Staging...";
        _deployCts?.Cancel();
    }

    public Task CommitBcdAndRebootAsync(PreparedWinPeDeployment prepared) =>
        _orchestrator.CommitBcdAndRebootAsync(prepared);

    public async Task CleanupStagingAsync(PreparedWinPeDeployment prepared)
    {
        StagingDryRunStatusText = "Đã hủy cài đặt — đang dọn sạch thư mục Staging...";
        await _orchestrator.CleanupStagingAsync(prepared.StagingRoot, prepared.Plan.Staging.RequiresShrinkCleanup);
        StagingDryRunStatusText = "Đã hủy cài đặt & dọn sạch thư mục Staging (chưa ghi BCD).";
    }

    [RelayCommand]
    private void SelectAllBasicApps()
    {
        foreach (var app in BasicApps)
        {
            app.IsSelected = true;
        }
    }

    [RelayCommand]
    private void ClearAllBasicApps()
    {
        foreach (var app in BasicApps)
        {
            app.IsSelected = false;
        }
    }

    private DeploymentPlan BuildCurrentDeploymentPlan()
    {
        if (SelectedDisk is null || SelectedEdition is null)
        {
            throw new InvalidOperationException("Chưa chọn đầy đủ bộ cài và ổ cứng đích.");
        }

        var srcDisk = SelectedDisk.SourceDisk;
        return new DeploymentPlan(
            PlanId: $"plan-{DateTimeOffset.Now:yyyyMMdd-HHmmss}",
            CreatedAtUtc: DateTimeOffset.UtcNow,
            HostFirmware: _hostFirmware == FirmwareType.Unknown ? FirmwareType.Uefi : _hostFirmware,
            ImageSource: new DeploymentImageSource(
                SelectedImagePath,
                SelectedEdition.Index,
                SelectedEdition.Name,
                SelectedEdition.Architecture),
            TargetDisk: new DeploymentDiskFingerprint(
                srcDisk.Number,
                srcDisk.UniqueId,
                srcDisk.SerialNumber,
                srcDisk.Model,
                srcDisk.SizeBytes,
                srcDisk.PartitionStyle),
            CleanEntireDisk: SelectedDisk.CleanEntireDisk,
            Partitions: SelectedDisk.Partitions
                .Select(p => new DeploymentPartitionAction(
                    p.SourcePartition.Index,
                    p.SourcePartition.PartitionGuid,
                    p.SourcePartition.OffsetBytes,
                    p.SourcePartition.SizeBytes,
                    p.SourcePartition.PartitionType,
                    p.MarkedForDeletion))
                .ToList(),
            Staging: new DeploymentStagingPlan(
                _lastStagingStrategy,
                _lastStagingTargetDrive,
                "LinhKienPCGiaSi-Staging",
                _lastStagingStrategy == StagingStrategy.ShrinkTempPartition),
            Drivers: new DeploymentDriverPackage("Drivers", 0, 0),
            BackupAllDrivers: AutoBackupAndRestoreDrivers,
            CheckAndDisableBitLocker: AutoDisableBitLocker,
            PostInstallWingetIds: BasicApps.Where(a => a.IsSelected).Select(a => a.WingetId).ToList(),
            Office: new OfficeInstallPlan(
                InstallOffice,
                SelectedOfficeEdition?.ProductId ?? "ProPlus2021Volume",
                OfficeApps.Where(a => !a.IsIncluded).Select(a => a.AppId).ToList()),
            UnattendOobe: new UnattendOobePlan(
                EnableUnattendOobe,
                string.IsNullOrWhiteSpace(WindowsAccountName) ? "User" : WindowsAccountName.Trim(),
                AutoLogonFirstBoot),
            ApplyTechnicianTweaks: ApplyTechnicianTweaks,
            RemoveBloatware: RemoveBloatware,
            BypassWin11Requirements: BypassWin11Requirements);
    }

    private Task DetectWin11HardwareCompatibilityAsync()
    {
        var hasSecureBoot = false;
        var hasTpm20 = false;

        try
        {
            using var sbKey = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State");
            if (sbKey?.GetValue("UEFISecureBootEnabled") is int sbVal && sbVal == 1)
            {
                hasSecureBoot = true;
            }
        }
        catch
        {
            hasSecureBoot = false;
        }

        try
        {
            using var searcher = new System.Management.ManagementObjectSearcher(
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
        catch
        {
            hasTpm20 = false;
        }

        var missing = new List<string>();
        if (!hasTpm20)
        {
            missing.Add("TPM 2.0");
        }
        if (!hasSecureBoot)
        {
            missing.Add("Secure Boot");
        }

        var supported = missing.Count == 0;
        var badge = supported
            ? "Phần cứng hỗ trợ chuẩn Win 11 (TPM 2.0 + Secure Boot)"
            : $"Thiếu {string.Join(" & ", missing)} — đã tự bật Bypass";

        _dispatcher.Post(() =>
        {
            IsWin11HardwareSupported = supported;
            IsCheckingWin11Hardware = false;
            BypassWin11Requirements = !supported;
            Win11HardwareCheckBadgeText = badge;
        });

        return Task.CompletedTask;
    }
}
