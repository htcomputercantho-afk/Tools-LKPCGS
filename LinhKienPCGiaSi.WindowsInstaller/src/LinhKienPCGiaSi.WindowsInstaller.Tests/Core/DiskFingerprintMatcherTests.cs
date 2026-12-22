using LinhKienPCGiaSi.WindowsInstaller.Core.Enums;
using LinhKienPCGiaSi.WindowsInstaller.Core.Models;
using LinhKienPCGiaSi.WindowsInstaller.Core.Services;

namespace LinhKienPCGiaSi.WindowsInstaller.Tests.Core;

public class DiskFingerprintMatcherTests
{
    [Fact]
    public void MatchTargetDisk_WhenDiskNumbersSwapInWinPe_MatchesByUniqueId()
    {
        var target = new DeploymentDiskFingerprint(
            HintDiskNumber: 0,
            UniqueId: "{AAAA-1111}",
            SerialNumber: "SN-INTEL",
            Model: "INTEL SSD",
            SizeBytes: 180_000_000_000,
            PartitionStyle: PartitionStyle.Gpt);

        // In WinPE, INTEL SSD shifted from Disk 0 to Disk 1.
        IReadOnlyList<PhysicalDiskInfo> winPeDisks =
        [
            new(0, "WD DATA", "SN-WD", 500_000_000_000, DiskMediaType.Ssd, PartitionStyle.Gpt, [], UniqueId: "{BBBB-2222}"),
            new(1, "INTEL SSD", "SN-INTEL", 180_000_000_000, DiskMediaType.Ssd, PartitionStyle.Gpt, [], UniqueId: "{AAAA-1111}"),
        ];

        var matched = DiskFingerprintMatcher.MatchTargetDisk(target, winPeDisks);

        Assert.NotNull(matched);
        Assert.Equal(1, matched.Number);
        Assert.Equal("INTEL SSD", matched.Model);
    }

    [Fact]
    public void MatchTargetDisk_WhenUniqueIdMissing_MatchesBySerialAndSize()
    {
        var target = new DeploymentDiskFingerprint(0, null, "SN-999", "Samsung NVMe", 512_000_000_000, PartitionStyle.Gpt);

        IReadOnlyList<PhysicalDiskInfo> winPeDisks =
        [
            new(1, "Samsung NVMe", "SN-999", 512_000_000_000, DiskMediaType.Ssd, PartitionStyle.Gpt, []),
            new(2, "Samsung NVMe", "SN-888", 512_000_000_000, DiskMediaType.Ssd, PartitionStyle.Gpt, []),
        ];

        var matched = DiskFingerprintMatcher.MatchTargetDisk(target, winPeDisks);

        Assert.NotNull(matched);
        Assert.Equal(1, matched.Number);
    }

    [Fact]
    public void MatchTargetDisk_WhenAmbiguousOrMissing_ReturnsNullFailClosed()
    {
        var target = new DeploymentDiskFingerprint(0, null, null, "Generic NVMe", 512_000_000_000, PartitionStyle.Gpt);

        IReadOnlyList<PhysicalDiskInfo> identicalDisks =
        [
            new(0, "Generic NVMe", null, 512_000_000_000, DiskMediaType.Ssd, PartitionStyle.Gpt, []),
            new(1, "Generic NVMe", null, 512_000_000_000, DiskMediaType.Ssd, PartitionStyle.Gpt, []),
        ];

        Assert.Null(DiskFingerprintMatcher.MatchTargetDisk(target, identicalDisks));
    }

    [Fact]
    public void MatchPartition_WhenDriveLettersShift_MatchesByGuidOrOffset()
    {
        var action = new DeploymentPartitionAction(
            HintPartitionIndex: 3,
            PartitionGuid: "{PART-GUID-3}",
            OffsetBytes: 121L * 1024 * 1024,
            SizeBytes: 150L * 1024 * 1024 * 1024,
            PartitionType: "Windows OS",
            Wipe: true);

        IReadOnlyList<PartitionInfo> live =
        [
            new(1, null, "EFI", "FAT32", 100L * 1024 * 1024, 1024 * 1024, PartitionGuid: "{PART-GUID-1}"),
            new(3, "E:", "WIN-11", "NTFS", 150L * 1024 * 1024 * 1024, 121L * 1024 * 1024, PartitionGuid: "{PART-GUID-3}"),
        ];

        var matched = DiskFingerprintMatcher.MatchPartition(action, live);

        Assert.NotNull(matched);
        Assert.Equal("E:", matched.DriveLetter);
        Assert.Equal(121L * 1024 * 1024, matched.OffsetBytes);
    }
}
