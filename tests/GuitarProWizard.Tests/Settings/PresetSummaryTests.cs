using GuitarProWizard.Core.Settings;

// Not namespace ...Tests.Settings: that name would hide the "Settings" variables of the other tests.
namespace GuitarProWizard.Tests.SettingsChecks;

/// <summary>The one-line description of a saved preset lists its main choices.</summary>
public sealed class PresetSummaryTests
{
    [Fact]
    public void SplitSheetsAndRetune_AreListedInOrder()
    {
        var settings = BuiltInPresets.Create("Every 8 bars");
        settings.Sheets.MakeSheets = true;
        settings.Pitch.Retune = RetuneTarget.DropD;

        Assert.Equal("Every 8 bars, PDF sheets, Drop D", PresetSummary.Of(settings));
    }

    [Fact]
    public void SingleBarBeatPartAndSemitone_UseTheSingularForm()
    {
        var bar = BuiltInPresets.Create("Every 4 bars");
        bar.Split.BarsPerPart = 1;
        bar.Pitch.Mode = TransposeMode.BySemitones;
        bar.Pitch.Semitones = 1;
        var beat = BuiltInPresets.Create("Every beat");
        beat.Split.BeatsPerPart = 1;
        var parts = BuiltInPresets.Create("Equal parts");
        parts.Split.NumberOfParts = 1;

        Assert.Equal("Every bar, +1 semitone", PresetSummary.Of(bar));
        Assert.StartsWith("Every beat", PresetSummary.Of(beat), StringComparison.Ordinal);
        Assert.StartsWith("1 part", PresetSummary.Of(parts), StringComparison.Ordinal);
    }

    [Fact]
    public void TwoDifferentPresets_GetDifferentDescriptions()
    {
        Assert.NotEqual(PresetSummary.Of(BuiltInPresets.Create("Every 4 bars")), PresetSummary.Of(BuiltInPresets.Create("Whole song → MIDI")));
    }
}
