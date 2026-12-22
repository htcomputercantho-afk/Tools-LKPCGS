using System.Diagnostics;
using System.Text.RegularExpressions;
using LinhKienPCGiaSi.WindowsInstaller.Core.Interfaces;
using Microsoft.Extensions.Logging;

namespace LinhKienPCGiaSi.WindowsInstaller.Infrastructure.WindowsSystem;

/// <summary>
/// Configures Windows Boot Manager (BCD) one-time RAMDISK boot entries for WinPE handoff.
/// Never invoked during Dry-Run verification.
/// </summary>
public sealed partial class BcdBootService(ILogger<BcdBootService> logger) : IBcdBootService
{
    public async Task<Guid> ConfigureOneTimeWinPeBootAsync(
        string winPeWimPath,
        string description,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(winPeWimPath);
        if (!File.Exists(winPeWimPath))
        {
            throw new FileNotFoundException("Không tìm thấy tệp nền WinPE (.wim).", winPeWimPath);
        }

        var drive = Path.GetPathRoot(winPeWimPath)!.TrimEnd('\\');
        var relPath = "\\" + Path.GetRelativePath(drive + "\\", winPeWimPath).TrimStart('\\');
        var sdiPath = Path.Combine(Path.GetDirectoryName(winPeWimPath)!, "boot.sdi");
        var relSdi = File.Exists(sdiPath)
            ? "\\" + Path.GetRelativePath(drive + "\\", sdiPath).TrimStart('\\')
            : @"\boot\boot.sdi";

        // 1. Ensure {ramdiskoptions} exists
        await RunBcdEditAsync(["/create", "{ramdiskoptions}", "/d", "Ramdisk Options"], ignoreFailure: true, cancellationToken);
        await RunBcdEditAsync(["/set", "{ramdiskoptions}", "ramdisksdidevice", $"partition={drive}"], false, cancellationToken);
        await RunBcdEditAsync(["/set", "{ramdiskoptions}", "ramdisksdipath", relSdi], false, cancellationToken);

        // 2. Create WinPE osloader entry
        var createOut = await RunBcdEditAsync(["/create", "/d", description, "/application", "osloader"], false, cancellationToken);
        var match = GuidRegex().Match(createOut);
        if (!match.Success || !Guid.TryParse(match.Value, out var entryGuid))
        {
            throw new InvalidOperationException($"Không thể đọc GUID từ bcdedit /create: {createOut}");
        }

        var guidToken = $"{{{entryGuid:D}}}";
        var deviceValue = $"ramdisk=[{drive}]{relPath},{{ramdiskoptions}}";
        var currentBcd = await RunBcdEditAsync(["/enum", "{current}"], ignoreFailure: true, cancellationToken);
        var isUefi = currentBcd.Contains(".efi", StringComparison.OrdinalIgnoreCase);
        var winloadPath = isUefi ? @"\Windows\System32\boot\winload.efi" : @"\Windows\System32\winload.exe";

        await RunBcdEditAsync(["/set", guidToken, "device", deviceValue], false, cancellationToken);
        await RunBcdEditAsync(["/set", guidToken, "osdevice", deviceValue], false, cancellationToken);
        await RunBcdEditAsync(["/set", guidToken, "path", winloadPath], false, cancellationToken);
        await RunBcdEditAsync(["/set", guidToken, "systemroot", @"\Windows"], false, cancellationToken);
        await RunBcdEditAsync(["/set", guidToken, "detecthal", "yes"], false, cancellationToken);
        await RunBcdEditAsync(["/set", guidToken, "winpe", "yes"], false, cancellationToken);
        await RunBcdEditAsync(["/set", guidToken, "nx", "OptIn"], ignoreFailure: true, cancellationToken);
        await RunBcdEditAsync(["/bootsequence", guidToken], false, cancellationToken);

        logger.LogInformation("Configured one-time WinPE BCD entry {Guid} for {Wim}.", guidToken, winPeWimPath);
        return entryGuid;
    }

    public async Task RemoveBootEntryAsync(Guid entryGuid, CancellationToken cancellationToken = default)
    {
        var guidToken = $"{{{entryGuid:D}}}";
        await RunBcdEditAsync(["/delete", guidToken, "/f"], ignoreFailure: true, cancellationToken);
        logger.LogInformation("Removed temporary WinPE BCD entry {Guid}.", guidToken);
    }

    private static async Task<string> RunBcdEditAsync(
        IReadOnlyList<string> args,
        bool ignoreFailure,
        CancellationToken cancellationToken)
    {
        var bcdEdit = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "bcdedit.exe");
        var psi = new ProcessStartInfo
        {
            FileName = File.Exists(bcdEdit) ? bcdEdit : "bcdedit.exe",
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
            ?? throw new InvalidOperationException("Không khởi chạy được bcdedit.exe.");

        var stdout = await proc.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderr = await proc.StandardError.ReadToEndAsync(cancellationToken);
        await proc.WaitForExitAsync(cancellationToken);

        if (proc.ExitCode != 0 && !ignoreFailure)
        {
            throw new InvalidOperationException($"bcdedit thất bại ({proc.ExitCode}): {stderr} {stdout}".Trim());
        }

        return stdout;
    }

    [GeneratedRegex(@"\{[0-9a-fA-F\-]{36}\}")]
    private static partial Regex GuidRegex();
}
