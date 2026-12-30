using System.Diagnostics;
using System.Text.RegularExpressions;

namespace LinhKienPCGiaSi.WindowsInstaller.Infrastructure.Storage;

/// <summary>
/// Mounts ISO files or extracts <c>sources\install.wim</c>/<c>install.esd</c> without requiring PowerShell.
/// Supports PowerShell <c>Mount-DiskImage</c>, <c>imdisk.exe</c> (standard in WinPE such as Anhdv Boot), and <c>7z.exe</c> fallback.
/// </summary>
public static partial class IsoMountHelper
{
    public sealed class IsoMountSession : IAsyncDisposable
    {
        private readonly Func<Task> _cleanupAsync;
        private int _disposed;

        internal IsoMountSession(string installImagePath, string? mountedDriveLetter, Func<Task> cleanupAsync)
        {
            InstallImagePath = installImagePath;
            MountedDriveLetter = mountedDriveLetter;
            _cleanupAsync = cleanupAsync;
        }

        public string InstallImagePath { get; }

        public string? MountedDriveLetter { get; }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                try
                {
                    await _cleanupAsync();
                }
                catch
                {
                    // Best-effort cleanup.
                }
            }
        }
    }

    public static bool IsPowerShellAvailable() => FindExecutable("powershell.exe",
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe")) is not null;

    public static async Task<IsoMountSession> MountOrExtractInstallImageAsync(string isoPath, CancellationToken cancellationToken)
    {
        if (!File.Exists(isoPath))
        {
            throw new FileNotFoundException("Không tìm thấy tệp ISO.", isoPath);
        }

        // 1. Try native PowerShell Mount-DiskImage when powershell.exe exists (standard Windows).
        var psPath = FindExecutable("powershell.exe",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe"));
        if (psPath is not null)
        {
            var psSession = await TryMountWithPowerShellAsync(psPath, isoPath, cancellationToken);
            if (psSession is not null)
            {
                return psSession;
            }
        }

        // 2. Try ImDisk (standard in Anhdv Boot & most WinPE builds, no PowerShell needed).
        var imDiskPath = FindImDiskExecutable();
        if (imDiskPath is not null)
        {
            var imDiskSession = await TryMountWithImDiskAsync(imDiskPath, isoPath, cancellationToken);
            if (imDiskSession is not null)
            {
                return imDiskSession;
            }
        }

        // 3. Fallback: extract sources\install.wim or sources\install.esd with 7z.exe.
        var sevenZipPath = Find7ZipExecutable();
        if (sevenZipPath is not null)
        {
            var sevenZipSession = await TryExtractWith7ZipAsync(sevenZipPath, isoPath, cancellationToken);
            if (sevenZipSession is not null)
            {
                return sevenZipSession;
            }
        }

        throw new InvalidOperationException(
            "Không thể đọc tệp ISO trong môi trường hiện tại (thiếu PowerShell Mount-DiskImage, ImDisk và 7-Zip hoặc ISO không chứa sources\\install.wim/install.esd). " +
            "Hãy mount ISO thủ công rồi chọn trực tiếp tệp install.wim / install.esd.");
    }

    private static async Task<IsoMountSession?> TryMountWithPowerShellAsync(string psPath, string isoPath, CancellationToken cancellationToken)
    {
        string? mountedLetter = null;
        try
        {
            var escaped = isoPath.Replace("'", "''", StringComparison.Ordinal);
            var (exitCode, output) = await RunProcessAsync(
                psPath,
                $"-NoProfile -Command \"$img = Mount-DiskImage -ImagePath '{escaped}' -PassThru; ($img | Get-Volume).DriveLetter\"",
                cancellationToken);

            if (exitCode != 0)
            {
                return null;
            }

            mountedLetter = output.Trim().Split('\n', StringSplitOptions.RemoveEmptyEntries).LastOrDefault()?.Trim();
            if (string.IsNullOrEmpty(mountedLetter) || mountedLetter.Length != 1 || !char.IsLetter(mountedLetter[0]))
            {
                return null;
            }

            var wimPath = FindInstallImageOnDrive(mountedLetter);
            if (wimPath is null)
            {
                await DismountPowerShellAsync(psPath, isoPath);
                return null;
            }

            var letterCopy = mountedLetter;
            return new IsoMountSession(wimPath, letterCopy, () => DismountPowerShellAsync(psPath, isoPath));
        }
        catch
        {
            if (!string.IsNullOrEmpty(mountedLetter))
            {
                await DismountPowerShellAsync(psPath, isoPath);
            }
            return null;
        }
    }

    private static async Task DismountPowerShellAsync(string psPath, string isoPath)
    {
        var escaped = isoPath.Replace("'", "''", StringComparison.Ordinal);
        await RunProcessAsync(
            psPath,
            $"-NoProfile -Command \"Dismount-DiskImage -ImagePath '{escaped}' -ErrorAction SilentlyContinue\"",
            CancellationToken.None);
    }

    private static async Task<IsoMountSession?> TryMountWithImDiskAsync(string imDiskPath, string isoPath, CancellationToken cancellationToken)
    {
        string? mountedLetter = null;
        try
        {
            var beforeDrives = DriveInfo.GetDrives()
                .Select(d => char.ToUpperInvariant(d.Name[0]))
                .ToHashSet();

            var (exitCode, output) = await RunProcessAsync(
                imDiskPath,
                $"-a -t file -f \"{isoPath}\" -o ro,cd -m #:",
                cancellationToken);

            if (exitCode != 0)
            {
                return null;
            }

            var match = ImDiskDeviceRegex().Match(output);
            if (match.Success)
            {
                mountedLetter = match.Groups[1].Value.ToUpperInvariant();
            }

            // Also verify/fallback via DriveInfo diff (give WinPE up to 1.5s to register the new volume).
            for (var attempt = 0; attempt < 8; attempt++)
            {
                if (!string.IsNullOrEmpty(mountedLetter) && Directory.Exists($"{mountedLetter}:\\"))
                {
                    break;
                }

                var added = DriveInfo.GetDrives()
                    .Select(d => char.ToUpperInvariant(d.Name[0]))
                    .FirstOrDefault(ch => !beforeDrives.Contains(ch));
                if (added != '\0')
                {
                    mountedLetter = added.ToString();
                    break;
                }

                await Task.Delay(200, cancellationToken);
            }

            if (string.IsNullOrEmpty(mountedLetter))
            {
                return null;
            }

            var wimPath = FindInstallImageOnDrive(mountedLetter);
            if (wimPath is null)
            {
                await DismountImDiskAsync(imDiskPath, mountedLetter);
                return null;
            }

            var letterCopy = mountedLetter;
            return new IsoMountSession(wimPath, letterCopy, () => DismountImDiskAsync(imDiskPath, letterCopy));
        }
        catch
        {
            if (!string.IsNullOrEmpty(mountedLetter))
            {
                await DismountImDiskAsync(imDiskPath, mountedLetter);
            }
            return null;
        }
    }

    private static async Task DismountImDiskAsync(string imDiskPath, string driveLetter)
    {
        var (code, _) = await RunProcessAsync(imDiskPath, $"-d -m {driveLetter}:", CancellationToken.None);
        if (code != 0)
        {
            await RunProcessAsync(imDiskPath, $"-D -m {driveLetter}:", CancellationToken.None);
        }
    }

    private static async Task<IsoMountSession?> TryExtractWith7ZipAsync(string sevenZipPath, string isoPath, CancellationToken cancellationToken)
    {
        var tempRoot = PickTempExtractDirectory();
        if (tempRoot is null)
        {
            return null;
        }

        try
        {
            Directory.CreateDirectory(tempRoot);
            var (exitCode, _) = await RunProcessAsync(
                sevenZipPath,
                $"x \"{isoPath}\" -o\"{tempRoot}\" sources\\install.wim sources\\install.esd -y",
                cancellationToken);

            var wim = Path.Combine(tempRoot, "sources", "install.wim");
            var esd = Path.Combine(tempRoot, "sources", "install.esd");
            var found = File.Exists(wim) ? wim : File.Exists(esd) ? esd : null;

            if (found is null || (exitCode != 0 && !File.Exists(found)))
            {
                TryDeleteDirectory(tempRoot);
                return null;
            }

            return new IsoMountSession(found, null, () =>
            {
                TryDeleteDirectory(tempRoot);
                return Task.CompletedTask;
            });
        }
        catch
        {
            TryDeleteDirectory(tempRoot);
            return null;
        }
    }

    private static string? FindInstallImageOnDrive(string driveLetter)
    {
        var sourcesDir = Path.Combine($"{driveLetter}:\\", "sources");
        var wimPath = Path.Combine(sourcesDir, "install.wim");
        if (File.Exists(wimPath))
        {
            return wimPath;
        }

        var esdPath = Path.Combine(sourcesDir, "install.esd");
        return File.Exists(esdPath) ? esdPath : null;
    }

    private static string? PickTempExtractDirectory()
    {
        try
        {
            var candidates = DriveInfo.GetDrives()
                .Where(d => d.IsReady && (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable))
                .OrderBy(d => string.Equals(d.Name, "X:\\", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                .ThenByDescending(d => d.AvailableFreeSpace)
                .ToList();

            var best = candidates.FirstOrDefault(d => d.AvailableFreeSpace >= 512L * 1024 * 1024);
            if (best is not null)
            {
                return Path.Combine(best.RootDirectory.FullName, "_LKPCGS_ISO_TMP_" + Guid.NewGuid().ToString("N")[..8]);
            }
        }
        catch
        {
            // Fallback to Path.GetTempPath below.
        }

        return Path.Combine(Path.GetTempPath(), "_LKPCGS_ISO_TMP_" + Guid.NewGuid().ToString("N")[..8]);
    }

    private static string? FindImDiskExecutable()
    {
        var sys32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
        return FindExecutable("imdisk.exe",
            Path.Combine(sys32, "imdisk.exe"),
            @"X:\Windows\System32\imdisk.exe");
    }

    private static string? Find7ZipExecutable()
    {
        var extra = new List<string>
        {
            @"X:\Program Files\7-Zip\7z.exe",
            @"X:\Program Files (x86)\7-Zip\7z.exe",
            @"C:\Program Files\7-Zip\7z.exe",
            @"C:\Program Files (x86)\7-Zip\7z.exe",
        };

        try
        {
            foreach (var d in DriveInfo.GetDrives().Where(d => d.IsReady))
            {
                var root = d.RootDirectory.FullName;
                extra.Add(Path.Combine(root, "MyTools", "7z.exe"));
                extra.Add(Path.Combine(root, "Apps", "7z", "7z.exe"));
                extra.Add(Path.Combine(root, "Apps", "7-Zip", "7z.exe"));
                extra.Add(Path.Combine(root, "Tools", "7z.exe"));
            }
        }
        catch
        {
            // Ignore drive enumeration issues.
        }

        return FindExecutable("7z.exe", extra.ToArray());
    }

    private static string? FindExecutable(string exeName, params string[] extraCandidates)
    {
        foreach (var candidate in extraCandidates)
        {
            if (!string.IsNullOrWhiteSpace(candidate) && File.Exists(candidate))
            {
                return candidate;
            }
        }

        var appLocal = Path.Combine(AppContext.BaseDirectory, exeName);
        if (File.Exists(appLocal))
        {
            return appLocal;
        }

        var cwdLocal = Path.Combine(Directory.GetCurrentDirectory(), exeName);
        if (File.Exists(cwdLocal))
        {
            return cwdLocal;
        }

        var pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrWhiteSpace(pathEnv))
        {
            foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    var full = Path.Combine(dir.Trim(), exeName);
                    if (File.Exists(full))
                    {
                        return full;
                    }
                }
                catch
                {
                    // Ignore invalid PATH segments.
                }
            }
        }

        return null;
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
            // Ignore cleanup failure.
        }
    }

    private static async Task<(int ExitCode, string StdOut)> RunProcessAsync(string fileName, string arguments, CancellationToken cancellationToken)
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
        return (proc.ExitCode, await stdoutTask);
    }

    [GeneratedRegex(@"Created device \d+:\s*([A-Za-z]):", RegexOptions.IgnoreCase)]
    private static partial Regex ImDiskDeviceRegex();
}
