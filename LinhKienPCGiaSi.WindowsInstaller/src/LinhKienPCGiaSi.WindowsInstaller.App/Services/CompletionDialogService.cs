using System.Runtime.InteropServices;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace LinhKienPCGiaSi.WindowsInstaller.App.Services;

public interface ICompletionNotificationService
{
    Task ShowCompletionAsync(string title, string message, InfoBarSeverity severity = InfoBarSeverity.Success);
}

public sealed class CompletionDialogService : ICompletionNotificationService
{
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool MessageBeep(uint uType);

    public Task ShowCompletionAsync(string title, string message, InfoBarSeverity severity = InfoBarSeverity.Success)
    {
        var tcs = new TaskCompletionSource();
        var mainWindow = App.GetService<MainWindow>();
        var dq = mainWindow.DispatcherQueue;

        if (dq is null)
        {
            tcs.TrySetResult();
            return tcs.Task;
        }

        if (!dq.TryEnqueue(async () =>
        {
            try
            {
                await ShowOnUiThreadAsync(mainWindow, title, message, severity);
            }
            finally
            {
                tcs.TrySetResult();
            }
        }))
        {
            tcs.TrySetResult();
        }

        return tcs.Task;
    }

    private static async Task ShowOnUiThreadAsync(
        MainWindow mainWindow,
        string title,
        string message,
        InfoBarSeverity severity)
    {
        PlaySystemSound(severity);

        var xamlRoot = mainWindow.Content?.XamlRoot;
        if (xamlRoot is null)
        {
            return;
        }

        var (glyph, accentColor, badgeText) = severity switch
        {
            InfoBarSeverity.Warning => ("\uE7BA", Color.FromArgb(255, 217, 119, 6), "Cần lưu ý"),
            InfoBarSeverity.Error => ("\uEA39", Color.FromArgb(255, 220, 38, 38), "Có lỗi xảy ra"),
            InfoBarSeverity.Informational => ("\uE946", Color.FromArgb(255, 37, 99, 235), "Thông báo"),
            _ => ("\uE73E", Color.FromArgb(255, 22, 163, 74), "Hoàn tất tác vụ"),
        };

        var accentBrush = new SolidColorBrush(accentColor);
        var softBgBrush = new SolidColorBrush(Color.FromArgb(28, accentColor.R, accentColor.G, accentColor.B));

        var iconCircle = new Border
        {
            Width = 52,
            Height = 52,
            CornerRadius = new CornerRadius(26),
            Background = softBgBrush,
            BorderBrush = accentBrush,
            BorderThickness = new Thickness(1.5),
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = new FontIcon
            {
                Glyph = glyph,
                FontSize = 24,
                Foreground = accentBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };

        var statusPill = new Border
        {
            CornerRadius = new CornerRadius(12),
            Background = softBgBrush,
            Padding = new Thickness(12, 4, 12, 4),
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = new TextBlock
            {
                Text = badgeText,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = accentBrush,
            },
        };

        var titleBlock = new TextBlock
        {
            Text = title,
            FontSize = 19,
            FontWeight = FontWeights.Bold,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            HorizontalAlignment = HorizontalAlignment.Center,
        };

        var messageBox = new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(16, 12, 16, 12),
            Background = new SolidColorBrush(Color.FromArgb(14, 128, 128, 128)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(32, 128, 128, 128)),
            BorderThickness = new Thickness(1),
            Child = new TextBlock
            {
                Text = message,
                FontSize = 14,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                LineHeight = 22,
            },
        };

        var contentPanel = new StackPanel
        {
            Spacing = 14,
            MinWidth = 380,
            Padding = new Thickness(4, 8, 4, 4),
            Children =
            {
                iconCircle,
                statusPill,
                titleBlock,
                messageBox,
            },
        };

        var dialog = new ContentDialog
        {
            XamlRoot = xamlRoot,
            Content = contentPanel,
            PrimaryButtonText = "Hoàn tất",
            DefaultButton = ContentDialogButton.Primary,
        };

        try
        {
            await dialog.ShowAsync();
        }
        catch
        {
            // Ignore if another dialog is already open.
        }
    }

    private static void PlaySystemSound(InfoBarSeverity severity)
    {
        try
        {
            const uint mbIconExclamation = 0x00000030;
            const uint mbIconAsterisk = 0x00000040;
            MessageBeep(severity is InfoBarSeverity.Warning or InfoBarSeverity.Error
                ? mbIconExclamation
                : mbIconAsterisk);
        }
        catch
        {
            // Ignore when audio playback is unavailable.
        }
    }
}
