using LinhKienPCGiaSi.WindowsInstaller.Core.Enums;

namespace LinhKienPCGiaSi.WindowsInstaller.Core.Models;

public sealed record ComputerInfo(
    string MachineName,
    string Manufacturer,
    string Model,
    string OperatingSystem,
    string OsArchitecture);

public sealed record CpuInfo(
    string Name,
    string Architecture,
    int LogicalProcessorCount,
    int? PhysicalCoreCount,
    int MaxClockSpeedMhz = 0,
    string Socket = "",
    int L3CacheKb = 0);

/// <summary>Read-only motherboard (baseboard) details.</summary>
public sealed record MotherboardInfo(
    string Manufacturer,
    string Product,
    string Version,
    string SerialNumber);

public sealed record MemoryInfo(
    long TotalBytes,
    long AvailableBytes);

public sealed record PartitionInfo(
    int Index,
    string? DriveLetter,
    string? Label,
    string? FileSystem,
    long SizeBytes,
    long OffsetBytes,
    string PartitionType = "Basic Data",
    bool IsHidden = false,
    bool IsSystem = false,
    string? PartitionGuid = null,
    bool IsBitLockerEncrypted = false);

public sealed record PhysicalDiskInfo(
    int Number,
    string Model,
    string? SerialNumber,
    long SizeBytes,
    DiskMediaType MediaType,
    PartitionStyle PartitionStyle,
    IReadOnlyList<PartitionInfo> Partitions,
    string BusType = "Unknown",
    string HealthStatus = "Không rõ",
    int? HealthPercent = null,
    int? TemperatureCelsius = null,
    int? PowerOnHours = null,
    long? TotalReadBytes = null,
    long? TotalWrittenBytes = null,
    string? UniqueId = null);

public sealed record BiosInfo(
    string Vendor,
    string Version,
    DateTimeOffset? ReleaseDate,
    FirmwareType FirmwareType);

/// <summary>Read-only logical volume mounted in Windows (e.g. C:\, D:\, USB).</summary>
public sealed record VolumeInfo(
    string RootPath,
    string Label,
    string FileSystem,
    string DriveKind,
    long TotalBytes,
    long FreeBytes,
    bool IsSystemVolume);

/// <summary>Read-only graphics adapter (discrete or integrated GPU).</summary>
public sealed record GpuInfo(
    string Name,
    long VramBytes,
    string DriverVersion,
    bool IsDiscrete,
    string DisplayMode = "");

/// <summary>Read-only physical RAM module installed in a DIMM slot.</summary>
public sealed record RamModuleInfo(
    string Manufacturer,
    string PartNumber,
    long CapacityBytes,
    int SpeedMhz,
    string MemoryType);

/// <summary>Read-only physical network adapter (LAN or Wi-Fi).</summary>
public sealed record NetworkAdapterInfo(
    string Name,
    string Kind,
    bool IsWifi,
    bool IsConnected,
    long SpeedBitsPerSecond = 0);

/// <summary>Real-time I/O activity snapshot for a single physical disk.</summary>
public sealed record DiskActivityInfo(
    int DiskNumber,
    long ReadBytesPerSec,
    long WriteBytesPerSec,
    int ActivePercent);

/// <summary>Lightweight real-time system telemetry snapshot.</summary>
public sealed record LiveTelemetrySnapshot(
    double CpuUsagePercent,
    long TotalMemoryBytes,
    long AvailableMemoryBytes,
    IReadOnlyList<DiskActivityInfo> DiskActivities,
    TimeSpan Uptime,
    double CpuClockGhz = 0);

/// <summary>Read-only Windows edition entry inside a WIM/ESD/ISO image.</summary>
public sealed record WindowsImageEdition(
    int Index,
    string Name,
    string Description,
    long SizeBytes,
    string Architecture = "",
    string Version = "",
    string Languages = "");

/// <summary>Live progress snapshot while downloading a Windows ISO/WIM/ESD file.</summary>
public sealed record IsoDownloadProgress(
    long BytesReceived,
    long? TotalBytes,
    double BytesPerSecond,
    TimeSpan? EstimatedRemaining);

/// <summary>Stored Google Drive folder &amp; API key settings for the internal ISO library.</summary>
public sealed record GoogleDriveSettings(
    string RootFolderId,
    string ApiKey);

/// <summary>ISO/WIM/ESD file discovered inside a Google Drive OS subfolder (e.g. '10' or '11').</summary>
public sealed record RemoteIsoFile(
    string FileId,
    string Name,
    long SizeBytes,
    DateTimeOffset? ModifiedTime,
    Uri DownloadUri);

/// <summary>Result of checking GitHub Releases for a newer application build.</summary>
public sealed record AppUpdateInfo(
    string CurrentVersion,
    string LatestVersion,
    bool IsUpdateAvailable,
    string ReleaseNotes,
    string DownloadUrl,
    long AssetSizeBytes,
    DateTimeOffset? PublishedAt,
    string ReleasePageUrl);

/// <summary>Live progress snapshot while downloading a self-update package.</summary>
public sealed record AppUpdateDownloadProgress(
    double Percent,
    long BytesReceived,
    long TotalBytes,
    double BytesPerSecond,
    string? StatusMessage = null);

