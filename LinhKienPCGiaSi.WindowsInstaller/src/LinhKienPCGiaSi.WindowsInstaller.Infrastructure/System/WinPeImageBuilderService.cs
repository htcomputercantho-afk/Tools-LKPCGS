using System.Diagnostics;
using System.Text;
using LinhKienPCGiaSi.WindowsInstaller.Core.Interfaces;
using LinhKienPCGiaSi.WindowsInstaller.Core.Models;
using Microsoft.Extensions.Logging;

namespace LinhKienPCGiaSi.WindowsInstaller.Infrastructure.WindowsSystem;

public sealed class WinPeImageBuilderService(
    IGoogleDriveIsoService googleDriveIsoService,
    IIsoDownloadService isoDownloadService,
    ILogger<WinPeImageBuilderService> logger) : IWinPeBuilderService
{
    public static string SharedWinPeBasePath => Path.Combine(
        Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory,
        "WinPE",
        "winpe.wim");

    public async Task<string> BuildBootableWinPeWimAsync(
        string sourceIsoOrWimPath,
        string stagingFolder,
        string planJsonPath,
        string driverFolder,
        string engineExeFolder,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stagingFolder);
        ArgumentException.ThrowIfNullOrWhiteSpace(planJsonPath);

        var baseWim = await ResolveOrExtractBaseWinPeAsync(sourceIsoOrWimPath, progress, cancellationToken);

        var winPeDir = Path.Combine(stagingFolder, "WinPE");
        var mountDir = Path.Combine(winPeDir, "Mount");
        var targetWim = Path.Combine(winPeDir, "winpe-lkpcgs.wim");
        var targetSdi = Path.Combine(winPeDir, "boot.sdi");

        Directory.CreateDirectory(winPeDir);
        if (Directory.Exists(mountDir))
        {
            await TryDiscardMountAsync(mountDir);
        }

        Directory.CreateDirectory(mountDir);
        progress?.Report("Đang sao chép nhân WinPE và tệp boot.sdi...");
        await Task.Run(() =>
        {
            File.Copy(baseWim, targetWim, overwrite: true);
            EnsureWimBootable(targetWim);
            CopyBootSdi(targetSdi);
        }, cancellationToken);

        var dismExe = GetDismPath();
        var mounted = false;

        try
        {
            progress?.Report("Đang mount ảnh WinPE (DISM /Mount-Image)...");
            await RunToolAsync(
                dismExe,
                [
                    "/Mount-Image",
                    $"/ImageFile:{targetWim}",
                    "/Index:1",
                    $"/MountDir:{mountDir}",
                ],
                cancellationToken);
            mounted = true;

            progress?.Report("Đang nhúng WinPE Deployment Engine, kịch bản & cấu hình tự chạy...");
            await Task.Run(() =>
            {
                var lkpcgsRoot = Path.Combine(mountDir, "LKPCGS");
                var destEngine = Path.Combine(lkpcgsRoot, "Engine");
                var destDrivers = Path.Combine(lkpcgsRoot, "Drivers");
                Directory.CreateDirectory(destEngine);
                Directory.CreateDirectory(destDrivers);

                if (Directory.Exists(engineExeFolder))
                {
                    CopyDirectory(engineExeFolder, destEngine, cancellationToken);
                }

                var targetEngineExe = Path.Combine(destEngine, "LinhKienPCGiaSi.WinPE.Engine.exe");
                if (!File.Exists(targetEngineExe))
                {
                    throw new FileNotFoundException("Không tìm thấy tệp thực thi WinPE Engine sau khi sao chép.", targetEngineExe);
                }

                if (Directory.Exists(driverFolder))
                {
                    CopyDirectory(driverFolder, destDrivers, cancellationToken);
                }

                File.Copy(planJsonPath, Path.Combine(lkpcgsRoot, "deployment-plan.json"), overwrite: true);

                var startCmdContent =
                    "@echo off\r\n" +
                    "setlocal\r\n" +
                    "title Linh Kien PC Gia Si - Auto WinPE Engine\r\n" +
                    "set \"DOTNET_BUNDLE_EXTRACT_BASE_DIR=%SYSTEMDRIVE%\\LKPCGS\\Temp\"\r\n" +
                    "if not exist \"%DOTNET_BUNDLE_EXTRACT_BASE_DIR%\" mkdir \"%DOTNET_BUNDLE_EXTRACT_BASE_DIR%\"\r\n" +
                    "\"%SYSTEMDRIVE%\\LKPCGS\\Engine\\LinhKienPCGiaSi.WinPE.Engine.exe\" --plan \"%SYSTEMDRIVE%\\LKPCGS\\deployment-plan.json\" --execute\r\n" +
                    "if errorlevel 1 (\r\n" +
                    "    echo.\r\n" +
                    "    echo [LOI] WinPE Engine dung lai voi ma loi %ERRORLEVEL%.\r\n" +
                    "    echo Nhan phim bat ky de mo CMD kiem tra...\r\n" +
                    "    pause >nul\r\n" +
                    "    cmd.exe\r\n" +
                    ")\r\n";
                File.WriteAllText(Path.Combine(lkpcgsRoot, "start.cmd"), startCmdContent, Encoding.ASCII);

                var winpeshlDir = Path.Combine(mountDir, "Windows", "System32");
                Directory.CreateDirectory(winpeshlDir);
                var winpeshlContent =
                    "[LaunchApps]\r\n" +
                    "%SYSTEMDRIVE%\\Windows\\System32\\cmd.exe, /c %SYSTEMDRIVE%\\LKPCGS\\start.cmd\r\n";
                File.WriteAllText(Path.Combine(winpeshlDir, "winpeshl.ini"), winpeshlContent, Encoding.ASCII);
            }, cancellationToken);

            // Expand WinPE writable RAMDisk scratch space to 512 MB so self-extracting .NET engine + DISM never run out of space.
            try
            {
                progress?.Report("Đang mở rộng bộ nhớ đệm WinPE (ScratchSpace 512 MB)...");
                await RunToolAsync(
                    dismExe,
                    [
                        $"/Image:{mountDir}",
                        "/Set-ScratchSpace:512",
                    ],
                    cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not set WinPE ScratchSpace to 512 MB; continuing with default.");
            }

            if (Directory.Exists(driverFolder)
                && Directory.GetFiles(driverFolder, "*.inf", SearchOption.AllDirectories).Length > 0)
            {
                progress?.Report("Đang tích hợp driver Intel VMD/RST & AMD RAID vào nhân WinPE...");
                await RunToolAsync(
                    dismExe,
                    [
                        $"/Image:{mountDir}",
                        "/Add-Driver",
                        $"/Driver:{driverFolder}",
                        "/Recurse",
                    ],
                    cancellationToken);
            }

            progress?.Report("Đang đóng gói hoàn tất tệp winpe-lkpcgs.wim (DISM /Unmount-Image /Commit)...");
            await RunToolAsync(
                dismExe,
                [
                    "/Unmount-Image",
                    $"/MountDir:{mountDir}",
                    "/Commit",
                ],
                cancellationToken);
            mounted = false;
            EnsureWimBootable(targetWim);
        }
        finally
        {
            if (mounted)
            {
                await TryDiscardMountAsync(mountDir);
            }

            try
            {
                if (Directory.Exists(mountDir))
                {
                    Directory.Delete(mountDir, recursive: true);
                }
            }
            catch
            {
                // Best-effort cleanup of empty mount directory.
            }
        }

        logger.LogInformation("Built bootable WinPE WIM at {TargetWim}", targetWim);
        return targetWim;
    }

    private async Task<string> ResolveOrExtractBaseWinPeAsync(
        string sourceIsoOrWimPath,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        var sharedPath = SharedWinPeBasePath;
        if (File.Exists(sharedPath) && new FileInfo(sharedPath).Length > 100L * 1024 * 1024)
        {
            progress?.Report("Đang dùng nhân WinPE sẵn có (WinPE\\winpe.wim)...");
            return sharedPath;
        }

        // Priority 1: Auto-download pre-extracted winpe.wim from Google Drive 'winpe' subfolder.
        try
        {
            progress?.Report("Đang kiểm tra & tải nhân WinPE từ thư mục 'winpe' trên Google Drive...");
            var winPeFiles = await googleDriveIsoService.ListIsoFilesAsync("winpe", cancellationToken);
            var remoteWim = winPeFiles.FirstOrDefault(f => f.Name.EndsWith(".wim", StringComparison.OrdinalIgnoreCase))
                ?? winPeFiles.FirstOrDefault();

            if (remoteWim is not null)
            {
                var winPeDir = Path.GetDirectoryName(sharedPath)!;
                Directory.CreateDirectory(winPeDir);
                var dlProgress = new Progress<IsoDownloadProgress>(p =>
                {
                    if (p.TotalBytes is > 0)
                    {
                        var pct = Math.Clamp((double)p.BytesReceived / p.TotalBytes.Value * 100.0, 0, 100);
                        var speedMb = p.BytesPerSecond / (1024d * 1024d);
                        var speedPart = speedMb > 0.05 ? $" · {speedMb:0.0} MB/s" : string.Empty;
                        progress?.Report($"Đang tải nhân WinPE từ Google Drive ({pct:0.0}%{speedPart})...");
                    }
                });

                var downloaded = await isoDownloadService.DownloadAsync(
                    remoteWim.DownloadUri,
                    winPeDir,
                    "winpe.wim",
                    dlProgress,
                    cancellationToken);

                if (!string.Equals(downloaded, sharedPath, StringComparison.OrdinalIgnoreCase) && File.Exists(downloaded))
                {
                    if (File.Exists(sharedPath))
                    {
                        File.Delete(sharedPath);
                    }

                    File.Move(downloaded, sharedPath);
                }

                if (File.Exists(sharedPath) && new FileInfo(sharedPath).Length > 100L * 1024 * 1024)
                {
                    logger.LogInformation("Downloaded WinPE base image from Google Drive to {Path}", sharedPath);
                    return sharedPath;
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not download WinPE from Google Drive 'winpe' folder; falling back to ISO extraction.");
        }

        // Priority 2 (Fallback): Extract sources\boot.wim Index 1 from the selected Windows ISO.
        if (string.IsNullOrWhiteSpace(sourceIsoOrWimPath)
            || !sourceIsoOrWimPath.EndsWith(".iso", StringComparison.OrdinalIgnoreCase)
            || !File.Exists(sourceIsoOrWimPath))
        {
            throw new FileNotFoundException(
                "Chưa có nhân WinPE sẵn (WinPE\\winpe.wim) và nguồn hiện tại không phải tệp .iso để trích xuất boot.wim Index 1.");
        }

        progress?.Report("Đang trích riêng nhân Microsoft WinPE (boot.wim Index 1) từ ISO lưu vào WinPE\\winpe.wim...");
        Directory.CreateDirectory(Path.GetDirectoryName(sharedPath)!);
        var tempOut = sharedPath + ".tmp";
        if (File.Exists(tempOut))
        {
            File.Delete(tempOut);
        }

        var beforeDrives = DriveInfo.GetDrives().Select(d => d.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var escapedIso = sourceIsoOrWimPath.Replace("'", "''");
        await RunToolAsync(
            "powershell.exe",
            ["-NoProfile", "-Command", $"Mount-DiskImage -ImagePath '{escapedIso}' | Out-Null"],
            cancellationToken);

        try
        {
            var mountedDrive = DriveInfo.GetDrives().FirstOrDefault(d => !beforeDrives.Contains(d.Name))
                ?? throw new InvalidOperationException("Không mount được tệp ISO để trích boot.wim.");

            var bootWim = Path.Combine(mountedDrive.Name, "sources", "boot.wim");
            if (!File.Exists(bootWim))
            {
                throw new FileNotFoundException("Không tìm thấy sources\\boot.wim bên trong tệp ISO.", bootWim);
            }

            await RunToolAsync(
                GetDismPath(),
                [
                    "/Export-Image",
                    $"/SourceImageFile:{bootWim}",
                    "/SourceIndex:1",
                    $"/DestinationImageFile:{tempOut}",
                    "/Compress:max",
                    "/Bootable",
                ],
                cancellationToken);

            if (File.Exists(sharedPath))
            {
                File.Delete(sharedPath);
            }

            File.Move(tempOut, sharedPath);
            logger.LogInformation("Saved extracted Microsoft WinPE base image at {SharedPath}", sharedPath);
            return sharedPath;
        }
        finally
        {
            try
            {
                await RunToolAsync(
                    "powershell.exe",
                    ["-NoProfile", "-Command", $"Dismount-DiskImage -ImagePath '{escapedIso}' | Out-Null"],
                    CancellationToken.None);
            }
            catch
            {
                // Best-effort ISO dismount.
            }

            if (File.Exists(tempOut))
            {
                try { File.Delete(tempOut); } catch { }
            }
        }
    }

    /// <summary>
    /// Ensures the WIM header's dwBootIndex field (offset 0x78) is non-zero so Windows Boot Manager
    /// does not reject the RAMDISK image with 0xC0000487 (STATUS_WIM_NOT_BOOTABLE).
    /// </summary>
    public static void EnsureWimBootable(string wimPath, uint bootIndex = 1)
    {
        if (bootIndex == 0 || !File.Exists(wimPath))
        {
            return;
        }

        const int wimBootIndexOffset = 0x78;
        using var fs = new FileStream(wimPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        if (fs.Length < wimBootIndexOffset + 4)
        {
            return;
        }

        Span<byte> magic = stackalloc byte[5];
        if (fs.Read(magic) != 5 || !magic.SequenceEqual("MSWIM"u8))
        {
            return;
        }

        fs.Position = wimBootIndexOffset;
        Span<byte> currentBytes = stackalloc byte[4];
        if (fs.Read(currentBytes) != 4)
        {
            return;
        }

        var currentBootIndex = BitConverter.ToUInt32(currentBytes);
        if (currentBootIndex == 0)
        {
            fs.Position = wimBootIndexOffset;
            Span<byte> newBytes = stackalloc byte[4];
            BitConverter.TryWriteBytes(newBytes, bootIndex);
            fs.Write(newBytes);
            fs.Flush();
        }
    }

    private static void CopyBootSdi(string targetSdi)
    {
        string[] candidates =
        [
            Path.Combine(AppContext.BaseDirectory, "WinPE", "boot.sdi"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Boot", "DVD", "EFI", "boot.sdi"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Boot", "DVD", "PCAT", "boot.sdi"),
        ];

        var source = candidates.FirstOrDefault(File.Exists)
            ?? throw new FileNotFoundException("Không tìm thấy tệp boot.sdi trên hệ thống.");

        File.Copy(source, targetSdi, overwrite: true);
    }

    private static string GetDismPath()
    {
        var dism = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "dism.exe");
        return File.Exists(dism) ? dism : "dism.exe";
    }

    private static async Task TryDiscardMountAsync(string mountDir)
    {
        try
        {
            await RunToolAsync(
                GetDismPath(),
                ["/Unmount-Image", $"/MountDir:{mountDir}", "/Discard"],
                CancellationToken.None);
        }
        catch
        {
            // Ignore discard failures during cleanup.
        }
    }

    private static void CopyDirectory(string sourceDir, string destDir, CancellationToken cancellationToken)
    {
        foreach (var dir in Directory.GetDirectories(sourceDir, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            Directory.CreateDirectory(Path.Combine(destDir, Path.GetRelativePath(sourceDir, dir)));
        }

        foreach (var file in Directory.GetFiles(sourceDir, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var target = Path.Combine(destDir, Path.GetRelativePath(sourceDir, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }

    private static async Task RunToolAsync(string fileName, IReadOnlyList<string> args, CancellationToken cancellationToken)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (var arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        using var proc = Process.Start(psi)
            ?? throw new InvalidOperationException($"Không thể khởi chạy {fileName}.");

        var stdoutTask = proc.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderrTask = proc.StandardError.ReadToEndAsync(cancellationToken);
        await proc.WaitForExitAsync(cancellationToken);

        var stdout = await stdoutTask;
        var stderr = await stderrTask;
        if (proc.ExitCode != 0)
        {
            throw new InvalidOperationException($"{Path.GetFileName(fileName)} lỗi (ExitCode={proc.ExitCode}): {stderr} {stdout}".Trim());
        }
    }
}
