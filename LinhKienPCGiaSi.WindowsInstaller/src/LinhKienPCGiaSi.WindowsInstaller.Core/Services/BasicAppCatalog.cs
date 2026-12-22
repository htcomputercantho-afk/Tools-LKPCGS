using LinhKienPCGiaSi.WindowsInstaller.Core.Models;

namespace LinhKienPCGiaSi.WindowsInstaller.Core.Services;

/// <summary>Curated list of common technician/customer applications installed via Microsoft winget.</summary>
public static class BasicAppCatalog
{
    public static IReadOnlyList<BasicAppDefinition> DefaultApps { get; } =
    [
        new("Google.Chrome", "Google Chrome", "Trình duyệt", true),
        new("CocCoc.CocCoc", "Cốc Cốc", "Trình duyệt", false),
        new("RARLab.WinRAR", "WinRAR", "Nén tệp", true),
        new("7zip.7zip", "7-Zip", "Nén tệp", false),
        new("UniKey.UniKey", "UniKey (Bộ gõ tiếng Việt)", "Tiện ích", true),
        new("lamquangminh.EVKey", "EVKey (Bộ gõ tiếng Việt)", "Tiện ích", false),
        new("VNGCorp.Zalo", "Zalo PC", "Liên lạc", true),
        new("DucFabulous.UltraViewer", "UltraViewer", "Hỗ trợ từ xa", true),
        new("TeamViewer.TeamViewer", "TeamViewer", "Hỗ trợ từ xa", false),
        new("Foxit.FoxitReader", "Foxit PDF Reader", "Văn phòng", false),
        new("CodecGuide.K-LiteCodecPack.Standard", "K-Lite Codec Pack", "Đa phương tiện", false),
    ];
}
