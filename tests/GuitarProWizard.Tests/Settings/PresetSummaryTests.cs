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
    public void CatalogueOnly_IsSpelledAsOnTheSettingsPages()
    {
        var settings = BuiltInPresets.Create("Every 8 bars");
        settings.Output.Format = OutputFormat.CatalogOnly;

        Assert.Contains("catalogue only", PresetSummary.Of(settings));
    }

    private static WizardSettings EveryEightBars(Action<WizardSettings> change)
    {
        var settings = BuiltInPresets.Create("Every 8 bars");
        change(settings);
        return settings;
    }

    private static string OwnTuning(string notes) => PresetSummary.Of(EveryEightBars(settings =>
    {
        settings.Pitch.Retune = RetuneTarget.Custom;
        settings.Pitch.CustomTuning = notes;
    }));

    [Fact]
    public void TwoOwnTunings_ListTheirNotes()
    {
        Assert.Equal("Every 8 bars, tuning C2 F2 A#2 D#3 G3 C4", OwnTuning("C2 F2 A#2 D#3 G3 C4"));
        Assert.Equal("Every 8 bars, tuning B1 E2 A2 D3 F#3 B3", OwnTuning("B1 E2 A2 D3 F#3 B3"));
    }

    [Theory]
    [InlineData("70, 85, 100", "Every 8 bars, at 70, 85, 100%")]
    [InlineData("50 100", "Every 8 bars, at 50, 100%")]
    [InlineData("100", "Every 8 bars")]
    public void PracticeSpeeds_AreListedWhenTheyAreNotTheStartValue(string speeds, string line) =>
        Assert.Equal(line, PresetSummary.Of(EveryEightBars(settings => settings.Practice.Speeds = speeds)));

    [Fact]
    public void KeptTracksAndOneFileEach_AreListed()
    {
        Assert.Equal("Every 8 bars, keeps Guitars", PresetSummary.Of(EveryEightBars(settings => settings.Tracks.KeepTracks = "Guitars")));
        Assert.Equal("Every 8 bars, one file per track", PresetSummary.Of(EveryEightBars(settings => settings.Tracks.OutputFiles = OutputFilesMode.OnePerTrack)));
        Assert.Equal("Every 8 bars, one file per family", PresetSummary.Of(EveryEightBars(settings => settings.Tracks.OutputFiles = OutputFilesMode.OnePerFamily)));
    }

    [Theory]
    [InlineData("tunings")]
    [InlineData("keys")]
    [InlineData("slowest tempo")]
    [InlineData("fastest tempo")]
    [InlineData("lowest level")]
    [InlineData("highest level")]
    public void ASetLibraryFilter_IsSaid(string filter)
    {
        var settings = EveryEightBars(changed =>
        {
            var library = changed.Library;
            library.Tunings = filter == "tunings" ? "Drop D" : "";
            library.Keys = filter == "keys" ? "E Minor" : "";
            library.MinimumTempo = filter == "slowest tempo" ? 100 : 0;
            library.MaximumTempo = filter == "fastest tempo" ? 90 : 0;
            library.MinimumLevel = filter == "lowest level" ? 3 : SongLevels.Lowest;
            library.MaximumLevel = filter == "highest level" ? 5 : SongLevels.Highest;
        });

        Assert.Equal("Every 8 bars, only some songs", PresetSummary.Of(settings));
    }

    [Fact]
    public void TwoDifferentPresets_GetDifferentDescriptions()
    {
        Assert.NotEqual(PresetSummary.Of(BuiltInPresets.Create("Every 4 bars")), PresetSummary.Of(BuiltInPresets.Create("Whole song → MIDI")));
    }
}
