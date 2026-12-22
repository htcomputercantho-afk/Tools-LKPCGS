using LinhKienPCGiaSi.WindowsInstaller.Core.Enums;

namespace LinhKienPCGiaSi.WindowsInstaller.Core.Models;

/// <summary>Snapshot of the runtime environment the application is running in.</summary>
public sealed record SystemStatus(
    bool IsElevated,
    FirmwareType FirmwareType,
    DateTimeOffset CollectedAt);
