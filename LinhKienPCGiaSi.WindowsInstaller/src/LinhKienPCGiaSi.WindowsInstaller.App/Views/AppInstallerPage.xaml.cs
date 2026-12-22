using LinhKienPCGiaSi.WindowsInstaller.App.ViewModels;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace LinhKienPCGiaSi.WindowsInstaller.App.Views;

public sealed partial class AppInstallerPage : Page
{
    public AppInstallerPage()
    {
        ViewModel = App.GetService<AppInstallerViewModel>();
        InitializeComponent();
    }

    public AppInstallerViewModel ViewModel { get; }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _ = ViewModel.EnsureScannedAsync();
    }
}
