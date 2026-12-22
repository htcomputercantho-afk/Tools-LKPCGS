using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace LinhKienPCGiaSi.WindowsInstaller.App.Views;

/// <summary>
/// Developer-only window launched with <c>--design-system-preview</c> to inspect tokens and control styles.
/// Does not affect MainWindow or production navigation.
/// </summary>
public sealed partial class DesignSystemPreviewWindow : Window
{
    public DesignSystemPreviewWindow()
    {
        InitializeComponent();
        Title = "Design System Preview — Linh Kiện PC Giá Sỉ Windows Installer";
        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
        if (File.Exists(iconPath))
        {
            AppWindow.SetIcon(iconPath);
        }
    }

    private async void OnOpenDialogClick(object sender, RoutedEventArgs e)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = RootGrid.XamlRoot,
            Style = (Style)Application.Current.Resources["AppContentDialogStyle"],
            Title = "Xác nhận mẫu (Preview)",
            Content = "Đây là hộp thoại ContentDialog mẫu sử dụng AppContentDialogStyle. Không có thao tác hệ thống nào được thực hiện.",
            PrimaryButtonText = "Đồng ý",
            CloseButtonText = "Đóng",
            DefaultButton = ContentDialogButton.Primary,
        };

        var result = await dialog.ShowAsync();
        DialogResultText.Text = result == ContentDialogResult.Primary
            ? "Kết quả hộp thoại: Đồng ý."
            : "Kết quả hộp thoại: Đã đóng.";
    }
}
