using LinhKienPCGiaSi.WindowsInstaller.Core.Interfaces;
using LinhKienPCGiaSi.WindowsInstaller.Infrastructure.Diagnostics;
using LinhKienPCGiaSi.WindowsInstaller.Infrastructure.Hardware;
using LinhKienPCGiaSi.WindowsInstaller.Infrastructure.Logging;
using LinhKienPCGiaSi.WindowsInstaller.Infrastructure.Storage;
using LinhKienPCGiaSi.WindowsInstaller.Infrastructure.Updates;
using LinhKienPCGiaSi.WindowsInstaller.Infrastructure.WindowsSystem;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace LinhKienPCGiaSi.WindowsInstaller.Infrastructure.DependencyInjection;

public static class ServiceCollectionExtensions
{
    /// <summary>Registers all Infrastructure implementations of Core interfaces.</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<ILogStore, InMemoryLogStore>();
        services.AddLogging();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ILoggerProvider, InMemoryLoggerProvider>());

        services.TryAddSingleton<IHardwareService, HardwareService>();
        services.TryAddSingleton<ISystemStatusService, SystemStatusService>();
        services.TryAddSingleton<ILiveTelemetryService, LiveTelemetryService>();
        services.TryAddSingleton<IWindowsImageService, WindowsImageService>();
        services.TryAddSingleton<IIsoDownloadService, IsoDownloadService>();
        services.TryAddSingleton<ISettingsService, JsonSettingsService>();
        services.TryAddSingleton<IGoogleDriveIsoService, GoogleDriveIsoService>();
        services.TryAddSingleton<IAuthService, LocalAuthService>();
        services.TryAddSingleton<IStorageDriverService, StorageDriverService>();
        services.TryAddSingleton<IDeploymentPlanService, DeploymentPlanService>();
        services.TryAddSingleton<IStagingService, DeploymentStagingService>();
        services.TryAddSingleton<IBcdBootService, BcdBootService>();
        services.TryAddSingleton<IWinPeBuilderService, WinPeImageBuilderService>();
        services.TryAddSingleton<IDeploymentOrchestrator, DeploymentOrchestratorService>();
        services.TryAddSingleton<IBitLockerService, BitLockerService>();
        services.TryAddSingleton<IAppUpdateService, GitHubAppUpdateService>();
        return services;
    }
}

