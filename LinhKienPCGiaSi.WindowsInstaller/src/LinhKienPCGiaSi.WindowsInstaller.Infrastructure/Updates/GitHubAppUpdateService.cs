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
            var runningExe = Path.GetFileNameWithoutExtension(Environment.ProcessPath) ?? "Tools-LKPCGS";
            var wantPeAsset = runningExe.Contains("-PE", StringComparison.OrdinalIgnoreCase);

            foreach (var asset in assetsEl.EnumerateArray())
            {
                var name = asset.TryGetProperty("name", out var nEl) ? nEl.GetString() ?? string.Empty : string.Empty;
                if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var isPeAsset = name.Contains("-PE", StringComparison.OrdinalIgnoreCase);
                if (wantPeAsset != isPeAsset)
                {
                    continue;
                }

                downloadUrl = asset.TryGetProperty("browser_download_url", out var uEl) ? uEl.GetString() ?? string.Empty : string.Empty;
                assetSize = asset.TryGetProperty("size", out var sEl) ? sEl.GetInt64() : 0;
                if (name.Contains("Tools-LKPCGS", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains("Tools LKPCGS", StringComparison.OrdinalIgnoreCase))
                {
                    break;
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
        IProgress<AppUpdateDownloadProgress>? progress = null,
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

        try
        {
            await DownloadWithResumeAsync(update.DownloadUrl, downloadedExe, update.AssetSizeBytes, progress, cancellationToken)
                .ConfigureAwait(false);
        }
        catch
        {
            try
            {
                Directory.Delete(tempDir, recursive: true);
            }
            catch
            {
                // Ignore cleanup failure.
            }

            throw;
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

        if (!Storage.IsoMountHelper.IsPowerShellAvailable())
        {
            var batPath = Path.Combine(tempDir, "apply-update.cmd");
            var batContent = $$"""
@echo off
title Tools LKPCGS - Dang cap nhat {{update.LatestVersion}}
set /a tries=0
:waitloop
set /a tries+=1
if %tries% GTR 40 goto fail
ping -n 2 127.0.0.1 >nul
copy /Y "{{downloadedExe}}" "{{currentExe}}" >nul 2>&1
if errorlevel 1 goto waitloop
start "" "{{currentExe}}"
ping -n 3 127.0.0.1 >nul
rmdir /s /q "{{tempDir}}" >nul 2>&1
:fail
""";
            await File.WriteAllTextAsync(batPath, batContent, Encoding.ASCII, cancellationToken);
            _logger.LogInformation("Đang khởi chạy trình cập nhật (WinPE cmd) lên phiên bản {Version}...", update.LatestVersion);
            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c \"{batPath}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            Environment.Exit(0);
            return;
        }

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

    private static async Task DownloadWithResumeAsync(
        string url,
        string destinationPath,
        long knownSizeBytes,
        IProgress<AppUpdateDownloadProgress>? progress,
        CancellationToken cancellationToken)
    {
        const int readTimeoutMs = 15_000;
        const int maxRetriesPerSegment = 6;
        const int segmentCount = 4;

        // Probe final redirected URL, content length & Range support.
        string effectiveUrl = url;
        long totalBytes = knownSizeBytes;
        bool supportsRanges = false;

        try
        {
            using var probeReq = new HttpRequestMessage(HttpMethod.Get, url);
            probeReq.Headers.Range = new RangeHeaderValue(0, 0);
            using var probeCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            probeCts.CancelAfter(15_000);
            using var probeResp = await Http.SendAsync(probeReq, HttpCompletionOption.ResponseHeadersRead, probeCts.Token)
                .ConfigureAwait(false);

            if (probeResp.RequestMessage?.RequestUri is { } finalUri)
            {
                effectiveUrl = finalUri.AbsoluteUri;
            }

            if (probeResp.StatusCode == System.Net.HttpStatusCode.PartialContent &&
                probeResp.Content.Headers.ContentRange?.Length is long crLen && crLen > 0)
            {
                totalBytes = crLen;
                supportsRanges = true;
            }
            else if (probeResp.Content.Headers.ContentLength is long cl && cl > 0)
            {
                totalBytes = cl;
                supportsRanges = probeResp.Headers.AcceptRanges.Contains("bytes");
            }
        }
        catch when (!cancellationToken.IsCancellationRequested)
        {
            // Fall back to knownSizeBytes and single resumable stream.
        }

        var sw = Stopwatch.StartNew();
        long downloadedTotal = 0;
        long lastReportTick = 0;

        void ReportProgress(string? hint = null, bool force = false)
        {
            if (progress is null)
            {
                return;
            }

            var nowTick = sw.ElapsedMilliseconds;
            if (!force && nowTick - Interlocked.Read(ref lastReportTick) < 200)
            {
                return;
            }

            Interlocked.Exchange(ref lastReportTick, nowTick);
            var bytes = Interlocked.Read(ref downloadedTotal);
            var elapsedSec = Math.Max(0.2, sw.Elapsed.TotalSeconds);
            var speed = bytes / elapsedSec;
            var pct = totalBytes > 0 ? Math.Clamp((double)bytes / totalBytes * 100d, 0d, 100d) : 0d;
            progress.Report(new AppUpdateDownloadProgress(pct, bytes, totalBytes, speed, hint));
        }

        if (supportsRanges && totalBytes >= 8 * 1024 * 1024)
        {
            using var handle = File.OpenHandle(
                destinationPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                FileOptions.Asynchronous,
                preallocationSize: totalBytes);

            var chunkSize = totalBytes / segmentCount;
            var tasks = new Task[segmentCount];

            for (var seg = 0; seg < segmentCount; seg++)
            {
                var segStart = seg * chunkSize;
                var segEnd = seg == segmentCount - 1 ? totalBytes - 1 : ((seg + 1) * chunkSize) - 1;
                tasks[seg] = DownloadSegmentAsync(
                    effectiveUrl,
                    handle,
                    segStart,
                    segEnd,
                    readTimeoutMs,
                    maxRetriesPerSegment,
                    bytesAdded =>
                    {
                        Interlocked.Add(ref downloadedTotal, bytesAdded);
                        ReportProgress();
                    },
                    hint => ReportProgress(hint, force: true),
                    cancellationToken);
            }

            await Task.WhenAll(tasks).ConfigureAwait(false);
            ReportProgress("Tải hoàn tất! Đang chuẩn bị khởi động lại...", force: true);
            return;
        }

        // Fallback: single-stream with automatic Range resume on stall.
        await using var fs = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None, 262_144, useAsync: true);
        var buffer = new byte[262_144];
        var attempt = 0;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, effectiveUrl);
                if (downloadedTotal > 0)
                {
                    req.Headers.Range = new RangeHeaderValue(downloadedTotal, null);
                }

                using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                connectCts.CancelAfter(20_000);
                using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, connectCts.Token)
                    .ConfigureAwait(false);
                resp.EnsureSuccessStatusCode();

                if (downloadedTotal > 0 && resp.StatusCode != System.Net.HttpStatusCode.PartialContent)
                {
                    // Server ignored Range header; restart from 0.
                    fs.SetLength(0);
                    fs.Position = 0;
                    downloadedTotal = 0;
                }

                if (totalBytes <= 0 && resp.Content.Headers.ContentLength is long cl && cl > 0)
                {
                    totalBytes = downloadedTotal + cl;
                }

                await using var stream = await resp.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                while (true)
                {
                    using var readCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    readCts.CancelAfter(readTimeoutMs);
                    var read = await stream.ReadAsync(buffer, readCts.Token).ConfigureAwait(false);
                    if (read == 0)
                    {
                        break;
                    }

                    await fs.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    Interlocked.Add(ref downloadedTotal, read);
                    attempt = 0;
                    ReportProgress();
                }

                if (totalBytes <= 0 || downloadedTotal >= totalBytes)
                {
                    ReportProgress("Tải hoàn tất! Đang chuẩn bị khởi động lại...", force: true);
                    return;
                }

                throw new IOException("Kết nối bị ngắt sớm trước khi tải xong tệp.");
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested && attempt < maxRetriesPerSegment)
            {
                attempt++;
                ReportProgress($"Mạng chậm/tạm dừng, đang tự kết nối lại (lần {attempt}/{maxRetriesPerSegment})...", force: true);
                await Task.Delay(1000 * attempt, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static async Task DownloadSegmentAsync(
        string url,
        Microsoft.Win32.SafeHandles.SafeFileHandle fileHandle,
        long start,
        long end,
        int readTimeoutMs,
        int maxRetries,
        Action<int> onBytesRead,
        Action<string> onRetryHint,
        CancellationToken cancellationToken)
    {
        var currentOffset = start;
        var buffer = new byte[131_072];
        var attempt = 0;

        while (currentOffset <= end)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.Range = new RangeHeaderValue(currentOffset, end);

                using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                connectCts.CancelAfter(20_000);
                using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, connectCts.Token)
                    .ConfigureAwait(false);
                resp.EnsureSuccessStatusCode();

                await using var stream = await resp.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                while (currentOffset <= end)
                {
                    using var readCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    readCts.CancelAfter(readTimeoutMs);
                    var read = await stream.ReadAsync(buffer, readCts.Token).ConfigureAwait(false);
                    if (read == 0)
                    {
                        break;
                    }

                    var toWrite = (int)Math.Min(read, end - currentOffset + 1);
                    await RandomAccess.WriteAsync(fileHandle, buffer.AsMemory(0, toWrite), currentOffset, cancellationToken)
                        .ConfigureAwait(false);
                    currentOffset += toWrite;
                    attempt = 0;
                    onBytesRead(toWrite);
                }

                if (currentOffset <= end)
                {
                    throw new IOException("Luồng tải bị ngắt trước khi hoàn tất phân đoạn.");
                }
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested && attempt < maxRetries)
            {
                attempt++;
                onRetryHint($"Kết nối tạm chậm, đang tự động nối lại luồng tải ({attempt}/{maxRetries})...");
                await Task.Delay(800 * attempt, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static HttpClient CreateHttpClient()
    {
        var handler = new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            ConnectTimeout = TimeSpan.FromSeconds(15),
            AutomaticDecompression = System.Net.DecompressionMethods.None,
            MaxConnectionsPerServer = 8,
        };
        var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Tools-LKPCGS-Updater", "1.0"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }
}
