using Microsoft.UI.Xaml.Controls;

namespace LinhKienPCGiaSi.WindowsInstaller.App.Navigation;

public static class PageKeys
{
    public const string Dashboard = "Dashboard";
    public const string WindowsInstaller = "WindowsInstaller";
    public const string BasicApps = "BasicApps";
    public const string Debloat = "Debloat";
    public const string Utilities = "Utilities";
    public const string Logs = "Logs";
    public const string Settings = "Settings";
}

/// <summary>Metadata describing a navigation destination for breadcrumb and header title.</summary>
public sealed record NavigationItemDescriptor(
    string Key,
    string Section,
    string Title,
    string Subtitle);

public interface INavigationService
{
    event EventHandler<NavigationItemDescriptor>? Navigated;

    string? CurrentKey { get; }

    NavigationItemDescriptor? CurrentItem { get; }

    void Initialize(Frame frame);

    /// <summary>Navigates to the page registered under <paramref name="pageKey"/>. Returns false if unknown or already current.</summary>
    bool NavigateTo(string pageKey);
}
