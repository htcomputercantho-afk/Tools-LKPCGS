using LinhKienPCGiaSi.WindowsInstaller.Core.Enums;
using LinhKienPCGiaSi.WindowsInstaller.Core.Services;

namespace LinhKienPCGiaSi.WindowsInstaller.Core.Models;

/// <summary>Invariant hardware fingerprint of a physical disk so WinPE never confuses Disk 0 vs Disk 1.</summary>
public sealed record DeploymentDiskFingerprint(
    int HintDiskNumber,
    string? UniqueId,
    string? SerialNumber,
    string Model,
    long SizeBytes,
    PartitionStyle PartitionStyle);

/// <summary>Invariant physical location &amp; action for a partition on the target disk.</summary>
public sealed record DeploymentPartitionAction(
    int HintPartitionIndex,
    string? PartitionGuid,
    long OffsetBytes,
    long SizeBytes,
    string PartitionType,
    bool Wipe);

public sealed record DeploymentImageSource(
    string OriginalImagePath,
    int EditionIndex,
    string EditionName,
    string Architecture);

public sealed record DeploymentStagingPlan(
    StagingStrategy Strategy,
    string? TargetDriveLetter,
    string StagedDirectoryName,
    bool RequiresShrinkCleanup,
    Guid? BcdEntryGuid = null);

public sealed record DeploymentDriverPackage(
    string RelativeDriverFolder,
    int ExportedHostInfCount,
    int BundledInfCount,
    int FullBackupInfCount = 0);

public sealed record BasicAppDefinition(
    string WingetId,
    string DisplayName,
    string Category,
    bool DefaultSelected,
    string IconGlyph = "\uE74C",
    string IconColorHex = "#2563EB");

public sealed record OfficeInstallPlan(
    bool Enabled,
    string ProductId,
    IReadOnlyList<string> ExcludedAppIds);

public sealed record UnattendOobePlan(
    bool Enabled,
    string Username,
    bool AutoLogonOnce);

/// <summary>
/// Serialized deployment script (deployment-plan.json) handed off from the Windows UI
/// to the standalone WinPE Deployment Engine.
/// </summary>
public sealed record DeploymentPlan(
    string PlanId,
    DateTimeOffset CreatedAtUtc,
    FirmwareType HostFirmware,
    DeploymentImageSource ImageSource,
    DeploymentDiskFingerprint TargetDisk,
    bool CleanEntireDisk,
    IReadOnlyList<DeploymentPartitionAction> Partitions,
    DeploymentStagingPlan Staging,
    DeploymentDriverPackage Drivers,
    bool BackupAllDrivers = true,
    bool CheckAndDisableBitLocker = true,
    IReadOnlyList<string>? PostInstallWingetIds = null,
    OfficeInstallPlan? Office = null,
    UnattendOobePlan? UnattendOobe = null,
    bool ApplyTechnicianTweaks = true,
    bool RemoveBloatware = true,
    bool BypassWin11Requirements = false);

public sealed record StagingPreparationResult(
    string StagingFolder,
    string PlanJsonPath,
    string DriverFolder,
    string? EngineExePath,
    int ExportedHostDriverCount,
    int BundledDriverCount,
    string DryRunOutput,
    int DryRunExitCode);

public sealed record PreparedWinPeDeployment(
    DeploymentPlan Plan,
    string StagingRoot,
    string PlanJsonPath,
    string BootableWimPath);
