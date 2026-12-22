using LinhKienPCGiaSi.WindowsInstaller.Core.Enums;
using LinhKienPCGiaSi.WindowsInstaller.Core.Interfaces;
using LinhKienPCGiaSi.WindowsInstaller.Core.Models;
using LinhKienPCGiaSi.WindowsInstaller.Core.Services;
using LinhKienPCGiaSi.WindowsInstaller.Infrastructure.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;

namespace LinhKienPCGiaSi.WindowsInstaller.Tests.Infrastructure;

public class DeploymentPlanServiceTests
{
    [Fact]
    public async Task SaveAndLoadPlan_RoundTripsCorrectly()
    {
        using var provider = new ServiceCollection().AddInfrastructure().BuildServiceProvider();
        var service = provider.GetRequiredService<IDeploymentPlanService>();

        var plan = new DeploymentPlan(
            PlanId: "plan-001",
            CreatedAtUtc: DateTimeOffset.UtcNow,
            HostFirmware: FirmwareType.Uefi,
            ImageSource: new DeploymentImageSource(@"C:\Users\ERIS\Downloads\win11.iso", 6, "Windows 11 Pro", "x64"),
            TargetDisk: new DeploymentDiskFingerprint(0, "{DISK-GUID}", "SN123", "INTEL SSD", 180_000_000_000, PartitionStyle.Gpt),
            CleanEntireDisk: true,
            Partitions:
            [
                new DeploymentPartitionAction(1, "{P1}", 1048576, 104857600, "EFI System", true),
            ],
            Staging: new DeploymentStagingPlan(StagingStrategy.MoveToProtectedVolume, "D:", "LinhKienPCGiaSi-Staging", false),
            Drivers: new DeploymentDriverPackage("Drivers", 2, 1, 15),
            BackupAllDrivers: true,
            CheckAndDisableBitLocker: true,
            PostInstallWingetIds: ["Google.Chrome", "VNG.Zalo"]);

        var tempFile = Path.Combine(Path.GetTempPath(), $"lkpcgs-plan-{Guid.NewGuid():N}.json");
        try
        {
            await service.SavePlanAsync(plan, tempFile);
            var loaded = await service.LoadPlanAsync(tempFile);

            Assert.NotNull(loaded);
            Assert.Equal(plan.PlanId, loaded.PlanId);
            Assert.Equal(plan.TargetDisk.UniqueId, loaded.TargetDisk.UniqueId);
            Assert.Equal(StagingStrategy.MoveToProtectedVolume, loaded.Staging.Strategy);
            Assert.Equal(2, loaded.Drivers.ExportedHostInfCount);
            Assert.Equal(15, loaded.Drivers.FullBackupInfCount);
            Assert.NotNull(loaded.PostInstallWingetIds);
            Assert.Equal(["Google.Chrome", "VNG.Zalo"], loaded.PostInstallWingetIds);
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }
}
