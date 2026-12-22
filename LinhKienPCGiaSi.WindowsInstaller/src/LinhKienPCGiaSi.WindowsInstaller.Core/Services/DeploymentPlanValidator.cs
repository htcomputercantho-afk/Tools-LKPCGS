using LinhKienPCGiaSi.WindowsInstaller.Core.Common;
using LinhKienPCGiaSi.WindowsInstaller.Core.Enums;
using LinhKienPCGiaSi.WindowsInstaller.Core.Models;

namespace LinhKienPCGiaSi.WindowsInstaller.Core.Services;

public enum StagingStrategy
{
    None = 0,
    DirectSource,
    MoveToProtectedVolume,
    ShrinkTempPartition,
    InsufficientSpace,
}

public sealed record DeploymentValidationRequest(
    string ImagePath,
    WindowsImageEdition? SelectedEdition,
    PhysicalDiskInfo? TargetDisk,
    bool CleanEntireDisk,
    IReadOnlyList<int> PartitionIndexesToDelete,
    FirmwareType HostFirmware,
    IReadOnlyList<VolumeInfo>? Volumes = null);

public sealed record DeploymentValidationResult(
    bool HasBlockingError,
    bool HasWarning,
    string SummaryMessage,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> Warnings,
    StagingStrategy StagingStrategy,
    string StagingPlanText,
    string? StagingTargetDriveLetter,
    string FirmwareCompatibilityText);

/// <summary>
/// Pure business-rule validator for Step 2 &amp; Step 3 disk/partition selection.
/// Supports intelligent Auto-Staging (moving ISO to Data drive or shrinking a 15 GB temp partition)
/// when the installation media resides on a partition marked for wipe.
/// </summary>
public static class DeploymentPlanValidator
{
    public const long MinimumTargetBytes = 25L * 1024 * 1024 * 1024; // 25 GB minimum OS partition
    public const long MinimumStagingFreeBytes = 15L * 1024 * 1024 * 1024; // 15 GB temp staging requirement

    public static string? ExtractDriveLetter(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return null;
        }

        var root = Path.GetPathRoot(filePath.Trim());
        if (string.IsNullOrWhiteSpace(root) || root.Length < 2 || root[1] != ':')
        {
            return null;
        }

        return $"{char.ToUpperInvariant(root[0])}:";
    }

    public static DeploymentValidationResult Validate(DeploymentValidationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var errors = new List<string>();
        var warnings = new List<string>();
        var mediaDrive = ExtractDriveLetter(request.ImagePath);

        if (string.IsNullOrWhiteSpace(request.ImagePath) || request.SelectedEdition is null)
        {
            errors.Add("Chưa hoàn tất Bước 1 (chọn tệp ảnh và phiên bản Windows).");
        }

        if (request.TargetDisk is null)
        {
            errors.Add("Chưa chọn ổ cứng vật lý đích để cài Windows.");
            return new DeploymentValidationResult(
                HasBlockingError: true,
                HasWarning: false,
                SummaryMessage: errors[0],
                Errors: errors,
                Warnings: warnings,
                StagingStrategy: StagingStrategy.None,
                StagingPlanText: "—",
                StagingTargetDriveLetter: null,
                FirmwareCompatibilityText: "Chưa kiểm tra");
        }

        var disk = request.TargetDisk;
        var deleteSet = request.PartitionIndexesToDelete.ToHashSet();

        // 1. Determine Auto-Staging plan when installation media sits on a partition marked for wipe.
        var (stagingStrategy, stagingText, stagingTargetDrive) = ResolveStagingPlan(
            mediaDrive,
            disk,
            request.CleanEntireDisk,
            deleteSet,
            request.Volumes,
            errors);

        // 2. Removable media warning.
        if (disk.MediaType == DiskMediaType.Removable)
        {
            warnings.Add("Ổ đĩa đang chọn là thiết bị di động (USB/Thẻ nhớ). Windows tiêu chuẩn không khuyến khích cài đặt lên thiết bị rời.");
        }

        // 3. Firmware (UEFI / Legacy BIOS) vs Disk PartitionStyle (GPT / MBR) check.
        var firmwareText = EvaluateFirmwareAlignment(request.HostFirmware, disk.PartitionStyle, request.CleanEntireDisk);

        // 4. Partition selection & minimum space check.
        var requiredBytes = Math.Max(MinimumTargetBytes, request.SelectedEdition?.SizeBytes ?? 0);
        if (request.CleanEntireDisk)
        {
            if (disk.SizeBytes > 0 && disk.SizeBytes < requiredBytes)
            {
                errors.Add(
                    $"Dung lượng ổ Disk {disk.Number} ({ByteSizeFormatter.Format(disk.SizeBytes)}) nhỏ hơn mức tối thiểu yêu cầu ({ByteSizeFormatter.Format(requiredBytes)}).");
            }
        }
        else
        {
            var toDelete = disk.Partitions.Where(p => deleteSet.Contains(p.Index)).ToList();

            if (toDelete.Count == 0 && disk.Partitions.Count > 0)
            {
                errors.Add("Chưa có phân vùng nào được đánh dấu để cài Windows. Hãy chọn ít nhất phân vùng hệ điều hành hoặc bật Làm sạch toàn bộ.");
            }
            else if (toDelete.Count > 0)
            {
                var availableAfterWipe = toDelete.Sum(p => p.SizeBytes);
                if (availableAfterWipe > 0 && availableAfterWipe < requiredBytes)
                {
                    errors.Add(
                        $"Tổng dung lượng các phân vùng sẽ xóa ({ByteSizeFormatter.Format(availableAfterWipe)}) nhỏ hơn mức tối thiểu để cài Windows ({ByteSizeFormatter.Format(requiredBytes)}). Hãy chọn thêm phân vùng hệ điều hành đủ dung lượng.");
                }
            }

            if (request.HostFirmware == FirmwareType.Uefi && disk.PartitionStyle == PartitionStyle.Mbr)
            {
                warnings.Add(
                    "Máy đang chạy UEFI nhưng ổ đĩa đích đang ở chuẩn MBR. Nên bật 'Làm sạch toàn bộ ổ này' để tự động chuyển sang chuẩn GPT UEFI sạch sẽ.");
            }
            else if (request.HostFirmware == FirmwareType.Bios && disk.PartitionStyle == PartitionStyle.Gpt)
            {
                warnings.Add(
                    "Máy đang chạy Legacy BIOS nhưng ổ đĩa đích đang ở chuẩn GPT. Legacy BIOS chỉ boot được từ ổ MBR (hoặc bật UEFI trong BIOS).");
            }
        }

        var hasError = errors.Count > 0;
        var hasWarn = warnings.Count > 0;
        var summary = hasError
            ? errors[0]
            : hasWarn
                ? warnings[0]
                : $"Kịch bản hợp lệ và an toàn · {firmwareText}";

        return new DeploymentValidationResult(
            HasBlockingError: hasError,
            HasWarning: hasWarn,
            SummaryMessage: summary,
            Errors: errors,
            Warnings: warnings,
            StagingStrategy: stagingStrategy,
            StagingPlanText: stagingText,
            StagingTargetDriveLetter: stagingTargetDrive,
            FirmwareCompatibilityText: firmwareText);
    }

    private static (StagingStrategy Strategy, string PlanText, string? TargetDrive) ResolveStagingPlan(
        string? mediaDrive,
        PhysicalDiskInfo targetDisk,
        bool cleanEntireDisk,
        HashSet<int> deleteSet,
        IReadOnlyList<VolumeInfo>? volumes,
        List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(mediaDrive))
        {
            return (StagingStrategy.None, "Chưa có tệp bộ cài Windows", null);
        }

        var mediaPartition = targetDisk.Partitions.FirstOrDefault(p =>
            string.Equals(p.DriveLetter?.TrimEnd('\\'), mediaDrive, StringComparison.OrdinalIgnoreCase));

        var mediaWillBeWiped = mediaPartition is not null && (cleanEntireDisk || deleteSet.Contains(mediaPartition.Index));
        if (!mediaWillBeWiped)
        {
            return (
                StagingStrategy.DirectSource,
                $"Dùng trực tiếp bộ cài tại {mediaDrive} (phân vùng này được giữ nguyên khi cài)",
                mediaDrive);
        }

        // Media sits on a partition that will be wiped -> look for another surviving fixed volume (Data drive or 2nd disk).
        var wipedLettersOnTargetDisk = targetDisk.Partitions
            .Where(p => !string.IsNullOrWhiteSpace(p.DriveLetter) && (cleanEntireDisk || deleteSet.Contains(p.Index)))
            .Select(p => p.DriveLetter!.TrimEnd('\\'))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (volumes is not null)
        {
            var dataCandidate = volumes
                .Select(v => new
                {
                    Volume = v,
                    Letter = NormalizeDriveLetter(v.RootPath),
                })
                .Where(x => !string.IsNullOrWhiteSpace(x.Letter)
                    && !string.Equals(x.Letter, mediaDrive, StringComparison.OrdinalIgnoreCase)
                    && !wipedLettersOnTargetDisk.Contains(x.Letter!)
                    && !string.Equals(x.Volume.DriveKind, "Mạng / Ảo", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(x.Volume.DriveKind, "CD/DVD", StringComparison.OrdinalIgnoreCase)
                    && x.Volume.FreeBytes >= MinimumStagingFreeBytes)
                .OrderByDescending(x => x.Volume.FreeBytes)
                .FirstOrDefault();

            if (dataCandidate is not null)
            {
                return (
                    StagingStrategy.MoveToProtectedVolume,
                    $"Tự động chuyển bộ cài từ {mediaDrive} sang {dataCandidate.Letter} (trống {ByteSizeFormatter.Format(dataCandidate.Volume.FreeBytes)}) trước khi vào WinPE để xóa sạch {mediaDrive}.",
                    dataCandidate.Letter);
            }

            // No surviving Data drive -> check if source partition has >= 15 GB free to shrink a temp staging partition.
            var sourceVol = volumes.FirstOrDefault(v =>
                string.Equals(NormalizeDriveLetter(v.RootPath), mediaDrive, StringComparison.OrdinalIgnoreCase));

            if (sourceVol is not null && sourceVol.FreeBytes < MinimumStagingFreeBytes)
            {
                errors.Add(
                    $"Tệp bộ cài nằm trên {mediaDrive} (chỉ còn trống {ByteSizeFormatter.Format(sourceVol.FreeBytes)}) và không có ổ Data khác đủ trống. Cần ít nhất {ByteSizeFormatter.Format(MinimumStagingFreeBytes)} trống trên {mediaDrive} để tạo phân vùng Staging tạm.");
                return (
                    StagingStrategy.InsufficientSpace,
                    $"Không đủ dung lượng trống ({ByteSizeFormatter.Format(MinimumStagingFreeBytes)}) để tạo phân vùng Staging tạm.",
                    null);
            }
        }

        return (
            StagingStrategy.ShrinkTempPartition,
            $"Tự động tách tạm ~15 GB cuối ổ {mediaDrive} để chứa bộ cài & WinPE; cài xong sẽ tự xóa phân vùng tạm và gộp lại vào C:.",
            null);
    }

    private static string? NormalizeDriveLetter(string? rootPath)
    {
        if (string.IsNullOrWhiteSpace(rootPath))
        {
            return null;
        }

        var trimmed = rootPath.Trim().TrimEnd('\\');
        return trimmed.Length >= 2 && trimmed[1] == ':'
            ? $"{char.ToUpperInvariant(trimmed[0])}:"
            : null;
    }

    private static string EvaluateFirmwareAlignment(
        FirmwareType firmware,
        PartitionStyle style,
        bool cleanEntireDisk)
    {
        if (cleanEntireDisk)
        {
            return firmware switch
            {
                FirmwareType.Uefi => "UEFI · Sẽ tạo mới GPT",
                FirmwareType.Bios => "Legacy BIOS · Sẽ tạo mới MBR",
                _ => $"Chuẩn {style}",
            };
        }

        return (firmware, style) switch
        {
            (FirmwareType.Uefi, PartitionStyle.Gpt) => "UEFI · GPT khớp",
            (FirmwareType.Bios, PartitionStyle.Mbr) => "Legacy · MBR khớp",
            (FirmwareType.Uefi, PartitionStyle.Mbr) => "Lệch chuẩn: UEFI trên ổ MBR",
            (FirmwareType.Bios, PartitionStyle.Gpt) => "Lệch chuẩn: Legacy trên ổ GPT",
            (FirmwareType.Uefi, PartitionStyle.Raw) => "UEFI · Ổ chưa khởi tạo (RAW)",
            _ => $"{firmware} · {style}",
        };
    }
}
