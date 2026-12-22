using System.Text.Json;
using System.Text.RegularExpressions;
using LinhKienPCGiaSi.WindowsInstaller.Core.Interfaces;
using LinhKienPCGiaSi.WindowsInstaller.Core.Models;

namespace LinhKienPCGiaSi.WindowsInstaller.Infrastructure.Storage;

/// <summary>Stores application configuration locally in %LocalAppData%\LinhKienPCGiaSi.WindowsInstaller\settings.json.</summary>
public sealed partial class JsonSettingsService : ISettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _settingsPath;
    private readonly string _sessionPath;

    public JsonSettingsService()
        : this(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LinhKienPCGiaSi.WindowsInstaller",
            "settings.json"))
    {
    }

    internal JsonSettingsService(string settingsPath)
    {
        _settingsPath = settingsPath;
        _sessionPath = Path.Combine(
            Path.GetDirectoryName(settingsPath) ?? AppContext.BaseDirectory,
            "session.json");
    }

    public GoogleDriveSettings GetGoogleDriveSettings()
    {
        try
        {
            if (!File.Exists(_settingsPath))
            {
                return DefaultDriveConfig.GetDefault();
            }

            var json = File.ReadAllText(_settingsPath);
            var stored = JsonSerializer.Deserialize<GoogleDriveSettings>(json, JsonOptions);
            if (stored is null
                || string.IsNullOrWhiteSpace(stored.RootFolderId)
                || string.IsNullOrWhiteSpace(stored.ApiKey))
            {
                return DefaultDriveConfig.GetDefault();
            }

            return stored;
        }
        catch
        {
            return DefaultDriveConfig.GetDefault();
        }
    }

    public void SaveGoogleDriveSettings(GoogleDriveSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var normalized = new GoogleDriveSettings(
            ExtractFolderId(settings.RootFolderId),
            settings.ApiKey?.Trim() ?? string.Empty);

        var dir = Path.GetDirectoryName(_settingsPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        File.WriteAllText(_settingsPath, JsonSerializer.Serialize(normalized, JsonOptions));
    }

    public UserAccount? GetRememberedAccount()
    {
        try
        {
            if (!File.Exists(_sessionPath))
            {
                return null;
            }

            var json = File.ReadAllText(_sessionPath);
            return JsonSerializer.Deserialize<UserAccount>(json, JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    public void SaveRememberedAccount(UserAccount? account)
    {
        try
        {
            if (account is null)
            {
                if (File.Exists(_sessionPath))
                {
                    File.Delete(_sessionPath);
                }

                return;
            }

            var dir = Path.GetDirectoryName(_sessionPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            File.WriteAllText(_sessionPath, JsonSerializer.Serialize(account, JsonOptions));
        }
        catch
        {
            // Ignore session persistence errors.
        }
    }

    /// <summary>Accepts either a raw Google Drive Folder ID or a full share URL and extracts the Folder ID.</summary>
    public static string ExtractFolderId(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        var trimmed = input.Trim();
        var match = DriveFolderUrlRegex().Match(trimmed);
        return match.Success ? match.Groups[1].Value : trimmed;
    }

    [GeneratedRegex(@"drive\.google\.com/drive/(?:u/\d+/)?folders/([a-zA-Z0-9_-]+)", RegexOptions.IgnoreCase)]
    private static partial Regex DriveFolderUrlRegex();
}
