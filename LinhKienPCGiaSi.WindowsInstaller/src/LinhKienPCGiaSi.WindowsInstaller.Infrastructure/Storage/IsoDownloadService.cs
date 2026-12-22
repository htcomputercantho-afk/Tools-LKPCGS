using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using LinhKienPCGiaSi.WindowsInstaller.Core.Interfaces;
using LinhKienPCGiaSi.WindowsInstaller.Core.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Win32.SafeHandles;

namespace LinhKienPCGiaSi.WindowsInstaller.Infrastructure.Storage;

/// <summary>
/// High-speed streaming ISO downloader supporting 8-way parallel HTTP Range segments (IDM-style)
/// with automatic single-stream fallback, atomic .part completion, and clean cancellation.
/// </summary>
public sealed class IsoDownloadService(ILogger<IsoDownloadService> logger) : IIsoDownloadService
{
    private const int ParallelConnections = 8;
    private const long MinMultiSegmentBytes = 16L * 1024 * 1024; // 16 MB
    private const int StreamBufferSize = 262_144; // 256 KB
    private static readonly HttpClient SharedHttpClient = CreateClient();

    public async Task<string> DownloadAsync(
        Uri sourceUri,
        string destinationFolder,
        string? suggestedFileName = null,
        IProgress<IsoDownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sourceUri);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationFolder);

        if (sourceUri.Scheme is not ("http" or "https"))
        {
            throw new ArgumentException("Chỉ hỗ trợ đường dẫn tải HTTP hoặc HTTPS.", nameof(sourceUri));
        }

        Directory.CreateDirectory(destinationFolder);
        logger.LogInformation("Starting ISO download from {Host}.", sourceUri.Host);

        // Probe length & Range support with a lightweight 1-byte Range request.
        var (totalBytes, supportsRanges, contentDisposition) = await ProbeAsync(sourceUri, cancellationToken);
        var fileName = ResolveFileName(sourceUri, contentDisposition, suggestedFileName);
        var finalPath = Path.Combine(destinationFolder, fileName);
        var partPath = finalPath + ".part";

        try
        {
            if (supportsRanges && totalBytes is >= MinMultiSegmentBytes)
            {
                logger.LogInformation(
                    "Using {Connections}-way parallel segmented download ({TotalBytes} bytes).",
                    ParallelConnections,
                    totalBytes.Value);
                await DownloadSegmentedAsync(sourceUri, partPath, totalBytes.Value, progress, cancellationToken);
            }
            else
            {
                await DownloadSingleStreamAsync(sourceUri, partPath, progress, cancellationToken);
            }

            if (File.Exists(finalPath))
            {
                File.Delete(finalPath);
            }

            File.Move(partPath, finalPath);
            logger.LogInformation("ISO download completed: {FilePath}", finalPath);
            return finalPath;
        }
        catch
        {
            TryDeleteFile(partPath);
            throw;
        }
    }

    public static string ResolveFileName(
        Uri sourceUri,
        ContentDispositionHeaderValue? contentDisposition,
        string? suggestedFileName)
    {
        var candidate = contentDisposition?.FileNameStar
            ?? contentDisposition?.FileName
            ?? Path.GetFileName(Uri.UnescapeDataString(sourceUri.AbsolutePath));

        candidate = candidate?.Trim('"', ' ');

        if (string.IsNullOrWhiteSpace(candidate) || !candidate.Contains('.'))
        {
            candidate = string.IsNullOrWhiteSpace(suggestedFileName)
                ? "Windows_Installer.iso"
                : suggestedFileName.Trim();
        }

        foreach (var invalid in Path.GetInvalidFileNameChars())
        {
            candidate = candidate.Replace(invalid, '_');
        }

        if (!candidate.EndsWith(".iso", StringComparison.OrdinalIgnoreCase)
            && !candidate.EndsWith(".wim", StringComparison.OrdinalIgnoreCase)
            && !candidate.EndsWith(".esd", StringComparison.OrdinalIgnoreCase))
        {
            candidate += ".iso";
        }

        return candidate;
    }

    private static async Task<(long? TotalBytes, bool SupportsRanges, ContentDispositionHeaderValue? Disposition)> ProbeAsync(
        Uri sourceUri,
        CancellationToken cancellationToken)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, sourceUri);
        req.Headers.Range = new RangeHeaderValue(0, 0);

        using var response = await SharedHttpClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        await EnsureSuccessOrQuotaMessageAsync(response, cancellationToken);

        var disposition = response.Content.Headers.ContentDisposition;
        if (response.StatusCode == HttpStatusCode.PartialContent && response.Content.Headers.ContentRange?.Length is > 0)
        {
            return (response.Content.Headers.ContentRange.Length, true, disposition);
        }

        return (response.Content.Headers.ContentLength, false, disposition);
    }

    private static async Task DownloadSegmentedAsync(
        Uri sourceUri,
        string partPath,
        long totalBytes,
        IProgress<IsoDownloadProgress>? progress,
        CancellationToken cancellationToken)
    {
        // Pre-allocate exact target size once; mark sparse on NTFS so out-of-order workers
        // writing at 7+ GB offsets do not trigger synchronous multi-gigabyte kernel zero-fill.
        using (var initStream = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
        {
            TryMarkSparse(initStream.SafeFileHandle);
            initStream.SetLength(totalBytes);
        }

        using SafeFileHandle fileHandle = File.OpenHandle(
            partPath,
            FileMode.Open,
            FileAccess.Write,
            FileShare.ReadWrite,
            FileOptions.Asynchronous);

        long totalReceived = 0;
        var chunkSize = totalBytes / ParallelConnections;

        using var reporterCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var reporterTask = ReportProgressLoopAsync(
            () => Interlocked.Read(ref totalReceived),
            totalBytes,
            progress,
            reporterCts.Token);

        try
        {
            var tasks = new Task[ParallelConnections];
            for (var i = 0; i < ParallelConnections; i++)
            {
                var start = i * chunkSize;
                var end = i == ParallelConnections - 1 ? totalBytes - 1 : start + chunkSize - 1;
                tasks[i] = DownloadSegmentWorkerAsync(
                    sourceUri,
                    fileHandle,
                    start,
                    end,
                    bytes => Interlocked.Add(ref totalReceived, bytes),
                    cancellationToken);
            }

            await Task.WhenAll(tasks);
        }
        finally
        {
            await reporterCts.CancelAsync();
            try
            {
                await reporterTask;
            }
            catch (OperationCanceledException)
            {
                // Expected when download completes.
            }
        }

        progress?.Report(new IsoDownloadProgress(totalBytes, totalBytes, 0, TimeSpan.Zero));
    }

    private static async Task DownloadSegmentWorkerAsync(
        Uri sourceUri,
        SafeFileHandle fileHandle,
        long rangeStart,
        long rangeEnd,
        Action<int> onBytesReceived,
        CancellationToken cancellationToken)
    {
        var currentOffset = rangeStart;
        var buffer = new byte[StreamBufferSize];

        // Up to 3 automatic retries per segment if a connection drops mid-stream.
        for (var attempt = 0; attempt < 3 && currentOffset <= rangeEnd; attempt++)
        {
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, sourceUri);
                req.Headers.Range = new RangeHeaderValue(currentOffset, rangeEnd);

                using var response = await SharedHttpClient.SendAsync(
                    req,
                    HttpCompletionOption.ResponseHeadersRead,
                    cancellationToken);
                using var cancelReg = cancellationToken.Register(() =>
                {
                    try { response.Dispose(); } catch { }
                });
                await EnsureSuccessOrQuotaMessageAsync(response, cancellationToken);

                await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                while (currentOffset <= rangeEnd)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var maxRead = (int)Math.Min(buffer.Length, rangeEnd - currentOffset + 1);
                    var read = await stream.ReadAsync(buffer.AsMemory(0, maxRead), cancellationToken);
                    if (read == 0)
                    {
                        break;
                    }

                    await RandomAccess.WriteAsync(fileHandle, buffer.AsMemory(0, read), currentOffset, cancellationToken);
                    currentOffset += read;
                    onBytesReceived(read);
                }

                if (currentOffset > rangeEnd)
                {
                    return;
                }
            }
            catch (Exception) when (cancellationToken.IsCancellationRequested)
            {
                throw new OperationCanceledException(cancellationToken);
            }
            catch (Exception) when (attempt < 2 && !cancellationToken.IsCancellationRequested)
            {
                await Task.Delay(500 * (attempt + 1), cancellationToken);
            }
        }

        if (currentOffset <= rangeEnd)
        {
            throw new IOException($"Phân đoạn tải ({rangeStart}–{rangeEnd}) kết thúc sớm trước khi đủ dữ liệu.");
        }
    }

    private static async Task ReportProgressLoopAsync(
        Func<long> getReceived,
        long totalBytes,
        IProgress<IsoDownloadProgress>? progress,
        CancellationToken cancellationToken)
    {
        if (progress is null)
        {
            return;
        }

        var sw = Stopwatch.StartNew();
        var samples = new Queue<(long ElapsedMs, long Bytes)>();
        samples.Enqueue((0, 0));

        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(300));
        while (await timer.WaitForNextTickAsync(cancellationToken))
        {
            var nowMs = sw.ElapsedMilliseconds;
            var received = getReceived();
            samples.Enqueue((nowMs, received));

            // Rolling 3-second window for smooth, responsive throughput & ETA.
            while (samples.Count > 2 && nowMs - samples.Peek().ElapsedMs > 3000)
            {
                samples.Dequeue();
            }

            var oldest = samples.Peek();
            var dtSec = (nowMs - oldest.ElapsedMs) / 1000.0;
            var bps = dtSec > 0.05 ? Math.Max(0, (received - oldest.Bytes) / dtSec) : 0;
            TimeSpan? eta = bps > 0 && totalBytes > received
                ? TimeSpan.FromSeconds((totalBytes - received) / bps)
                : null;

            progress.Report(new IsoDownloadProgress(received, totalBytes, bps, eta));
        }
    }

    private static async Task DownloadSingleStreamAsync(
        Uri sourceUri,
        string partPath,
        IProgress<IsoDownloadProgress>? progress,
        CancellationToken cancellationToken)
    {
        using var response = await SharedHttpClient.GetAsync(
            sourceUri,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        using var cancelReg = cancellationToken.Register(() =>
        {
            try { response.Dispose(); } catch { }
        });
        await EnsureSuccessOrQuotaMessageAsync(response, cancellationToken);

        var totalBytes = response.Content.Headers.ContentLength;
        await using var remoteStream = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using var localStream = new FileStream(
            partPath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            bufferSize: StreamBufferSize,
            useAsync: true);

        var buffer = new byte[StreamBufferSize];
        long received = 0;
        var stopwatch = Stopwatch.StartNew();
        var lastReportMs = 0L;

        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var read = await remoteStream.ReadAsync(buffer, cancellationToken);
                if (read == 0)
                {
                    break;
                }

                await localStream.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                received += read;

                var elapsedMs = stopwatch.ElapsedMilliseconds;
                if (elapsedMs - lastReportMs >= 300 || (totalBytes.HasValue && received == totalBytes.Value))
                {
                    lastReportMs = elapsedMs;
                    var bps = elapsedMs > 0 ? received / (elapsedMs / 1000.0) : 0;
                    TimeSpan? eta = totalBytes.HasValue && bps > 0 && totalBytes.Value > received
                        ? TimeSpan.FromSeconds((totalBytes.Value - received) / bps)
                        : null;
                    progress?.Report(new IsoDownloadProgress(received, totalBytes, bps, eta));
                }
            }
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
    }

    private static async Task EnsureSuccessOrQuotaMessageAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var errBody = await response.Content.ReadAsStringAsync(cancellationToken);
        if (errBody.Contains("downloadQuotaExceeded", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Google Drive đã tạm giới hạn lượt tải 24 giờ cho tệp này (downloadQuotaExceeded). Vui lòng thử lại sau hoặc dùng link khác.");
        }

        response.EnsureSuccessStatusCode();
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Best-effort cleanup of .part file.
        }
    }

    private static HttpClient CreateClient()
    {
        // Use HTTP/1.1 with multiple concurrent TCP connections per host (like IDM/aria2)
        // so Google Drive allocates independent TCP congestion windows per segment.
        var handler = new SocketsHttpHandler
        {
            MaxConnectionsPerServer = ParallelConnections * 2,
            PooledConnectionLifetime = TimeSpan.FromMinutes(10),
            ConnectTimeout = TimeSpan.FromSeconds(15),
            AutomaticDecompression = DecompressionMethods.None,
            EnableMultipleHttp2Connections = true,
        };

        var client = new HttpClient(handler)
        {
            Timeout = Timeout.InfiniteTimeSpan,
            DefaultRequestVersion = HttpVersion.Version11,
            DefaultVersionPolicy = HttpVersionPolicy.RequestVersionExact,
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("LinhKienPCGiaSi-WindowsInstaller/0.1");
        return client;
    }

    private static void TryMarkSparse(SafeFileHandle handle)
    {
        try
        {
            const uint fsctlSetSparse = 0x000900C4;
            _ = DeviceIoControl(handle, fsctlSetSparse, IntPtr.Zero, 0, IntPtr.Zero, 0, out _, IntPtr.Zero);
        }
        catch
        {
            // Non-NTFS volumes (e.g. exFAT/FAT32) simply ignore sparse marking.
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(
        SafeFileHandle hDevice,
        uint dwIoControlCode,
        IntPtr lpInBuffer,
        int nInBufferSize,
        IntPtr lpOutBuffer,
        int nOutBufferSize,
        out int lpBytesReturned,
        IntPtr lpOverlapped);
}
