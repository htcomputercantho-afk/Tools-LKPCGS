using LinhKienPCGiaSi.WindowsInstaller.Infrastructure.Hardware;
using LinhKienPCGiaSi.WindowsInstaller.Infrastructure.WindowsSystem;

namespace LinhKienPCGiaSi.WindowsInstaller.Tests.Infrastructure;

public class WinPeImageBuilderTests
{
    [Fact]
    public void EnsureWimBootable_SetsBootIndexToOne_WhenHeaderBootIndexIsZero()
    {
        var tempFile = Path.GetTempFileName();
        try
        {
            var header = new byte[208];
            "MSWIM\0\0\0"u8.CopyTo(header);
            // Leave offset 0x78 as 0 (non-bootable WIM).
            File.WriteAllBytes(tempFile, header);

            WinPeImageBuilderService.EnsureWimBootable(tempFile);

            var updated = File.ReadAllBytes(tempFile);
            var bootIndex = BitConverter.ToUInt32(updated, 0x78);
            Assert.Equal(1u, bootIndex);
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }

    [Fact]
    public void EnsureWimBootable_PreservesExistingBootIndex_WhenAlreadyNonZero()
    {
        var tempFile = Path.GetTempFileName();
        try
        {
            var header = new byte[208];
            "MSWIM\0\0\0"u8.CopyTo(header);
            BitConverter.TryWriteBytes(header.AsSpan(0x78), 2u);
            File.WriteAllBytes(tempFile, header);

            WinPeImageBuilderService.EnsureWimBootable(tempFile);

            var updated = File.ReadAllBytes(tempFile);
            var bootIndex = BitConverter.ToUInt32(updated, 0x78);
            Assert.Equal(2u, bootIndex);
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }

    [Fact]
    public void DiskPartEnumerator_ParsesListDiskAndPartitions()
    {
        const string listDisk = """
              Disk ###  Status         Size     Free     Dyn  Gpt
              --------  -------------  -------  -------  ---  ---
              Disk 0    Online          127 GB  1024 KB        *
              Disk 1    Online          512 GB      0 B
            """;
        var disks = DiskPartDiskEnumerator.ParseListDisk(listDisk);
        Assert.Equal(2, disks.Count);
        Assert.Equal(127L * 1024 * 1024 * 1024, disks[0].ApproxSizeBytes);

        const string listPart = """
              Partition ###  Type              Size     Offset
              -------------  ----------------  -------  -------
              Partition 1    System             100 MB  1024 KB
              Partition 2    Reserved            16 MB   101 MB
              Partition 3    Primary            126 GB   117 MB
            """;
        var parts = DiskPartDiskEnumerator.ParseListPartition(listPart);
        Assert.Equal(3, parts.Count);
        Assert.Equal(100L * 1024 * 1024, parts[0].SizeBytes);
        Assert.Equal(1024L * 1024, parts[0].ApproxOffsetBytes);

        const string detail = """
            Disk 0 is now the selected disk.

            Partition 3 is now the selected partition.

            Offset in Bytes: 122683392
            """;
        var offsets = DiskPartDiskEnumerator.ParseDetailPartitionOffsets(detail);
        Assert.Equal(122683392L, offsets[(0, 3)]);
    }

    [Fact]
    public void ParseDiskPartDetailOutput_ExtractsGptAndMbrDiskIds()
    {
        const string sample = """
            Disk 0 is now the selected disk.

            Msft Virtual Disk
            Disk ID: {61659C8D-282A-4FAD-A5AA-097B04146C4}
            Type   : SAS

            Disk 1 is now the selected disk.

            Generic Flash Disk
            Disk ID: 1A2B3C4D
            Type   : USB
            """;

        var parsed = HardwareService.ParseDiskPartDetailOutput(sample, [0, 1]);

        Assert.Equal("{61659C8D-282A-4FAD-A5AA-097B04146C4}", parsed[0].UniqueId);
        Assert.Equal(LinhKienPCGiaSi.WindowsInstaller.Core.Enums.PartitionStyle.Gpt, parsed[0].Style);
        Assert.Equal("1A2B3C4D", parsed[1].UniqueId);
        Assert.Equal(LinhKienPCGiaSi.WindowsInstaller.Core.Enums.PartitionStyle.Mbr, parsed[1].Style);
    }
}
