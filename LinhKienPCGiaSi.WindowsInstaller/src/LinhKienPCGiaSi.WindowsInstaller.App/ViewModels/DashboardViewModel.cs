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
using Microsoft.Extensions.Logging;

namespace LinhKienPCGiaSi.WindowsInstaller.App.ViewModels;

public sealed partial class TelemetryBarItem : ObservableObject
{
    [ObservableProperty]
    public partial double BarHeight { get; set; } = 4;

    [ObservableProperty]
    public partial string Label { get; set; } = "0%";
}

public sealed partial class PhysicalDiskDisplayItem(
    int diskNumber,
    string title,
    string specSummary,
    string sizeText,
    string healthStatus,
    string healthDetail,
    string powerOnText,
    string totalReadWriteText) : ObservableObject
{
    public int DiskNumber { get; } = diskNumber;

    public string Title { get; } = title;

    public string SpecSummary { get; } = specSummary;

    public string SizeText { get; } = sizeText;

    public string HealthStatus { get; } = healthStatus;

    public string HealthDetail { get; } = healthDetail;

    public string PowerOnText { get; } = powerOnText;

    public string TotalReadWriteText { get; } = totalReadWriteText;

    [ObservableProperty]
    public partial string ReadWriteText { get; set; } = "Đọc: 0 B/s · Ghi: 0 B/s";

    [ObservableProperty]
    public partial double ActivePercent { get; set; }
}

public sealed record VolumeDisplayItem(
    string RootPath,
    string DisplayName,
    string DriveKind,
    string FileSystem,
    string CapacitySummary,
    string FreeSummary,
    double UsedPercent);

public sealed partial class DashboardViewModel(
    IHardwareService hardware,
    ISystemStatusService systemStatus,
    ILiveTelemetryService telemetry,
    IUiDispatcher dispatcher,
    INavigationService navigation,
    ILogger<DashboardViewModel> logger) : ObservableObject
{
    private const int ChartSampleCount = 24;
    private readonly double[] _cpuSamples = new double[ChartSampleCount];
    private readonly double[] _ramSamples = new double[ChartSampleCount];
    private CancellationTokenSource? _realtimeCts;

    public ObservableCollection<TelemetryBarItem> CpuHistoryBars { get; } = new(
        Enumerable.Range(0, ChartSampleCount).Select(_ => new TelemetryBarItem()));

    public ObservableCollection<TelemetryBarItem> RamHistoryBars { get; } = new(
        Enumerable.Range(0, ChartSampleCount).Select(_ => new TelemetryBarItem()));

    public ObservableCollection<PhysicalDiskDisplayItem> PhysicalDisks { get; } = [];

    public ObservableCollection<VolumeDisplayItem> Volumes { get; } = [];

    [ObservableProperty]
    public partial string TotalStorageSummary { get; set; } = "—";

    [ObservableProperty]
    public partial string TotalStorageFreeText { get; set; } = "—";

    [ObservableProperty]
    public partial double TotalStorageUsedPercent { get; set; }

    [ObservableProperty]
    public partial string ReadinessTitle { get; set; } = "Đang kiểm tra trạng thái hệ thống...";

    [ObservableProperty]
    public partial string ReadinessSubtitle { get; set; } = "Đang đọc thông số Mainboard, CPU, GPU, RAM, mạng và sức khỏe ổ cứng.";

    [ObservableProperty]
    public partial string AdminCheckText { get; set; } = "—";

    [ObservableProperty]
    public partial string FirmwareCheckText { get; set; } = "—";

    [ObservableProperty]
    public partial string SystemDriveCheckText { get; set; } = "—";

    // Card 1: Motherboard & BIOS
    [ObservableProperty]
    public partial string MotherboardName { get; set; } = "—";

    [ObservableProperty]
    public partial string MotherboardDetail { get; set; } = "—";

    [ObservableProperty]
    public partial string BiosDetail { get; set; } = "—";

    // Card 2: CPU (with live %)
    [ObservableProperty]
    public partial string Cpu { get; set; } = "—";

    [ObservableProperty]
    public partial double CpuUsagePercent { get; set; }

    [ObservableProperty]
    public partial string CpuUsageText { get; set; } = "0%";

    [ObservableProperty]
    public partial string CpuClockText { get; set; } = "— GHz";

    [ObservableProperty]
    public partial string CpuCoresClock { get; set; } = "—";

    [ObservableProperty]
    public partial string CpuSocketCache { get; set; } = "—";

    // Card 3: OS
    [ObservableProperty]
    public partial string OperatingSystem { get; set; } = "—";

    [ObservableProperty]
    public partial string OsMachineDetail { get; set; } = "—";

    [ObservableProperty]
    public partial string UptimeText { get; set; } = "—";

    // Card 4: GPU
    [ObservableProperty]
    public partial string GpuName { get; set; } = "Đang quét...";

    [ObservableProperty]
    public partial string GpuDetail { get; set; } = "—";

    [ObservableProperty]
    public partial string GpuDriverDisplay { get; set; } = "—";

    // Card 5: RAM (with live %)
    [ObservableProperty]
    public partial string MemorySummary { get; set; } = "—";

    [ObservableProperty]
    public partial string MemoryDetail { get; set; } = "—";

    [ObservableProperty]
    public partial string RamModulesSummary { get; set; } = "Đang đọc thông tin thanh RAM...";

    [ObservableProperty]
    public partial double MemoryUsedPercent { get; set; }

    // Card 6: Network (LAN & Wi-Fi)
    [ObservableProperty]
    public partial string LanAdapterName { get; set; } = "Không phát hiện card mạng dây";

    [ObservableProperty]
    public partial string LanStatusText { get; set; } = "—";

    [ObservableProperty]
    public partial string WifiAdapterName { get; set; } = "Không phát hiện card Wi-Fi";

    [ObservableProperty]
    public partial string WifiStatusText { get; set; } = "Không trang bị hoặc chưa cài driver";

    [ObservableProperty]
    public partial string PhysicalDiskCountText { get; set; } = "0 ổ cứng";

    [ObservableProperty]
    public partial string VolumeCountText { get; set; } = "0 ổ đĩa";

    public void Activate()
    {
        _ = LoadAndStartRealtimeAsync();
    }

    public void Deactivate()
    {
        _realtimeCts?.Cancel();
        _realtimeCts?.Dispose();
        _realtimeCts = null;
    }

    [RelayCommand]
    private void NavigateToModule(string pageKey)
    {
        if (!string.IsNullOrWhiteSpace(pageKey))
        {
            navigation.NavigateTo(pageKey);
        }
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            var computerTask = hardware.GetComputerInfoAsync();
            var moboTask = hardware.GetMotherboardInfoAsync();
            var cpuTask = hardware.GetCpuInfoAsync();
            var memoryTask = hardware.GetMemoryInfoAsync();
            var biosTask = hardware.GetBiosInfoAsync();
            var statusTask = systemStatus.GetStatusAsync();
            var volumesTask = hardware.GetVolumesAsync();
            var disksTask = hardware.GetPhysicalDisksAsync();
            var gpusTask = hardware.GetGpusAsync();
            var ramsTask = hardware.GetRamModulesAsync();
            var netsTask = hardware.GetNetworkAdaptersAsync();

            await Task.WhenAll(
                computerTask, moboTask, cpuTask, memoryTask, biosTask,
                statusTask, volumesTask, disksTask, gpusTask, ramsTask, netsTask);

            var computer = await computerTask;
            var mobo = await moboTask;
            var cpu = await cpuTask;
            var memory = await memoryTask;
            var bios = await biosTask;
            var status = await statusTask;
            var volumes = await volumesTask;
            var disks = await disksTask;
            var gpus = await gpusTask;
            var rams = await ramsTask;
            var nets = await netsTask;

            // 1. Motherboard & BIOS
            MotherboardName = $"{mobo.Manufacturer} {mobo.Product}".Trim();
            var fwMode = status.FirmwareType == FirmwareType.Uefi
                ? "UEFI"
                : status.FirmwareType == FirmwareType.Bios
                    ? "Legacy BIOS"
                    : "Không rõ";
            MotherboardDetail = string.IsNullOrWhiteSpace(mobo.Version)
                ? $"Chuẩn {fwMode}"
                : $"Rev {mobo.Version} · {fwMode}";
            var biosDate = bios.ReleaseDate.HasValue ? $" ({bios.ReleaseDate.Value:dd/MM/yyyy})" : string.Empty;
            BiosDetail = $"BIOS {bios.Version}{biosDate}";

            // 2. CPU
            Cpu = cpu.Name;
            var coreText = cpu.PhysicalCoreCount.HasValue
                ? $"{cpu.PhysicalCoreCount.Value}C/{cpu.LogicalProcessorCount}T"
                : $"{cpu.LogicalProcessorCount} luồng";
            var clockText = cpu.MaxClockSpeedMhz > 0
                ? $" · {(cpu.MaxClockSpeedMhz / 1000.0).ToString("0.00", CultureInfo.InvariantCulture)} GHz"
                : string.Empty;
            CpuCoresClock = $"{coreText}{clockText}";

            var cpuMeta = new List<string> { cpu.Architecture };
            if (!string.IsNullOrWhiteSpace(cpu.Socket))
            {
                cpuMeta.Add(cpu.Socket);
            }

            if (cpu.L3CacheKb > 0)
            {
                var l3Mb = cpu.L3CacheKb >= 1024 ? $"{cpu.L3CacheKb / 1024} MB L3" : $"{cpu.L3CacheKb} KB L3";
                cpuMeta.Add(l3Mb);
            }

            CpuSocketCache = string.Join(" · ", cpuMeta);

            // 3. Operating System
            OperatingSystem = computer.OperatingSystem;
            OsMachineDetail = $"{computer.MachineName} · {computer.OsArchitecture}";
            UpdateUptime(TimeSpan.FromMilliseconds(Environment.TickCount64));

            // 4. GPU
            if (gpus.Count > 0)
            {
                var primary = gpus[0];
                GpuName = primary.Name;
                var kind = primary.IsDiscrete ? "Rời" : "Tích hợp";
                var vramText = primary.VramBytes > 0 ? ByteSizeFormatter.Format(primary.VramBytes) : "Shared";
                var extra = gpus.Count > 1 ? $" (+{gpus.Count - 1})" : string.Empty;
                GpuDetail = $"{kind} · {vramText}{extra}";

                var gpuMeta = new List<string>();
                if (!string.IsNullOrWhiteSpace(primary.DisplayMode))
                {
                    gpuMeta.Add(primary.DisplayMode);
                }

                if (!string.IsNullOrWhiteSpace(primary.DriverVersion))
                {
                    gpuMeta.Add($"Driver {primary.DriverVersion}");
                }

                GpuDriverDisplay = gpuMeta.Count > 0 ? string.Join(" · ", gpuMeta) : "—";
            }
            else
            {
                GpuName = "Không xác định";
                GpuDetail = "Chưa nhận GPU";
                GpuDriverDisplay = "—";
            }

            // 5. RAM + Modules
            UpdateMemoryMetrics(memory.TotalBytes, memory.AvailableBytes);

            if (rams.Count > 0)
            {
                var lines = rams.Select((r, idx) =>
                {
                    var label = string.Join(' ', new[] { r.Manufacturer, r.PartNumber }.Where(s => !string.IsNullOrWhiteSpace(s)));
                    if (string.IsNullOrWhiteSpace(label))
                    {
                        label = $"Thanh RAM #{idx + 1}";
                    }

                    var speed = r.SpeedMhz > 0 ? $" @ {r.SpeedMhz} MHz" : string.Empty;
                    return $"Khe {idx + 1}: {label} — {ByteSizeFormatter.Format(r.CapacityBytes)} {r.MemoryType}{speed}";
                });
                RamModulesSummary = string.Join(Environment.NewLine, lines);
            }
            else
            {
                RamModulesSummary = "Không đọc được mã từng thanh RAM";
            }

            // 6. Network (LAN & Wi-Fi)
            var lan = nets.FirstOrDefault(n => !n.IsWifi);
            if (lan is not null)
            {
                LanAdapterName = lan.Name;
                var speedStr = FormatLinkSpeed(lan.SpeedBitsPerSecond);
                LanStatusText = lan.IsConnected
                    ? (string.IsNullOrEmpty(speedStr) ? "Online" : $"Online · {speedStr}")
                    : "Chưa cắm cáp";
            }
            else
            {
                LanAdapterName = "Không có LAN";
                LanStatusText = "—";
            }

            var wifi = nets.FirstOrDefault(n => n.IsWifi);
            if (wifi is not null)
            {
                WifiAdapterName = wifi.Name;
                var speedStr = FormatLinkSpeed(wifi.SpeedBitsPerSecond);
                WifiStatusText = wifi.IsConnected
                    ? (string.IsNullOrEmpty(speedStr) ? "Online" : $"Online · {speedStr}")
                    : "Chưa kết nối";
            }
            else
            {
                WifiAdapterName = "Không có Wi-Fi";
                WifiStatusText = "Chưa gắn card / thiếu driver";
            }

            // Physical Disks & S.M.A.R.T (Health, Temp, Power-On Hours)
            PhysicalDisks.Clear();
            foreach (var d in disks)
            {
                var mediaText = d.MediaType switch
                {
                    DiskMediaType.Ssd => "SSD",
                    DiskMediaType.Hdd => "HDD",
                    DiskMediaType.Removable => "Di động",
                    _ => "Ổ đĩa",
                };
                var styleText = d.PartitionStyle == PartitionStyle.Unknown ? string.Empty : $" · {d.PartitionStyle.ToString().ToUpperInvariant()}";
                var serialText = !string.IsNullOrWhiteSpace(d.SerialNumber) ? $" · SN: {d.SerialNumber}" : string.Empty;
                var spec = $"Disk {d.Number} · {mediaText} · {d.BusType}{styleText}{serialText}";

                var healthParts = new List<string>();
                if (d.HealthPercent.HasValue)
                {
                    healthParts.Add($"Độ bền {d.HealthPercent.Value}%");
                }

                if (d.TemperatureCelsius.HasValue)
                {
                    healthParts.Add($"{d.TemperatureCelsius.Value}°C");
                }

                var healthDetail = healthParts.Count > 0 ? string.Join(" · ", healthParts) : "S.M.A.R.T bình thường";
                var powerOnText = d.PowerOnHours.HasValue
                    ? FormatPowerOnHours(d.PowerOnHours.Value)
                    : "Thời gian dùng: Không hỗ trợ S.M.A.R.T";

                var totalReadStr = d.TotalReadBytes.HasValue ? ByteSizeFormatter.Format(d.TotalReadBytes.Value) : "—";
                var totalWriteStr = d.TotalWrittenBytes.HasValue ? ByteSizeFormatter.Format(d.TotalWrittenBytes.Value) : "—";
                var totalRwText = d.TotalReadBytes.HasValue || d.TotalWrittenBytes.HasValue
                    ? $"Tổng đọc: {totalReadStr} · Tổng ghi: {totalWriteStr}"
                    : "Tổng đọc/ghi: Không hỗ trợ S.M.A.R.T";

                PhysicalDisks.Add(new PhysicalDiskDisplayItem(
                    d.Number,
                    d.Model,
                    spec,
                    ByteSizeFormatter.Format(d.SizeBytes),
                    d.HealthStatus,
                    healthDetail,
                    powerOnText,
                    totalRwText));
            }

            PhysicalDiskCountText = $"{PhysicalDisks.Count} ổ cứng vật lý";

            // Logical Volumes
            Volumes.Clear();
            foreach (var v in volumes)
            {
                var volUsed = Math.Max(0, v.TotalBytes - v.FreeBytes);
                var pct = v.TotalBytes > 0 ? Math.Round((double)volUsed / v.TotalBytes * 100d, 1) : 0;
                Volumes.Add(new VolumeDisplayItem(
                    v.RootPath,
                    $"{v.Label} ({v.RootPath})",
                    v.DriveKind,
                    v.FileSystem,
                    $"{ByteSizeFormatter.Format(volUsed)} / {ByteSizeFormatter.Format(v.TotalBytes)} ({pct.ToString("0.#", CultureInfo.InvariantCulture)}%)",
                    $"Còn trống {ByteSizeFormatter.Format(v.FreeBytes)}",
                    pct));
            }

            var driveList = string.Join(", ", Volumes.Select(v => v.RootPath));
            VolumeCountText = Volumes.Count > 0
                ? $"{Volumes.Count} ổ ({driveList})"
                : "0 ổ đĩa";

            var totalCap = volumes.Sum(v => v.TotalBytes);
            var totalFree = volumes.Sum(v => v.FreeBytes);
            var totalUsed = Math.Max(0, totalCap - totalFree);
            TotalStorageUsedPercent = totalCap > 0
                ? Math.Round((double)totalUsed / totalCap * 100d, 1)
                : 0;
            TotalStorageSummary = totalCap > 0
                ? $"{ByteSizeFormatter.Format(totalUsed)} / {ByteSizeFormatter.Format(totalCap)}"
                : "—";
            TotalStorageFreeText = totalCap > 0
                ? $"Trống {ByteSizeFormatter.Format(totalFree)} ({(100 - TotalStorageUsedPercent).ToString("0.#", CultureInfo.InvariantCulture)}%)"
                : "—";

            AdminCheckText = status.IsElevated ? "Quyền Admin: Đạt" : "Cần quyền Admin";
            FirmwareCheckText = status.FirmwareType == FirmwareType.Uefi ? "UEFI / GPT" : status.FirmwareType.ToString();

            var sysVol = volumes.FirstOrDefault(v => v.IsSystemVolume);
            SystemDriveCheckText = sysVol is not null
                ? $"Ổ {sysVol.RootPath} trống {ByteSizeFormatter.Format(sysVol.FreeBytes)}"
                : "Không xác định ổ hệ thống";

            ReadinessTitle = status.IsElevated
                ? "Hệ thống sẵn sàng triển khai cài đặt Windows"
                : "Cần khởi chạy với quyền Administrator để triển khai";
            ReadinessSubtitle =
                $"{computer.MachineName} · {computer.OperatingSystem} · {PhysicalDiskCountText} · {VolumeCountText}.";
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Không tải được dữ liệu trang Tổng quan.");
        }
    }

    private async Task LoadAndStartRealtimeAsync()
    {
        Deactivate();
        await LoadAsync();

        var cts = new CancellationTokenSource();
        _realtimeCts = cts;

        try
        {
            // Take initial CPU baseline sample immediately.
            var initial = await telemetry.GetSnapshotAsync(cts.Token);
            dispatcher.Post(() => ApplyTelemetry(initial));

            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(1500));
            while (await timer.WaitForNextTickAsync(cts.Token))
            {
                var snapshot = await telemetry.GetSnapshotAsync(cts.Token);
                dispatcher.Post(() => ApplyTelemetry(snapshot));
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown when navigating away from Dashboard.
        }
        catch (Exception) when (cts.IsCancellationRequested)
        {
            // Ignore cancellation race during page navigation.
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Lỗi vòng lặp cập nhật thông số thời gian thực.");
        }
    }

    private void ApplyTelemetry(LiveTelemetrySnapshot snapshot)
    {
        CpuUsagePercent = snapshot.CpuUsagePercent;
        CpuUsageText = $"{snapshot.CpuUsagePercent.ToString("0.#", CultureInfo.InvariantCulture)}%";
        CpuClockText = snapshot.CpuClockGhz > 0
            ? $"{snapshot.CpuClockGhz.ToString("0.00", CultureInfo.InvariantCulture)} GHz"
            : "— GHz";
        PushSample(_cpuSamples, CpuHistoryBars, snapshot.CpuUsagePercent);

        if (snapshot.TotalMemoryBytes > 0)
        {
            UpdateMemoryMetrics(snapshot.TotalMemoryBytes, snapshot.AvailableMemoryBytes);
            PushSample(_ramSamples, RamHistoryBars, MemoryUsedPercent);
        }

        UpdateUptime(snapshot.Uptime);

        foreach (var act in snapshot.DiskActivities)
        {
            var item = PhysicalDisks.FirstOrDefault(d => d.DiskNumber == act.DiskNumber);
            if (item is not null)
            {
                item.ActivePercent = act.ActivePercent;
                item.ReadWriteText =
                    $"Đọc: {FormatThroughput(act.ReadBytesPerSec)} · Ghi: {FormatThroughput(act.WriteBytesPerSec)}";
            }
        }
    }

    private static void PushSample(double[] buffer, ObservableCollection<TelemetryBarItem> bars, double percent)
    {
        var clamped = Math.Clamp(percent, 0d, 100d);
        Array.Copy(buffer, 1, buffer, 0, buffer.Length - 1);
        buffer[^1] = clamped;

        const double maxHeight = 52d;
        for (var i = 0; i < buffer.Length; i++)
        {
            var val = buffer[i];
            bars[i].BarHeight = Math.Max(4d, Math.Round(val / 100d * maxHeight, 1));
            bars[i].Label = $"{val.ToString("0.#", CultureInfo.InvariantCulture)}%";
        }
    }

    private void UpdateMemoryMetrics(long totalBytes, long availableBytes)
    {
        var usedBytes = Math.Max(0, totalBytes - availableBytes);
        MemoryUsedPercent = totalBytes > 0
            ? Math.Round((double)usedBytes / totalBytes * 100d, 1)
            : 0;
        MemorySummary = $"{MemoryUsedPercent.ToString("0.#", CultureInfo.InvariantCulture)}%";
        MemoryDetail = $"{ByteSizeFormatter.Format(usedBytes)} / {ByteSizeFormatter.Format(totalBytes)} · Trống {ByteSizeFormatter.Format(availableBytes)}";
    }

    private void UpdateUptime(TimeSpan uptime)
    {
        UptimeText = uptime.Days > 0
            ? $"Uptime: {uptime.Days}d {uptime.Hours}h {uptime.Minutes}m {uptime.Seconds}s"
            : $"Uptime: {uptime.Hours}h {uptime.Minutes}m {uptime.Seconds}s";
    }

    private static string FormatPowerOnHours(int hours)
    {
        var days = hours / 24;
        return days > 0
            ? $"Đã dùng: {hours.ToString("N0", CultureInfo.InvariantCulture)} giờ (~{days} ngày)"
            : $"Đã dùng: {hours} giờ";
    }

    private static string FormatThroughput(long bytesPerSec) =>
        bytesPerSec <= 0 ? "0 KB/s" : $"{ByteSizeFormatter.Format(bytesPerSec)}/s";

    private static string FormatLinkSpeed(long bps)
    {
        if (bps <= 0)
        {
            return string.Empty;
        }

        if (bps >= 1_000_000_000)
        {
            return $"{(bps / 1_000_000_000.0).ToString("0.#", CultureInfo.InvariantCulture)} Gbps";
        }

        return $"{(bps / 1_000_000.0).ToString("0", CultureInfo.InvariantCulture)} Mbps";
    }
}
