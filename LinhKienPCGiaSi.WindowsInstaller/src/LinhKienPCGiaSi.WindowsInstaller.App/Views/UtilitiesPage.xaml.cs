using LinhKienPCGiaSi.WindowsInstaller.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace LinhKienPCGiaSi.WindowsInstaller.App.Views;

public sealed partial class UtilitiesPage : Page
{
    public UtilitiesPage()
    {
        ViewModel = App.GetService<UtilitiesViewModel>();
        InitializeComponent();
    }

    public UtilitiesViewModel ViewModel { get; }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _ = ViewModel.RefreshAllStatusAsync();
    }

    private void OnDisableBitLockerClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: BitLockerDriveItem item })
        {
            ViewModel.DisableBitLockerForDriveCommand.Execute(item);
        }
    }
}
