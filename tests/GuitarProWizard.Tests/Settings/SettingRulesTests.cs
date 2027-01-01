using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.SettingsChecks;

/// <summary>Which settings change nothing, and what the pages say about it.</summary>
public class SettingRulesTests
{
    [Fact]
    public void MatchOctaves_IsNotUsedWithMatchTransposed()
    {
        Assert.Equal("", SettingRules.OctaveMatchReason(false));
        Assert.Equal("Match transposed is on, which includes octaves.", SettingRules.OctaveMatchReason(true));
    }

    [Fact]
    public void KeepRepeatsWhole_IsNotUsedOnceRepeatsAreWrittenOut()
    {
        Assert.Equal("", SettingRules.KeepRepeatsReason(false));
        Assert.Equal("Not used while \"Write out repeats\" is on.", SettingRules.KeepRepeatsReason(true));
        var split = new SplitSettings { WriteOutRepeats = true, KeepRepeatBlocksWhole = false };
        Assert.DoesNotContain("between repeat signs", ResultSentences.Split(split), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(OutputFormat.GuitarProAndMidi, "")]
    [InlineData(OutputFormat.GuitarPro, "")]
    [InlineData(OutputFormat.Midi, "Lyrics,ChordNames,SectionMarkers,Texts")]
    [InlineData(OutputFormat.MusicXml, "Lyrics,ChordNames,SectionMarkers,Dynamics,Texts")]
    [InlineData(OutputFormat.TextTab, "Lyrics,SectionMarkers,Dynamics,Texts")]
    public void Notation_ASwitchThatReachesNoFileHasAReason(OutputFormat format, string withoutEffect)
    {
        KeepSwitch[] all = Enum.GetValues<KeepSwitch>();

        Assert.Equal(withoutEffect, string.Join(",", all.Where(one => SettingRules.NotationReason(one, format, makeSheets: false).Length > 0)));
        Assert.All(all, one => Assert.Equal("", SettingRules.NotationReason(one, format, makeSheets: true)));
    }

    [Theory]
    [InlineData(OutputFormat.Midi, "the new files keep the notes and dynamics and playing techniques.", "A MIDI file does not hold them.")]
    [InlineData(OutputFormat.MusicXml, "the new files keep the notes and playing techniques.", "A MusicXML file does not hold them.")]
    [InlineData(OutputFormat.TextTab, "the new files keep the notes and chords and playing techniques.", "A text tab does not hold them.")]
    public void Notation_TheResultLineNamesOnlyWhatTheFileHolds(OutputFormat format, string start, string reason)
    {
        Assert.StartsWith(start, ResultSentences.Notation(new KeepSettings(), new SheetSettings { MakeSheets = false }, format));
        Assert.Equal(reason, SettingRules.NotationReason(KeepSwitch.Lyrics, format, makeSheets: false));
    }

    [Fact]
    public void CatalogueOnly_EveryPageAboutSongFilesSaysThatNoneAreWritten()
    {
        const string none = "not used while Save as is Catalogue only (Output page); no song files are written.";

        Assert.Equal(none, ResultSentences.ForSongFiles(OutputFormat.CatalogOnly, ResultSentences.Split(new SplitSettings())));
        Assert.Equal("kept", ResultSentences.ForSongFiles(OutputFormat.Midi, "kept"));
    }

    [Fact]
    public void CatalogueOnly_DoesNotCheckTheNumbersOfThePagesItSwitchesOff()
    {
        var settings = new WizardSettings { Output = { Format = OutputFormat.CatalogOnly }, Split = { BarsPerPart = 0 }, Match = { MinimumPatternBars = 0 } };

        Assert.DoesNotContain(SettingsValidator.Validate(settings, checkFolders: false), problem => problem.Field.StartsWith("Split.", StringComparison.Ordinal)
            || problem.Field.StartsWith("Match.", StringComparison.Ordinal));
    }

    [Fact]
    public void When_ShowsWithWholeSongOnlyWhileARowIsSavedWithAfterSplit()
    {
        var before = new TrackOperationSettings { When = OperationTiming.BeforeSplit };
        var after = new TrackOperationSettings { When = OperationTiming.AfterSplit };

        Assert.True(SettingRules.ShowsWhen(SplitMethod.EveryNBars, [before]));
        Assert.False(SettingRules.ShowsWhen(SplitMethod.WholeSong, [before]));
        Assert.True(SettingRules.ShowsWhen(SplitMethod.WholeSong, [before, after]));
    }

    [Fact]
    public void TheOrderSentence_NamesTheTwoRoundsOnlyWhenTheRowsDiffer()
    {
        var before = new TrackOperationSettings { When = OperationTiming.BeforeSplit };
        var after = new TrackOperationSettings { When = OperationTiming.AfterSplit };

        Assert.Equal("Changes are done from top to bottom.", SettingRules.ChangeOrderText([]));
        Assert.Equal("Changes are done from top to bottom.", SettingRules.ChangeOrderText([after, after]));
        Assert.Equal("Changes are done from top to bottom: first the ones before the split, then the ones after it.",
            SettingRules.ChangeOrderText([after, before]));
    }

    [Fact]
    public void NoShownTextOfTheSettings_SaysByRepeats()
    {
        Assert.DoesNotContain("Text=\"By repeats\"", AppSource.File("SettingsPage.xaml"));
        Assert.DoesNotContain("Name=\"By repeats\"", AppSource.File("SettingsPage.xaml"));
        Assert.DoesNotContain("\\\"By repeats\\\" cannot", AppSource.File("ViewModels", "SettingsViewModel.cs"));
        Assert.Equal("every stretch between repeat signs becomes a part.",
            ResultSentences.Split(new SplitSettings { Method = SplitMethod.ByRepeats, MinimumBarsPerPart = 1 }));
    }

    [Fact]
    public void TheSettingsPage_GreysTheSwitchesAndThePages()
    {
        string page = AppSource.File("SettingsPage.xaml");

        Assert.All(["UsesOctaveMatch", "UsesKeepRepeats", "UsesLyrics", "UsesChordNames", "UsesSectionMarkers", "UsesDynamics", "UsesPlayingTechniques"],
            (string name) => Assert.Contains($"IsEnabled=\"{{Binding Settings.{name}}}\"", page, StringComparison.Ordinal));
        Assert.Equal(5, page.Split("<StackPanel IsEnabled=\"{Binding Settings.WritesSongFiles}\">").Length - 1);
        Assert.Contains("Text=\"{Binding Settings.ChangeOrderText}\"", page);
        Assert.Contains("Text=\"Tick the tracks that go into the new files.\"", page);
    }
}
