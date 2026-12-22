using LinhKienPCGiaSi.WindowsInstaller.Core.Enums;
using LinhKienPCGiaSi.WindowsInstaller.Core.Models;
using LinhKienPCGiaSi.WindowsInstaller.Core.Services;

namespace LinhKienPCGiaSi.WindowsInstaller.Tests.Core;

public class DiskPartScriptBuilderTests
{
    [Fact]
    public void Build_CleanEntireDiskUefi_GeneratesCleanConvertGptAndEfiMsrWindows()
    {
        var script = DiskPartScriptBuilder.Build(1, FirmwareType.Uefi, cleanEntireDisk: true, []);

        Assert.Contains("select disk 1", script);
        Assert.Contains("clean", script);
        Assert.Contains("convert gpt", script);
        Assert.Contains("create partition efi size=100", script);
        Assert.Contains("create partition msr size=16", script);
        Assert.Contains("assign letter=S", script);
        Assert.Contains("assign letter=W", script);
    }

    [Fact]
    public void Build_SelectiveWipe_DeletesMarkedPartitionsDescendingAndPreservesData()
    {
        IReadOnlyList<PartitionInfo> wipe =
        [
            new(1, null, "EFI", "FAT32", 100_000_000, 1_048_576),
            new(3, "C:", "WIN-11", "NTFS", 150_000_000_000, 121_000_000),
        ];

        var script = DiskPartScriptBuilder.Build(0, FirmwareType.Uefi, cleanEntireDisk: false, wipe);

        Assert.DoesNotContain("\nclean\r", script);
        Assert.DoesNotContain("select partition 4", script);
        var idx3 = script.IndexOf("select partition 3", StringComparison.Ordinal);
        var idx1 = script.IndexOf("select partition 1", StringComparison.Ordinal);
        Assert.True(idx3 >= 0 && idx1 > idx3);
    }
}
