using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text;
using System.Text.Json;
using LinhKienPCGiaSi.WindowsInstaller.Core.Interfaces;
using LinhKienPCGiaSi.WindowsInstaller.Core.Models;
using Microsoft.Extensions.Logging;

namespace LinhKienPCGiaSi.WindowsInstaller.Infrastructure.Updates;

/// <summary>
/// Checks GitHub Releases (latest) and swaps the running single-file executable via a temporary updater script.
/// </summary>
public sealed class GitHubAppUpdateService : IAppUpdateService
{
    // Leave empty until the user sets their GitHub repo in Settings (e.g. "owner/Tools-LKPCGS"),
    // or set a default here later.
    private const string DefaultRepository = "htcomputercantho-afk/Tools-LKPCGS";

    private static readonly HttpClient Http = CreateHttpClient();
    private readonly string _settingsFilePath;
    private readonly ILogger<GitHubAppUpdateService> _logger;

    public GitHubAppUpdateService(ILogger<GitHubAppUpdateService> logger)
    {
        _logger = logger;
        var appDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LinhKienPCGiaSi.WindowsInstaller");
        Directory.CreateDirectory(appDataDir);
        _settingsFilePath = Path.Combine(appDataDir, "update-settings.json");
    }

    public string GetConfiguredRepository()
    {
        try
        {
            if (File.Exists(_settingsFilePath))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(_settingsFilePath));
                if (doc.RootElement.TryGetProperty("repository", out var prop))
                {
                    var val = NormalizeRepo(prop.GetString() ?? string.Empty);
                    if (!string.IsNullOrWhiteSpace(val))
                    {
                        return val;
                    }
                }
            }
        }
        catch
        {
            // Fall back to default.
        }

        return DefaultRepository;
    }

    public void SaveRepository(string repository)
    {
        var normalized = NormalizeRepo(repository);
        var json = JsonSerializer.Serialize(new { repository = normalized }, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(_settingsFilePath, json, Encoding.UTF8);
    }

    public async Task<AppUpdateInfo> CheckForUpdateAsync(
        string? repositoryOverride = null,
        CancellationToken cancellationToken = default)
    {
        var repo = NormalizeRepo(string.IsNullOrWhiteSpace(repositoryOverride)
            ? GetConfiguredRepository()
            : repositoryOverride);

        if (string.IsNullOrWhiteSpace(repo) || !repo.Contains('/'))
        {
            throw new InvalidOperationException("Chưa cấu hình GitHub Repository (dạng: ten-tai-khoan/ten-repo).");
        }

        var currentVersion = GetCurrentVersion();
        var currentStr = $"{currentVersion.Major}.{currentVersion.Minor}.{currentVersion.Build}";

        var apiUrl = $"https://api.github.com/repos/{repo}/releases/latest";
        using var response = await Http.GetAsync(apiUrl, cancellationToken);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            throw new InvalidOperationException($"Chưa có bản Release nào trên GitHub ({repo}) hoặc repo không tồn tại / đang để Private.");
        }

        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        var root = doc.RootElement;

        var tagName = root.TryGetProperty("tag_name", out var tagEl) ? tagEl.GetString() ?? "0.0.0" : "0.0.0";
        var latestVersion = ParseNormalizedVersion(tagName);
        var latestStr = $"{latestVersion.Major}.{latestVersion.Minor}.{latestVersion.Build}";
        var releaseNotes = root.TryGetProperty("body", out var bodyEl) ? bodyEl.GetString() ?? string.Empty : string.Empty;
        var htmlUrl = root.TryGetProperty("html_url", out var htmlEl) ? htmlEl.GetString() ?? string.Empty : string.Empty;
        DateTimeOffset? publishedAt = root.TryGetProperty("published_at", out var pubEl) &&
                                      DateTimeOffset.TryParse(pubEl.GetString(), out var dt)
            ? dt
            : null;

        var downloadUrl = string.Empty;
        long assetSize = 0;

        if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assetsEl.EnumerateArray())
            {
                var name = asset.TryGetProperty("name", out var nEl) ? nEl.GetString() ?? string.Empty : string.Empty;
                if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    downloadUrl = asset.TryGetProperty("browser_download_url", out var uEl) ? uEl.GetString() ?? string.Empty : string.Empty;
                    assetSize = asset.TryGetProperty("size", out var sEl) ? sEl.GetInt64() : 0;
                    if (name.Contains("Tools-LKPCGS", StringComparison.OrdinalIgnoreCase) ||
                        name.Contains("Tools LKPCGS", StringComparison.OrdinalIgnoreCase))
                    {
                        break;
                    }
                }
            }
        }

        var isNewer = latestVersion > currentVersion && !string.IsNullOrWhiteSpace(downloadUrl);
        return new AppUpdateInfo(
            currentStr,
            latestStr,
            isNewer,
            releaseNotes,
            downloadUrl,
            assetSize,
            publishedAt,
            htmlUrl);
    }

    public async Task DownloadAndApplyUpdateAsync(
        AppUpdateInfo update,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(update.DownloadUrl))
        {
            throw new InvalidOperationException("Bản phát hành không có tệp .exe để tải xuống.");
        }

        var currentExe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(currentExe) || !File.Exists(currentExe))
        {
            throw new InvalidOperationException("Không xác định được đường dẫn tệp đang chạy.");
        }

        var tempDir = Path.Combine(Path.GetTempPath(), $"LKPCGS_Update_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var downloadedExe = Path.Combine(tempDir, "Tools-LKPCGS.exe");

        using (var response = await Http.GetAsync(update.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken))
        {
            response.EnsureSuccessStatusCode();
            var totalBytes = response.Content.Headers.ContentLength ?? update.AssetSizeBytes;

            await using var contentStream = await response.Content.ReadAsStreamAsync(cancellationToken);
            await using var fileStream = new FileStream(downloadedExe, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);

            var buffer = new byte[81920];
            long totalRead = 0;
            int read;
            while ((read = await contentStream.ReadAsync(buffer, cancellationToken)) > 0)
            {
                await fileStream.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                totalRead += read;
                if (totalBytes > 0)
                {
                    progress?.Report(Math.Clamp((double)totalRead / totalBytes * 100d, 0d, 100d));
                }
            }
        }

        if (new FileInfo(downloadedExe).Length < 5 * 1024 * 1024)
        {
            throw new InvalidDataException("Tệp cập nhật tải về không hợp lệ (dung lượng quá nhỏ).");
        }

        var pid = Environment.ProcessId;
        var cmdPath = Path.Combine(tempDir, "apply-update.cmd");
        var cmdContent = $"""
@echo off
setlocal
:waitloop
tasklist /FI "PID eq {pid}" 2>NUL | find /I "{pid}" >NUL
if "%ERRORLEVEL%"=="0" (
    timeout /t 1 /nobreak >NUL
    goto waitloop
)
copy /Y "{downloadedExe}" "{currentExe}" >NUL
if errorlevel 1 (
    start "" "{downloadedExe}"
    exit /b 0
)
start "" "{currentExe}"
rmdir /s /q "{tempDir}" >NUL 2>&1
""";
        await File.WriteAllTextAsync(cmdPath, cmdContent, Encoding.ASCII, cancellationToken);

        _logger.LogInformation("Đang khởi chạy trình cập nhật lên phiên bản {Version}...", update.LatestVersion);

        Process.Start(new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/c \"{cmdPath}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
        });

        Environment.Exit(0);
    }

    private static Version GetCurrentVersion()
    {
        var v = Assembly.GetEntryAssembly()?.GetName().Version ?? typeof(GitHubAppUpdateService).Assembly.GetName().Version;
        return v is null ? new Version(0, 1, 0) : new Version(v.Major, v.Minor, v.Build);
    }

    private static Version ParseNormalizedVersion(string raw)
    {
        var cleaned = raw.Trim().TrimStart('v', 'V');
        var dashIdx = cleaned.IndexOf('-');
        if (dashIdx > 0)
        {
            cleaned = cleaned[..dashIdx];
        }

        return Version.TryParse(cleaned, out var parsed)
            ? new Version(parsed.Major, parsed.Minor, Math.Max(0, parsed.Build))
            : new Version(0, 0, 0);
    }

    private static string NormalizeRepo(string input)
    {
        var s = input.Trim();
        if (s.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase))
        {
            s = s["https://github.com/".Length..];
        }
        else if (s.StartsWith("http://github.com/", StringComparison.OrdinalIgnoreCase))
        {
            s = s["http://github.com/".Length..];
        }

        if (s.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
        {
            s = s[..^4];
        }

        return s.Trim('/');
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Tools-LKPCGS-Updater", "1.0"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }
}
