using LinhKienPCGiaSi.WindowsInstaller.App.Navigation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace LinhKienPCGiaSi.WindowsInstaller.App.Views;

/// <summary>Simple placeholder page for modules not yet implemented in Phase 1C.</summary>
public sealed partial class ModulePlaceholderPage : Page
{
    public ModulePlaceholderPage()
    {
        InitializeComponent();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);

        if (e.Parameter is NavigationItemDescriptor descriptor)
        {
            Layout.Description = descriptor.Subtitle;
            SectionBadge.Content = descriptor.Section;
        }
    }
}
