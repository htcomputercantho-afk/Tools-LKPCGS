using LinhKienPCGiaSi.WindowsInstaller.App.Navigation;
using LinhKienPCGiaSi.WindowsInstaller.App.Services;
using LinhKienPCGiaSi.WindowsInstaller.App.ViewModels;
using LinhKienPCGiaSi.WindowsInstaller.App.Views;
using LinhKienPCGiaSi.WindowsInstaller.Infrastructure.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;

namespace LinhKienPCGiaSi.WindowsInstaller.App;

public partial class App : Application
{
    private readonly IHost _host;
    private Window? _previewWindow;

    public App()
    {
        InitializeComponent();
        UnhandledException += OnAppUnhandledException;
        _host = BuildHost();
    }

    private static void OnAppUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        try
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "LinhKienPCGiaSi.WindowsInstaller");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "crash.log"), $"{DateTimeOffset.Now:O}\n{e.Message}\n{e.Exception}");
        }
        catch
        {
            // Ignore logging failures during crash.
        }
    }

    /// <summary>Resolves a service from the application container (used by Views to obtain their ViewModel).</summary>
    public static T GetService<T>()
        where T : notnull =>
        ((App)Current)._host.Services.GetRequiredService<T>();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _host.Start();
        var logger = _host.Services.GetRequiredService<ILogger<App>>();

        if (IsDesignSystemPreviewRequested())
        {
            logger.LogInformation("Đang mở cửa sổ xem trước hệ thống giao diện.");
            _previewWindow = new DesignSystemPreviewWindow();
            _previewWindow.Activate();
            return;
        }

        logger.LogInformation("Ứng dụng đã khởi động.");
        _host.Services.GetRequiredService<MainWindow>().Activate();
    }

    private static bool IsDesignSystemPreviewRequested() =>
        Environment.GetCommandLineArgs().Any(a =>
            string.Equals(a, "--design-system-preview", StringComparison.OrdinalIgnoreCase));

    private static IHost BuildHost()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            ContentRootPath = AppContext.BaseDirectory,
        });

        ConfigureServices(builder.Services);
        return builder.Build();
    }

    // Centralised service registration.
    private static void ConfigureServices(IServiceCollection services)
    {
        services.AddInfrastructure();

        services.AddSingleton<IUiDispatcher, UiDispatcher>();
        services.AddSingleton<INavigationService, NavigationService>();
        services.AddSingleton<ICompletionNotificationService, CompletionDialogService>();

        services.AddSingleton<MainWindow>();
        services.AddSingleton<MainViewModel>();
        services.AddSingleton<LoginViewModel>();
        services.AddTransient<DashboardViewModel>();
        services.AddSingleton<WindowsInstallerViewModel>();
        services.AddSingleton<AppInstallerViewModel>();
        services.AddSingleton<DebloatViewModel>();
        services.AddSingleton<UtilitiesViewModel>();
        services.AddTransient<SettingsViewModel>();
        services.AddTransient<LogsViewModel>();
    }
}
