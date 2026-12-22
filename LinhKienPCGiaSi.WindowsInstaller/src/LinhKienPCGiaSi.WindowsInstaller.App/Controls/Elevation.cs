using System.Numerics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace LinhKienPCGiaSi.WindowsInstaller.App.Controls;

/// <summary>
/// Attached property wrapper around <see cref="UIElement.Translation"/> (Z-axis) and <see cref="ThemeShadow"/>
/// so elevation tokens can be applied declaratively in XAML Styles.
/// </summary>
public static class Elevation
{
    public static readonly DependencyProperty DepthProperty =
        DependencyProperty.RegisterAttached(
            "Depth",
            typeof(double),
            typeof(Elevation),
            new PropertyMetadata(0d, OnDepthChanged));

    public static double GetDepth(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (double)element.GetValue(DepthProperty);
    }

    public static void SetDepth(DependencyObject element, double value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(DepthProperty, value);
    }

    private static void OnDepthChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement element || e.NewValue is not double depth)
        {
            return;
        }

        var current = element.Translation;
        element.Translation = new Vector3(current.X, current.Y, (float)depth);
        element.Shadow = depth > 0 ? new ThemeShadow() : null;
    }
}
