using LinhKienPCGiaSi.WindowsInstaller.App.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace LinhKienPCGiaSi.WindowsInstaller.App.Views;

public sealed partial class SettingsPage : Page
{
    public SettingsPage()
    {
        ViewModel = App.GetService<SettingsViewModel>();
        InitializeComponent();
    }

    public SettingsViewModel ViewModel { get; }
}
