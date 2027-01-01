using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace Clipton.WinUI;

/// <summary>Two or more dialog actions, using native Buttons and equal-width cells.
/// Keep the primary action first and stack only when the localized labels cannot fit.</summary>
internal sealed class DialogActionRow : Panel
{
    private const double Spacing = 8;
    private bool _horizontal;

    internal static Button CreateAction(string text)
    {
        var button = new Button
        {
            Content = new TextBlock
            {
                Text = text,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center
            },
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        AutomationProperties.SetName(button, text);
        return button;
    }

    // The natural label width includes the native button chrome and text scale.
    // Equal cells prevent a long localized label shrinking the neighboring action.
    internal static bool FitsHorizontally(double availableWidth, double naturalCellWidth, int count)
        => count <= 1 || double.IsPositiveInfinity(availableWidth)
            || availableWidth >= (naturalCellWidth * count) + ((count - 1) * Spacing);

    protected override Size MeasureOverride(Size availableSize)
    {
        var count = Children.Count;
        if (count == 0) return new Size(0, 0);

        var naturalWidth = 0d;
        foreach (var child in Children)
        {
            child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            naturalWidth = System.Math.Max(naturalWidth, child.DesiredSize.Width);
        }

        _horizontal = FitsHorizontally(availableSize.Width, naturalWidth, count);
        var desiredWidth = _horizontal ? naturalWidth * count + (count - 1) * Spacing : naturalWidth;
        var width = System.Math.Min(desiredWidth, availableSize.Width);
        var cellWidth = _horizontal
            ? System.Math.Max(0, (width - (count - 1) * Spacing) / count)
            : width;
        var height = 0d;
        foreach (var child in Children)
        {
            child.Measure(new Size(cellWidth, double.PositiveInfinity));
            height = _horizontal ? System.Math.Max(height, child.DesiredSize.Height)
                : height + child.DesiredSize.Height;
        }
        if (!_horizontal) height += (count - 1) * Spacing;
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var count = Children.Count;
        if (count == 0) return finalSize;

        var cellWidth = _horizontal
            ? System.Math.Max(0, (finalSize.Width - (count - 1) * Spacing) / count)
            : finalSize.Width;
        var offset = 0d;
        foreach (var child in Children)
        {
            if (_horizontal)
            {
                child.Arrange(new Rect(offset, 0, cellWidth, finalSize.Height));
                offset += cellWidth + Spacing;
            }
            else
            {
                child.Arrange(new Rect(0, offset, cellWidth, child.DesiredSize.Height));
                offset += child.DesiredSize.Height + Spacing;
            }
        }

        return finalSize;
    }
}
