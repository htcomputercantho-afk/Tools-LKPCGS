namespace LinhKienPCGiaSi.WindowsInstaller.Core.Models;

/// <summary>Authenticated internal technician account.</summary>
public sealed record UserAccount(
    string Username,
    string DisplayName,
    string Tier);

public sealed record AuthResult(
    bool Succeeded,
    UserAccount? Account = null,
    string? ErrorMessage = null);
