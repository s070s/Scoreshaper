using System.Windows.Controls;

namespace GuitarProWizard.App;

/// <summary>The look of a place while something is dragged over it, so it shows it takes the drop: the accent border, and the hover tint.</summary>
internal static class DropHighlight
{
    /// <summary>Without <paramref name="tints"/> only the border changes. The place's own colours come from its style, so clearing gives them back.</summary>
    public static void Show(Border place, bool isOver, bool tints = true)
    {
        if (!isOver)
        {
            place.ClearValue(Border.BorderBrushProperty);
            place.ClearValue(Border.BackgroundProperty);
            return;
        }

        place.SetResourceReference(Border.BorderBrushProperty, "AccentTextFillColorPrimaryBrush");
        if (tints)
        {
            place.SetResourceReference(Border.BackgroundProperty, "ControlFillColorSecondaryBrush");
        }
    }
}
