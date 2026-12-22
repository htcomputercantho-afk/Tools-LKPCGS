using System.Diagnostics;
using System.Management;
using LinhKienPCGiaSi.WindowsInstaller.Core.Interfaces;
using LinhKienPCGiaSi.WindowsInstaller.Core.Models;
using Microsoft.Extensions.Logging;

namespace LinhKienPCGiaSi.WindowsInstaller.Infrastructure.WindowsSystem;

/// <summary>
/// Automatically extracts active third-party storage controller drivers (e.g. Intel RST / VMD,
/// AMD RAID, OEM NVMe) from the running Windows host using pnputil, and merges any optional
/// bundled drivers from &lt;AppDir&gt;\Drivers\Storage.
/// </summary>
public sealed class StorageDriverService(ILogger<StorageDriverService> logger) : IStorageDriverService
{
    public async Task<DeploymentDriverPackage> CollectStorageDriversAsync(
        string stagingDriverFolder,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stagingDriverFolder);

        var hostFolder = Path.Combine(stagingDriverFolder, "Host");
        var bundledFolder = Path.Combine(stagingDriverFolder, "Bundled");
        Directory.CreateDirectory(hostFolder);
        Directory.CreateDirectory(bundledFolder);

        var hostInfs = await Task.Run(QueryThirdPartyStorageInfNames, cancellationToken);
        var exportedCount = 0;

        foreach (var infName in hostInfs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await ExportDriverWithPnpUtilAsync(infName, hostFolder, cancellationToken))
            {
                exportedCount++;
            }
        }

        var bundledSource = Path.Combine(AppContext.BaseDirectory, "Drivers", "Storage");
        var bundledCount = 0;
        if (Directory.Exists(bundledSource))
        {
            bundledCount = await Task.Run(() => CopyDirectoryContents(bundledSource, bundledFolder), cancellationToken);
        }

        logger.LogInformation(
            "Collected storage drivers: {HostCount} host OEM INF(s), {BundledCount} bundled INF(s).",
            exportedCount,
            bundledCount);

        return new DeploymentDriverPackage(
            RelativeDriverFolder: Path.GetFileName(stagingDriverFolder),
            ExportedHostInfCount: exportedCount,
            BundledInfCount: bundledCount);
    }

    public async Task<int> BackupAllHostDriversAsync(
        string fullBackupFolder,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullBackupFolder);
        Directory.CreateDirectory(fullBackupFolder);

        // Export ONLY active third-party (oem*.inf) drivers currently bound to hardware,
        // skipping superseded/old duplicate packages in DriverStore (saves several GB).
        var activeOemInfs = await Task.Run(QueryAllActiveThirdPartyInfNames, cancellationToken);
        var exportedCount = 0;

        foreach (var inf in activeOemInfs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await ExportDriverWithPnpUtilAsync(inf, fullBackupFolder, cancellationToken))
            {
                exportedCount++;
            }
        }

        logger.LogInformation("Backed up {Count} active OEM driver INF(s) to {Folder}.", exportedCount, fullBackupFolder);
        return exportedCount;
    }

    public Task<long> EstimateHostDriversBackupSizeBytesAsync(CancellationToken cancellationToken = default) =>
        Task.Run(() =>
        {
            try
            {
                var repoDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "DriverStore", "FileRepository");
                if (!Directory.Exists(repoDir))
                {
                    return 0L;
                }

                var activeOemInfs = QueryAllActiveThirdPartyInfNames();
                if (activeOemInfs.Count == 0)
                {
                    return 0L;
                }

                var oemToOriginal = MapPublishedOemToOriginalNames();
                var activeOriginals = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var oem in activeOemInfs)
                {
                    if (oemToOriginal.TryGetValue(oem, out var orig))
                    {
                        activeOriginals.Add(orig);
                    }
                }

                if (activeOriginals.Count == 0)
                {
                    return 0L;
                }

                long totalBytes = 0;
                foreach (var orig in activeOriginals)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    // Pick only the newest folder per active driver original name (avoid counting old superseded copies).
                    var newestDir = Directory.EnumerateDirectories(repoDir, orig + "_*")
                        .Select(d => new DirectoryInfo(d))
                        .OrderByDescending(d => d.LastWriteTimeUtc)
                        .FirstOrDefault();

                    if (newestDir is null)
                    {
                        continue;
                    }

                    foreach (var file in newestDir.EnumerateFiles("*", SearchOption.AllDirectories))
                    {
                        try
                        {
                            totalBytes += file.Length;
                        }
                        catch
                        {
                            // Ignore locked files.
                        }
                    }
                }

                return totalBytes;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to estimate active host driver backup size.");
                return 0L;
            }
        }, cancellationToken);

    private IReadOnlyList<string> QueryAllActiveThirdPartyInfNames()
    {
        var infs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT InfName FROM Win32_PnPSignedDriver");

            foreach (ManagementObject obj in searcher.Get())
            {
                var inf = (obj["InfName"] as string)?.Trim();
                if (!string.IsNullOrWhiteSpace(inf)
                    && inf.StartsWith("oem", StringComparison.OrdinalIgnoreCase)
                    && inf.EndsWith(".inf", StringComparison.OrdinalIgnoreCase))
                {
                    infs.Add(inf);
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to query active third-party drivers from Win32_PnPSignedDriver.");
        }

        return [.. infs];
    }

    private static Dictionary<string, string> MapPublishedOemToOriginalNames()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var pnpUtil = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "pnputil.exe");
        var psi = new ProcessStartInfo
        {
            FileName = File.Exists(pnpUtil) ? pnpUtil : "pnputil.exe",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            CreateNoWindow = true,
        };
        psi.ArgumentList.Add("/enum-drivers");

        using var proc = Process.Start(psi);
        if (proc is null)
        {
            return map;
        }

        var output = proc.StandardOutput.ReadToEnd();
        proc.WaitForExit(5000);

        string? currentOem = null;
        foreach (var rawLine in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var colonIdx = rawLine.IndexOf(':');
            if (colonIdx <= 0)
            {
                continue;
            }

            var value = rawLine[(colonIdx + 1)..].Trim();
            if (value.StartsWith("oem", StringComparison.OrdinalIgnoreCase)
                && value.EndsWith(".inf", StringComparison.OrdinalIgnoreCase))
            {
                currentOem = value;
            }
            else if (currentOem is not null && value.EndsWith(".inf", StringComparison.OrdinalIgnoreCase))
            {
                map[currentOem] = value;
                currentOem = null;
            }
        }

        return map;
    }

    private IReadOnlyList<string> QueryThirdPartyStorageInfNames()
    {
        var infs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT DeviceClass, InfName, DeviceName FROM Win32_PnPSignedDriver WHERE DeviceClass='SCSIAdapter' OR DeviceClass='HDC'");

            foreach (ManagementObject obj in searcher.Get())
            {
                var inf = (obj["InfName"] as string)?.Trim();
                if (!string.IsNullOrWhiteSpace(inf)
                    && inf.StartsWith("oem", StringComparison.OrdinalIgnoreCase)
                    && inf.EndsWith(".inf", StringComparison.OrdinalIgnoreCase))
                {
                    infs.Add(inf);
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to query Win32_PnPSignedDriver for storage drivers.");
        }

        return [.. infs];
    }

    private async Task<bool> ExportDriverWithPnpUtilAsync(
        string infName,
        string destinationFolder,
        CancellationToken cancellationToken)
    {
        try
        {
            var pnpUtil = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "pnputil.exe");
            var psi = new ProcessStartInfo
            {
                FileName = File.Exists(pnpUtil) ? pnpUtil : "pnputil.exe",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            psi.ArgumentList.Add("/export-driver");
            psi.ArgumentList.Add(infName);
            psi.ArgumentList.Add(destinationFolder);

            using var process = Process.Start(psi);
            if (process is null)
            {
                return false;
            }

            await process.WaitForExitAsync(cancellationToken);
            if (process.ExitCode == 0)
            {
                return true;
            }

            var err = await process.StandardError.ReadToEndAsync(cancellationToken);
            logger.LogWarning("pnputil /export-driver {Inf} exited with {Code}: {Err}", infName, process.ExitCode, err);
            return false;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to export driver {Inf}.", infName);
            return false;
        }
    }

    private static int CopyDirectoryContents(string sourceDir, string destDir)
    {
        var infCount = 0;
        foreach (var dir in Directory.GetDirectories(sourceDir, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(sourceDir, dir);
            Directory.CreateDirectory(Path.Combine(destDir, rel));
        }

        foreach (var file in Directory.GetFiles(sourceDir, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(sourceDir, file);
            var target = Path.Combine(destDir, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
            if (file.EndsWith(".inf", StringComparison.OrdinalIgnoreCase))
            {
                infCount++;
            }
        }

        return infCount;
    }
}
