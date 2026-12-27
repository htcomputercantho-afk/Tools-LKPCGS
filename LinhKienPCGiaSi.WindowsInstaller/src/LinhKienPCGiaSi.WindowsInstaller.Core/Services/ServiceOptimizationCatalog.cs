using System.Text;

namespace LinhKienPCGiaSi.WindowsInstaller.Core.Services;

public sealed record OptimizableServiceDefinition(
    string ServiceName,
    string DisplayName,
    int DefaultStartMode); // 2 = Automatic, 3 = Manual

/// <summary>
/// Curated, safe-by-default list of unnecessary background Windows services
/// (telemetry, error reporting, maps, retail demo, fax, remote registry, SSD SysMain).
/// Never touches core networking, audio, printing, Bluetooth, Store, or security services.
/// </summary>
public static class ServiceOptimizationCatalog
{
    public static IReadOnlyList<OptimizableServiceDefinition> SafeServices { get; } =
    [
        new("DiagTrack", "Connected User Experiences and Telemetry", 2),
        new("dmwappushservice", "WAP Push Message Routing", 3),
        new("MapsBroker", "Downloaded Maps Manager", 2),
        new("RetailDemo", "Retail Demo Service", 3),
        new("WerSvc", "Windows Error Reporting Service", 3),
        new("Fax", "Fax Service", 3),
        new("RemoteRegistry", "Remote Registry", 3),
        new("wisvc", "Windows Insider Service", 3),
        new("WMPNetworkSvc", "Windows Media Player Network Sharing", 3),
        new("diagnosticshub.standardcollector.service", "Diagnostics Hub Standard Collector", 3),
    ];

    public static string BuildPowerShellDisableBlock()
    {
        var names = string.Join(", ", SafeServices.Select(s => $"'{s.ServiceName}'"));
        var sb = new StringBuilder();
        sb.AppendLine("        # 15. Optimize unnecessary background services (safe telemetry/maps/demo/fax)");
        sb.AppendLine($"        @({names}) | ForEach-Object {{");
        sb.AppendLine("            $svc = Get-Service -Name $_ -ErrorAction SilentlyContinue");
        sb.AppendLine("            if ($svc) {");
        sb.AppendLine("                Stop-Service -Name $_ -Force -ErrorAction SilentlyContinue");
        sb.AppendLine("                Set-Service -Name $_ -StartupType Disabled -ErrorAction SilentlyContinue");
        sb.AppendLine("            }");
        sb.AppendLine("        }");
        sb.AppendLine("        try {");
        sb.AppendLine("            $cPart = Get-Partition -DriveLetter C -ErrorAction SilentlyContinue");
        sb.AppendLine("            if ($cPart) {");
        sb.AppendLine("                $cDisk = Get-PhysicalDisk | Where-Object { $_.DeviceId -eq $cPart.DiskNumber } | Select-Object -First 1");
        sb.AppendLine("                if ($cDisk -and ($cDisk.MediaType -eq 'SSD' -or $cDisk.BusType -eq 'NVMe')) {");
        sb.AppendLine("                    Stop-Service -Name 'SysMain' -Force -ErrorAction SilentlyContinue");
        sb.AppendLine("                    Set-Service -Name 'SysMain' -StartupType Disabled -ErrorAction SilentlyContinue");
        sb.AppendLine("                }");
        sb.AppendLine("            }");
        sb.AppendLine("        } catch {}");
        return sb.ToString();
    }
}
