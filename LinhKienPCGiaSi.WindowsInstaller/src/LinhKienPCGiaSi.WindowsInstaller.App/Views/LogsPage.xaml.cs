using LinhKienPCGiaSi.WindowsInstaller.App.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace LinhKienPCGiaSi.WindowsInstaller.App.Views;

public sealed partial class LogsPage : Page
{
    public LogsPage()
    {
        ViewModel = App.GetService<LogsViewModel>();
        InitializeComponent();
        Loaded += (_, _) => ViewModel.Activate();
        Unloaded += (_, _) => ViewModel.Deactivate();
    }

    public LogsViewModel ViewModel { get; }
}
