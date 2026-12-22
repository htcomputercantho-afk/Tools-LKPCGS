using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;
using LinhKienPCGiaSi.WindowsInstaller.Core.Enums;
using LinhKienPCGiaSi.WindowsInstaller.Core.Interfaces;
using LinhKienPCGiaSi.WindowsInstaller.Core.Models;
using LinhKienPCGiaSi.WindowsInstaller.Infrastructure.WindowsSystem;
using Microsoft.Win32;

namespace LinhKienPCGiaSi.WindowsInstaller.Infrastructure.Hardware;

/// <summary>
/// Read-only hardware and storage discovery using Windows runtime APIs, Registry and WMI.
/// Performs zero write or destructive operations.
/// </summary>
public sealed class HardwareService : IHardwareService
{
    private const string BiosKey = @"HARDWARE\DESCRIPTION\System\BIOS";
    private const string CpuKey = @"HARDWARE\DESCRIPTION\System\CentralProcessor\0";
    private const string WindowsVersionKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
    private const string DisplayClassKey = @"SYSTEM\ControlSet001\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
    private const string Unknown = "Unknown";

    public Task<ComputerInfo> GetComputerInfoAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var info = new ComputerInfo(
            Environment.MachineName,
            ReadRegistryString(BiosKey, "SystemManufacturer"),
            ReadRegistryString(BiosKey, "SystemProductName"),
            ReadOperatingSystemDisplayName(),
            RuntimeInformation.OSArchitecture.ToString());
        return Task.FromResult(info);
    }

    public Task<MotherboardInfo> GetMotherboardInfoAsync(CancellationToken cancellationToken = default) =>
        Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                using var searcher = new ManagementObjectSearcher("SELECT Manufacturer, Product, Version, SerialNumber FROM Win32_BaseBoard");
                foreach (ManagementObject obj in searcher.Get())
                {
                    var manufacturer = CleanHardwareString(obj["Manufacturer"] as string);
                    var product = CleanHardwareString(obj["Product"] as string);
                    var version = CleanHardwareString(obj["Version"] as string);
                    var serial = CleanHardwareString(obj["SerialNumber"] as string);

                    if (!string.IsNullOrEmpty(manufacturer) || !string.IsNullOrEmpty(product))
                    {
                        return new MotherboardInfo(
                            string.IsNullOrEmpty(manufacturer) ? Unknown : manufacturer,
                            string.IsNullOrEmpty(product) ? Unknown : product,
                            version,
                            serial);
                    }
                }
            }
            catch
            {
                // Fall back to BIOS registry values.
            }

            return new MotherboardInfo(
                ReadRegistryString(BiosKey, "BaseBoardManufacturer"),
                ReadRegistryString(BiosKey, "BaseBoardProduct"),
                ReadRegistryString(BiosKey, "BaseBoardVersion"),
                string.Empty);
        }, cancellationToken);

    public Task<CpuInfo> GetCpuInfoAsync(CancellationToken cancellationToken = default) =>
        Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var name = ReadRegistryString(CpuKey, "ProcessorNameString");
            var arch = GetCpuArchitecture();
            var logical = Environment.ProcessorCount;
            int? cores = null;
            var maxClock = 0;
            var socket = string.Empty;
            var l3Cache = 0;

            try
            {
                using var searcher = new ManagementObjectSearcher(
                    "SELECT Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, SocketDesignation, L3CacheSize FROM Win32_Processor");
                foreach (ManagementObject obj in searcher.Get())
                {
                    if (obj["Name"] is string wmiName && !string.IsNullOrWhiteSpace(wmiName))
                    {
                        name = wmiName.Trim();
                    }

                    if (obj["NumberOfCores"] is not null)
                    {
                        cores = Convert.ToInt32(obj["NumberOfCores"], CultureInfo.InvariantCulture);
                    }

                    if (obj["NumberOfLogicalProcessors"] is not null)
                    {
                        logical = Convert.ToInt32(obj["NumberOfLogicalProcessors"], CultureInfo.InvariantCulture);
                    }

                    if (obj["MaxClockSpeed"] is not null)
                    {
                        maxClock = Convert.ToInt32(obj["MaxClockSpeed"], CultureInfo.InvariantCulture);
                    }

                    socket = CleanHardwareString(obj["SocketDesignation"] as string);
                    if (obj["L3CacheSize"] is not null)
                    {
                        l3Cache = Convert.ToInt32(obj["L3CacheSize"], CultureInfo.InvariantCulture);
                    }

                    break;
                }
            }
            catch
            {
                // Keep registry/runtime fallback.
            }

            return new CpuInfo(name, arch, logical, cores, maxClock, socket, l3Cache);
        }, cancellationToken);

    public Task<MemoryInfo> GetMemoryInfoAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var status = new NativeMethods.MemoryStatusEx { Length = (uint)Marshal.SizeOf<NativeMethods.MemoryStatusEx>() };
        var info = NativeMethods.GlobalMemoryStatusEx(ref status)
            ? new MemoryInfo((long)status.TotalPhys, (long)status.AvailPhys)
            : new MemoryInfo(0, 0);
        return Task.FromResult(info);
    }

    public Task<IReadOnlyList<PhysicalDiskInfo>> GetPhysicalDisksAsync(CancellationToken cancellationToken = default) =>
        Task.Run<IReadOnlyList<PhysicalDiskInfo>>(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var disks = QueryStoragePhysicalDisks();
            if (disks.Count > 0)
            {
                if (disks.Any(d => string.IsNullOrWhiteSpace(d.UniqueId)))
                {
                    var dpIds = QueryDiskPartUniqueIds(disks.Select(d => d.Number));
                    disks = disks.Select(d =>
                        string.IsNullOrWhiteSpace(d.UniqueId) && dpIds.TryGetValue(d.Number, out var dp) && !string.IsNullOrWhiteSpace(dp.UniqueId)
                            ? d with { UniqueId = dp.UniqueId, PartitionStyle = d.PartitionStyle == PartitionStyle.Unknown ? dp.Style : d.PartitionStyle }
                            : d).ToList();
                }

                return disks;
            }

            var win32 = QueryWin32DiskDrives();
            return win32.Count > 0 ? win32 : DiskPartDiskEnumerator.Enumerate();
        }, cancellationToken);

    public Task<IReadOnlyList<VolumeInfo>> GetVolumesAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var systemRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
        var volumes = new List<VolumeInfo>();

        foreach (var drive in DriveInfo.GetDrives())
        {
            if (!drive.IsReady)
            {
                continue;
            }

            if (drive.DriveType is not (DriveType.Fixed or DriveType.Removable))
            {
                continue;
            }

            var isSystem = string.Equals(drive.Name, systemRoot, StringComparison.OrdinalIgnoreCase);
            var kind = drive.DriveType == DriveType.Removable
                ? "USB / Di động"
                : isSystem ? "Ổ hệ thống" : "Ổ dữ liệu";

            var label = string.IsNullOrWhiteSpace(drive.VolumeLabel) ? "Local Disk" : drive.VolumeLabel.Trim();
            volumes.Add(new VolumeInfo(
                drive.Name.TrimEnd('\\'),
                label,
                drive.DriveFormat,
                kind,
                drive.TotalSize,
                drive.AvailableFreeSpace,
                isSystem));
        }

        return Task.FromResult<IReadOnlyList<VolumeInfo>>(volumes);
    }

    public Task<IReadOnlyList<GpuInfo>> GetGpusAsync(CancellationToken cancellationToken = default) =>
        Task.Run<IReadOnlyList<GpuInfo>>(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var regVram = ReadRegistryGpuVramMap();
            var result = new List<GpuInfo>();

            try
            {
                using var searcher = new ManagementObjectSearcher(
                    "SELECT Name, AdapterRAM, DriverVersion, CurrentHorizontalResolution, CurrentVerticalResolution, CurrentRefreshRate FROM Win32_VideoController");
                foreach (ManagementObject obj in searcher.Get())
                {
                    var name = (obj["Name"] as string)?.Trim();
                    if (string.IsNullOrEmpty(name))
                    {
                        continue;
                    }

                    long vram = 0;
                    if (regVram.TryGetValue(name, out var exactVram) && exactVram > 0)
                    {
                        vram = exactVram;
                    }
                    else if (obj["AdapterRAM"] is not null)
                    {
                        vram = Convert.ToInt64(obj["AdapterRAM"], CultureInfo.InvariantCulture);
                    }

                    var driver = (obj["DriverVersion"] as string)?.Trim() ?? string.Empty;
                    var displayMode = string.Empty;
                    if (obj["CurrentHorizontalResolution"] is not null && obj["CurrentVerticalResolution"] is not null)
                    {
                        var w = Convert.ToInt32(obj["CurrentHorizontalResolution"], CultureInfo.InvariantCulture);
                        var h = Convert.ToInt32(obj["CurrentVerticalResolution"], CultureInfo.InvariantCulture);
                        var hz = obj["CurrentRefreshRate"] is not null
                            ? Convert.ToInt32(obj["CurrentRefreshRate"], CultureInfo.InvariantCulture)
                            : 0;
                        if (w > 0 && h > 0)
                        {
                            displayMode = hz > 0 ? $"{w}×{h} @ {hz} Hz" : $"{w}×{h}";
                        }
                    }

                    var isDiscrete = IsDiscreteGpuName(name);
                    result.Add(new GpuInfo(name, vram, driver, isDiscrete, displayMode));
                }
            }
            catch
            {
                // WMI may be unavailable in restricted environments.
            }

            return result
                .OrderByDescending(g => g.IsDiscrete)
                .ThenByDescending(g => g.VramBytes)
                .ToList();
        }, cancellationToken);

    public Task<IReadOnlyList<RamModuleInfo>> GetRamModulesAsync(CancellationToken cancellationToken = default) =>
        Task.Run<IReadOnlyList<RamModuleInfo>>(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = new List<RamModuleInfo>();

            try
            {
                using var searcher = new ManagementObjectSearcher(
                    "SELECT Manufacturer, PartNumber, Capacity, ConfiguredClockSpeed, Speed, SMBIOSMemoryType FROM Win32_PhysicalMemory");
                foreach (ManagementObject obj in searcher.Get())
                {
                    var capacity = obj["Capacity"] is not null ? Convert.ToInt64(obj["Capacity"], CultureInfo.InvariantCulture) : 0;
                    if (capacity <= 0)
                    {
                        continue;
                    }

                    var manufacturer = CleanHardwareString(obj["Manufacturer"] as string);
                    var partNumber = CleanHardwareString(obj["PartNumber"] as string);
                    var clock = obj["ConfiguredClockSpeed"] is not null
                        ? Convert.ToInt32(obj["ConfiguredClockSpeed"], CultureInfo.InvariantCulture)
                        : obj["Speed"] is not null
                            ? Convert.ToInt32(obj["Speed"], CultureInfo.InvariantCulture)
                            : 0;
                    var memTypeCode = obj["SMBIOSMemoryType"] is not null
                        ? Convert.ToInt32(obj["SMBIOSMemoryType"], CultureInfo.InvariantCulture)
                        : 0;

                    result.Add(new RamModuleInfo(
                        manufacturer,
                        partNumber,
                        capacity,
                        clock,
                        MapMemoryType(memTypeCode)));
                }
            }
            catch
            {
                // WMI may be unavailable in restricted environments.
            }

            return result;
        }, cancellationToken);

    public Task<IReadOnlyList<NetworkAdapterInfo>> GetNetworkAdaptersAsync(CancellationToken cancellationToken = default) =>
        Task.Run<IReadOnlyList<NetworkAdapterInfo>>(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = new List<NetworkAdapterInfo>();

            try
            {
                using var searcher = new ManagementObjectSearcher(
                    "SELECT Name, NetConnectionID, PhysicalAdapter, NetConnectionStatus, Speed FROM Win32_NetworkAdapter WHERE PhysicalAdapter = TRUE");
                foreach (ManagementObject obj in searcher.Get())
                {
                    var name = (obj["Name"] as string)?.Trim();
                    if (string.IsNullOrEmpty(name) || IsVirtualOrIgnoredAdapter(name))
                    {
                        continue;
                    }

                    var connId = (obj["NetConnectionID"] as string)?.Trim() ?? string.Empty;
                    var isWifi = IsWifiAdapter(name, connId);
                    var status = obj["NetConnectionStatus"] is not null
                        ? Convert.ToInt32(obj["NetConnectionStatus"], CultureInfo.InvariantCulture)
                        : 0;
                    var isConnected = status == 2;
                    long speed = 0;
                    if (isConnected && obj["Speed"] is not null)
                    {
                        var rawSpeed = Convert.ToUInt64(obj["Speed"], CultureInfo.InvariantCulture);
                        if (rawSpeed is > 0 and < 1_000_000_000_000UL)
                        {
                            speed = (long)rawSpeed;
                        }
                    }

                    result.Add(new NetworkAdapterInfo(
                        name,
                        isWifi ? "Wi-Fi" : "LAN (Ethernet)",
                        isWifi,
                        isConnected,
                        speed));
                }
            }
            catch
            {
                // WMI may be unavailable in restricted environments.
            }

            return result
                .GroupBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.OrderByDescending(x => x.IsConnected).First())
                .OrderBy(a => a.IsWifi)
                .ThenByDescending(a => a.IsConnected)
                .ToList();
        }, cancellationToken);

    public Task<BiosInfo> GetBiosInfoAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var info = new BiosInfo(
            ReadRegistryString(BiosKey, "BIOSVendor"),
            ReadRegistryString(BiosKey, "BIOSVersion"),
            ParseDate(ReadRegistryString(BiosKey, "BIOSReleaseDate")),
            SystemStatusService.GetFirmwareType());
        return Task.FromResult(info);
    }

    /// <summary>Native CPU architecture (not the OS or process architecture).</summary>
    internal static string GetCpuArchitecture()
    {
        NativeMethods.GetNativeSystemInfo(out var info);
        return MapProcessorArchitecture(info.ProcessorArchitecture);
    }

    internal static string MapProcessorArchitecture(ushort value) => value switch
    {
        0 => "x86",
        5 => "ARM",
        6 => "IA64",
        9 => "x64",
        12 => "ARM64",
        _ => Unknown,
    };

    internal static DateTimeOffset? ParseDate(string value) =>
        DateTimeOffset.TryParse(value, CultureInfo.GetCultureInfo("en-US"), DateTimeStyles.AssumeLocal, out var date)
            ? date
            : null;

    private static List<PhysicalDiskInfo> QueryStoragePhysicalDisks()
    {
        var result = new List<PhysicalDiskInfo>();
        try
        {
            var scope = new ManagementScope(@"\\.\root\Microsoft\Windows\Storage");
            scope.Connect();

            // Partition styles & invariant UniqueId / GPT Guid by disk number
            var styles = new Dictionary<int, (PartitionStyle Style, string? UniqueId)>();
            using (var diskSearcher = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT Number, PartitionStyle, Guid, UniqueId FROM MSFT_Disk")))
            {
                foreach (ManagementObject disk in diskSearcher.Get())
                {
                    if (disk["Number"] is null)
                    {
                        continue;
                    }

                    var num = Convert.ToInt32(disk["Number"], CultureInfo.InvariantCulture);
                    var ps = disk["PartitionStyle"] is not null ? Convert.ToInt32(disk["PartitionStyle"], CultureInfo.InvariantCulture) : 0;
                    var style = ps switch
                    {
                        1 => PartitionStyle.Mbr,
                        2 => PartitionStyle.Gpt,
                        _ => PartitionStyle.Raw,
                    };
                    var diskGuid = (disk["Guid"] as string)?.Trim();
                    var uniqueId = (disk["UniqueId"] as string)?.Trim();
                    styles[num] = (style, !string.IsNullOrWhiteSpace(diskGuid) ? diskGuid : uniqueId);
                }
            }

            // All partitions per disk (including hidden EFI, MSR, Recovery)
            var partitionsByDisk = QueryDiskPartitions(scope);

            var sataSmartMap = SmartReader.TryReadAllSataWmi();

            using var physSearcher = new ManagementObjectSearcher(
                scope,
                new ObjectQuery("SELECT ObjectId, DeviceId, FriendlyName, SerialNumber, Size, MediaType, BusType, HealthStatus FROM MSFT_PhysicalDisk"));
            foreach (ManagementObject phys in physSearcher.Get())
            {
                var devId = (phys["DeviceId"] as string)?.Trim() ?? string.Empty;
                _ = int.TryParse(devId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var num);

                var model = (phys["FriendlyName"] as string)?.Trim() ?? "Physical Disk";
                var serial = (phys["SerialNumber"] as string)?.Trim();
                var size = phys["Size"] is not null ? Convert.ToInt64(phys["Size"], CultureInfo.InvariantCulture) : 0;
                var mediaCode = phys["MediaType"] is not null ? Convert.ToInt32(phys["MediaType"], CultureInfo.InvariantCulture) : 0;
                var busCode = phys["BusType"] is not null ? Convert.ToInt32(phys["BusType"], CultureInfo.InvariantCulture) : 0;
                var healthCode = phys["HealthStatus"] is not null ? Convert.ToInt32(phys["HealthStatus"], CultureInfo.InvariantCulture) : -1;

                var bus = MapBusType(busCode);
                var media = busCode == 7
                    ? DiskMediaType.Removable
                    : mediaCode switch
                    {
                        3 => DiskMediaType.Hdd,
                        4 or 5 => DiskMediaType.Ssd,
                        _ => busCode == 17 ? DiskMediaType.Ssd : DiskMediaType.Unknown,
                    };

                var healthText = healthCode switch
                {
                    0 => "Tốt (Healthy)",
                    1 => "Cảnh báo",
                    2 => "Lỗi / Nguy hiểm",
                    _ => "Không rõ",
                };

                var (relHealth, relTemp, relHours) = ReadReliabilityCounter(phys);
                var directSmart = busCode == 17
                    ? SmartReader.TryReadNvme(num)
                    : MatchSataSmart(sataSmartMap, model, serial);

                var healthPct = relHealth ?? directSmart.HealthPercent;
                var temp = relTemp ?? directSmart.TemperatureCelsius;
                var powerOnHours = relHours ?? directSmart.PowerOnHours;
                var hasDiskMeta = styles.TryGetValue(num, out var diskMeta);
                var style = hasDiskMeta ? diskMeta.Style : PartitionStyle.Unknown;
                var uniqueId = hasDiskMeta ? diskMeta.UniqueId : null;
                var parts = partitionsByDisk.TryGetValue(num, out var diskParts)
                    ? (IReadOnlyList<PartitionInfo>)diskParts
                    : [];

                result.Add(new PhysicalDiskInfo(
                    num,
                    model,
                    serial,
                    size,
                    media,
                    style,
                    parts,
                    bus,
                    healthText,
                    healthPct,
                    temp,
                    powerOnHours,
                    directSmart.TotalReadBytes,
                    directSmart.TotalWrittenBytes,
                    uniqueId));
            }
        }
        catch
        {
            // Fall back to Win32_DiskDrive.
        }

        return result.OrderBy(d => d.Number).ToList();
    }

    private static Dictionary<int, List<PartitionInfo>> QueryDiskPartitions(ManagementScope scope)
    {
        var map = new Dictionary<int, List<PartitionInfo>>();
        var driveMeta = new Dictionary<char, (string Label, string FileSystem)>();
        var bitLockerDrives = QueryBitLockerEncryptedDrives();
        var systemDriveLetter = (Path.GetPathRoot(Environment.SystemDirectory) ?? "C:")[0];

        foreach (var d in DriveInfo.GetDrives())
        {
            if (d.IsReady && d.Name.Length > 0)
            {
                driveMeta[char.ToUpperInvariant(d.Name[0])] = (
                    string.IsNullOrWhiteSpace(d.VolumeLabel) ? "Local Disk" : d.VolumeLabel.Trim(),
                    d.DriveFormat);
            }
        }

        try
        {
            using var searcher = new ManagementObjectSearcher(
                scope,
                new ObjectQuery("SELECT DiskNumber, PartitionNumber, DriveLetter, Size, Offset, GptType, Guid, IsHidden, IsSystem, IsBoot FROM MSFT_Partition"));

            foreach (ManagementObject obj in searcher.Get())
            {
                if (obj["DiskNumber"] is null)
                {
                    continue;
                }

                var diskNum = Convert.ToInt32(obj["DiskNumber"], CultureInfo.InvariantCulture);
                var partNum = obj["PartitionNumber"] is not null ? Convert.ToInt32(obj["PartitionNumber"], CultureInfo.InvariantCulture) : 0;
                var size = obj["Size"] is not null ? Convert.ToInt64(obj["Size"], CultureInfo.InvariantCulture) : 0L;
                var offset = obj["Offset"] is not null ? Convert.ToInt64(obj["Offset"], CultureInfo.InvariantCulture) : 0L;
                var gptType = (obj["GptType"] as string)?.Trim() ?? string.Empty;
                var partGuid = (obj["Guid"] as string)?.Trim();
                var isHiddenFlag = obj["IsHidden"] is bool h && h;
                var isSystemFlag = obj["IsSystem"] is bool s && s;
                var isBootFlag = obj["IsBoot"] is bool b && b;

                string? driveLetter = null;
                string? label = null;
                string? fs = null;

                if (obj["DriveLetter"] is not null)
                {
                    var ch = Convert.ToChar(obj["DriveLetter"], CultureInfo.InvariantCulture);
                    if (char.IsLetter(ch))
                    {
                        var upper = char.ToUpperInvariant(ch);
                        driveLetter = $"{upper}:";
                        if (driveMeta.TryGetValue(upper, out var meta))
                        {
                            label = meta.Label;
                            fs = meta.FileSystem;
                        }
                    }
                }

                var (partType, isHidden, isSystem) = ClassifyPartition(
                    gptType,
                    driveLetter,
                    systemDriveLetter,
                    isHiddenFlag,
                    isSystemFlag,
                    isBootFlag);

                if (string.IsNullOrWhiteSpace(label))
                {
                    label = partType;
                }

                if (!map.TryGetValue(diskNum, out var list))
                {
                    list = [];
                    map[diskNum] = list;
                }

                var isBitLocker = !string.IsNullOrWhiteSpace(driveLetter) && bitLockerDrives.Contains(driveLetter);
                list.Add(new PartitionInfo(partNum, driveLetter, label, fs, size, offset, partType, isHidden, isSystem, partGuid, isBitLocker));
            }

            foreach (var list in map.Values)
            {
                list.Sort((a, b) => a.OffsetBytes.CompareTo(b.OffsetBytes));
            }
        }
        catch
        {
            // Ignore if MSFT_Partition is unavailable.
        }

        return map;
    }

    private static HashSet<string> QueryBitLockerEncryptedDrives()
    {
        var encrypted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var bdeScope = new ManagementScope(@"\\.\root\CIMV2\Security\MicrosoftVolumeEncryption");
            bdeScope.Connect();
            using var searcher = new ManagementObjectSearcher(
                bdeScope,
                new ObjectQuery("SELECT DriveLetter, ProtectionStatus, ConversionStatus FROM Win32_EncryptableVolume"));
            foreach (ManagementObject obj in searcher.Get())
            {
                var letter = (obj["DriveLetter"] as string)?.Trim();
                if (string.IsNullOrWhiteSpace(letter))
                {
                    continue;
                }

                var protection = obj["ProtectionStatus"] is not null
                    ? Convert.ToInt32(obj["ProtectionStatus"], CultureInfo.InvariantCulture)
                    : 0;
                var conversion = obj["ConversionStatus"] is not null
                    ? Convert.ToInt32(obj["ConversionStatus"], CultureInfo.InvariantCulture)
                    : 0;

                if (protection != 0 || conversion != 0)
                {
                    encrypted.Add(letter.TrimEnd('\\'));
                }
            }
        }
        catch
        {
            // Ignore when BitLocker WMI provider is unavailable (e.g. WinPE or restricted editions).
        }

        return encrypted;
    }

    private static (string PartitionType, bool IsHidden, bool IsSystem) ClassifyPartition(
        string gptType,
        string? driveLetter,
        char systemDriveLetter,
        bool isHiddenFlag,
        bool isSystemFlag,
        bool isBootFlag)
    {
        if (gptType.Equals("{c12a7328-f81f-11d2-ba4b-00a0c93ec93b}", StringComparison.OrdinalIgnoreCase))
        {
            return ("EFI System (Ẩn)", true, true);
        }

        if (gptType.Equals("{e3c9e316-0b5c-4db8-817d-f92df00215ae}", StringComparison.OrdinalIgnoreCase))
        {
            return ("MSR Reserved (Ẩn)", true, true);
        }

        if (gptType.Equals("{de94bba4-06d1-4d40-a16a-bfd50179d6ac}", StringComparison.OrdinalIgnoreCase))
        {
            return ("Recovery (Ẩn)", true, true);
        }

        var isWindowsOsDrive = !string.IsNullOrEmpty(driveLetter)
            && char.ToUpperInvariant(driveLetter[0]) == char.ToUpperInvariant(systemDriveLetter);

        if (isWindowsOsDrive)
        {
            return ("Windows OS", false, true);
        }

        if (isHiddenFlag || string.IsNullOrEmpty(driveLetter))
        {
            return (isSystemFlag || isBootFlag ? "Hệ thống (Ẩn)" : "Phân vùng ẩn", true, isSystemFlag || isBootFlag);
        }

        return ("Dữ liệu (Data)", false, false);
    }

    private static SmartMetrics MatchSataSmart(Dictionary<string, SmartMetrics> sataMap, string model, string? serial)
    {
        if (sataMap.Count == 0)
        {
            return default;
        }

        var cleanModel = model.Replace(" ", "_", StringComparison.Ordinal);
        foreach (var kv in sataMap)
        {
            if ((!string.IsNullOrWhiteSpace(serial) && kv.Key.Contains(serial.Trim(), StringComparison.OrdinalIgnoreCase))
                || kv.Key.Contains(cleanModel, StringComparison.OrdinalIgnoreCase)
                || kv.Key.Contains(model.Split(' ')[0], StringComparison.OrdinalIgnoreCase))
            {
                return kv.Value;
            }
        }

        return default;
    }

    private static (int? HealthPercent, int? Temp, int? PowerOnHours) ReadReliabilityCounter(ManagementObject physicalDisk)
    {
        try
        {
            using var related = physicalDisk.GetRelated("MSFT_StorageReliabilityCounter");
            foreach (ManagementObject rel in related)
            {
                int? temp = null;
                if (rel["Temperature"] is not null)
                {
                    var t = Convert.ToInt32(rel["Temperature"], CultureInfo.InvariantCulture);
                    if (t is > 0 and < 120)
                    {
                        temp = t;
                    }
                }

                int? healthPct = null;
                if (rel["Wear"] is not null)
                {
                    var wear = Convert.ToInt32(rel["Wear"], CultureInfo.InvariantCulture);
                    if (wear is >= 0 and <= 100)
                    {
                        healthPct = 100 - wear;
                    }
                }

                int? powerOnHours = null;
                if (rel["PowerOnHours"] is not null)
                {
                    var hours = Convert.ToInt64(rel["PowerOnHours"], CultureInfo.InvariantCulture);
                    if (hours is > 0 and < int.MaxValue)
                    {
                        powerOnHours = (int)hours;
                    }
                }

                return (healthPct, temp, powerOnHours);
            }
        }
        catch
        {
            // Drive firmware or permissions may not expose reliability counters.
        }

        return (null, null, null);
    }

    private static List<PhysicalDiskInfo> QueryWin32DiskDrives()
    {
        var result = new List<PhysicalDiskInfo>();
        try
        {
            var partitionsByDisk = QueryWin32PartitionsByDisk();
            var rawDisks = new List<(int Index, string Model, string? Serial, long Size, string Bus, string Status)>();

            using var searcher = new ManagementObjectSearcher("SELECT Index, Model, SerialNumber, Size, InterfaceType, Status FROM Win32_DiskDrive");
            foreach (ManagementObject obj in searcher.Get())
            {
                var idx = obj["Index"] is not null ? Convert.ToInt32(obj["Index"], CultureInfo.InvariantCulture) : 0;
                var model = (obj["Model"] as string)?.Trim() ?? "Physical Disk";
                var serial = (obj["SerialNumber"] as string)?.Trim();
                var size = obj["Size"] is not null ? Convert.ToInt64(obj["Size"], CultureInfo.InvariantCulture) : 0;
                var bus = (obj["InterfaceType"] as string)?.Trim() ?? Unknown;
                var status = string.Equals(obj["Status"] as string, "OK", StringComparison.OrdinalIgnoreCase)
                    ? "Tốt (OK)"
                    : (obj["Status"] as string) ?? "Không rõ";

                rawDisks.Add((idx, model, serial, size, bus, status));
            }

            var diskPartIds = QueryDiskPartUniqueIds(rawDisks.Select(d => d.Index));

            foreach (var d in rawDisks)
            {
                diskPartIds.TryGetValue(d.Index, out var dpInfo);
                var parts = partitionsByDisk.TryGetValue(d.Index, out var pList)
                    ? pList
                    : [];

                result.Add(new PhysicalDiskInfo(
                    d.Index,
                    d.Model,
                    d.Serial,
                    d.Size,
                    DiskMediaType.Unknown,
                    dpInfo.Style,
                    parts,
                    d.Bus,
                    d.Status,
                    UniqueId: dpInfo.UniqueId));
            }
        }
        catch
        {
            // Ignore in restricted environments.
        }

        return result.OrderBy(d => d.Number).ToList();
    }

    private static Dictionary<int, List<PartitionInfo>> QueryWin32PartitionsByDisk()
    {
        var map = new Dictionary<int, List<PartitionInfo>>();
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT DiskIndex, Index, StartingOffset, Size, Type FROM Win32_DiskPartition");
            foreach (ManagementObject obj in searcher.Get())
            {
                var diskIdx = obj["DiskIndex"] is not null ? Convert.ToInt32(obj["DiskIndex"], CultureInfo.InvariantCulture) : -1;
                if (diskIdx < 0)
                {
                    continue;
                }

                var partIndex = obj["Index"] is not null ? Convert.ToInt32(obj["Index"], CultureInfo.InvariantCulture) + 1 : 1;
                var offset = obj["StartingOffset"] is not null ? Convert.ToInt64(obj["StartingOffset"], CultureInfo.InvariantCulture) : 0L;
                var size = obj["Size"] is not null ? Convert.ToInt64(obj["Size"], CultureInfo.InvariantCulture) : 0L;
                var rawType = (obj["Type"] as string)?.Trim() ?? string.Empty;

                var isHidden = rawType.Contains("System", StringComparison.OrdinalIgnoreCase)
                    || rawType.Contains("Reserved", StringComparison.OrdinalIgnoreCase)
                    || rawType.Contains("Recovery", StringComparison.OrdinalIgnoreCase);

                var label = rawType.Contains("System", StringComparison.OrdinalIgnoreCase)
                    ? "EFI System (Ẩn)"
                    : rawType.Contains("Reserved", StringComparison.OrdinalIgnoreCase)
                        ? "MSR Reserved (Ẩn)"
                        : rawType.Contains("Recovery", StringComparison.OrdinalIgnoreCase)
                            ? "Recovery (Ẩn)"
                            : string.IsNullOrWhiteSpace(rawType) ? "Data" : rawType;

                if (!map.TryGetValue(diskIdx, out var list))
                {
                    list = [];
                    map[diskIdx] = list;
                }

                list.Add(new PartitionInfo(
                    partIndex,
                    DriveLetter: null,
                    Label: null,
                    FileSystem: null,
                    SizeBytes: size,
                    PartitionType: label,
                    IsHidden: isHidden,
                    IsSystem: false,
                    OffsetBytes: offset));
            }

            foreach (var list in map.Values)
            {
                list.Sort((a, b) => a.Index.CompareTo(b.Index));
            }
        }
        catch
        {
            // Best-effort partition enumeration.
        }

        return map;
    }

    private static Dictionary<int, (string? UniqueId, PartitionStyle Style)> QueryDiskPartUniqueIds(IEnumerable<int> diskIndices)
    {
        var indices = diskIndices.Distinct().OrderBy(i => i).ToList();
        if (indices.Count == 0)
        {
            return [];
        }

        var scriptPath = Path.Combine(Path.GetTempPath(), $"lkpcgs-dp-{Guid.NewGuid():N}.txt");
        try
        {
            var lines = new List<string>();
            foreach (var idx in indices)
            {
                lines.Add($"select disk {idx}");
                lines.Add("detail disk");
            }

            lines.Add("exit");
            File.WriteAllLines(scriptPath, lines);

            var diskpartExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "diskpart.exe");
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = File.Exists(diskpartExe) ? diskpartExe : "diskpart.exe",
                Arguments = $"/s \"{scriptPath}\"",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };

            using var proc = System.Diagnostics.Process.Start(psi);
            if (proc is null)
            {
                return [];
            }

            var output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(15_000);
            return ParseDiskPartDetailOutput(output, indices);
        }
        catch
        {
            return [];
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

    public static Dictionary<int, (string? UniqueId, PartitionStyle Style)> ParseDiskPartDetailOutput(
        string output,
        IReadOnlyList<int> queriedIndices)
    {
        var result = new Dictionary<int, (string? UniqueId, PartitionStyle Style)>();
        if (string.IsNullOrWhiteSpace(output))
        {
            return result;
        }

        int? currentDisk = null;
        var seqIdx = 0;

        foreach (var rawLine in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var line = rawLine.Trim();

            // Match "Disk 0 is now the selected disk." (or localized equivalent containing Disk <N>)
            if (line.Contains("selected disk", StringComparison.OrdinalIgnoreCase)
                || line.StartsWith("Disk ", StringComparison.OrdinalIgnoreCase))
            {
                var tokens = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (tokens.Length >= 2 && int.TryParse(tokens[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedIdx))
                {
                    currentDisk = parsedIdx;
                    continue;
                }
            }

            if (line.StartsWith("Disk ID:", StringComparison.OrdinalIgnoreCase))
            {
                var idValue = line["Disk ID:".Length..].Trim();
                var targetDisk = currentDisk ?? (seqIdx < queriedIndices.Count ? queriedIndices[seqIdx++] : (int?)null);
                if (targetDisk.HasValue && !string.IsNullOrWhiteSpace(idValue))
                {
                    var style = idValue.StartsWith('{') && idValue.EndsWith('}')
                        ? PartitionStyle.Gpt
                        : string.Equals(idValue, "00000000", StringComparison.OrdinalIgnoreCase)
                            ? PartitionStyle.Unknown
                            : PartitionStyle.Mbr;

                    result[targetDisk.Value] = (idValue, style);
                    currentDisk = null;
                }
            }
        }

        return result;
    }

    private static Dictionary<string, long> ReadRegistryGpuVramMap()
    {
        var map = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var root = Registry.LocalMachine.OpenSubKey(DisplayClassKey, writable: false);
            if (root is null)
            {
                return map;
            }

            foreach (var subName in root.GetSubKeyNames())
            {
                if (subName.Length != 4 || !subName.All(char.IsDigit))
                {
                    continue;
                }

                using var sub = root.OpenSubKey(subName, writable: false);
                var desc = (sub?.GetValue("DriverDesc") as string)?.Trim();
                var qwMem = sub?.GetValue("HardwareInformation.qwMemorySize");
                if (string.IsNullOrEmpty(desc) || qwMem is null)
                {
                    continue;
                }

                long bytes = qwMem switch
                {
                    long l => l,
                    ulong ul => (long)ul,
                    byte[] b when b.Length >= 8 => BitConverter.ToInt64(b, 0),
                    int i => i,
                    _ => 0,
                };

                if (bytes > 0)
                {
                    map[desc] = bytes;
                }
            }
        }
        catch
        {
            // Ignore registry access issues.
        }

        return map;
    }

    private static bool IsDiscreteGpuName(string name)
    {
        if (name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)
            || name.Contains("GeForce", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Quadro", StringComparison.OrdinalIgnoreCase)
            || name.Contains("RTX", StringComparison.OrdinalIgnoreCase)
            || name.Contains("GTX", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Radeon RX", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Radeon Pro", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Intel Arc", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    private static bool IsVirtualOrIgnoredAdapter(string name) =>
        name.Contains("Virtual", StringComparison.OrdinalIgnoreCase)
        || name.Contains("Hyper-V", StringComparison.OrdinalIgnoreCase)
        || name.Contains("VMware", StringComparison.OrdinalIgnoreCase)
        || name.Contains("VirtualBox", StringComparison.OrdinalIgnoreCase)
        || name.Contains("TAP-", StringComparison.OrdinalIgnoreCase)
        || name.Contains("VPN", StringComparison.OrdinalIgnoreCase)
        || name.Contains("WAN Miniport", StringComparison.OrdinalIgnoreCase)
        || name.Contains("Bluetooth", StringComparison.OrdinalIgnoreCase)
        || name.Contains("Loopback", StringComparison.OrdinalIgnoreCase)
        || name.Contains("Kernel Debug", StringComparison.OrdinalIgnoreCase);

    private static bool IsWifiAdapter(string name, string connectionId) =>
        name.Contains("Wi-Fi", StringComparison.OrdinalIgnoreCase)
        || name.Contains("WiFi", StringComparison.OrdinalIgnoreCase)
        || name.Contains("Wireless", StringComparison.OrdinalIgnoreCase)
        || name.Contains("WLAN", StringComparison.OrdinalIgnoreCase)
        || name.Contains("802.11", StringComparison.OrdinalIgnoreCase)
        || connectionId.Contains("Wi-Fi", StringComparison.OrdinalIgnoreCase)
        || connectionId.Contains("Wireless", StringComparison.OrdinalIgnoreCase);

    private static string MapBusType(int code) => code switch
    {
        3 => "ATA",
        7 => "USB",
        8 => "RAID",
        10 => "SAS",
        11 => "SATA",
        12 => "SD",
        17 => "NVMe",
        _ => "Khác",
    };

    private static string MapMemoryType(int smbiosCode) => smbiosCode switch
    {
        20 => "DDR",
        21 => "DDR2",
        24 => "DDR3",
        26 => "DDR4",
        34 => "DDR5",
        _ => "RAM",
    };

    private static string CleanHardwareString(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var trimmed = value.Trim();
        return trimmed.Equals("Unknown", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("None", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("Default string", StringComparison.OrdinalIgnoreCase)
            ? string.Empty
            : trimmed;
    }

    private static string ReadOperatingSystemDisplayName()
    {
        var productName = ReadRegistryString(WindowsVersionKey, "ProductName");
        var displayVersion = ReadRegistryString(WindowsVersionKey, "DisplayVersion");
        var buildStr = ReadRegistryString(WindowsVersionKey, "CurrentBuildNumber");

        if (productName == Unknown)
        {
            return RuntimeInformation.OSDescription;
        }

        if (int.TryParse(buildStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out var build) && build >= 22000)
        {
            productName = productName.Replace("Windows 10", "Windows 11", StringComparison.OrdinalIgnoreCase);
        }

        var parts = new List<string> { productName };
        if (displayVersion != Unknown)
        {
            parts.Add(displayVersion);
        }

        if (buildStr != Unknown)
        {
            parts.Add($"(Build {buildStr})");
        }

        return string.Join(' ', parts);
    }

    private static string ReadRegistryString(string subKey, string name)
    {
        using var key = Registry.LocalMachine.OpenSubKey(subKey, writable: false);
        return key?.GetValue(name) as string is { Length: > 0 } value ? value.Trim() : Unknown;
    }
}
