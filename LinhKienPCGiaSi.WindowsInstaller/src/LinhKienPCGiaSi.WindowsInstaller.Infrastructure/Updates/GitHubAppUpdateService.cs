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
        var psPath = Path.Combine(tempDir, "apply-update.ps1");
        var safeDownloaded = downloadedExe.Replace("'", "''");
        var safeCurrent = currentExe.Replace("'", "''");
        var safeTempDir = tempDir.Replace("'", "''");
        var safeVersion = update.LatestVersion.Replace("'", "''");

        var psContent = $$"""
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

[System.Windows.Forms.Application]::EnableVisualStyles()

$form = New-Object System.Windows.Forms.Form
$form.FormBorderStyle = 'None'
$form.StartPosition = 'CenterScreen'
$form.Size = New-Object System.Drawing.Size(440, 170)
$form.BackColor = [System.Drawing.Color]::White
$form.TopMost = $true
$form.ShowInTaskbar = $true
$form.Text = 'Tools LKPCGS - Dang cap nhat'

$border = New-Object System.Windows.Forms.Panel
$border.Dock = 'Fill'
$border.Padding = New-Object System.Windows.Forms.Padding(20)
$border.BackColor = [System.Drawing.Color]::FromArgb(248, 250, 252)
$form.Controls.Add($border)

$accent = New-Object System.Windows.Forms.Panel
$accent.Dock = 'Top'
$accent.Height = 4
$accent.BackColor = [System.Drawing.Color]::FromArgb(37, 99, 235)
$form.Controls.Add($accent)

$title = New-Object System.Windows.Forms.Label
$title.Text = 'Tools LKPCGS • Đang cập nhật v{{safeVersion}}'
$title.Font = New-Object System.Drawing.Font('Segoe UI', 12, [System.Drawing.FontStyle]::Bold)
$title.ForeColor = [System.Drawing.Color]::FromArgb(15, 23, 42)
$title.Location = New-Object System.Drawing.Point(22, 22)
$title.Size = New-Object System.Drawing.Size(396, 28)
$border.Controls.Add($title)

$desc = New-Object System.Windows.Forms.Label
$desc.Text = "Đang hoàn tất thay thế tệp và tự khởi động lại phần mềm...`nVui lòng đợi trong giây lát."
$desc.Font = New-Object System.Drawing.Font('Segoe UI', 9.5)
$desc.ForeColor = [System.Drawing.Color]::FromArgb(71, 85, 105)
$desc.Location = New-Object System.Drawing.Point(22, 56)
$desc.Size = New-Object System.Drawing.Size(396, 42)
$border.Controls.Add($desc)

$bar = New-Object System.Windows.Forms.ProgressBar
$bar.Style = 'Marquee'
$bar.MarqueeAnimationSpeed = 25
$bar.Location = New-Object System.Drawing.Point(22, 112)
$bar.Size = New-Object System.Drawing.Size(396, 16)
$border.Controls.Add($bar)

$targetPid = {{pid}}
$downloaded = '{{safeDownloaded}}'
$current = '{{safeCurrent}}'
$tempRoot = '{{safeTempDir}}'
$stage = 0
$ticks = 0

$timer = New-Object System.Windows.Forms.Timer
$timer.Interval = 300
$timer.Add_Tick({
    $script:ticks++
    if ($script:stage -eq 0) {
        $p = Get-Process -Id $targetPid -ErrorAction SilentlyContinue
        if (-not $p -or $script:ticks -gt 30) {
            $script:stage = 1
            $launchedPath = $current
            $copied = $false
            for ($i = 0; $i -lt 6; $i++) {
                try {
                    Copy-Item -Path $downloaded -Destination $current -Force -ErrorAction Stop
                    $copied = $true
                    break
                } catch {
                    Start-Sleep -Milliseconds 350
                }
            }
            if (-not $copied) {
                $launchedPath = $downloaded
            }
            Start-Process -FilePath $launchedPath
            $desc.Text = "Đã cập nhật xong! Đang mở lại Tools LKPCGS v{{safeVersion}}..."
            $script:ticks = 0
        }
    } elseif ($script:stage -eq 1) {
        if ($script:ticks -ge 8) {
            $timer.Stop()
            $form.Close()
            if (Test-Path $tempRoot) {
                Start-Process -FilePath 'cmd.exe' -ArgumentList "/c timeout /t 2 /nobreak >nul & rmdir /s /q `"$tempRoot`"" -WindowStyle Hidden
            }
        }
    }
})

$form.Add_Shown({ $timer.Start() })
[void][System.Windows.Forms.Application]::Run($form)
""";

        await File.WriteAllTextAsync(psPath, psContent, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), cancellationToken);

        _logger.LogInformation("Đang khởi chạy trình cập nhật lên phiên bản {Version}...", update.LatestVersion);

        Process.Start(new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -STA -WindowStyle Hidden -File \"{psPath}\"",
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
