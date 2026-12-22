using LinhKienPCGiaSi.WindowsInstaller.Core.Enums;

namespace LinhKienPCGiaSi.WindowsInstaller.Core.Models;

public sealed record LogEntry(
    DateTimeOffset Timestamp,
    LogSeverity Severity,
    string Category,
    string Message,
    string? Exception = null);
