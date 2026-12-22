using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;
using LinhKienPCGiaSi.WindowsInstaller.Core.Interfaces;
using LinhKienPCGiaSi.WindowsInstaller.Core.Models;
using LinhKienPCGiaSi.WindowsInstaller.Infrastructure.WindowsSystem;

namespace LinhKienPCGiaSi.WindowsInstaller.Infrastructure.Diagnostics;

/// <summary>
/// Read-only real-time telemetry (CPU %, RAM usage, per-disk Read/Write B/s and Active %).
/// </summary>
public sealed class LiveTelemetryService : ILiveTelemetryService
{
    private readonly object _cpuGate = new();
    private ulong _prevIdle;
    private ulong _prevKernel;
    private ulong _prevUser;
    private bool _hasCpuBaseline;
    private int _baseCpuMhz;

    public Task<LiveTelemetrySnapshot> GetSnapshotAsync(CancellationToken cancellationToken = default) =>
        Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            var cpuPct = SampleCpuUsagePercent();
            var cpuClockGhz = SampleCpuClockGhz();

            var mem = new NativeMethods.MemoryStatusEx { Length = (uint)Marshal.SizeOf<NativeMethods.MemoryStatusEx>() };
            var (totalMem, availMem) = NativeMethods.GlobalMemoryStatusEx(ref mem)
                ? ((long)mem.TotalPhys, (long)mem.AvailPhys)
                : (0L, 0L);

            var diskActivities = SamplePhysicalDiskActivity();
            var uptime = TimeSpan.FromMilliseconds(Environment.TickCount64);

            return new LiveTelemetrySnapshot(cpuPct, totalMem, availMem, diskActivities, uptime, cpuClockGhz);
        }, cancellationToken);

    private double SampleCpuUsagePercent()
    {
        if (!NativeMethods.GetSystemTimes(out var idle, out var kernel, out var user))
        {
            return 0;
        }

        lock (_cpuGate)
        {
            if (!_hasCpuBaseline)
            {
                _prevIdle = idle;
                _prevKernel = kernel;
                _prevUser = user;
                _hasCpuBaseline = true;
                return 0;
            }

            var idleDelta = idle - _prevIdle;
            var kernelDelta = kernel - _prevKernel;
            var userDelta = user - _prevUser;

            _prevIdle = idle;
            _prevKernel = kernel;
            _prevUser = user;

            var total = kernelDelta + userDelta;
            if (total == 0)
            {
                return 0;
            }

            // kernelTime includes idleTime on Windows.
            var busy = total > idleDelta ? total - idleDelta : 0;
            return Math.Clamp(Math.Round((double)busy / total * 100d, 1), 0, 100);
        }
    }

    private double SampleCpuClockGhz()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT ProcessorFrequency, PercentProcessorPerformance FROM Win32_PerfFormattedData_Counters_ProcessorInformation WHERE Name = '_Total'");
            foreach (ManagementObject obj in searcher.Get())
            {
                var baseMhz = obj["ProcessorFrequency"] is not null
                    ? Convert.ToDouble(obj["ProcessorFrequency"], CultureInfo.InvariantCulture)
                    : 0d;
                var perfPct = obj["PercentProcessorPerformance"] is not null
                    ? Convert.ToDouble(obj["PercentProcessorPerformance"], CultureInfo.InvariantCulture)
                    : 0d;

                if (baseMhz <= 0)
                {
                    baseMhz = GetBaseCpuMhz();
                }

                if (baseMhz > 0 && perfPct > 0)
                {
                    return Math.Round(baseMhz * (perfPct / 100d) / 1000d, 2);
                }
            }
        }
        catch
        {
            // Fall back to static/current clock speed below.
        }

        var fallbackMhz = GetBaseCpuMhz();
        return fallbackMhz > 0 ? Math.Round(fallbackMhz / 1000d, 2) : 0d;
    }

    private int GetBaseCpuMhz()
    {
        if (_baseCpuMhz > 0)
        {
            return _baseCpuMhz;
        }

        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT MaxClockSpeed FROM Win32_Processor");
            foreach (ManagementObject obj in searcher.Get())
            {
                if (obj["MaxClockSpeed"] is not null)
                {
                    _baseCpuMhz = Convert.ToInt32(obj["MaxClockSpeed"], CultureInfo.InvariantCulture);
                    break;
                }
            }
        }
        catch
        {
            // Ignore WMI query errors.
        }

        return _baseCpuMhz;
    }

    private static List<DiskActivityInfo> SamplePhysicalDiskActivity()
    {
        var list = new List<DiskActivityInfo>();
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT Name, DiskReadBytesPersec, DiskWriteBytesPersec, PercentDiskTime FROM Win32_PerfFormattedData_PerfDisk_PhysicalDisk");
            foreach (ManagementObject obj in searcher.Get())
            {
                var name = (obj["Name"] as string)?.Trim();
                if (string.IsNullOrEmpty(name) || string.Equals(name, "_Total", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                // Instance names look like "0 C:" or "1 D:"
                var spaceIdx = name.IndexOf(' ');
                var numPart = spaceIdx > 0 ? name[..spaceIdx] : name;
                if (!int.TryParse(numPart, NumberStyles.Integer, CultureInfo.InvariantCulture, out var diskNum))
                {
                    continue;
                }

                var readBps = obj["DiskReadBytesPersec"] is not null
                    ? Convert.ToInt64(obj["DiskReadBytesPersec"], CultureInfo.InvariantCulture)
                    : 0L;
                var writeBps = obj["DiskWriteBytesPersec"] is not null
                    ? Convert.ToInt64(obj["DiskWriteBytesPersec"], CultureInfo.InvariantCulture)
                    : 0L;
                var activePct = obj["PercentDiskTime"] is not null
                    ? Math.Clamp(Convert.ToInt32(obj["PercentDiskTime"], CultureInfo.InvariantCulture), 0, 100)
                    : 0;

                list.Add(new DiskActivityInfo(diskNum, readBps, writeBps, activePct));
            }
        }
        catch
        {
            // Perf WMI may be unavailable in restricted environments.
        }

        return list;
    }
}
