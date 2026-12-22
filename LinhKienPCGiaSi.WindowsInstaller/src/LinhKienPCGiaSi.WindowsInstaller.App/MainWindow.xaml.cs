using System.ComponentModel;
using System.Runtime.InteropServices;
using LinhKienPCGiaSi.WindowsInstaller.App.Navigation;
using LinhKienPCGiaSi.WindowsInstaller.App.ViewModels;
using LinhKienPCGiaSi.WindowsInstaller.Core.Models;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;

namespace LinhKienPCGiaSi.WindowsInstaller.App;

public sealed partial class MainWindow : Window
{
    private const double AutoCompactThresholdWidth = 960;
    private const int LoginWindowWidth = 900;
    private const int LoginWindowHeight = 580;

    private readonly INavigationService _navigation;
    private bool _autoCollapsed;
    private bool _shellInitialized;

    public MainWindow(MainViewModel viewModel, INavigationService navigation)
    {
        ViewModel = viewModel;
        _navigation = navigation;

        InitializeComponent();
        Title = viewModel.ProductName;

        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
        if (File.Exists(iconPath))
        {
            AppWindow.SetIcon(iconPath);
        }

        _navigation.Initialize(ContentFrame);
        _navigation.Navigated += OnServiceNavigated;
        LoginScreen.ViewModel.SignedIn += OnSignedIn;
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;

        if (ViewModel.RestoredAccount is { } remembered)
        {
            OnSignedIn(this, remembered);
        }
        else
        {
            ApplyLoginWindowBounds();
        }

        if (Content is FrameworkElement root)
        {
            root.Loaded += OnRootLoaded;
        }
    }

    private void OnRootLoaded(object sender, RoutedEventArgs e)
    {
        if (Content is FrameworkElement root)
        {
            root.Loaded -= OnRootLoaded;
        }

        _ = ViewModel.CheckUpdateOnStartupCommand.ExecuteAsync(null);
    }

    public MainViewModel ViewModel { get; }

    private void OnServiceNavigated(object? sender, NavigationItemDescriptor descriptor)
    {
        foreach (var child in NavItemsPanel.Children)
        {
            if (child is RadioButton { Tag: string tag } rb && string.Equals(tag, descriptor.Key, StringComparison.Ordinal))
            {
                if (rb.IsChecked != true)
                {
                    rb.IsChecked = true;
                }

                break;
            }
        }
    }

    private void OnSignedIn(object? sender, UserAccount account)
    {
        ViewModel.CompleteSignIn(account);

        if (!_shellInitialized)
        {
            _shellInitialized = true;
            NavDashboard.IsChecked = true;
            ViewModel.LoadStatusCommand.Execute(null);
        }

        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsResizable = true;
            presenter.IsMaximizable = true;
            presenter.Maximize();
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsAuthenticated) && !ViewModel.IsAuthenticated)
        {
            ApplyLoginWindowBounds();
        }
    }

    private void ApplyLoginWindowBounds()
    {
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            if (presenter.State == OverlappedPresenterState.Maximized)
            {
                presenter.Restore();
            }

            presenter.IsMaximizable = true;
            presenter.IsResizable = true;
        }

        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var dpi = GetDpiForWindow(hwnd);
        var scale = dpi > 0 ? dpi / 96.0 : 1.0;

        var display = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
        var workWidth = display?.WorkArea.Width ?? 1366;
        var workHeight = display?.WorkArea.Height ?? 768;

        var targetWidth = Math.Min((int)Math.Round(LoginWindowWidth * scale), (int)(workWidth * 0.94));
        var targetHeight = Math.Min((int)Math.Round(LoginWindowHeight * scale), (int)(workHeight * 0.92));

        AppWindow.Resize(new SizeInt32(targetWidth, targetHeight));
        CenterOnPrimaryDisplay(targetWidth, targetHeight);
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    private void CenterOnPrimaryDisplay(int width, int height)
    {
        var display = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
        if (display is null)
        {
            return;
        }

        var workArea = display.WorkArea;
        var x = workArea.X + ((workArea.Width - width) / 2);
        var y = workArea.Y + ((workArea.Height - height) / 2);
        AppWindow.Move(new PointInt32(x, y));
    }

    private void OnNavItemChecked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string key })
        {
            ViewModel.NavigateTo(key);
        }
    }

    private void OnShellSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.NewSize.Width < AutoCompactThresholdWidth && ViewModel.IsPaneOpen)
        {
            ViewModel.IsPaneOpen = false;
            _autoCollapsed = true;
        }
        else if (e.NewSize.Width >= AutoCompactThresholdWidth && _autoCollapsed && !ViewModel.IsPaneOpen)
        {
            ViewModel.IsPaneOpen = true;
            _autoCollapsed = false;
        }
    }
}
