using LinhKienPCGiaSi.WindowsInstaller.App.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace LinhKienPCGiaSi.WindowsInstaller.App.Views;

public sealed partial class DashboardPage : Page
{
    public DashboardPage()
    {
        ViewModel = App.GetService<DashboardViewModel>();
        InitializeComponent();
        Loaded += (_, _) => ViewModel.Activate();
        Unloaded += (_, _) => ViewModel.Deactivate();
    }

    public DashboardViewModel ViewModel { get; }
}
