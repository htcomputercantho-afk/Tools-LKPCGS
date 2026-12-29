using LinhKienPCGiaSi.WindowsInstaller.App.Services;
using LinhKienPCGiaSi.WindowsInstaller.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using WinRT.Interop;

namespace LinhKienPCGiaSi.WindowsInstaller.App.Views;

public sealed partial class WindowsInstallerPage : Page
{
    public WindowsInstallerPage()
    {
        ViewModel = App.GetService<WindowsInstallerViewModel>();
        InitializeComponent();
        Loaded += (_, _) =>
        {
            if (ViewModel.Disks.Count == 0)
            {
                ViewModel.LoadDisksCommand.Execute(null);
            }
        };
    }

    public WindowsInstallerViewModel ViewModel { get; }

    private async void OnBrowseImageClick(object sender, RoutedEventArgs e)
    {
        var mainWindow = App.GetService<MainWindow>();
        var hwnd = WindowNative.GetWindowHandle(mainWindow);
        var selectedPath = NativeFileDialog.ShowOpenWindowsImageDialog(hwnd);
        if (!string.IsNullOrWhiteSpace(selectedPath))
        {
            await ViewModel.LoadImageFileAsync(selectedPath);
        }
    }

    private void OnBrowseDownloadFolderClick(object sender, RoutedEventArgs e)
    {
        var mainWindow = App.GetService<MainWindow>();
        var hwnd = WindowNative.GetWindowHandle(mainWindow);
        var folder = NativeFileDialog.ShowSelectFolderDialog(hwnd);
        if (!string.IsNullOrWhiteSpace(folder))
        {
            ViewModel.DownloadFolder = folder;
        }
    }

    private void OnImageDragOver(object sender, DragEventArgs e)
    {
        if (e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            e.AcceptedOperation = DataPackageOperation.Copy;
            e.DragUIOverride.Caption = "Thả tệp ISO / WIM / ESD vào đây";
        }
    }

    private async void OnImageDrop(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return;
        }

        var items = await e.DataView.GetStorageItemsAsync();
        var file = items.OfType<StorageFile>().FirstOrDefault(f =>
            f.FileType.Equals(".iso", StringComparison.OrdinalIgnoreCase)
            || f.FileType.Equals(".wim", StringComparison.OrdinalIgnoreCase)
            || f.FileType.Equals(".esd", StringComparison.OrdinalIgnoreCase));

        if (file is not null)
        {
            await ViewModel.LoadImageFileAsync(file.Path);
        }
    }

    private async void OnPreviewPlanClick(object sender, RoutedEventArgs e)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Style = (Style)Application.Current.Resources["AppContentDialogStyle"],
            Title = "Kịch bản cài đặt Windows (Xem trước)",
            Content = BuildSummaryDialogContent(isConfirmMode: false),
            CloseButtonText = "Đóng",
            DefaultButton = ContentDialogButton.None,
        };

        await dialog.ShowAsync();
    }

    private async void OnStagingDryRunClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var result = await ViewModel.RunStagingDryRunAsync();
            var textBlock = new TextBlock
            {
                Text = $"Thư mục Staging: {result.StagingFolder}\n"
                    + $"Driver trích từ máy: {result.ExportedHostDriverCount} gói · Driver Intel VMD/AMD tích hợp: {result.BundledDriverCount} gói\n"
                    + $"Mã thoát Dry-Run: {result.DryRunExitCode}\n\n"
                    + result.DryRunOutput,
                FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas"),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true,
            };

            var scroll = new ScrollViewer
            {
                MaxHeight = 420,
                Content = textBlock,
            };

            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Style = (Style)Application.Current.Resources["AppContentDialogStyle"],
                Title = result.DryRunExitCode == 0
                    ? "Kết quả Staging & Test Dry-Run (An toàn 100%)"
                    : "Kết quả Staging & Test Dry-Run (Có lỗi)",
                Content = scroll,
                CloseButtonText = "Đóng",
                DefaultButton = ContentDialogButton.Close,
            };

            await dialog.ShowAsync();
        }
        catch (Exception ex)
        {
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Style = (Style)Application.Current.Resources["AppContentDialogStyle"],
                Title = "Lỗi kiểm tra Staging Dry-Run",
                Content = ex.Message,
                CloseButtonText = "Đóng",
                DefaultButton = ContentDialogButton.Close,
            };

            await dialog.ShowAsync();
        }
    }

    private void OnPartitionRepeaterSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (sender is not ItemsRepeater repeater ||
            repeater.Layout is not UniformGridLayout layout ||
            repeater.ItemsSource is not System.Collections.ICollection items ||
            items.Count == 0 ||
            e.NewSize.Width <= 0)
        {
            return;
        }

        var count = items.Count;
        var spacing = layout.MinColumnSpacing;
        var ideal = (e.NewSize.Width - Math.Max(0, count - 1) * spacing - 8) / count;
        layout.MinItemWidth = Math.Max(180, Math.Floor(ideal));
    }

    private void OnProportionalBarSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (sender is not ItemsRepeater repeater ||
            repeater.ItemsSource is not System.Collections.Generic.IReadOnlyList<ViewModels.InstallerPartitionItem> parts ||
            parts.Count == 0 ||
            e.NewSize.Width <= 0)
        {
            return;
        }

        const double gap = 2.0;
        var usableWidth = Math.Max(20.0, e.NewSize.Width - Math.Max(0, parts.Count - 1) * gap);
        var totalBytes = Math.Max(1.0, parts.Sum(p => (double)Math.Max(1L, p.SizeBytes)));

        var widths = new double[parts.Count];
        var used = 0.0;
        var maxIdx = 0;
        for (var i = 0; i < parts.Count; i++)
        {
            if (parts[i].SizeBytes > parts[maxIdx].SizeBytes)
            {
                maxIdx = i;
            }

            var w = Math.Max(8.0, Math.Floor(usableWidth * (parts[i].SizeBytes / totalBytes)));
            widths[i] = w;
            used += w;
        }

        // Give any remainder or take overflow from the largest partition so the bar fills 100%.
        widths[maxIdx] = Math.Max(8.0, widths[maxIdx] + (usableWidth - used));
        for (var i = 0; i < parts.Count; i++)
        {
            parts[i].ProportionalBarWidth = widths[i];
        }
    }

    private async void OnStartWinPeDeployClick(object sender, RoutedEventArgs e)
    {
        var confirmDialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Style = (Style)Application.Current.Resources["AppContentDialogStyle"],
            Title = "Xác nhận bắt đầu cài đặt Windows",
            Content = BuildSummaryDialogContent(isConfirmMode: true),
            PrimaryButtonText = "Xác nhận & Bắt đầu cài đặt",
            CloseButtonText = "Hủy",
            DefaultButton = ContentDialogButton.Primary,
        };

        if (await confirmDialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        try
        {
            var prepared = await ViewModel.PrepareWinPeDeploymentAsync();
            if (prepared is null)
            {
                return;
            }

            var rebootDialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Style = (Style)Application.Current.Resources["AppContentDialogStyle"],
                Title = "Đã sẵn sàng khởi động vào WinPE",
                Content = BuildRebootReadyContent(),
                PrimaryButtonText = "Khởi động lại & Cài ngay",
                CloseButtonText = "Hủy & Dọn dẹp",
                DefaultButton = ContentDialogButton.Primary,
            };

            if (await rebootDialog.ShowAsync() == ContentDialogResult.Primary)
            {
                await ViewModel.CommitBcdAndRebootAsync(prepared);
            }
            else
            {
                await ViewModel.CleanupStagingAsync(prepared);
            }
        }
        catch (Exception ex)
        {
            var errDialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Style = (Style)Application.Current.Resources["AppContentDialogStyle"],
                Title = "Lỗi chuẩn bị triển khai WinPE",
                Content = ex.Message,
                CloseButtonText = "Đóng",
                DefaultButton = ContentDialogButton.None,
            };

            await errDialog.ShowAsync();
        }
    }

    private StackPanel BuildSummaryDialogContent(bool isConfirmMode)
    {
        var res = Application.Current.Resources;
        var root = new StackPanel { Spacing = 14, MinWidth = 480 };

        // Top info / warning banner
        var banner = new Border
        {
            Background = (Microsoft.UI.Xaml.Media.Brush)res[isConfirmMode ? "WarningSubtleBrush" : "InfoSubtleBrush"],
            BorderBrush = (Microsoft.UI.Xaml.Media.Brush)res[isConfirmMode ? "WarningBrush" : "InfoBrush"],
            BorderThickness = new Thickness(1),
            CornerRadius = (CornerRadius)res["RadiusMedium"],
            Padding = new Thickness(12, 10, 12, 10),
        };
        var bannerGrid = new Grid { ColumnSpacing = 10 };
        bannerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bannerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var icon = new FontIcon
        {
            FontFamily = (Microsoft.UI.Xaml.Media.FontFamily)res["AppIconFontFamily"],
            Glyph = isConfirmMode ? "\uE7BA" : "\uE946",
            FontSize = 16,
            Foreground = (Microsoft.UI.Xaml.Media.Brush)res[isConfirmMode ? "WarningBrush" : "InfoBrush"],
            VerticalAlignment = VerticalAlignment.Center,
        };
        var bannerText = new TextBlock
        {
            Text = isConfirmMode
                ? "Sau khi chuẩn bị xong WinPE & BCD, máy tính sẽ khởi động lại vào WinPE để xóa các phân vùng đã chọn và cài đặt Windows mới."
                : "Chế độ xem trước an toàn: chưa thực thi xóa phân vùng hay ghi BCD khởi động.",
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12.5,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = (Microsoft.UI.Xaml.Media.Brush)res[isConfirmMode ? "WarningBrush" : "InfoBrush"],
        };
        Grid.SetColumn(icon, 0);
        Grid.SetColumn(bannerText, 1);
        bannerGrid.Children.Add(icon);
        bannerGrid.Children.Add(bannerText);
        banner.Child = bannerGrid;
        root.Children.Add(banner);

        // Structured summary card
        var card = new Border
        {
            Background = (Microsoft.UI.Xaml.Media.Brush)res["SurfaceSecondaryBrush"],
            BorderBrush = (Microsoft.UI.Xaml.Media.Brush)res["BorderSubtleBrush"],
            BorderThickness = new Thickness(1),
            CornerRadius = (CornerRadius)res["RadiusMedium"],
            Padding = new Thickness(14),
        };

        var grid = new Grid { ColumnSpacing = 14, RowSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(145) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var selectedApps = ViewModel.BasicApps.Where(a => a.IsSelected).Select(a => a.DisplayName).ToList();
        var extras = new List<string>();
        if (ViewModel.AutoBackupAndRestoreDrivers)
        {
            extras.Add("Backup/Restore Driver");
        }
        if (ViewModel.AutoDisableBitLocker)
        {
            extras.Add("Tắt BitLocker");
        }
        if (ViewModel.BypassWin11Requirements)
        {
            extras.Add("Bypass Win 11 (TPM/Secure Boot)");
        }
        if (selectedApps.Count > 0)
        {
            extras.Add($"Cài {selectedApps.Count} app ({string.Join(", ", selectedApps)})");
        }
        if (ViewModel.InstallOffice && ViewModel.SelectedOfficeEdition is not null)
        {
            extras.Add(ViewModel.SelectedOfficeEdition.DisplayName);
        }

        var rows = new (string Label, string Value, string ValueBrushKey)[]
        {
            ("Bộ cài Windows", ViewModel.SummaryImageText, "TextPrimaryBrush"),
            ("Ổ cứng đích", ViewModel.SummaryDiskText, "TextPrimaryBrush"),
            ("Chuẩn Boot", ViewModel.FirmwareAlignmentBadgeText, "TextPrimaryBrush"),
            ("Phương án Staging", ViewModel.SummaryStagingText, "BrandPrimaryBrush"),
            ("Phân vùng sẽ xóa", ViewModel.SummaryDeleteText, "ErrorBrush"),
            ("Phân vùng bảo vệ", ViewModel.SummaryProtectText, "SuccessBrush"),
            ("Tự động kèm theo", extras.Count > 0 ? string.Join(" · ", extras) : "Không có", "TextPrimaryBrush"),
        };

        for (var i = 0; i < rows.Length; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var lbl = new TextBlock
            {
                Text = rows[i].Label,
                FontSize = 12.5,
                Foreground = (Microsoft.UI.Xaml.Media.Brush)res["TextSecondaryBrush"],
            };
            var val = new TextBlock
            {
                Text = rows[i].Value,
                FontSize = 12.5,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                Foreground = (Microsoft.UI.Xaml.Media.Brush)res[rows[i].ValueBrushKey],
            };
            Grid.SetRow(lbl, i);
            Grid.SetColumn(lbl, 0);
            Grid.SetRow(val, i);
            Grid.SetColumn(val, 1);
            grid.Children.Add(lbl);
            grid.Children.Add(val);
        }

        card.Child = grid;
        root.Children.Add(card);
        return root;
    }

    private static StackPanel BuildRebootReadyContent()
    {
        var res = Application.Current.Resources;
        var root = new StackPanel { Spacing = 12, MinWidth = 440 };

        var banner = new Border
        {
            Background = (Microsoft.UI.Xaml.Media.Brush)res["SuccessSubtleBrush"],
            BorderBrush = (Microsoft.UI.Xaml.Media.Brush)res["SuccessBrush"],
            BorderThickness = new Thickness(1),
            CornerRadius = (CornerRadius)res["RadiusMedium"],
            Padding = new Thickness(12, 10, 12, 10),
        };
        banner.Child = new TextBlock
        {
            Text = "Đã hoàn tất chuẩn bị bộ cài, tích hợp driver Intel VMD/AMD RAID, đóng gói winpe-lkpcgs.wim và cấu hình BCD khởi động 1 lần.",
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12.5,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = (Microsoft.UI.Xaml.Media.Brush)res["SuccessBrush"],
        };
        root.Children.Add(banner);

        root.Children.Add(new TextBlock
        {
            Text = "Bấm \"Khởi động lại ngay\" để máy tự động boot vào WinPE tiến hành cài đặt Windows sạch.",
            TextWrapping = TextWrapping.Wrap,
            FontSize = 13,
            Foreground = (Microsoft.UI.Xaml.Media.Brush)res["TextPrimaryBrush"],
        });

        return root;
    }
}
