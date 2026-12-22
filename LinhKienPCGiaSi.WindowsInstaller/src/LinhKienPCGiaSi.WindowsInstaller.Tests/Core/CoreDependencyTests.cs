using System.Reflection;
using LinhKienPCGiaSi.WindowsInstaller.Core.Common;

namespace LinhKienPCGiaSi.WindowsInstaller.Tests.Core;

/// <summary>Guards the layering rule: Core must not depend on UI, Infrastructure or Windows-specific libraries.</summary>
public class CoreDependencyTests
{
    [Fact]
    public void Core_DoesNotReferenceForbiddenAssemblies()
    {
        var references = typeof(ProductInfo).Assembly.GetReferencedAssemblies()
            .Select(a => a.Name ?? string.Empty)
            .ToList();

        Assert.DoesNotContain(references, n => n.Contains("Infrastructure", StringComparison.Ordinal));
        Assert.DoesNotContain(references, n => n.StartsWith("Microsoft.UI", StringComparison.Ordinal));
        Assert.DoesNotContain(references, n => n.StartsWith("Microsoft.WindowsAppSDK", StringComparison.Ordinal));
        Assert.DoesNotContain(references, n => n.StartsWith("System.Management", StringComparison.Ordinal));
        Assert.DoesNotContain(references, n => n.StartsWith("Microsoft.Windows", StringComparison.Ordinal));
        Assert.DoesNotContain(references, n => n.Contains("PowerShell", StringComparison.Ordinal));
    }

    [Fact]
    public void Infrastructure_DoesNotReferenceApp()
    {
        var infra = Assembly.Load("LinhKienPCGiaSi.WindowsInstaller.Infrastructure");
        Assert.DoesNotContain(
            infra.GetReferencedAssemblies(),
            a => a.Name is not null && a.Name.EndsWith(".App", StringComparison.Ordinal));
    }
}
