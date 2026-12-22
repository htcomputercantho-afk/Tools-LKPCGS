using System.Security.Principal;
using LinhKienPCGiaSi.WindowsInstaller.Core.Enums;
using LinhKienPCGiaSi.WindowsInstaller.Core.Interfaces;
using LinhKienPCGiaSi.WindowsInstaller.Core.Models;

namespace LinhKienPCGiaSi.WindowsInstaller.Infrastructure.WindowsSystem;

/// <summary>Read-only system status. Performs no write or disk operation.</summary>
public sealed class SystemStatusService : ISystemStatusService
{
    public Task<SystemStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new SystemStatus(IsElevated(), GetFirmwareType(), DateTimeOffset.Now));
    }

    internal static bool IsElevated()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    internal static FirmwareType GetFirmwareType()
    {
        if (!NativeMethods.GetFirmwareType(out var raw))
        {
            return FirmwareType.Unknown;
        }

        return raw switch
        {
            1 => FirmwareType.Bios,
            2 => FirmwareType.Uefi,
            _ => FirmwareType.Unknown,
        };
    }
}

