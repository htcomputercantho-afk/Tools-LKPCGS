using LinhKienPCGiaSi.WindowsInstaller.App.ViewModels;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace LinhKienPCGiaSi.WindowsInstaller.App.Views;

public sealed partial class LoginView : UserControl
{
    public LoginView()
    {
        ViewModel = App.GetService<LoginViewModel>();
        InitializeComponent();
    }

    public LoginViewModel ViewModel { get; }

    private void OnInputKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter && ViewModel.SignInCommand.CanExecute(null))
        {
            ViewModel.SignInCommand.Execute(null);
            e.Handled = true;
        }
    }
}
