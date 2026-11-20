using GuitarProWizard.Core.Batch;

namespace GuitarProWizard.App.ViewModels;

/// <summary>One chip on the results card: a reason songs were skipped and how many songs it holds ("Already there 5 songs").</summary>
public sealed record ReasonChip(string Label, int Songs)
{
    /// <summary>What a screen reader reads for the chip.</summary>
    public override string ToString() => $"{Label} {ResultWords.Songs(Songs)}";
}
