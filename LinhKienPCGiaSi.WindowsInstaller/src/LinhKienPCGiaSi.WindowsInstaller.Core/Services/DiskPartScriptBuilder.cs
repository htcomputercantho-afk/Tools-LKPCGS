using System.Globalization;
using System.Text;
using LinhKienPCGiaSi.WindowsInstaller.Core.Enums;
using LinhKienPCGiaSi.WindowsInstaller.Core.Models;

namespace LinhKienPCGiaSi.WindowsInstaller.Core.Services;

/// <summary>
/// Generates deterministic DiskPart scripts for clean OS deployment in WinPE
/// while strictly preserving unprotected Data partitions.
/// </summary>
public static class DiskPartScriptBuilder
{
    public const char SystemPartitionLetter = 'S';
    public const char WindowsPartitionLetter = 'W';

    public static string ResolveWindowsVolumeLabel(string? editionName, string? imagePath)
    {
        var combined = $"{editionName} {Path.GetFileName(imagePath)}";
        if (combined.Contains("11", StringComparison.OrdinalIgnoreCase))
        {
            return "WIN-11";
        }

        if (combined.Contains("10", StringComparison.OrdinalIgnoreCase))
        {
            return "WIN-10";
        }

        return "WINDOWS";
    }

    public static string Build(
        int liveDiskNumber,
        FirmwareType firmware,
        bool cleanEntireDisk,
        IReadOnlyList<PartitionInfo> livePartitionsToWipe,
        string windowsVolumeLabel = "WINDOWS")
    {
        ArgumentNullException.ThrowIfNull(livePartitionsToWipe);

        var sb = new StringBuilder();
        sb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"select disk {liveDiskNumber}"));

        if (cleanEntireDisk)
        {
            sb.AppendLine("clean");
            sb.AppendLine(firmware == FirmwareType.Bios ? "convert mbr" : "convert gpt");
        }
        else
        {
            if (livePartitionsToWipe.Count == 0)
            {
                throw new InvalidOperationException("Không có phân vùng nào được chỉ định để xóa ở chế độ giữ dữ liệu.");
            }

            // Delete from highest partition index to lowest so lower indexes stay stable.
            foreach (var part in livePartitionsToWipe.OrderByDescending(p => p.Index))
            {
                sb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"select partition {part.Index}"));
                sb.AppendLine("delete partition override");
            }
        }

        if (firmware == FirmwareType.Bios)
        {
            sb.AppendLine("create partition primary size=100");
            sb.AppendLine("format quick fs=ntfs label=\"SYSTEM\"");
            sb.AppendLine("active");
            sb.AppendLine($"assign letter={SystemPartitionLetter}");
            sb.AppendLine("create partition primary");
            sb.AppendLine($"format quick fs=ntfs label=\"{windowsVolumeLabel}\"");
            sb.AppendLine($"assign letter={WindowsPartitionLetter}");
        }
        else
        {
            sb.AppendLine("create partition efi size=100");
            sb.AppendLine("format quick fs=fat32 label=\"SYSTEM\"");
            sb.AppendLine($"assign letter={SystemPartitionLetter}");
            sb.AppendLine("create partition msr size=16");
            sb.AppendLine("create partition primary");
            sb.AppendLine($"format quick fs=ntfs label=\"{windowsVolumeLabel}\"");
            sb.AppendLine($"assign letter={WindowsPartitionLetter}");
        }

        sb.AppendLine("exit");
        return sb.ToString();
    }
}
