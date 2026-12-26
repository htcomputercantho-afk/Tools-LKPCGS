using LinhKienPCGiaSi.WindowsInstaller.Core.Models;

namespace LinhKienPCGiaSi.WindowsInstaller.Core.Services;

/// <summary>Curated list of common technician/customer applications installed via Microsoft winget.</summary>
public static class BasicAppCatalog
{
    public static IReadOnlyList<BasicAppDefinition> DefaultApps { get; } =
    [
        new("Google.Chrome", "Google Chrome", "Trình duyệt", true, "\uE774", "#1A73E8"),
        new("CocCoc.CocCoc", "Cốc Cốc", "Trình duyệt", false, "\uE774", "#16A34A"),
        new("RARLab.WinRAR", "WinRAR", "Nén tệp", true, "\uE8B7", "#7C3AED"),
        new("7zip.7zip", "7-Zip", "Nén tệp", false, "\uE8B7", "#334155"),
        new("UniKey.UniKey", "UniKey (Bộ gõ tiếng Việt)", "Tiện ích", true, "\uE765", "#DC2626"),
        new("lamquangminh.EVKey", "EVKey (Bộ gõ tiếng Việt)", "Tiện ích", false, "\uE765", "#0284C7"),
        new("VNGCorp.Zalo", "Zalo PC", "Liên lạc", true, "\uE8BD", "#0068FF"),
        new("DucFabulous.UltraViewer", "UltraViewer", "Hỗ trợ từ xa", true, "\uE7F4", "#0EA5E9"),
        new("TeamViewer.TeamViewer", "TeamViewer", "Hỗ trợ từ xa", false, "\uE7F4", "#0E5FD8"),
        new("Foxit.FoxitReader", "Foxit PDF Reader", "Văn phòng", false, "\uE8A5", "#EA580C"),
        new("CodecGuide.K-LiteCodecPack.Standard", "K-Lite Codec Pack", "Đa phương tiện", false, "\uE714", "#1D4ED8"),

        // Thư viện hệ thống cần thiết
        new("Microsoft.VCRedist.2015+.x64", "Visual C++ 2015–2022 (x64)", "Thư viện hệ thống", false, "\uE943", "#6D28D9"),
        new("Microsoft.VCRedist.2015+.x86", "Visual C++ 2015–2022 (x86)", "Thư viện hệ thống", false, "\uE943", "#7C3AED"),
        new("Microsoft.DotNet.DesktopRuntime.8", ".NET Desktop Runtime 8 (x64)", "Thư viện hệ thống", false, "\uE943", "#512BD4"),
        new("Microsoft.DirectX", "DirectX End-User Runtime", "Thư viện hệ thống", false, "\uE7FC", "#16A34A"),
    ];
}
