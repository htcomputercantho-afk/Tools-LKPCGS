using System.Xml.Linq;
using LinhKienPCGiaSi.WindowsInstaller.Core.Services;

namespace LinhKienPCGiaSi.WindowsInstaller.Tests.Core;

public class UnattendXmlBuilderTests
{
    [Fact]
    public void Build_WithCustomUsernameAndAutoLogon_ProducesValidXmlWithoutOldBranding()
    {
        var xml = UnattendXmlBuilder.Build("KhachHang", autoLogonOnce: true);

        var doc = XDocument.Parse(xml);
        Assert.NotNull(doc.Root);
        Assert.Contains("<Name>KhachHang</Name>", xml);
        Assert.Contains("<AutoLogon>", xml);
        Assert.Contains("<Username>KhachHang</Username>", xml);
        Assert.Contains("dd/MM/yyyy", xml);
        Assert.DoesNotContain("VT-HTCT", xml, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Build_WithBlankUsernameAndNoAutoLogon_FallsBackToUser()
    {
        var xml = UnattendXmlBuilder.Build("   ", autoLogonOnce: false);

        var doc = XDocument.Parse(xml);
        Assert.NotNull(doc.Root);
        Assert.Contains("<Name>User</Name>", xml);
        Assert.DoesNotContain("<AutoLogon>", xml);
    }
}
