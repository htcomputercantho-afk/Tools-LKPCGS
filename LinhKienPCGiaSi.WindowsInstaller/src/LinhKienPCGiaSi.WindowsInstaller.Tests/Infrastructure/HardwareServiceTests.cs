using LinhKienPCGiaSi.WindowsInstaller.Core.Interfaces;
using LinhKienPCGiaSi.WindowsInstaller.Infrastructure.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;

namespace LinhKienPCGiaSi.WindowsInstaller.Tests.Infrastructure;

/// <summary>Read-only smoke tests; they require no physical disk access.</summary>
public class HardwareServiceTests
{
    private static ServiceProvider Build() => new ServiceCollection().AddInfrastructure().BuildServiceProvider();

    [Fact]
    public void AddInfrastructure_RegistersCoreInterfaces()
    {
        using var provider = Build();

        Assert.NotNull(provider.GetRequiredService<IHardwareService>());
        Assert.NotNull(provider.GetRequiredService<ISystemStatusService>());
        Assert.NotNull(provider.GetRequiredService<ILogStore>());
    }

    [Fact]
    public async Task GetComputerInfo_ReturnsMachineName()
    {
        using var provider = Build();
        var info = await provider.GetRequiredService<IHardwareService>().GetComputerInfoAsync();

        Assert.Equal(Environment.MachineName, info.MachineName);
    }

    [Fact]
    public async Task GetCpuAndMemory_ReturnPlausibleValues()
    {
        using var provider = Build();
        var hardware = provider.GetRequiredService<IHardwareService>();

        Assert.True((await hardware.GetCpuInfoAsync()).LogicalProcessorCount > 0);
        Assert.Contains((await hardware.GetCpuInfoAsync()).Architecture, new[] { "x86", "x64", "ARM", "ARM64", "IA64" });
        var memory = await hardware.GetMemoryInfoAsync();
        Assert.True(memory.TotalBytes > 0);
        Assert.True(memory.AvailableBytes <= memory.TotalBytes);
    }

    [Fact]
    public async Task GetPhysicalDisks_DoesNotThrow()
    {
        using var provider = Build();
        var disks = await provider.GetRequiredService<IHardwareService>().GetPhysicalDisksAsync();
        Assert.NotNull(disks);
    }

    [Fact]
    public async Task GetGpusRamAndNetwork_DoNotThrow()
    {
        using var provider = Build();
        var hardware = provider.GetRequiredService<IHardwareService>();

        Assert.NotNull(await hardware.GetMotherboardInfoAsync());
        Assert.NotNull(await hardware.GetGpusAsync());
        Assert.NotNull(await hardware.GetRamModulesAsync());
        Assert.NotNull(await hardware.GetNetworkAdaptersAsync());
    }

    [Fact]
    public async Task GetVolumes_ReturnsAtLeastOneReadyVolume()
    {
        using var provider = Build();
        var volumes = await provider.GetRequiredService<IHardwareService>().GetVolumesAsync();

        Assert.NotEmpty(volumes);
        Assert.All(volumes, v => Assert.True(v.TotalBytes > 0));
    }

    [Fact]
    public async Task LiveTelemetry_ReturnsPlausibleSnapshot()
    {
        using var provider = Build();
        var telemetry = provider.GetRequiredService<ILiveTelemetryService>();
        var snapshot = await telemetry.GetSnapshotAsync();

        Assert.InRange(snapshot.CpuUsagePercent, 0, 100);
        Assert.True(snapshot.TotalMemoryBytes > 0);
        Assert.NotNull(snapshot.DiskActivities);
    }

    [Fact]
    public void ParseDismWimInfo_ExtractsEditions()
    {
        const string sample = """
            Index : 1
            Name : Windows 11 Home
            Description : Windows 11 Home
            Size : 15,000,000,000 bytes

            Index : 6
            Name : Windows 11 Pro
            Description : Windows 11 Pro
            Size : 15,500,000,000 bytes
            """;

        var editions = LinhKienPCGiaSi.WindowsInstaller.Infrastructure.Storage.WindowsImageService.ParseDismWimInfo(sample);

        Assert.Equal(2, editions.Count);
        Assert.Equal(1, editions[0].Index);
        Assert.Equal("Windows 11 Home", editions[0].Name);
        Assert.Equal(6, editions[1].Index);
        Assert.Equal("Windows 11 Pro", editions[1].Name);
        Assert.Equal(15_500_000_000L, editions[1].SizeBytes);
    }

    [Fact]
    public void ResolveFileName_UsesUrlFileNameOrFallback()
    {
        var name1 = LinhKienPCGiaSi.WindowsInstaller.Infrastructure.Storage.IsoDownloadService.ResolveFileName(
            new Uri("https://files.example.com/isos/Win11_24H2.iso"),
            null,
            "fallback.iso");
        Assert.Equal("Win11_24H2.iso", name1);

        var name2 = LinhKienPCGiaSi.WindowsInstaller.Infrastructure.Storage.IsoDownloadService.ResolveFileName(
            new Uri("https://files.example.com/download?id=123"),
            null,
            "Win11_LTSC.iso");
        Assert.Equal("Win11_LTSC.iso", name2);
    }

    [Fact]
    public async Task ComputeSha256_ReturnsExpectedHash()
    {
        var tempFile = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(tempFile, "abc");
            using var provider = Build();
            var hash = await provider.GetRequiredService<IWindowsImageService>().ComputeSha256Async(tempFile);
            Assert.Equal("BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD", hash);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }

    [Fact]
    public void ExtractFolderId_ParsesShareUrlAndRawId()
    {
        Assert.Equal(
            "1AbCdEfGhIjKlMnOpQrStUvWxYz",
            LinhKienPCGiaSi.WindowsInstaller.Infrastructure.Storage.JsonSettingsService.ExtractFolderId(
                "https://drive.google.com/drive/folders/1AbCdEfGhIjKlMnOpQrStUvWxYz?usp=sharing"));
        Assert.Equal(
            "rawFolderId123",
            LinhKienPCGiaSi.WindowsInstaller.Infrastructure.Storage.JsonSettingsService.ExtractFolderId("rawFolderId123"));
    }

    [Fact]
    public void ParseGoogleDriveIsoFiles_FiltersIsoWimEsdOnly()
    {
        const string json = """
            {
              "files": [
                { "id": "f1", "name": "Win11_24H2_x64.iso", "size": "5800000000" },
                { "id": "f2", "name": "readme.txt", "size": "120" },
                { "id": "f3", "name": "install.esd", "size": "4200000000" }
              ]
            }
            """;

        var files = LinhKienPCGiaSi.WindowsInstaller.Infrastructure.Storage.GoogleDriveIsoService.ParseIsoFiles(json, "TESTKEY");

        Assert.Equal(2, files.Count);
        Assert.Equal("Win11_24H2_x64.iso", files[0].Name);
        Assert.Contains("alt=media&supportsAllDrives=true&key=TESTKEY", files[0].DownloadUri.AbsoluteUri, StringComparison.Ordinal);
        Assert.Equal("install.esd", files[1].Name);
    }

    [Fact]
    public async Task GetStatus_ReturnsSnapshot()
    {
        using var provider = Build();
        var status = await provider.GetRequiredService<ISystemStatusService>().GetStatusAsync();

        Assert.True(status.CollectedAt <= DateTimeOffset.Now);
    }
}
