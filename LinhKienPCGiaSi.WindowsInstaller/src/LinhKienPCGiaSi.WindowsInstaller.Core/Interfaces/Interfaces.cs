using LinhKienPCGiaSi.WindowsInstaller.Core.Models;

namespace LinhKienPCGiaSi.WindowsInstaller.Core.Interfaces;

/// <summary>Read-only access to hardware information.</summary>
public interface IHardwareService
{
    Task<ComputerInfo> GetComputerInfoAsync(CancellationToken cancellationToken = default);

    Task<MotherboardInfo> GetMotherboardInfoAsync(CancellationToken cancellationToken = default);

    Task<CpuInfo> GetCpuInfoAsync(CancellationToken cancellationToken = default);

    Task<MemoryInfo> GetMemoryInfoAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PhysicalDiskInfo>> GetPhysicalDisksAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<VolumeInfo>> GetVolumesAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<GpuInfo>> GetGpusAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RamModuleInfo>> GetRamModulesAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<NetworkAdapterInfo>> GetNetworkAdaptersAsync(CancellationToken cancellationToken = default);

    Task<BiosInfo> GetBiosInfoAsync(CancellationToken cancellationToken = default);
}

/// <summary>Read-only description of the runtime environment.</summary>
public interface ISystemStatusService
{
    Task<SystemStatus> GetStatusAsync(CancellationToken cancellationToken = default);
}

/// <summary>Provides lightweight real-time CPU, RAM and physical disk I/O telemetry.</summary>
public interface ILiveTelemetryService
{
    Task<LiveTelemetrySnapshot> GetSnapshotAsync(CancellationToken cancellationToken = default);
}

/// <summary>Read-only inspection of Windows installation images (.wim, .esd, .iso).</summary>
public interface IWindowsImageService
{
    Task<IReadOnlyList<WindowsImageEdition>> GetEditionsAsync(string imagePath, CancellationToken cancellationToken = default);

    Task<string> ComputeSha256Async(string filePath, CancellationToken cancellationToken = default);
}

/// <summary>Streams a Windows ISO/WIM/ESD file from an HTTP/HTTPS URL with live progress and safe atomic completion.</summary>
public interface IIsoDownloadService
{
    Task<string> DownloadAsync(
        Uri sourceUri,
        string destinationFolder,
        string? suggestedFileName = null,
        IProgress<IsoDownloadProgress>? progress = null,
        CancellationToken cancellationToken = default);
}

/// <summary>Persists local application settings (e.g. Google Drive ISO library credentials &amp; remembered session).</summary>
public interface ISettingsService
{
    GoogleDriveSettings GetGoogleDriveSettings();

    void SaveGoogleDriveSettings(GoogleDriveSettings settings);

    UserAccount? GetRememberedAccount();

    void SaveRememberedAccount(UserAccount? account);
}

/// <summary>Lists ISO/WIM/ESD files from a Google Drive subfolder ('10' or '11') using Drive API v3.</summary>
public interface IGoogleDriveIsoService
{
    Task<IReadOnlyList<RemoteIsoFile>> ListIsoFilesAsync(
        string osSubFolderName,
        CancellationToken cancellationToken = default);
}

/// <summary>Bounded in-memory store of recent log entries, shown on the Logs page.</summary>
public interface ILogStore
{
    event EventHandler? Changed;

    void Add(LogEntry entry);

    IReadOnlyList<LogEntry> GetEntries();

    void Clear();
}

/// <summary>Authenticates internal technician accounts. Swap implementation when connecting a backend API.</summary>
public interface IAuthService
{
    UserAccount? CurrentUser { get; }

    Task<AuthResult> SignInAsync(
        string username,
        string password,
        bool rememberSession = false,
        CancellationToken cancellationToken = default);

    void SignOut();
}

/// <summary>
/// Exports active host storage/NVMe/Intel RST/VMD drivers and gathers optional bundled drivers
/// for injection into WinPE and the freshly applied Windows image.
/// </summary>
public interface IStorageDriverService
{
    Task<DeploymentDriverPackage> CollectStorageDriversAsync(
        string stagingDriverFolder,
        CancellationToken cancellationToken = default);

    Task<int> BackupAllHostDriversAsync(
        string fullBackupFolder,
        CancellationToken cancellationToken = default);

    Task<long> EstimateHostDriversBackupSizeBytesAsync(CancellationToken cancellationToken = default);
}

/// <summary>Checks and disables BitLocker / Device Encryption before staging or WinPE deployment.</summary>
public interface IBitLockerService
{
    Task<bool> IsEncryptedOrProtectedAsync(string driveLetter, CancellationToken cancellationToken = default);

    Task DisableAndWaitAsync(
        string driveLetter,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default);
}

/// <summary>Builds, persists, and loads deployment-plan.json scripts.</summary>
public interface IDeploymentPlanService
{
    Task SavePlanAsync(DeploymentPlan plan, string filePath, CancellationToken cancellationToken = default);

    Task<DeploymentPlan?> LoadPlanAsync(string filePath, CancellationToken cancellationToken = default);
}

/// <summary>
/// Prepares the staging directory (deployment-plan.json, storage drivers, WinPE Engine binary)
/// and optionally executes a safe Dry-Run verification.
/// </summary>
public interface IStagingService
{
    Task<StagingPreparationResult> PrepareAndVerifyDryRunAsync(
        DeploymentPlan plan,
        string stagingFolder,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default);
}

/// <summary>Manages one-time Windows Boot Manager (BCD) entries for WinPE boot handoff.</summary>
public interface IBcdBootService
{
    Task<Guid> ConfigureOneTimeWinPeBootAsync(
        string winPeWimPath,
        string description,
        CancellationToken cancellationToken = default);

    Task RemoveBootEntryAsync(Guid entryGuid, CancellationToken cancellationToken = default);
}

/// <summary>
/// Extracts (once &amp; caches) a clean Microsoft WinPE base image from a Windows ISO (boot.wim Index 1)
/// or uses a pre-placed WinPE\winpe.wim, then injects the WinPE Engine, drivers, and auto-run config.
/// </summary>
public interface IWinPeBuilderService
{
    Task<string> BuildBootableWinPeWimAsync(
        string sourceIsoOrWimPath,
        string stagingFolder,
        string planJsonPath,
        string driverFolder,
        string engineExeFolder,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Full pre-reboot deployment orchestrator: auto-stages ISO/WIM (moving to Data drive or shrinking 15 GB),
/// collects drivers, builds bootable winpe-lkpcgs.wim, and registers a one-time BCD WinPE boot entry.
/// </summary>
public interface IDeploymentOrchestrator
{
    Task<PreparedWinPeDeployment> PrepareBootToWinPeAsync(
        DeploymentPlan plan,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default);

    Task CommitBcdAndRebootAsync(
        PreparedWinPeDeployment prepared,
        CancellationToken cancellationToken = default);

    Task CleanupStagingAsync(
        string stagingRoot,
        bool requiresShrinkCleanup,
        CancellationToken cancellationToken = default);
}

/// <summary>Checks GitHub Releases and performs self-update of the single-file executable.</summary>
public interface IAppUpdateService
{
    string GetConfiguredRepository();

    void SaveRepository(string repository);

    Task<AppUpdateInfo> CheckForUpdateAsync(
        string? repositoryOverride = null,
        CancellationToken cancellationToken = default);

    Task DownloadAndApplyUpdateAsync(
        AppUpdateInfo update,
        IProgress<AppUpdateDownloadProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
