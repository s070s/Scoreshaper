namespace GuitarProWizard.Core.Pitch;

/// <summary>The scale names every scale list offers (tool dialogs and the Fretboard pane), in the order of <see cref="ScaleTable.All"/>.</summary>
public static class ScaleCatalog
{
    public static IReadOnlyList<string> Names { get; } = [.. ScaleTable.All.Select(scale => scale.Name)];
}
