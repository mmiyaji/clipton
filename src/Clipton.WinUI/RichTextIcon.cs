using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;

namespace Clipton.WinUI;

/// <summary>Lucide's official text-initial icon, outlined from its 2px rounded SVG strokes.
/// Source: https://github.com/lucide-icons/lucide/blob/main/icons/text-initial.svg.
/// ISC license and copyright in THIRD-PARTY-NOTICES; original SVG in docs/third-party.
/// </summary>
internal static class RichTextIcon
{
    internal const string Marker = "lucide:text-initial";
    // Source stroke-to-outline conversion preserves the Lucide 24px coordinate
    // system and rounded linecaps. The 0.01 source-pixel tolerance is smaller than
    // one physical pixel even at typical high-DPI UI icon sizes.
    private const string Outline = "F1M3,18L21,18C21.552,18 22,18.448 22,19 22,19.552 21.552,20 21,20L3,20C2.448,20 2,19.552 2,19 2,18.448 2.448,18 3,18z M15,11L21,11C21.552,11 22,11.448 22,12 22,12.552 21.552,13 21,13L15,13C14.448,13 14,12.552 14,12 14,11.448 14.448,11 15,11z M7,5.697L5.481,9 8.519,9 7,5.697z M15,4L21,4C21.552,4 22,4.448 22,5 22,5.552 21.552,6 21,6L15,6C14.448,6 14,5.552 14,5 14,4.448 14.448,4 15,4z M7,3L7.413,3.058 7.788,3.224 8.104,3.484 8.341,3.828 8.355,3.858 11.908,11.582C12.139,12.084 11.92,12.678 11.418,12.908 10.916,13.139 10.322,12.92 10.092,12.418L9.439,11 4.561,11 3.908,12.418C3.678,12.92 3.084,13.139 2.582,12.908 2.08,12.678 1.861,12.084 2.092,11.582L5.645,3.858 5.659,3.828 5.896,3.484 6.212,3.224 6.587,3.058 7,3z";
    internal static PathIcon Create(double size)
    {
        // WinUI Geometry objects cannot be attached to multiple PathIcons.
        // Parse the small, static vector once per actual icon instance so the
        // native popup, rich menu and history can coexist without sharing parents.
        var icon = (PathIcon)XamlReader.Load(
            $"<PathIcon xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" Data=\"{Outline}\" />");
        // PathIcon does not automatically scale source coordinates into Width/Height.
        icon.Data.Transform = new ScaleTransform { ScaleX = size / 24, ScaleY = size / 24 };
        icon.Width = size;
        icon.Height = size;
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.VerticalAlignment = VerticalAlignment.Center;
        return icon;
    }
}