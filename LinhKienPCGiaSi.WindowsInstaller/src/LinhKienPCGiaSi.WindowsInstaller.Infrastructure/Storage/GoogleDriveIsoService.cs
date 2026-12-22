using System.Globalization;
using System.Net;
using System.Text.Json;
using LinhKienPCGiaSi.WindowsInstaller.Core.Interfaces;
using LinhKienPCGiaSi.WindowsInstaller.Core.Models;
using Microsoft.Extensions.Logging;

namespace LinhKienPCGiaSi.WindowsInstaller.Infrastructure.Storage;

/// <summary>
/// Read-only Google Drive API v3 client that locates the '10' or '11' subfolder inside the
/// configured 'windows iso' root folder and lists all ISO/WIM/ESD files for direct streaming download.
/// </summary>
public sealed class GoogleDriveIsoService(
    ISettingsService settingsService,
    ILogger<GoogleDriveIsoService> logger) : IGoogleDriveIsoService
{
    private static readonly HttpClient SharedHttpClient = new() { Timeout = TimeSpan.FromSeconds(30) };

    public async Task<IReadOnlyList<RemoteIsoFile>> ListIsoFilesAsync(
        string osSubFolderName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(osSubFolderName);

        var settings = settingsService.GetGoogleDriveSettings();
        var rootFolderId = JsonSettingsService.ExtractFolderId(settings.RootFolderId);
        var apiKey = settings.ApiKey?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(rootFolderId) || string.IsNullOrWhiteSpace(apiKey))
        {
            throw new InvalidOperationException(
                "Chưa cấu hình Google Drive Folder ID và API Key. Vui lòng vào mục Cài đặt để nhập thông tin kho ISO.");
        }

        var subFolderId = await FindSubFolderIdAsync(rootFolderId, osSubFolderName.Trim(), apiKey, cancellationToken);
        if (string.IsNullOrEmpty(subFolderId))
        {
            throw new DirectoryNotFoundException(
                $"Không tìm thấy thư mục con '{osSubFolderName}' bên trong thư mục Google Drive đã cấu hình.");
        }

        var query = $"'{subFolderId}' in parents and trashed = false and mimeType != 'application/vnd.google-apps.folder'";
        var url =
            $"https://www.googleapis.com/drive/v3/files?q={Uri.EscapeDataString(query)}"
            + "&fields=files(id,name,size,modifiedTime)&orderBy=name&pageSize=100"
            + "&supportsAllDrives=true&includeItemsFromAllDrives=true"
            + $"&key={Uri.EscapeDataString(apiKey)}";

        var json = await SendDriveGetAsync(url, cancellationToken);
        var files = ParseIsoFiles(json, apiKey);

        logger.LogInformation("Loaded {Count} ISO files from Google Drive folder '{Folder}'.", files.Count, osSubFolderName);
        return files;
    }

    public static IReadOnlyList<RemoteIsoFile> ParseIsoFiles(string json, string apiKey)
    {
        var result = new List<RemoteIsoFile>();
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("files", out var filesEl) || filesEl.ValueKind != JsonValueKind.Array)
        {
            return result;
        }

        foreach (var item in filesEl.EnumerateArray())
        {
            var id = item.TryGetProperty("id", out var idEl) ? idEl.GetString() : null;
            var name = item.TryGetProperty("name", out var nameEl) ? nameEl.GetString() : null;
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            if (!name.EndsWith(".iso", StringComparison.OrdinalIgnoreCase)
                && !name.EndsWith(".wim", StringComparison.OrdinalIgnoreCase)
                && !name.EndsWith(".esd", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            long size = 0;
            if (item.TryGetProperty("size", out var sizeEl))
            {
                if (sizeEl.ValueKind == JsonValueKind.String)
                {
                    _ = long.TryParse(sizeEl.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out size);
                }
                else if (sizeEl.ValueKind == JsonValueKind.Number)
                {
                    size = sizeEl.GetInt64();
                }
            }

            DateTimeOffset? modified = null;
            if (item.TryGetProperty("modifiedTime", out var modEl) && modEl.ValueKind == JsonValueKind.String
                && DateTimeOffset.TryParse(modEl.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dt))
            {
                modified = dt;
            }

            var downloadUri = new Uri(
                $"https://www.googleapis.com/drive/v3/files/{Uri.EscapeDataString(id)}?alt=media&supportsAllDrives=true&key={Uri.EscapeDataString(apiKey)}");

            result.Add(new RemoteIsoFile(id, name, size, modified, downloadUri));
        }

        return result;
    }

    private static async Task<string?> FindSubFolderIdAsync(
        string rootFolderId,
        string subFolderName,
        string apiKey,
        CancellationToken cancellationToken)
    {
        var safeName = subFolderName.Replace("'", "\\'", StringComparison.Ordinal);
        var query =
            $"'{rootFolderId}' in parents and trashed = false "
            + $"and mimeType = 'application/vnd.google-apps.folder' and name = '{safeName}'";
        var url =
            $"https://www.googleapis.com/drive/v3/files?q={Uri.EscapeDataString(query)}"
            + "&fields=files(id,name)&pageSize=10"
            + "&supportsAllDrives=true&includeItemsFromAllDrives=true"
            + $"&key={Uri.EscapeDataString(apiKey)}";

        var json = await SendDriveGetAsync(url, cancellationToken);
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("files", out var filesEl) || filesEl.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var item in filesEl.EnumerateArray())
        {
            if (item.TryGetProperty("id", out var idEl) && idEl.GetString() is { Length: > 0 } id)
            {
                return id;
            }
        }

        return null;
    }

    private static async Task<string> SendDriveGetAsync(string url, CancellationToken cancellationToken)
    {
        using var response = await SharedHttpClient.GetAsync(url, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (response.IsSuccessStatusCode)
        {
            return body;
        }

        if (response.StatusCode == HttpStatusCode.Forbidden && body.Contains("downloadQuotaExceeded", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Tệp trên Google Drive đã chạm giới hạn lượt tải 24 giờ. Vui lòng thử lại sau hoặc dùng bản khác.");
        }

        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Forbidden or HttpStatusCode.NotFound)
        {
            throw new InvalidOperationException(
                $"Google Drive API từ chối yêu cầu ({(int)response.StatusCode}). Hãy kiểm tra lại API Key, Folder ID và quyền chia sẻ công khai 'Bất kỳ ai có đường liên kết đều có thể xem'.");
        }

        throw new HttpRequestException($"Lỗi kết nối Google Drive ({(int)response.StatusCode}).");
    }
}
