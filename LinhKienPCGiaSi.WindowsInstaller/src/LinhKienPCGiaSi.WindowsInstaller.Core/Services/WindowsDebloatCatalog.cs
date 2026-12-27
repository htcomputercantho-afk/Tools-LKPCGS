using System.Text;

namespace LinhKienPCGiaSi.WindowsInstaller.Core.Services;

public sealed record DebloatAppDefinition(
    string PackagePattern,
    string DisplayName,
    string Category,
    bool DefaultSelected);

/// <summary>
/// Curated safe Windows 10/11 bloatware &amp; background-ad removal catalog.
/// Preserves Microsoft Store, Calculator, Snipping Tool, Camera, Photos, and Windows Security.
/// </summary>
public static class WindowsDebloatCatalog
{
    public static IReadOnlyList<DebloatAppDefinition> DefaultBloatware { get; } =
    [
        // Quảng cáo & Mạng xã hội tự cài sẵn
        new("Clipchamp.Clipchamp", "Clipchamp (Trình sửa video)", "Quảng cáo & Giải trí", true),
        new("BytedancePte.Ltd.TikTok", "TikTok", "Quảng cáo & Giải trí", true),
        new("FACEBOOK", "Facebook", "Quảng cáo & Giải trí", true),
        new("Instagram", "Instagram", "Quảng cáo & Giải trí", true),
        new("SpotifyAB.SpotifyMusic", "Spotify", "Quảng cáo & Giải trí", true),
        new("Disney", "Disney+", "Quảng cáo & Giải trí", true),
        new("Netflix", "Netflix", "Quảng cáo & Giải trí", true),
        new("AmazonVideo.PrimeVideo", "Prime Video", "Quảng cáo & Giải trí", true),
        new("Microsoft.MicrosoftSolitaireCollection", "Microsoft Solitaire Collection", "Quảng cáo & Giải trí", true),

        // App tin tức & tiện ích dư thừa chạy nền
        new("Microsoft.BingNews", "Bing News (Tin tức)", "Chạy nền & Tin tức", true),
        new("Microsoft.BingWeather", "Bing Weather (Thời tiết)", "Chạy nền & Tin tức", true),
        new("Microsoft.BingFinance", "Bing Finance (Tài chính)", "Chạy nền & Tin tức", true),
        new("Microsoft.BingSports", "Bing Sports (Thể thao)", "Chạy nền & Tin tức", true),
        new("Microsoft.BingSearch", "Bing Search", "Chạy nền & Tin tức", true),
        new("Microsoft.549981C3F5F10", "Cortana", "Chạy nền & Tin tức", true),
        new("Microsoft.WindowsMaps", "Windows Maps (Bản đồ)", "Chạy nền & Tin tức", true),
        new("Microsoft.GetHelp", "Get Help", "Chạy nền & Tin tức", true),
        new("Microsoft.Getstarted", "Tips (Mẹo Windows)", "Chạy nền & Tin tức", true),
        new("Microsoft.WindowsFeedbackHub", "Feedback Hub", "Chạy nền & Tin tức", true),
        new("Microsoft.People", "People (Danh bạ)", "Chạy nền & Tin tức", true),
        new("Microsoft.Todos", "Microsoft To Do", "Chạy nền & Tin tức", true),
        new("Microsoft.PowerAutomateDesktop", "Power Automate Desktop", "Chạy nền & Tin tức", true),
        new("MicrosoftCorporationII.MicrosoftFamily", "Microsoft Family Safety", "Chạy nền & Tin tức", true),

        // App Microsoft ép chạy nền / ghim rác
        new("Microsoft.MicrosoftOfficeHub", "Microsoft 365 Copilot (OfficeHub)", "App Microsoft ép nền", true),
        new("Microsoft.Copilot", "Microsoft Copilot", "App Microsoft ép nền", true),
        new("Microsoft.OutlookForWindows", "Outlook (New)", "App Microsoft ép nền", true),
        new("MicrosoftTeams", "Microsoft Teams (Free)", "App Microsoft ép nền", true),
        new("MSTeams", "Microsoft Teams (Work/School)", "App Microsoft ép nền", true),
        new("Microsoft.YourPhone", "Phone Link (Liên kết điện thoại)", "App Microsoft ép nền", true),
        new("Microsoft.MixedReality.Portal", "Mixed Reality Portal", "App Microsoft ép nền", true),
        new("Microsoft.ZuneMusic", "Groove / Media Player cũ", "App Microsoft ép nền", false),
        new("Microsoft.ZuneVideo", "Movies & TV", "App Microsoft ép nền", false),
    ];

    public static string BuildDebloatPowerShellBlock(
        IEnumerable<string>? packagePatterns = null,
        bool disableBackgroundAds = true)
    {
        var patterns = (packagePatterns ?? DefaultBloatware.Where(b => b.DefaultSelected).Select(b => b.PackagePattern))
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var sb = new StringBuilder();
        sb.AppendLine("Write-Host '-> Dang go bo app rac / quang cao & tat chay nen...' -ForegroundColor Yellow");

        if (patterns.Count > 0)
        {
            var arrayLiteral = string.Join(", ", patterns.Select(p => $"'*{p.Replace("'", "''")}*'"));
            sb.AppendLine($"$bloatPatterns = @({arrayLiteral})");
            sb.AppendLine("$provApps = @(Get-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue)");
            sb.AppendLine("foreach ($prov in $provApps) {");
            sb.AppendLine("    foreach ($pat in $bloatPatterns) {");
            sb.AppendLine("        if ($prov.DisplayName -like $pat -or $prov.PackageName -like $pat) {");
            sb.AppendLine("            Remove-AppxProvisionedPackage -Online -PackageName $prov.PackageName -ErrorAction SilentlyContinue | Out-Null");
            sb.AppendLine("            break");
            sb.AppendLine("        }");
            sb.AppendLine("    }");
            sb.AppendLine("}");
            sb.AppendLine("foreach ($pass in 1..2) {");
            sb.AppendLine("    $userAppx = @(Get-AppxPackage -ErrorAction SilentlyContinue)");
            sb.AppendLine("    $allAppx = @(Get-AppxPackage -AllUsers -ErrorAction SilentlyContinue)");
            sb.AppendLine("    $removedAny = $false");
            sb.AppendLine("    foreach ($pat in $bloatPatterns) {");
            sb.AppendLine("        $userAppx | Where-Object { $_.Name -like $pat } | ForEach-Object { $removedAny = $true; Remove-AppxPackage -Package $_.PackageFullName -ErrorAction SilentlyContinue }");
            sb.AppendLine("        $allAppx | Where-Object { $_.Name -like $pat } | ForEach-Object { $removedAny = $true; Remove-AppxPackage -Package $_.PackageFullName -AllUsers -ErrorAction SilentlyContinue }");
            sb.AppendLine("    }");
            sb.AppendLine("    if (-not $removedAny) { break }");
            sb.AppendLine("    Start-Sleep -Milliseconds 600");
            sb.AppendLine("}");
        }

        if (disableBackgroundAds)
        {
            sb.AppendLine("$cdm = 'HKCU:\\Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager'");
            sb.AppendLine("if (-not (Test-Path $cdm)) { New-Item -Path $cdm -Force | Out-Null }");
            sb.AppendLine("@('SilentInstalledAppsEnabled','SystemPaneSuggestionsEnabled','SubscribedContent-338388Enabled','SubscribedContent-338389Enabled','SubscribedContent-353694Enabled','SubscribedContent-353696Enabled','SoftLandingEnabled') | ForEach-Object {");
            sb.AppendLine("    New-ItemProperty -Path $cdm -Name $_ -Value 0 -PropertyType DWord -Force | Out-Null");
            sb.AppendLine("}");
            sb.AppendLine("$cloudPol = 'HKLM:\\SOFTWARE\\Policies\\Microsoft\\Windows\\CloudContent'");
            sb.AppendLine("if (-not (Test-Path $cloudPol)) { New-Item -Path $cloudPol -Force | Out-Null }");
            sb.AppendLine("New-ItemProperty -Path $cloudPol -Name 'DisableWindowsConsumerFeatures' -Value 1 -PropertyType DWord -Force | Out-Null");
        }

        return sb.ToString();
    }
}
