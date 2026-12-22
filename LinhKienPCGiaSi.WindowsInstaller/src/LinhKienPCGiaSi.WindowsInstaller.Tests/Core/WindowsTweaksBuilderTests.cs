using LinhKienPCGiaSi.WindowsInstaller.Core.Services;

namespace LinhKienPCGiaSi.WindowsInstaller.Tests.Core;

public class WindowsTweaksBuilderTests
{
    [Fact]
    public void BuildPowerShellBlock_IncludesAllRequestedTechnicianTweaks()
    {
        var script = WindowsTweaksBuilder.BuildPowerShellBlock();

        Assert.Contains("SearchboxTaskbarMode", script);
        Assert.Contains("TipbandDesiredVisibility", script);
        Assert.Contains("SystemUsesLightTheme", script);
        Assert.Contains("AppsUseLightTheme", script);
        Assert.Contains("HideFileExt", script);
        Assert.Contains("LaunchTo", script);
        Assert.Contains("AllowDevelopmentWithoutDevLicense", script);
        Assert.Contains("ConsentPromptBehaviorAdmin", script);
        Assert.Contains("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", script);
        Assert.Contains("C:\\pagefile.sys 4096 8192", script);
        Assert.Contains("OneDriveSetup.exe", script);
        Assert.Contains("VerifiedAndReputablePolicyState", script);
    }

    [Fact]
    public void BuildDebloatPowerShellBlock_IncludesAppxRemovalAndContentDeliveryPolicies()
    {
        var script = WindowsDebloatCatalog.BuildDebloatPowerShellBlock();

        Assert.Contains("Remove-AppxPackage", script);
        Assert.Contains("Microsoft.BingNews", script);
        Assert.Contains("SilentInstalledAppsEnabled", script);
        Assert.Contains("DisableWindowsConsumerFeatures", script);
    }
}
