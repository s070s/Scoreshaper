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
    public void TwoDifferentPresets_GetDifferentDescriptions()
    {
        Assert.NotEqual(PresetSummary.Of(BuiltInPresets.Create("Every 4 bars")), PresetSummary.Of(BuiltInPresets.Create("Whole song → MIDI")));
    }
}
