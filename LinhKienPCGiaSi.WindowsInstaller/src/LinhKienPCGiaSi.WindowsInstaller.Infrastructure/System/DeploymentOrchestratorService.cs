using System.Diagnostics;
using System.Globalization;
using LinhKienPCGiaSi.WindowsInstaller.Core.Common;
using LinhKienPCGiaSi.WindowsInstaller.Core.Interfaces;
using LinhKienPCGiaSi.WindowsInstaller.Core.Models;
using LinhKienPCGiaSi.WindowsInstaller.Core.Services;
using Microsoft.Extensions.Logging;

namespace LinhKienPCGiaSi.WindowsInstaller.Infrastructure.WindowsSystem;

public sealed class DeploymentOrchestratorService(
    IStorageDriverService driverService,
    IDeploymentPlanService planService,
    IWinPeBuilderService winPeBuilder,
    IBcdBootService bcdBootService,
    IBitLockerService bitLockerService,
    ILogger<DeploymentOrchestratorService> logger) : IDeploymentOrchestrator
{
    public async Task<PreparedWinPeDeployment> PrepareBootToWinPeAsync(
        DeploymentPlan plan,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);

        var originalSource = plan.ImageSource.OriginalImagePath;
        string? createdStagingRoot = null;

        try
        {
            // 1. Check & disable BitLocker on relevant drives prior to shrinking or WinPE handoff.
            if (plan.CheckAndDisableBitLocker)
            {
                await EnsureBitLockerDisabledAsync(plan, progress, cancellationToken);
            }

            // 2. Resolve / create staging volume & extract install.wim/esd directly into Staging.
            var (stagingRoot, stagedImagePath) = await PrepareStagingMediaAsync(plan, progress, cancellationToken);
            createdStagingRoot = stagingRoot;
            var bootDriverFolder = Path.Combine(stagingRoot, "Drivers");
            var fullBackupFolder = Path.Combine(stagingRoot, "DriversBackup");
            var planJsonPath = Path.Combine(stagingRoot, "deployment-plan.json");

            // 3. Collect boot-critical storage drivers (Intel VMD/RST, AMD RAID) for WinPE RAMDisk.
            progress?.Report("Đang trích xuất driver ổ cứng & gom gói Intel VMD / AMD RAID...");
            var driverPackage = await driverService.CollectStorageDriversAsync(bootDriverFolder, cancellationToken);

            // 4. Auto backup active host OEM drivers outside RAMDisk for post-install restore.
            var fullBackupCount = 0;
            if (plan.BackupAllDrivers)
            {
                progress?.Report("Đang sao lưu các driver đang hoạt động của máy để tự động phục hồi sau cài...");
                fullBackupCount = await driverService.BackupAllHostDriversAsync(fullBackupFolder, cancellationToken);
            }

            driverPackage = driverPackage with { FullBackupInfCount = fullBackupCount };

            // 5. Persist deployment-plan.json with staged .wim/.esd path and driver counts.
            var updatedPlan = plan with
            {
                ImageSource = plan.ImageSource with { OriginalImagePath = stagedImagePath },
                Drivers = driverPackage,
            };
            await planService.SavePlanAsync(updatedPlan, planJsonPath, cancellationToken);

            // 6. Build bootable WinPE WIM (does NOT touch BCD yet until user confirms reboot).
            var engineExePath = LocateEngineExecutable()
                ?? throw new FileNotFoundException("Không tìm thấy LinhKienPCGiaSi.WinPE.Engine.exe để nhúng vào WinPE.");
            var engineDir = Path.GetDirectoryName(engineExePath)!;

            var bootableWim = await winPeBuilder.BuildBootableWinPeWimAsync(
                originalSource,
                stagingRoot,
                planJsonPath,
                bootDriverFolder,
                engineDir,
                progress,
                cancellationToken);

            logger.LogInformation("Prepared WinPE staging at {StagingRoot} (BCD deferred until reboot confirmation).", stagingRoot);
            return new PreparedWinPeDeployment(updatedPlan, stagingRoot, planJsonPath, bootableWim);
        }
        catch (OperationCanceledException)
        {
            if (!string.IsNullOrWhiteSpace(createdStagingRoot))
            {
                progress?.Report("Đang hủy và dọn sạch thư mục Staging...");
                await CleanupStagingAsync(createdStagingRoot, plan.Staging.RequiresShrinkCleanup, CancellationToken.None);
            }

            throw;
        }
    }

    public async Task CommitBcdAndRebootAsync(
        PreparedWinPeDeployment prepared,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(prepared);

        var bcdGuid = await bcdBootService.ConfigureOneTimeWinPeBootAsync(
            prepared.BootableWimPath,
            "Linh Kien PC Gia Si - WinPE Installer",
            cancellationToken);

        var finalPlan = prepared.Plan with
        {
            Staging = prepared.Plan.Staging with { BcdEntryGuid = bcdGuid },
        };
        await planService.SavePlanAsync(finalPlan, prepared.PlanJsonPath, cancellationToken);
        logger.LogInformation("Committed one-time WinPE BCD entry {Guid}; rebooting now.", bcdGuid);

        var shutdownExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "shutdown.exe");
        var psi = new ProcessStartInfo
        {
            FileName = File.Exists(shutdownExe) ? shutdownExe : "shutdown.exe",
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        psi.ArgumentList.Add("/r");
        psi.ArgumentList.Add("/t");
        psi.ArgumentList.Add("3");
        psi.ArgumentList.Add("/c");
        psi.ArgumentList.Add("Linh Kien PC Gia Si Windows Installer: Dang khoi dong lai vao WinPE...");

        using var proc = Process.Start(psi);
        if (proc is not null)
        {
            await proc.WaitForExitAsync(cancellationToken);
        }
    }

    public Task CleanupStagingAsync(
        string stagingRoot,
        bool requiresShrinkCleanup,
        CancellationToken cancellationToken = default) =>
        Task.Run(() =>
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(stagingRoot) && Directory.Exists(stagingRoot))
                {
                    Directory.Delete(stagingRoot, recursive: true);
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Best-effort cleanup of staging directory {Dir} failed.", stagingRoot);
            }
        }, cancellationToken);

    private async Task EnsureBitLockerDisabledAsync(
        DeploymentPlan plan,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        var drivesToCheck = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var mediaDrive = DeploymentPlanValidator.ExtractDriveLetter(plan.ImageSource.OriginalImagePath);
        if (!string.IsNullOrWhiteSpace(mediaDrive))
        {
            drivesToCheck.Add(mediaDrive);
        }

        if (!string.IsNullOrWhiteSpace(plan.Staging.TargetDriveLetter))
        {
            drivesToCheck.Add(plan.Staging.TargetDriveLetter);
        }

        var systemDrive = DeploymentPlanValidator.ExtractDriveLetter(Environment.SystemDirectory);
        if (!string.IsNullOrWhiteSpace(systemDrive))
        {
            drivesToCheck.Add(systemDrive);
        }

        foreach (var drive in drivesToCheck)
        {
            progress?.Report($"Đang kiểm tra trạng thái BitLocker trên ổ {drive}...");
            await bitLockerService.DisableAndWaitAsync(drive, progress, cancellationToken);
        }
    }

    private async Task<(string StagingRoot, string StagedImagePath)> PrepareStagingMediaAsync(
        DeploymentPlan plan,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        var sourceImage = plan.ImageSource.OriginalImagePath;
        var dirName = plan.Staging.StagedDirectoryName;

        string stagingRoot;
        if (plan.Staging.Strategy == StagingStrategy.DirectSource)
        {
            var sourceRoot = Path.GetPathRoot(sourceImage) ?? "D:\\";
            stagingRoot = Path.Combine(sourceRoot, dirName);
        }
        else if (plan.Staging.Strategy == StagingStrategy.MoveToProtectedVolume
            && !string.IsNullOrWhiteSpace(plan.Staging.TargetDriveLetter))
        {
            var candidateRoot = Path.Combine($"{plan.Staging.TargetDriveLetter.TrimEnd('\\')}\\", dirName);
            if (TryEnsureWritableDirectory(Path.Combine(candidateRoot, "Source")))
            {
                stagingRoot = candidateRoot;
            }
            else
            {
                // Target Data drive is read-only / access denied -> fall back to shrinking 15 GB on source drive.
                var mediaDrive = DeploymentPlanValidator.ExtractDriveLetter(sourceImage)
                    ?? throw new InvalidOperationException("Ổ Data không cho phép ghi và không xác định được ổ nguồn để tách Staging.");
                var tempLetter = PickUnusedDriveLetter();
                progress?.Report($"Ổ {plan.Staging.TargetDriveLetter} không cho phép ghi — chuyển sang tách tạm 15 GB trên {mediaDrive} (ổ {tempLetter}:)...");
                await ShrinkAndCreateStagingPartitionAsync(mediaDrive[0], tempLetter, cancellationToken);
                stagingRoot = Path.Combine($"{tempLetter}:\\", dirName);
            }
        }
        else if (plan.Staging.Strategy == StagingStrategy.ShrinkTempPartition)
        {
            var mediaDrive = DeploymentPlanValidator.ExtractDriveLetter(sourceImage)
                ?? throw new InvalidOperationException("Không xác định được ổ đĩa chứa bộ cài.");
            var tempLetter = PickUnusedDriveLetter();

            progress?.Report($"Đang tách tạm 15 GB cuối ổ {mediaDrive} (ổ {tempLetter}:) để làm phân vùng Staging...");
            await ShrinkAndCreateStagingPartitionAsync(mediaDrive[0], tempLetter, cancellationToken);
            stagingRoot = Path.Combine($"{tempLetter}:\\", dirName);
        }
        else
        {
            throw new InvalidOperationException($"Phương án Staging '{plan.Staging.Strategy}' không hợp lệ để triển khai.");
        }

        var stagedSourceDir = Path.Combine(stagingRoot, "Source");
        Directory.CreateDirectory(stagedSourceDir);

        // If source is .iso, mount it on host Windows and extract ONLY sources\install.wim or install.esd
        // so WinPE never needs PowerShell Mount-DiskImage.
        if (sourceImage.EndsWith(".iso", StringComparison.OrdinalIgnoreCase))
        {
            var extracted = await ExtractInstallImageFromIsoAsync(sourceImage, stagedSourceDir, progress, cancellationToken);
            return (stagingRoot, extracted);
        }

        if (plan.Staging.Strategy == StagingStrategy.DirectSource)
        {
            return (stagingRoot, sourceImage);
        }

        var destImage = Path.Combine(stagedSourceDir, Path.GetFileName(sourceImage));
        await CopyFileWithProgressAsync(sourceImage, destImage, progress, cancellationToken);
        return (stagingRoot, destImage);
    }

    private static async Task<string> ExtractInstallImageFromIsoAsync(
        string isoPath,
        string stagedSourceDir,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        progress?.Report("Đang trích xuất install.wim / install.esd từ tệp ISO sang thư mục Staging...");
        var beforeDrives = DriveInfo.GetDrives().Select(d => d.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var escaped = isoPath.Replace("'", "''");

        await RunPowerShellAsync($"Mount-DiskImage -ImagePath '{escaped}' | Out-Null", cancellationToken);
        try
        {
            var mounted = DriveInfo.GetDrives().FirstOrDefault(d => !beforeDrives.Contains(d.Name))
                ?? throw new InvalidOperationException("Không mount được tệp ISO để trích xuất install.wim/esd.");

            var wimPath = Path.Combine(mounted.Name, "sources", "install.wim");
            var esdPath = Path.Combine(mounted.Name, "sources", "install.esd");
            var chosen = File.Exists(wimPath) ? wimPath : File.Exists(esdPath) ? esdPath : null;
            if (chosen is null)
            {
                throw new FileNotFoundException("Không tìm thấy sources\\install.wim hoặc install.esd trong tệp ISO.");
            }

            var destPath = Path.Combine(stagedSourceDir, Path.GetFileName(chosen));
            await CopyFileWithProgressAsync(chosen, destPath, progress, cancellationToken);
            return destPath;
        }
        finally
        {
            try
            {
                await RunPowerShellAsync($"Dismount-DiskImage -ImagePath '{escaped}' | Out-Null", CancellationToken.None);
            }
            catch
            {
                // Best-effort dismount.
            }
        }
    }

    private static async Task RunPowerShellAsync(string command, CancellationToken cancellationToken)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            UseShellExecute = false,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        psi.ArgumentList.Add("-NoProfile");
        psi.ArgumentList.Add("-Command");
        psi.ArgumentList.Add(command);

        using var proc = Process.Start(psi)
            ?? throw new InvalidOperationException("Không thể khởi chạy powershell.exe.");
        await proc.WaitForExitAsync(cancellationToken);
    }

    private static async Task ShrinkAndCreateStagingPartitionAsync(
        char sourceDriveLetter,
        char tempDriveLetter,
        CancellationToken cancellationToken)
    {
        var script =
            $"select volume {sourceDriveLetter}\r\n" +
            "shrink desired=15360 minimum=15360\r\n" +
            "create partition primary\r\n" +
            "format quick fs=ntfs label=\"LKPCGS-STAGE\"\r\n" +
            $"assign letter={tempDriveLetter}\r\n" +
            "exit\r\n";

        var scriptPath = Path.Combine(Path.GetTempPath(), $"lkpcgs-shrink-{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(scriptPath, script, cancellationToken);
        try
        {
            var diskPart = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "diskpart.exe");
            var psi = new ProcessStartInfo
            {
                FileName = File.Exists(diskPart) ? diskPart : "diskpart.exe",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            psi.ArgumentList.Add("/s");
            psi.ArgumentList.Add(scriptPath);

            using var proc = Process.Start(psi)
                ?? throw new InvalidOperationException("Không khởi chạy được diskpart.exe.");
            var stdout = await proc.StandardOutput.ReadToEndAsync(cancellationToken);
            await proc.WaitForExitAsync(cancellationToken);
            if (proc.ExitCode != 0)
            {
                throw new InvalidOperationException($"Không thể tách phân vùng Staging 15 GB (DiskPart {proc.ExitCode}): {stdout}");
            }
        }
        finally
        {
            if (File.Exists(scriptPath))
            {
                File.Delete(scriptPath);
            }
        }
    }

    private static char PickUnusedDriveLetter()
    {
        var used = DriveInfo.GetDrives()
            .Select(d => char.ToUpperInvariant(d.Name[0]))
            .ToHashSet();

        for (var ch = 'T'; ch >= 'M'; ch--)
        {
            if (!used.Contains(ch))
            {
                return ch;
            }
        }

        throw new InvalidOperationException("Không còn ký tự ổ đĩa trống để gán phân vùng Staging tạm.");
    }

    private static bool TryEnsureWritableDirectory(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            var probe = Path.Combine(path, $".write-test-{Guid.NewGuid():N}.tmp");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static async Task CopyFileWithProgressAsync(
        string sourcePath,
        string destPath,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        var totalBytes = new FileInfo(sourcePath).Length;
        const int bufferSize = 4 * 1024 * 1024;
        var buffer = new byte[bufferSize];
        long copied = 0;
        var sw = Stopwatch.StartNew();
        var lastReportMs = -500L;

        await using var src = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize, useAsync: true);
        await using var dst = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize, useAsync: true);

        while (true)
        {
            var read = await src.ReadAsync(buffer, cancellationToken);
            if (read == 0)
            {
                break;
            }

            await dst.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            copied += read;

            if (sw.ElapsedMilliseconds - lastReportMs >= 400 || copied == totalBytes)
            {
                lastReportMs = sw.ElapsedMilliseconds;
                var pct = totalBytes > 0 ? copied * 100.0 / totalBytes : 100.0;
                progress?.Report(string.Create(
                    CultureInfo.InvariantCulture,
                    $"Đang chuyển bộ cài sang Staging: {ByteSizeFormatter.Format(copied)} / {ByteSizeFormatter.Format(totalBytes)} ({pct:0.0}%)"));
            }
        }
    }

    private static string? LocateEngineExecutable()
    {
        var bundled = Path.Combine(AppContext.BaseDirectory, "WinPEEngine", "LinhKienPCGiaSi.WinPE.Engine.exe");
        if (File.Exists(bundled))
        {
            return bundled;
        }

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 8 && dir is not null; i++, dir = dir.Parent)
        {
            var candidateDebug = Path.Combine(
                dir.FullName, "src", "LinhKienPCGiaSi.WinPE.Engine", "bin", "Debug", "net10.0-windows", "win-x64", "LinhKienPCGiaSi.WinPE.Engine.exe");
            if (File.Exists(candidateDebug))
            {
                return candidateDebug;
            }

            var candidateRelease = Path.Combine(
                dir.FullName, "src", "LinhKienPCGiaSi.WinPE.Engine", "bin", "Release", "net10.0-windows", "win-x64", "LinhKienPCGiaSi.WinPE.Engine.exe");
            if (File.Exists(candidateRelease))
            {
                return candidateRelease;
            }
        }

        return null;
    }
}
