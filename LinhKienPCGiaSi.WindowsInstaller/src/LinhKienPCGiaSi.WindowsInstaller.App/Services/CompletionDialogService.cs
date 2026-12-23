using System.Runtime.InteropServices;
using LinhKienPCGiaSi.WindowsInstaller.Core.Interfaces;
using LinhKienPCGiaSi.WindowsInstaller.Core.Models;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace LinhKienPCGiaSi.WindowsInstaller.App.Services;

public interface ICompletionNotificationService
{
    Task ShowCompletionAsync(string title, string message, InfoBarSeverity severity = InfoBarSeverity.Success);

    Task ShowUpdateDialogAsync(AppUpdateInfo update, IAppUpdateService updateService);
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

    public Task ShowUpdateDialogAsync(AppUpdateInfo update, IAppUpdateService updateService)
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
                await ShowUpdateOnUiThreadAsync(mainWindow, update, updateService);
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

    private static async Task ShowUpdateOnUiThreadAsync(
        MainWindow mainWindow,
        AppUpdateInfo update,
        IAppUpdateService updateService)
    {
        PlaySystemSound(InfoBarSeverity.Informational);

        var xamlRoot = mainWindow.Content?.XamlRoot;
        if (xamlRoot is null)
        {
            return;
        }

        var brandBlue = Color.FromArgb(255, 37, 99, 235);
        var brandGreen = Color.FromArgb(255, 22, 163, 74);
        var blueBrush = new SolidColorBrush(brandBlue);
        var greenBrush = new SolidColorBrush(brandGreen);
        var softBlueBg = new SolidColorBrush(Color.FromArgb(26, brandBlue.R, brandBlue.G, brandBlue.B));
        var softGreenBg = new SolidColorBrush(Color.FromArgb(26, brandGreen.R, brandGreen.G, brandGreen.B));

        var iconCircle = new Border
        {
            Width = 58,
            Height = 58,
            CornerRadius = new CornerRadius(29),
            Background = softBlueBg,
            BorderBrush = blueBrush,
            BorderThickness = new Thickness(1.5),
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = new FontIcon
            {
                Glyph = "\uE896",
                FontSize = 26,
                Foreground = blueBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };

        var pill = new Border
        {
            CornerRadius = new CornerRadius(12),
            Background = softGreenBg,
            Padding = new Thickness(12, 4, 12, 4),
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = new TextBlock
            {
                Text = "Phiên bản mới sẵn sàng",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = greenBrush,
            },
        };

        var titleBlock = new TextBlock
        {
            Text = $"Đã có Tools LKPCGS v{update.LatestVersion}",
            FontSize = 20,
            FontWeight = FontWeights.Bold,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
        };

        var sizeText = update.AssetSizeBytes > 0
            ? $" · {update.AssetSizeBytes / (1024d * 1024d):F1} MB"
            : string.Empty;

        var versionRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Center,
            Children =
            {
                new Border
                {
                    CornerRadius = new CornerRadius(6),
                    Background = new SolidColorBrush(Color.FromArgb(22, 128, 128, 128)),
                    Padding = new Thickness(8, 3, 8, 3),
                    Child = new TextBlock { Text = $"v{update.CurrentVersion}", FontSize = 12.5, FontWeight = FontWeights.SemiBold },
                },
                new FontIcon { Glyph = "\uE72A", FontSize = 12, VerticalAlignment = VerticalAlignment.Center },
                new Border
                {
                    CornerRadius = new CornerRadius(6),
                    Background = softGreenBg,
                    Padding = new Thickness(8, 3, 8, 3),
                    Child = new TextBlock { Text = $"v{update.LatestVersion}{sizeText}", FontSize = 12.5, FontWeight = FontWeights.Bold, Foreground = greenBrush },
                },
            },
        };

        var notesText = string.IsNullOrWhiteSpace(update.ReleaseNotes)
            ? "• Cải thiện hiệu năng và sửa lỗi hệ thống.\n• Bấm \"Cập nhật ngay\" để tự động tải và nâng cấp."
            : update.ReleaseNotes.Trim();

        var notesScroll = new ScrollViewer
        {
            MaxHeight = 150,
            Content = new TextBlock
            {
                Text = notesText,
                FontSize = 13.5,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 21,
            },
        };

        var notesCard = new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14, 12, 14, 12),
            Background = new SolidColorBrush(Color.FromArgb(14, 128, 128, 128)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(32, 128, 128, 128)),
            BorderThickness = new Thickness(1),
            Child = notesScroll,
        };

        var progressBar = new ProgressBar
        {
            Minimum = 0,
            Maximum = 100,
            Value = 0,
            Visibility = Visibility.Collapsed,
        };

        var statusLabel = new TextBlock
        {
            FontSize = 12.5,
            TextAlignment = TextAlignment.Center,
            Foreground = blueBrush,
            Visibility = Visibility.Collapsed,
        };

        var panel = new StackPanel
        {
            Spacing = 12,
            MinWidth = 420,
            Padding = new Thickness(4, 6, 4, 2),
            Children =
            {
                iconCircle,
                pill,
                titleBlock,
                versionRow,
                notesCard,
                progressBar,
                statusLabel,
            },
        };

        var dialog = new ContentDialog
        {
            XamlRoot = xamlRoot,
            Content = panel,
            PrimaryButtonText = "Cập nhật ngay",
            SecondaryButtonText = "Để sau",
            DefaultButton = ContentDialogButton.Primary,
        };

        var isUpdating = false;
        CancellationTokenSource? downloadCts = null;

        dialog.SecondaryButtonClick += (_, args) =>
        {
            if (isUpdating && downloadCts is not null)
            {
                downloadCts.Cancel();
            }
        };

        dialog.PrimaryButtonClick += async (_, args) =>
        {
            if (isUpdating)
            {
                args.Cancel = true;
                return;
            }

            args.Cancel = true;
            isUpdating = true;
            downloadCts = new CancellationTokenSource();
            dialog.IsPrimaryButtonEnabled = false;
            dialog.SecondaryButtonText = "Hủy tải";
            dialog.IsSecondaryButtonEnabled = true;
            progressBar.Visibility = Visibility.Visible;
            progressBar.Value = 0;
            statusLabel.Visibility = Visibility.Visible;
            statusLabel.Foreground = blueBrush;
            statusLabel.Text = $"Đang kết nối & tải bản v{update.LatestVersion}...";

            try
            {
                var progress = new Progress<AppUpdateDownloadProgress>(p =>
                    mainWindow.DispatcherQueue.TryEnqueue(() =>
                    {
                        progressBar.Value = p.Percent;
                        if (!string.IsNullOrWhiteSpace(p.StatusMessage))
                        {
                            statusLabel.Text = p.StatusMessage;
                            return;
                        }

                        var recvMb = p.BytesReceived / (1024d * 1024d);
                        var totalMb = p.TotalBytes > 0 ? p.TotalBytes / (1024d * 1024d) : 0d;
                        var speedMb = p.BytesPerSecond / (1024d * 1024d);
                        statusLabel.Text = totalMb > 0
                            ? $"Đang tải v{update.LatestVersion}: {p.Percent:0}% ({recvMb:F1} / {totalMb:F1} MB · {speedMb:F1} MB/s)"
                            : $"Đang tải v{update.LatestVersion}: {recvMb:F1} MB ({speedMb:F1} MB/s)";
                    }));

                var token = downloadCts.Token;
                await Task.Run(() => updateService.DownloadAndApplyUpdateAsync(update, progress, token), token);
            }
            catch (OperationCanceledException)
            {
                isUpdating = false;
                dialog.IsPrimaryButtonEnabled = true;
                dialog.SecondaryButtonText = "Để sau";
                progressBar.Visibility = Visibility.Collapsed;
                statusLabel.Text = "Đã hủy tải bản cập nhật.";
            }
            catch (Exception ex)
            {
                isUpdating = false;
                dialog.IsPrimaryButtonEnabled = true;
                dialog.SecondaryButtonText = "Để sau";
                progressBar.Visibility = Visibility.Collapsed;
                statusLabel.Text = $"Lỗi cập nhật: {ex.Message}";
                statusLabel.Foreground = new SolidColorBrush(Color.FromArgb(255, 220, 38, 38));
            }
            finally
            {
                downloadCts?.Dispose();
                downloadCts = null;
            }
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
