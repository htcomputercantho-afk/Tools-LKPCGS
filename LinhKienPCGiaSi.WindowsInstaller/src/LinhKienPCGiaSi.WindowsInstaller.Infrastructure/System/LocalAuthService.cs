using LinhKienPCGiaSi.WindowsInstaller.Core.Interfaces;
using LinhKienPCGiaSi.WindowsInstaller.Core.Models;
using Microsoft.Extensions.Logging;

namespace LinhKienPCGiaSi.WindowsInstaller.Infrastructure.WindowsSystem;

/// <summary>
/// Local development authentication service for internal technician testing.
/// Restores remembered session (without storing plaintext passwords) and clears it on SignOut.
/// </summary>
public sealed class LocalAuthService : IAuthService
{
    public const string DefaultTestUsername = "admin";
    public const string DefaultTestPassword = "123456";

    private readonly ISettingsService _settingsService;
    private readonly ILogger<LocalAuthService> _logger;

    public LocalAuthService(ISettingsService settingsService, ILogger<LocalAuthService> logger)
    {
        _settingsService = settingsService;
        _logger = logger;
        CurrentUser = _settingsService.GetRememberedAccount();
    }

    public UserAccount? CurrentUser { get; private set; }

    public Task<AuthResult> SignInAsync(
        string username,
        string password,
        bool rememberSession = false,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var normalizedUser = username?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(normalizedUser) || string.IsNullOrEmpty(password))
        {
            return Task.FromResult(new AuthResult(false, ErrorMessage: "Vui lòng nhập đầy đủ tên đăng nhập và mật khẩu."));
        }

        if (string.Equals(normalizedUser, DefaultTestUsername, StringComparison.OrdinalIgnoreCase)
            && string.Equals(password, DefaultTestPassword, StringComparison.Ordinal))
        {
            var account = new UserAccount(DefaultTestUsername, "Kỹ thuật viên", "PRO");
            CurrentUser = account;
            _settingsService.SaveRememberedAccount(rememberSession ? account : null);
            _logger.LogInformation("Technician '{Username}' signed in with tier {Tier} (remember={Remember}).", account.Username, account.Tier, rememberSession);
            return Task.FromResult(new AuthResult(true, account));
        }

        _logger.LogWarning("Failed sign-in attempt for username '{Username}'.", normalizedUser);
        return Task.FromResult(new AuthResult(false, ErrorMessage: "Tên đăng nhập hoặc mật khẩu không chính xác."));
    }

    public void SignOut()
    {
        if (CurrentUser is not null)
        {
            _logger.LogInformation("Technician '{Username}' signed out.", CurrentUser.Username);
            CurrentUser = null;
        }

        _settingsService.SaveRememberedAccount(null);
    }
}
