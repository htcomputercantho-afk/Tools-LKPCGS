using LinhKienPCGiaSi.WindowsInstaller.App.ViewModels;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace LinhKienPCGiaSi.WindowsInstaller.App.Views;

public sealed partial class DebloatPage : Page
{
    public DebloatPage()
    {
        ViewModel = App.GetService<DebloatViewModel>();
        InitializeComponent();
    }

    public DebloatViewModel ViewModel { get; }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _ = ViewModel.EnsureScannedAsync();
    }
}
