using LinhKienPCGiaSi.WindowsInstaller.App.Views;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml.Controls;

namespace LinhKienPCGiaSi.WindowsInstaller.App.Navigation;

public sealed class NavigationService(ILogger<NavigationService> logger) : INavigationService
{
    private static readonly Dictionary<string, (Type PageType, NavigationItemDescriptor Descriptor)> Routes =
        new(StringComparer.Ordinal)
        {
            [PageKeys.Dashboard] = (
                typeof(DashboardPage),
                new NavigationItemDescriptor(
                    PageKeys.Dashboard,
                    "TỔNG QUAN",
                    "Tổng quan",
                    "Tổng hợp trạng thái hệ thống, phần cứng và sức khỏe ổ cứng theo thời gian thực.")),
            [PageKeys.WindowsInstaller] = (
                typeof(WindowsInstallerPage),
                new NavigationItemDescriptor(
                    PageKeys.WindowsInstaller,
                    "CÔNG CỤ",
                    "Cài đặt Windows",
                    "Quy trình chuẩn bị cài đặt Windows sạch trực tiếp qua WinPE tự động.")),
            [PageKeys.BasicApps] = (
                typeof(AppInstallerPage),
                new NavigationItemDescriptor(
                    PageKeys.BasicApps,
                    "CÔNG CỤ",
                    "Cài ứng dụng cơ bản",
                    "Cài đặt nhanh phần mềm cơ bản và Microsoft Office trực tiếp trên Windows hiện tại.")),
            [PageKeys.Debloat] = (
                typeof(DebloatPage),
                new NavigationItemDescriptor(
                    PageKeys.Debloat,
                    "CÔNG CỤ",
                    "Dọn app rác",
                    "Gỡ bỏ app quảng cáo, app chạy nền dư thừa để giảm tốn RAM trên Windows.")),
            [PageKeys.Utilities] = (
                typeof(UtilitiesPage),
                new NavigationItemDescriptor(
                    PageKeys.Utilities,
                    "CÔNG CỤ",
                    "Tiện ích",
                    "Tắt BitLocker, tắt Windows Update (giữ Microsoft Store) và tắt/bật Windows Defender.")),
            [PageKeys.Logs] = (
                typeof(LogsPage),
                new NavigationItemDescriptor(
                    PageKeys.Logs,
                    "HỆ THỐNG",
                    "Nhật ký",
                    "Theo dõi lịch sử sự kiện và hoạt động của ứng dụng.")),
            [PageKeys.Settings] = (
                typeof(SettingsPage),
                new NavigationItemDescriptor(
                    PageKeys.Settings,
                    "HỆ THỐNG",
                    "Cài đặt",
                    "Cấu hình ứng dụng và thông tin phiên bản.")),
        };

    private Frame? _frame;

    public event EventHandler<NavigationItemDescriptor>? Navigated;

    public string? CurrentKey { get; private set; }

    public NavigationItemDescriptor? CurrentItem { get; private set; }

    public void Initialize(Frame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        _frame = frame;
    }

    public bool NavigateTo(string pageKey)
    {
        if (_frame is null)
        {
            throw new InvalidOperationException("NavigationService has not been initialized with a Frame.");
        }

        if (!Routes.TryGetValue(pageKey, out var route))
        {
            logger.LogWarning("Không tìm thấy trang '{PageKey}'.", pageKey);
            return false;
        }

        if (pageKey == CurrentKey)
        {
            return false;
        }

        if (!_frame.Navigate(route.PageType, route.Descriptor))
        {
            return false;
        }

        CurrentKey = pageKey;
        CurrentItem = route.Descriptor;
        Navigated?.Invoke(this, route.Descriptor);
        logger.LogInformation("Đã chuyển sang mục {PageKey}.", pageKey);
        return true;
    }
}
