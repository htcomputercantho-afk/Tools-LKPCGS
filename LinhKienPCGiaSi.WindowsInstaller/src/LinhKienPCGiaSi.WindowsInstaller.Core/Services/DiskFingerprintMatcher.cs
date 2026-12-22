using LinhKienPCGiaSi.WindowsInstaller.Core.Models;

namespace LinhKienPCGiaSi.WindowsInstaller.Core.Services;

/// <summary>
/// Fail-closed hardware fingerprint matcher used in WinPE to locate the exact target disk
/// and partitions regardless of PnP DiskNumber or DriveLetter shifts.
/// </summary>
public static class DiskFingerprintMatcher
{
    public static PhysicalDiskInfo? MatchTargetDisk(
        DeploymentDiskFingerprint target,
        IReadOnlyList<PhysicalDiskInfo> liveDisks)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(liveDisks);

        // 1. Primary invariant: GPT Disk GUID / UniqueId
        if (!string.IsNullOrWhiteSpace(target.UniqueId))
        {
            var byUniqueId = liveDisks
                .Where(d => string.Equals(d.UniqueId?.Trim(), target.UniqueId.Trim(), StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (byUniqueId.Count == 1)
            {
                return byUniqueId[0];
            }
        }

        // 2. Secondary invariant: SerialNumber + Model + exact SizeBytes
        if (!string.IsNullOrWhiteSpace(target.SerialNumber))
        {
            var bySerial = liveDisks
                .Where(d => d.SizeBytes == target.SizeBytes
                    && string.Equals(d.SerialNumber?.Trim(), target.SerialNumber.Trim(), StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (bySerial.Count == 1)
            {
                return bySerial[0];
            }
        }

        // 3. Fallback invariant: Model + exact SizeBytes (only if unambiguous — exactly 1 match)
        var byModelAndSize = liveDisks
            .Where(d => d.SizeBytes == target.SizeBytes
                && string.Equals(d.Model.Trim(), target.Model.Trim(), StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (byModelAndSize.Count == 1)
        {
            return byModelAndSize[0];
        }

        // 4. Win32_DiskDrive cylinder-rounding fallback (within 16 MB + unambiguous model or single disk)
        const long toleranceBytes = 16L * 1024 * 1024;
        var byApproxSize = liveDisks
            .Where(d => Math.Abs(d.SizeBytes - target.SizeBytes) <= toleranceBytes
                && (d.Model.Contains(target.Model.Trim(), StringComparison.OrdinalIgnoreCase)
                    || target.Model.Contains(d.Model.Trim(), StringComparison.OrdinalIgnoreCase)))
            .ToList();

        return byApproxSize.Count == 1 ? byApproxSize[0] : null;
    }

    public static PartitionInfo? MatchPartition(
        DeploymentPartitionAction target,
        IReadOnlyList<PartitionInfo> livePartitions)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(livePartitions);

        if (!string.IsNullOrWhiteSpace(target.PartitionGuid))
        {
            var byGuid = livePartitions
                .Where(p => string.Equals(p.PartitionGuid?.Trim(), target.PartitionGuid.Trim(), StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (byGuid.Count == 1)
            {
                return byGuid[0];
            }
        }

        var byGeometry = livePartitions
            .Where(p => p.OffsetBytes == target.OffsetBytes && p.SizeBytes == target.SizeBytes)
            .ToList();

        if (byGeometry.Count == 1)
        {
            return byGeometry[0];
        }

        // diskpart prints rounded sizes (e.g. "166 GB"): accept exact offset + size within max(2 MiB, 2%).
        var byOffsetAndApproxSize = livePartitions
            .Where(p => p.OffsetBytes == target.OffsetBytes
                && Math.Abs(p.SizeBytes - target.SizeBytes) <= Math.Max(2L * 1024 * 1024, (long)(target.SizeBytes * 0.02)))
            .ToList();

        return byOffsetAndApproxSize.Count == 1 ? byOffsetAndApproxSize[0] : null;
    }
}
