using System.Diagnostics;
using LinhKienPCGiaSi.WindowsInstaller.Core.Interfaces;
using Microsoft.Extensions.Logging;

namespace LinhKienPCGiaSi.WindowsInstaller.Infrastructure.WindowsSystem;

/// <summary>
/// Checks BitLocker / Windows Device Encryption state via manage-bde.exe and
/// automatically decrypts protected volumes prior to shrinking or WinPE deployment.
/// </summary>
public sealed class BitLockerService(ILogger<BitLockerService> logger) : IBitLockerService
{
    public async Task<bool> IsEncryptedOrProtectedAsync(string driveLetter, CancellationToken cancellationToken = default)
    {
        var drive = NormalizeDrive(driveLetter);
        if (drive is null)
        {
            return false;
        }

        var (exitCode, output) = await RunManageBdeAsync(["-status", drive], cancellationToken);
        if (exitCode != 0 && string.IsNullOrWhiteSpace(output))
        {
            return false;
        }

        var isProtected = output.Contains("Protection On", StringComparison.OrdinalIgnoreCase);
        var isEncrypted = output.Contains("Fully Encrypted", StringComparison.OrdinalIgnoreCase)
            || output.Contains("Used Space Only Encrypted", StringComparison.OrdinalIgnoreCase)
            || output.Contains("Encryption in Progress", StringComparison.OrdinalIgnoreCase)
            || output.Contains("Decryption in Progress", StringComparison.OrdinalIgnoreCase);

        return isProtected || isEncrypted;
    }

    public async Task DisableAndWaitAsync(
        string driveLetter,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var drive = NormalizeDrive(driveLetter);
        if (drive is null || !await IsEncryptedOrProtectedAsync(drive, cancellationToken))
        {
            return;
        }

        progress?.Report($"Phát hiện BitLocker đang bật trên ổ {drive} — đang chạy lệnh tắt & giải mã...");
        logger.LogInformation("Disabling BitLocker on drive {Drive}.", drive);

        var (offExit, offOut) = await RunManageBdeAsync(["-off", drive], cancellationToken);
        if (offExit != 0 && !offOut.Contains("already", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Không thể tắt BitLocker trên ổ {drive}: {offOut}".Trim());
        }

        // Poll until Fully Decrypted and Protection Off.
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (_, statusOut) = await RunManageBdeAsync(["-status", drive], cancellationToken);

            var decrypted = statusOut.Contains("Fully Decrypted", StringComparison.OrdinalIgnoreCase)
                && !statusOut.Contains("Protection On", StringComparison.OrdinalIgnoreCase);

            if (decrypted)
            {
                progress?.Report($"Đã tắt hoàn toàn BitLocker trên ổ {drive}.");
                logger.LogInformation("BitLocker disabled and fully decrypted on drive {Drive}.", drive);
                return;
            }

            var pctLine = statusOut
                .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault(l => l.Contains("Percentage Encrypted", StringComparison.OrdinalIgnoreCase))
                ?.Trim();

            progress?.Report(string.IsNullOrWhiteSpace(pctLine)
                ? $"Đang giải mã BitLocker trên ổ {drive}..."
                : $"Đang tắt BitLocker trên ổ {drive} ({pctLine})...");

            await Task.Delay(3000, cancellationToken);
        }
    }

    private static string? NormalizeDrive(string? driveLetter)
    {
        if (string.IsNullOrWhiteSpace(driveLetter))
        {
            return null;
        }

        var trimmed = driveLetter.Trim().TrimEnd('\\');
        return trimmed.Length >= 2 && trimmed[1] == ':'
            ? $"{char.ToUpperInvariant(trimmed[0])}:"
            : null;
    }

    private static async Task<(int ExitCode, string Output)> RunManageBdeAsync(
        IReadOnlyList<string> args,
        CancellationToken cancellationToken)
    {
        var exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "manage-bde.exe");
        if (!File.Exists(exe))
        {
            return (0, "Fully Decrypted");
        }

        var psi = new ProcessStartInfo
        {
            FileName = exe,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (var arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        using var proc = Process.Start(psi);
        if (proc is null)
        {
            return (-1, string.Empty);
        }

        var stdout = await proc.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderr = await proc.StandardError.ReadToEndAsync(cancellationToken);
        await proc.WaitForExitAsync(cancellationToken);
        return (proc.ExitCode, string.IsNullOrWhiteSpace(stderr) ? stdout : $"{stdout}\n{stderr}");
    }
}
