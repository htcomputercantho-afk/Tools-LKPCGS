using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using LinhKienPCGiaSi.WindowsInstaller.Core.Interfaces;
using LinhKienPCGiaSi.WindowsInstaller.Core.Models;

namespace LinhKienPCGiaSi.WindowsInstaller.Infrastructure.Storage;

/// <summary>
/// Read-only inspection of Windows installation images (.wim, .esd, .iso).
/// Uses read-only DISM /Get-WimInfo; performs zero disk or OS modifications.
/// </summary>
public sealed partial class WindowsImageService : IWindowsImageService
{
    public async Task<IReadOnlyList<WindowsImageEdition>> GetEditionsAsync(string imagePath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(imagePath);
        if (!File.Exists(imagePath))
        {
            throw new FileNotFoundException("Không tìm thấy tệp ảnh cài đặt Windows.", imagePath);
        }

        var ext = Path.GetExtension(imagePath).ToLowerInvariant();
        if (ext is ".wim" or ".esd")
        {
            return await InspectWimFileAsync(imagePath, cancellationToken);
        }

        if (ext == ".iso")
        {
            return await InspectIsoFileAsync(imagePath, cancellationToken);
        }

        throw new NotSupportedException($"Định dạng '{ext}' chưa được hỗ trợ. Vui lòng chọn tệp .iso, .wim hoặc .esd.");
    }

    public async Task<string> ComputeSha256Async(string filePath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException("Không tìm thấy tệp để tính mã SHA-256.", filePath);
        }

        await using var stream = new FileStream(
            filePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 1024 * 1024,
            useAsync: true);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken);
        return Convert.ToHexString(hash);
    }

    private static async Task<IReadOnlyList<WindowsImageEdition>> InspectIsoFileAsync(string isoPath, CancellationToken cancellationToken)
    {
        string? mountedLetter = null;
        try
        {
            var escaped = isoPath.Replace("'", "''", StringComparison.Ordinal);
            var mountOutput = await RunProcessAsync(
                "powershell.exe",
                $"-NoProfile -Command \"$img = Mount-DiskImage -ImagePath '{escaped}' -PassThru; ($img | Get-Volume).DriveLetter\"",
                cancellationToken);

            mountedLetter = mountOutput.Trim().Split('\n', StringSplitOptions.RemoveEmptyEntries).LastOrDefault()?.Trim();
            if (string.IsNullOrEmpty(mountedLetter) || mountedLetter.Length != 1 || !char.IsLetter(mountedLetter[0]))
            {
                return [];
            }

            var sourcesDir = Path.Combine($"{mountedLetter}:\\", "sources");
            var wimPath = Path.Combine(sourcesDir, "install.wim");
            if (!File.Exists(wimPath))
            {
                wimPath = Path.Combine(sourcesDir, "install.esd");
            }

            if (!File.Exists(wimPath))
            {
                return [];
            }

            return await InspectWimFileAsync(wimPath, cancellationToken);
        }
        finally
        {
            if (!string.IsNullOrEmpty(mountedLetter))
            {
                var escaped = isoPath.Replace("'", "''", StringComparison.Ordinal);
                _ = await RunProcessAsync(
                    "powershell.exe",
                    $"-NoProfile -Command \"Dismount-DiskImage -ImagePath '{escaped}' -ErrorAction SilentlyContinue\"",
                    CancellationToken.None);
            }
        }
    }

    private static async Task<IReadOnlyList<WindowsImageEdition>> InspectWimFileAsync(string wimPath, CancellationToken cancellationToken)
    {
        var output = await RunProcessAsync(
            "dism.exe",
            $"/English /Get-WimInfo /WimFile:\"{wimPath}\"",
            cancellationToken);

        var editions = ParseDismWimInfo(output);
        if (editions.Count == 0)
        {
            return editions;
        }

        // Query detailed metadata (Architecture, Version, Languages) from the first edition in the same pass.
        var detailOutput = await RunProcessAsync(
            "dism.exe",
            $"/English /Get-WimInfo /WimFile:\"{wimPath}\" /Index:{editions[0].Index}",
            cancellationToken);
        var (arch, version, languages) = ParseDismEditionDetails(detailOutput);

        return editions
            .Select(e => e with { Architecture = arch, Version = version, Languages = languages })
            .ToList();
    }

    public static (string Architecture, string Version, string Languages) ParseDismEditionDetails(string output)
    {
        var arch = string.Empty;
        var version = string.Empty;
        var languages = new List<string>();
        var inLanguages = false;

        foreach (var rawLine in output.Split('\n'))
        {
            var line = rawLine.Trim();
            if (string.IsNullOrEmpty(line))
            {
                inLanguages = false;
                continue;
            }

            if (line.StartsWith("Architecture :", StringComparison.OrdinalIgnoreCase))
            {
                inLanguages = false;
                arch = line["Architecture :".Length..].Trim();
            }
            else if (line.StartsWith("Version :", StringComparison.OrdinalIgnoreCase))
            {
                inLanguages = false;
                version = line["Version :".Length..].Trim();
            }
            else if (line.StartsWith("Languages :", StringComparison.OrdinalIgnoreCase))
            {
                inLanguages = true;
                var inlineLang = line["Languages :".Length..].Trim();
                if (!string.IsNullOrEmpty(inlineLang))
                {
                    languages.Add(inlineLang.Replace("(Default)", string.Empty, StringComparison.OrdinalIgnoreCase).Trim());
                }
            }
            else if (inLanguages)
            {
                if (line.Contains(':'))
                {
                    inLanguages = false;
                }
                else
                {
                    languages.Add(line.Replace("(Default)", string.Empty, StringComparison.OrdinalIgnoreCase).Trim());
                }
            }
        }

        return (arch, version, string.Join(", ", languages.Where(l => !string.IsNullOrWhiteSpace(l)).Distinct()));
    }

    public static IReadOnlyList<WindowsImageEdition> ParseDismWimInfo(string output)
    {
        var editions = new List<WindowsImageEdition>();
        int? currentIndex = null;
        string? name = null;
        string? desc = null;
        long size = 0;

        void Flush()
        {
            if (currentIndex.HasValue && !string.IsNullOrWhiteSpace(name))
            {
                editions.Add(new WindowsImageEdition(currentIndex.Value, name, desc ?? name, size));
            }

            currentIndex = null;
            name = null;
            desc = null;
            size = 0;
        }

        foreach (var rawLine in output.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.StartsWith("Index :", StringComparison.OrdinalIgnoreCase))
            {
                Flush();
                if (int.TryParse(line["Index :".Length..].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var idx))
                {
                    currentIndex = idx;
                }
            }
            else if (line.StartsWith("Name :", StringComparison.OrdinalIgnoreCase))
            {
                name = line["Name :".Length..].Trim();
            }
            else if (line.StartsWith("Description :", StringComparison.OrdinalIgnoreCase))
            {
                desc = line["Description :".Length..].Trim();
            }
            else if (line.StartsWith("Size :", StringComparison.OrdinalIgnoreCase))
            {
                var digits = DigitsRegex().Replace(line["Size :".Length..], string.Empty);
                if (long.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out var bytes))
                {
                    size = bytes;
                }
            }
        }

        Flush();
        return editions;
    }

    private static async Task<string> RunProcessAsync(string fileName, string arguments, CancellationToken cancellationToken)
    {
        using var proc = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            },
        };

        proc.Start();
        var stdoutTask = proc.StandardOutput.ReadToEndAsync(cancellationToken);
        await proc.WaitForExitAsync(cancellationToken);
        return await stdoutTask;
    }

    [GeneratedRegex("[^0-9]")]
    private static partial Regex DigitsRegex();
}
