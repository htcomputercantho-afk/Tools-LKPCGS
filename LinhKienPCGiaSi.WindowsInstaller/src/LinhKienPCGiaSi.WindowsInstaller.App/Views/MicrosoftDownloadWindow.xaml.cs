using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.Web.WebView2.Core;
using Windows.Graphics;

namespace LinhKienPCGiaSi.WindowsInstaller.App.Views;

/// <summary>
/// Displays the official Microsoft Windows download page in WebView2.
/// When the user clicks Microsoft's download button, intercepts DownloadStarting
/// and hands the official CDN URL back to the app's streaming ISO downloader.
/// </summary>
public sealed partial class MicrosoftDownloadWindow : Window
{
    private readonly Uri _targetUri;

    public MicrosoftDownloadWindow(string title, string officialUrl)
    {
        _targetUri = new Uri(officialUrl);
        InitializeComponent();
        Title = title;

        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
        if (File.Exists(iconPath))
        {
            AppWindow.SetIcon(iconPath);
        }

        AppWindow.Resize(new SizeInt32(1080, 760));
        _ = InitializeBrowserAsync();
    }

    public event EventHandler<Uri>? DownloadLinkCaptured;

    private async Task InitializeBrowserAsync()
    {
        try
        {
            await Browser.EnsureCoreWebView2Async();
            Browser.CoreWebView2.DownloadStarting += OnDownloadStarting;
            Browser.CoreWebView2.Navigate(_targetUri.AbsoluteUri);
        }
        catch
        {
            // WebView2 runtime might be unavailable on stripped Windows images.
        }
    }

    private void OnDownloadStarting(CoreWebView2 sender, CoreWebView2DownloadStartingEventArgs args)
    {
        var rawUri = args.DownloadOperation?.Uri;
        if (string.IsNullOrWhiteSpace(rawUri) || !Uri.TryCreate(rawUri, UriKind.Absolute, out var downloadUri))
        {
            return;
        }

        // Hand off the official Microsoft download link to our built-in streaming downloader.
        args.Cancel = true;
        args.Handled = true;
        DownloadLinkCaptured?.Invoke(this, downloadUri);
        Close();
    }

    private void OnOpenInExternalBrowserClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(_targetUri.AbsoluteUri) { UseShellExecute = true });
        }
        catch
        {
            // Ignore shell launch errors.
        }
    }
}
