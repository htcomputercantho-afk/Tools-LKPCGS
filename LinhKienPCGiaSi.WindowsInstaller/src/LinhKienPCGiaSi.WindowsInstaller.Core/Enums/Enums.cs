namespace LinhKienPCGiaSi.WindowsInstaller.Core.Enums;

/// <summary>Partition table style of a physical disk.</summary>
public enum PartitionStyle
{
    Unknown = 0,
    Mbr,
    Gpt,
    Raw,
}

/// <summary>Kind of storage media.</summary>
public enum DiskMediaType
{
    Unknown = 0,
    Hdd,
    Ssd,
    Removable,
}

/// <summary>Firmware interface the machine booted with.</summary>
public enum FirmwareType
{
    Unknown = 0,
    Bios,
    Uefi,
}

/// <summary>Severity of a log entry (independent of Microsoft.Extensions.Logging).</summary>
public enum LogSeverity
{
    Trace = 0,
    Debug,
    Information,
    Warning,
    Error,
    Critical,
}
