using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LinhKienPCGiaSi.WindowsInstaller.Core.Interfaces;
using LinhKienPCGiaSi.WindowsInstaller.Core.Models;
using Microsoft.UI.Xaml;

namespace LinhKienPCGiaSi.WindowsInstaller.App.ViewModels;

public sealed partial class LoginViewModel(IAuthService authService) : ObservableObject
{
    public event EventHandler<UserAccount>? SignedIn;

    public string AppVersion { get; } =
        typeof(LoginViewModel).Assembly.GetName().Version is { } v
            ? $"{v.Major}.{v.Minor}.{v.Build}"
            : "0.1.0";

    [ObservableProperty]
    public partial string Username { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Password { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool RememberSession { get; set; } = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string ErrorMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    public Visibility HasError =>
        string.IsNullOrWhiteSpace(ErrorMessage) ? Visibility.Collapsed : Visibility.Visible;

    [RelayCommand]
    private async Task SignInAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        ErrorMessage = string.Empty;
        try
        {
            var result = await authService.SignInAsync(Username, Password, RememberSession);
            if (result.Succeeded && result.Account is not null)
            {
                Password = string.Empty;
                SignedIn?.Invoke(this, result.Account);
            }
            else
            {
                ErrorMessage = result.ErrorMessage ?? "Đăng nhập không thành công.";
            }
        }
        finally
        {
            IsBusy = false;
        }
    }
}
