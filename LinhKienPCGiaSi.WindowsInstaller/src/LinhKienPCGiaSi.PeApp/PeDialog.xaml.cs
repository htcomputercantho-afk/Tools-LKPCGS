using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace LinhKienPCGiaSi.PeApp;

public enum PeDialogKind
{
    Info,
    Success,
    Warning,
    Error,
    Confirm,
}

public partial class PeDialog : Window
{
    public PeDialog(string title, string message, PeDialogKind kind, string primaryText = "Đóng", string? cancelText = null)
    {
        InitializeComponent();
        TitleText.Text = title;
        MessageText.Text = message;
        PrimaryBtn.Content = primaryText;

        if (!string.IsNullOrWhiteSpace(cancelText))
        {
            CancelBtn.Content = cancelText;
            CancelBtn.Visibility = Visibility.Visible;
        }

        ApplyTheme(kind);
    }

    private void ApplyTheme(PeDialogKind kind)
    {
        var (accent, badgeBg, glyphFg, glyph) = kind switch
        {
            PeDialogKind.Success => ("#16A34A", "#DCFCE7", "#15803D", "✓"),
            PeDialogKind.Warning => ("#D97706", "#FEF3C7", "#B45309", "!"),
            PeDialogKind.Error => ("#DC2626", "#FEE2E2", "#B91C1C", "✕"),
            PeDialogKind.Confirm => ("#0284C7", "#E0F2FE", "#0369A1", "?"),
            _ => ("#2563EB", "#DBEAFE", "#1D4ED8", "i"),
        };

        AccentBar.Background = BrushFromHex(accent);
        IconBadge.Background = BrushFromHex(badgeBg);
        IconGlyph.Foreground = BrushFromHex(glyphFg);
        IconGlyph.Text = glyph;

        if (kind == PeDialogKind.Error || kind == PeDialogKind.Warning || kind == PeDialogKind.Success)
        {
            PrimaryBtn.Background = BrushFromHex(accent);
        }
    }

    private static SolidColorBrush BrushFromHex(string hex) =>
        (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;

    private void OnHeaderMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void OnPrimaryClick(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    public static void Info(Window? owner, string title, string message) =>
        ShowDialogCore(owner, title, message, PeDialogKind.Info, "Đã hiểu");

    public static void Success(Window? owner, string title, string message) =>
        ShowDialogCore(owner, title, message, PeDialogKind.Success, "Hoàn tất");

    public static void Warning(Window? owner, string title, string message) =>
        ShowDialogCore(owner, title, message, PeDialogKind.Warning, "Đã hiểu");

    public static void Error(Window? owner, string title, string message) =>
        ShowDialogCore(owner, title, message, PeDialogKind.Error, "Đóng");

    public static bool Confirm(Window? owner, string title, string message, string yesText = "Xác nhận", string noText = "Hủy") =>
        ShowDialogCore(owner, title, message, PeDialogKind.Confirm, yesText, noText);

    private static bool ShowDialogCore(
        Window? owner,
        string title,
        string message,
        PeDialogKind kind,
        string primaryText,
        string? cancelText = null)
    {
        var dlg = new PeDialog(title, message, kind, primaryText, cancelText);
        if (owner is not null && owner.IsLoaded)
        {
            dlg.Owner = owner;
        }
        else
        {
            dlg.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        return dlg.ShowDialog() == true;
    }
}
