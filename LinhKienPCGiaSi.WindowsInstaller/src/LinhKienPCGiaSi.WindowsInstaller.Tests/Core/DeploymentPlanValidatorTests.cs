using LinhKienPCGiaSi.WindowsInstaller.Core.Enums;
using LinhKienPCGiaSi.WindowsInstaller.Core.Models;
using LinhKienPCGiaSi.WindowsInstaller.Core.Services;

namespace LinhKienPCGiaSi.WindowsInstaller.Tests.Core;

public class DeploymentPlanValidatorTests
{
    private static readonly WindowsImageEdition ProEdition = new(
        Index: 6,
        Name: "Windows 11 Pro",
        Description: "Windows 11 Pro",
        SizeBytes: 18L * 1024 * 1024 * 1024,
        Architecture: "x64",
        Version: "10.0.26100",
        Languages: "en-US");

    private static PhysicalDiskInfo SampleGptDisk() => new(
        Number: 0,
        Model: "NVMe SSD 512GB",
        SerialNumber: "SN001",
        SizeBytes: 500L * 1024 * 1024 * 1024,
        MediaType: DiskMediaType.Ssd,
        PartitionStyle: PartitionStyle.Gpt,
        Partitions:
        [
            new PartitionInfo(1, null, "EFI System", "FAT32", 100L * 1024 * 1024, 1024 * 1024, "EFI System", IsHidden: true, IsSystem: false),
            new PartitionInfo(2, null, "MSR", null, 16L * 1024 * 1024, 105L * 1024 * 1024, "Microsoft Reserved", IsHidden: true, IsSystem: false),
            new PartitionInfo(3, "C:", "WIN-11", "NTFS", 150L * 1024 * 1024 * 1024, 121L * 1024 * 1024, "Basic Data", IsHidden: false, IsSystem: true),
            new PartitionInfo(4, "D:", "DATA", "NTFS", 340L * 1024 * 1024 * 1024, 151L * 1024 * 1024 * 1024, "Basic Data", IsHidden: false, IsSystem: false),
        ]);

    private static IReadOnlyList<VolumeInfo> TwoDrivesVolumes(long cFreeBytes = 60L * 1024 * 1024 * 1024, long dFreeBytes = 120L * 1024 * 1024 * 1024) =>
    [
        new VolumeInfo(@"C:\", "WIN-11", "NTFS", "Ổ cứng cố định", 150L * 1024 * 1024 * 1024, cFreeBytes, true),
        new VolumeInfo(@"D:\", "DATA", "NTFS", "Ổ cứng cố định", 340L * 1024 * 1024 * 1024, dFreeBytes, false),
    ];

    [Fact]
    public void Validate_ValidUefiGptPlanWithIsoOnData_UsesDirectSource()
    {
        var result = DeploymentPlanValidator.Validate(new DeploymentValidationRequest(
            ImagePath: @"D:\ISOs\win11.iso",
            SelectedEdition: ProEdition,
            TargetDisk: SampleGptDisk(),
            CleanEntireDisk: false,
            PartitionIndexesToDelete: [1, 2, 3],
            HostFirmware: FirmwareType.Uefi,
            Volumes: TwoDrivesVolumes()));

        Assert.False(result.HasBlockingError);
        Assert.False(result.HasWarning);
        Assert.Equal(StagingStrategy.DirectSource, result.StagingStrategy);
        Assert.Contains("UEFI · GPT khớp", result.FirmwareCompatibilityText);
    }

    [Fact]
    public void Validate_IsoOnCBeingWiped_WithSurvivingDataDrive_PlansMoveToDataDrive()
    {
        var result = DeploymentPlanValidator.Validate(new DeploymentValidationRequest(
            ImagePath: @"C:\Users\ERIS\Downloads\win11.iso",
            SelectedEdition: ProEdition,
            TargetDisk: SampleGptDisk(),
            CleanEntireDisk: false,
            PartitionIndexesToDelete: [1, 2, 3],
            HostFirmware: FirmwareType.Uefi,
            Volumes: TwoDrivesVolumes()));

        Assert.False(result.HasBlockingError);
        Assert.Equal(StagingStrategy.MoveToProtectedVolume, result.StagingStrategy);
        Assert.Equal("D:", result.StagingTargetDriveLetter);
    }

    [Fact]
    public void Validate_SingleCDriveCleanAll_WithEnoughFreeSpace_PlansShrinkTempPartition()
    {
        var singleDisk = new PhysicalDiskInfo(
            0, "NVMe 256GB", "SN002", 256L * 1024 * 1024 * 1024, DiskMediaType.Ssd, PartitionStyle.Gpt,
            [
                new PartitionInfo(1, null, "EFI System", "FAT32", 100L * 1024 * 1024, 1024 * 1024, "EFI System", IsHidden: true, IsSystem: false),
                new PartitionInfo(2, "C:", "WIN-11", "NTFS", 250L * 1024 * 1024 * 1024, 105L * 1024 * 1024, "Basic Data", IsHidden: false, IsSystem: true),
            ]);
        IReadOnlyList<VolumeInfo> singleVol =
        [
            new VolumeInfo(@"C:\", "WIN-11", "NTFS", "Ổ cứng cố định", 250L * 1024 * 1024 * 1024, 60L * 1024 * 1024 * 1024, true),
        ];

        var result = DeploymentPlanValidator.Validate(new DeploymentValidationRequest(
            ImagePath: @"C:\Users\ERIS\Downloads\win11.iso",
            SelectedEdition: ProEdition,
            TargetDisk: singleDisk,
            CleanEntireDisk: true,
            PartitionIndexesToDelete: [1, 2],
            HostFirmware: FirmwareType.Uefi,
            Volumes: singleVol));

        Assert.False(result.HasBlockingError);
        Assert.Equal(StagingStrategy.ShrinkTempPartition, result.StagingStrategy);
    }

    [Fact]
    public void Validate_SingleCDriveWithInsufficientFreeSpaceForStaging_IsBlocked()
    {
        var singleDisk = new PhysicalDiskInfo(
            0, "NVMe 256GB", "SN002", 256L * 1024 * 1024 * 1024, DiskMediaType.Ssd, PartitionStyle.Gpt,
            [
                new PartitionInfo(1, "C:", "WIN-11", "NTFS", 250L * 1024 * 1024 * 1024, 1024 * 1024, "Basic Data", IsHidden: false, IsSystem: true),
            ]);
        IReadOnlyList<VolumeInfo> lowSpaceVol =
        [
            new VolumeInfo(@"C:\", "WIN-11", "NTFS", "Ổ cứng cố định", 250L * 1024 * 1024 * 1024, 5L * 1024 * 1024 * 1024, true),
        ];

        var result = DeploymentPlanValidator.Validate(new DeploymentValidationRequest(
            ImagePath: @"C:\Users\ERIS\Downloads\win11.iso",
            SelectedEdition: ProEdition,
            TargetDisk: singleDisk,
            CleanEntireDisk: true,
            PartitionIndexesToDelete: [1],
            HostFirmware: FirmwareType.Uefi,
            Volumes: lowSpaceVol));

        Assert.True(result.HasBlockingError);
        Assert.Equal(StagingStrategy.InsufficientSpace, result.StagingStrategy);
    }

    [Fact]
    public void Validate_UefiHostOnMbrDiskWithoutCleanAll_ProducesWarning()
    {
        var mbrDisk = SampleGptDisk() with { PartitionStyle = PartitionStyle.Mbr };
        var result = DeploymentPlanValidator.Validate(new DeploymentValidationRequest(
            ImagePath: @"E:\ISOs\win11.iso",
            SelectedEdition: ProEdition,
            TargetDisk: mbrDisk,
            CleanEntireDisk: false,
            PartitionIndexesToDelete: [3],
            HostFirmware: FirmwareType.Uefi,
            Volumes: TwoDrivesVolumes()));

        Assert.False(result.HasBlockingError);
        Assert.True(result.HasWarning);
        Assert.Contains("MBR", result.SummaryMessage);
    }

    [Fact]
    public void Validate_OnlyHiddenPartitionsSelectedUnderMinimumSize_IsBlocked()
    {
        var result = DeploymentPlanValidator.Validate(new DeploymentValidationRequest(
            ImagePath: @"D:\ISOs\win11.iso",
            SelectedEdition: ProEdition,
            TargetDisk: SampleGptDisk(),
            CleanEntireDisk: false,
            PartitionIndexesToDelete: [1, 2],
            HostFirmware: FirmwareType.Uefi,
            Volumes: TwoDrivesVolumes()));

        Assert.True(result.HasBlockingError);
    }
}
