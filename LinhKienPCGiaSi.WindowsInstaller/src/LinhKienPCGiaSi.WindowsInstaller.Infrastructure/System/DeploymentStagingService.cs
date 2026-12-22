using System.Diagnostics;
using System.Text;
using LinhKienPCGiaSi.WindowsInstaller.Core.Interfaces;
using LinhKienPCGiaSi.WindowsInstaller.Core.Models;
using Microsoft.Extensions.Logging;

namespace LinhKienPCGiaSi.WindowsInstaller.Infrastructure.WindowsSystem;

public sealed class DeploymentStagingService(
    IStorageDriverService driverService,
    IDeploymentPlanService planService,
    ILogger<DeploymentStagingService> logger) : IStagingService
{
    public async Task<StagingPreparationResult> PrepareAndVerifyDryRunAsync(
        DeploymentPlan plan,
        string stagingFolder,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentException.ThrowIfNullOrWhiteSpace(stagingFolder);

        Directory.CreateDirectory(stagingFolder);
        var driverFolder = Path.Combine(stagingFolder, plan.Drivers.RelativeDriverFolder);
        var engineFolder = Path.Combine(stagingFolder, "Engine");
        var planJsonPath = Path.Combine(stagingFolder, "deployment-plan.json");

        progress?.Report("Đang trích xuất driver ổ cứng từ Windows hiện hành & gom gói Intel VMD / AMD RAID...");
        var driverPackage = await driverService.CollectStorageDriversAsync(driverFolder, cancellationToken);

        var updatedPlan = plan with { Drivers = driverPackage };
        progress?.Report("Đang xuất kịch bản deployment-plan.json (kèm Disk GUID & Partition Offset)...");
        await planService.SavePlanAsync(updatedPlan, planJsonPath, cancellationToken);

        progress?.Report("Đang chuẩn bị WinPE Deployment Engine...");
        var copiedEngineExe = await CopyWinPeEngineAsync(engineFolder, cancellationToken);

        string dryRunOutput;
        int exitCode;

        if (copiedEngineExe is not null && File.Exists(copiedEngineExe))
        {
            progress?.Report("Đang chạy kiểm tra mô phỏng (Dry-Run) trên WinPE Deployment Engine...");
            (exitCode, dryRunOutput) = await RunDryRunAsync(copiedEngineExe, planJsonPath, cancellationToken);
        }
        else
        {
            exitCode = -1;
            dryRunOutput = "Không tìm thấy tệp thực thi LinhKienPCGiaSi.WinPE.Engine.exe. Hãy build project LinhKienPCGiaSi.WinPE.Engine trước.";
        }

        logger.LogInformation(
            "Staging Dry-Run finished (ExitCode={Code}, HostDrivers={Host}, BundledDrivers={Bundled}).",
            exitCode,
            driverPackage.ExportedHostInfCount,
            driverPackage.BundledInfCount);

        return new StagingPreparationResult(
            StagingFolder: stagingFolder,
            PlanJsonPath: planJsonPath,
            DriverFolder: driverFolder,
            EngineExePath: copiedEngineExe,
            ExportedHostDriverCount: driverPackage.ExportedHostInfCount,
            BundledDriverCount: driverPackage.BundledInfCount,
            DryRunOutput: dryRunOutput,
            DryRunExitCode: exitCode);
    }

    private static async Task<string?> CopyWinPeEngineAsync(string destinationFolder, CancellationToken cancellationToken)
    {
        var sourceExe = LocateEngineExecutable();
        if (sourceExe is null)
        {
            return null;
        }

        var sourceDir = Path.GetDirectoryName(sourceExe)!;
        await Task.Run(() =>
        {
            Directory.CreateDirectory(destinationFolder);
            foreach (var file in Directory.GetFiles(sourceDir, "*", SearchOption.TopDirectoryOnly))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var target = Path.Combine(destinationFolder, Path.GetFileName(file));
                File.Copy(file, target, overwrite: true);
            }
        }, cancellationToken);

        return Path.Combine(destinationFolder, Path.GetFileName(sourceExe));
    }

    private static string? LocateEngineExecutable()
    {
        var bundled = Path.Combine(AppContext.BaseDirectory, "WinPEEngine", "LinhKienPCGiaSi.WinPE.Engine.exe");
        if (File.Exists(bundled))
        {
            return bundled;
        }

        // Dev-tree fallback: walk up to find src\LinhKienPCGiaSi.WinPE.Engine\bin\...\LinhKienPCGiaSi.WinPE.Engine.exe
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 8 && dir is not null; i++, dir = dir.Parent)
        {
            var candidateDebug = Path.Combine(
                dir.FullName,
                "src",
                "LinhKienPCGiaSi.WinPE.Engine",
                "bin",
                "Debug",
                "net10.0-windows",
                "win-x64",
                "LinhKienPCGiaSi.WinPE.Engine.exe");
            if (File.Exists(candidateDebug))
            {
                return candidateDebug;
            }

            var candidateRelease = Path.Combine(
                dir.FullName,
                "src",
                "LinhKienPCGiaSi.WinPE.Engine",
                "bin",
                "Release",
                "net10.0-windows",
                "win-x64",
                "LinhKienPCGiaSi.WinPE.Engine.exe");
            if (File.Exists(candidateRelease))
            {
                return candidateRelease;
            }
        }

        return null;
    }

    private static async Task<(int ExitCode, string Output)> RunDryRunAsync(
        string engineExePath,
        string planJsonPath,
        CancellationToken cancellationToken)
    {
        var psi = new ProcessStartInfo
        {
            FileName = engineExePath,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        psi.ArgumentList.Add("--plan");
        psi.ArgumentList.Add(planJsonPath);

        using var proc = Process.Start(psi);
        if (proc is null)
        {
            return (-1, "Không thể khởi chạy WinPE.Engine.");
        }

        var stdoutTask = proc.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderrTask = proc.StandardError.ReadToEndAsync(cancellationToken);
        await proc.WaitForExitAsync(cancellationToken);

        var stdout = await stdoutTask;
        var stderr = await stderrTask;
        var combined = string.IsNullOrWhiteSpace(stderr)
            ? stdout
            : $"{stdout}\n[STDERR]\n{stderr}";

        return (proc.ExitCode, combined.Trim());
    }
}
