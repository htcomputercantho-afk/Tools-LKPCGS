using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace LinhKienPCGiaSi.WindowsInstaller.App.Controls;

/// <summary>
/// Standardized page content layout shared across Dashboard, Logs, Settings and all future modules.
/// Keeps consistent padding, max width, description/actions row, main content and supporting section.
/// </summary>
public sealed partial class PageContentLayout : UserControl
{
    public static readonly DependencyProperty DescriptionProperty =
        DependencyProperty.Register(
            nameof(Description),
            typeof(string),
            typeof(PageContentLayout),
            new PropertyMetadata(string.Empty, OnLayoutPropertyChanged));

    public static readonly DependencyProperty HeaderActionsProperty =
        DependencyProperty.Register(
            nameof(HeaderActions),
            typeof(object),
            typeof(PageContentLayout),
            new PropertyMetadata(null, OnLayoutPropertyChanged));

    public static readonly DependencyProperty MainContentProperty =
        DependencyProperty.Register(
            nameof(MainContent),
            typeof(object),
            typeof(PageContentLayout),
            new PropertyMetadata(null));

    public static readonly DependencyProperty SupportingContentProperty =
        DependencyProperty.Register(
            nameof(SupportingContent),
            typeof(object),
            typeof(PageContentLayout),
            new PropertyMetadata(null, OnLayoutPropertyChanged));

    public static readonly DependencyProperty IsBusyProperty =
        DependencyProperty.Register(
            nameof(IsBusy),
            typeof(bool),
            typeof(PageContentLayout),
            new PropertyMetadata(false, OnBusyPropertyChanged));

    public PageContentLayout()
    {
        InitializeComponent();
        UpdateSectionVisibility();
    }

    public string Description
    {
        get => (string)GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    public object? HeaderActions
    {
        get => GetValue(HeaderActionsProperty);
        set => SetValue(HeaderActionsProperty, value);
    }

    public object? MainContent
    {
        get => GetValue(MainContentProperty);
        set => SetValue(MainContentProperty, value);
    }

    public object? SupportingContent
    {
        get => GetValue(SupportingContentProperty);
        set => SetValue(SupportingContentProperty, value);
    }

    public bool IsBusy
    {
        get => (bool)GetValue(IsBusyProperty);
        set => SetValue(IsBusyProperty, value);
    }

    public bool IsNotBusy => !IsBusy;

    private static void OnBusyPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PageContentLayout layout)
        {
            layout.Bindings.Update();
        }
    }

    private static void OnLayoutPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PageContentLayout layout)
        {
            layout.UpdateSectionVisibility();
        }
    }

    private void UpdateSectionVisibility()
    {
        var hasDesc = !string.IsNullOrWhiteSpace(Description);
        DescriptionText.Visibility = hasDesc ? Visibility.Visible : Visibility.Collapsed;
        IntroRow.Visibility = hasDesc || HeaderActions is not null ? Visibility.Visible : Visibility.Collapsed;
        SupportingPresenter.Visibility = SupportingContent is not null ? Visibility.Visible : Visibility.Collapsed;
    }
}
