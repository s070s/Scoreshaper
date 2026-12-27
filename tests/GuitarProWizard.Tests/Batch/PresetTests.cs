using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Sheets;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>Runs every built-in preset on a small band song (guitar, bass, drums) and a guitar-only song.</summary>
public sealed class PresetTests : IDisposable
{
    private const int BarCount = 24;
    private const string BandSong = "band.gp";
    private const string GuitarSong = "solo.gp";

    private readonly TempFolder temp = new("presets");
    private readonly string input;
    private readonly string output;

    public PresetTests()
    {
        input = Path.Combine(root, "in");
        output = Path.Combine(root, "out");
        Directory.CreateDirectory(input);
        File.WriteAllBytes(Path.Combine(input, BandSong), TestSongs.ToGuitarProBytes(Band()));
        var guitarFrets = Enumerable.Range(0, BarCount).Select(bar => bar % 4).ToArray();
        File.WriteAllBytes(Path.Combine(input, GuitarSong), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(guitarFrets)));
    }

    public void Dispose() => temp.Dispose();

    private string root => temp.Path;

    public static TheoryData<string> PresetNames()
    {
        var names = new TheoryData<string>();
        foreach (string name in BuiltInPresets.Names)
        {
            names.Add(name);
        }

        return names;
    }

    [Theory]
    [MemberData(nameof(PresetNames))]
    public async Task EveryPreset_IsValidAndWritesCheckedFiles(string preset)
    {
        Assert.Empty(SettingsValidator.Validate(BuiltInPresets.Create(preset), checkFolders: false));

        var result = await Run(preset);

        var failures = result.Files.Where(file => file.Status == FileStatus.Failed)
            .Select(file => $"{file.RelativePath}: {file.Reason} {string.Join(" ", file.Details)}").ToList();
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
        var band = result.Files.Single(file => file.RelativePath == BandSong);
        Assert.Equal(FileStatus.Success, band.Status);
        var outputs = band.Parts.SelectMany(part => part.Outputs).ToList();
        if (BuiltInPresets.Create(preset).Output.Format == OutputFormat.CatalogOnly)
        {
            Assert.Empty(outputs);
            Assert.True(File.Exists(Path.Combine(result.ReportFolder, Core.Library.CatalogWriter.HtmlFileName)));
            return;
        }

        Assert.NotEmpty(outputs);
        Assert.All(outputs, path => Assert.True(File.Exists(path), path));
        var presetSettings = BuiltInPresets.Create(preset);
        var allowed = OutputFormats.ExtensionsFor(presetSettings.Output.Format, presetSettings.Sheets.MakeSheets);
        Assert.All(outputs, path => Assert.Contains(Path.GetExtension(path), allowed));
    }

    [Theory]
    [InlineData("Guitars only", "Guitar")]
    [InlineData("Bass only", "Bass")]
    [InlineData("Drums only", "Drums")]
    [InlineData("Backing track without guitars → MIDI", "Bass, Drums")]
    [InlineData("Backing track without bass → MIDI", "Guitar, Drums")]
    [InlineData("Backing track without drums → MIDI", "Guitar, Bass")]
    public async Task TrackPresets_KeepTheRightTracks(string preset, string expectedTracks)
    {
        var result = await Run(preset);

        var band = result.Files.Single(file => file.RelativePath == BandSong);
        Assert.All(band.Parts, part => Assert.Equal(expectedTracks, part.Tracks));
    }

    [Fact]
    public async Task GuitarBassDrumsSeparately_MakesOneSetOfPartsPerFamily()
    {
        var result = await Run("Split guitar, bass and drums separately");

        var band = result.Files.Single(file => file.RelativePath == BandSong);
        var families = band.Parts.Select(part => part.Tracks).Distinct().Order().ToList();
        Assert.Equal(["Bass", "Drums", "Guitars"], families);
        Assert.True(Directory.Exists(Path.Combine(output, "band", "Drums")));
    }

    [Fact]
    public async Task PrintableSheetsPerInstrument_MakesASheetForEachKindOfInstrument()
    {
        var result = await Run(BuiltInPresets.PrintableSheetsPerInstrumentPresetName);

        var band = result.Files.Single(file => file.RelativePath == BandSong);
        var families = band.Parts.Select(part => part.Tracks).Distinct().Order().ToList();
        Assert.Equal(["Bass", "Drums", "Guitars"], families);
        Assert.All(band.Parts.Where(part => part.Outputs.Count > 0), part => Assert.Contains(part.Outputs, path => path.EndsWith(SheetWriter.Extension, StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public async Task EveryTrackSeparately_MakesOneSetOfPartsPerTrackWithoutATrackList()
    {
        var result = await Run("Split every track separately");

        var band = result.Files.Single(file => file.RelativePath == BandSong);
        var tracks = band.Parts.Select(part => part.Tracks).Distinct().Order().ToList();
        Assert.Equal(["Bass", "Drums", "Guitar"], tracks);
    }

    [Fact]
    public async Task EveryTwoBeats_MakesHalfBarParts()
    {
        var result = await Run("Every 2 beats");

        var solo = result.Files.Single(file => file.RelativePath == GuitarSong);
        Assert.Equal(BarCount * 2, solo.Parts.Count);
        Assert.Equal("1 (beats 1-2)", solo.Parts[0].OriginalBars);
        Assert.Equal("1 (beats 3-4)", solo.Parts[1].OriginalBars);
    }

    [Theory]
    [InlineData("Practice parts of 1 beat")]
    [InlineData("Practice parts of 2 beats")]
    public void BeatPresets_WriteGuitarProOnlyAndSayTheyMakeManySmallFiles(string preset)
    {
        Assert.Equal(OutputFormat.GuitarPro, BuiltInPresets.Create(preset).Output.Format);
        Assert.Contains("many small files", PresetGuide.Describe(preset).Description);
    }

    [Fact]
    public void PresetDescriptions_SayGuitarProAndMidiExactlyWhenThePresetSavesBoth()
    {
        foreach (string preset in BuiltInPresets.Names)
        {
            bool savesBoth = BuiltInPresets.Create(preset).Output.Format == OutputFormat.GuitarProAndMidi;
            Assert.Equal(savesBoth, PresetGuide.Describe(preset).Description.Contains("Guitar Pro and MIDI", StringComparison.Ordinal));
        }

        Assert.Contains("Guitar Pro and MIDI", PresetGuide.Describe(BuiltInPresets.DefaultPresetName).Description);
    }

    [Fact]
    public void PresetDescriptions_SayThatRepeatsAreLeftOutExactlyWhenTheyAre()
    {
        const string SaysSo = "is left out|repeats left out|each once|once in all|leaves out (music|bars)";

        var wrong = BuiltInPresets.Names.Where(preset =>
        {
            bool leavesOut = BuiltInPresets.Create(preset).Duplicates.Mode != DuplicateRemovalMode.Off;
            string words = preset + " " + PresetGuide.Describe(preset).Description;
            return leavesOut != System.Text.RegularExpressions.Regex.IsMatch(words, SaysSo);
        });

        Assert.Empty(wrong);
    }

    [Fact]
    public void PresetInfo_ReadsAsItsNameForAScreenReader()
    {
        // A drop-down entry is read by its ToString; the record's default text would be "PresetInfo { Name = ... }".
        foreach (string preset in BuiltInPresets.Names)
        {
            Assert.Equal(preset, PresetGuide.Describe(preset).ToString());
        }
    }

    [Fact]
    public void PresetDescriptions_UseUsSpellingAndNoProgramWords()
    {
        foreach (string preset in BuiltInPresets.Names)
        {
            string description = PresetGuide.Describe(preset).Description;
            Assert.DoesNotContain("practise", description, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Pattern", description, StringComparison.Ordinal);
        }

        Assert.Contains("leaves out music that repeats, in blocks of 2 bars or more", PresetGuide.Describe(BuiltInPresets.DefaultPresetName).Description);
    }

    [Theory]
    [InlineData("Drums only")]
    [InlineData("Backing track without guitars → MIDI")]
    public async Task SongWithNothingToKeep_IsSkippedNotFailed(string preset)
    {
        var result = await Run(preset);

        var solo = result.Files.Single(file => file.RelativePath == GuitarSong);
        Assert.Equal(FileStatus.Skipped, solo.Status);
        Assert.Contains("nothing to save", solo.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task PracticeLoops_KeepEachLoopWholeAndDropRepeatedLoops()
    {
        // A riff "A B A B" twice: each 4-bar loop must keep all 4 bars; the second loop is the same as the first.
        File.WriteAllBytes(Path.Combine(input, "loop.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(0, 2, 0, 2, 0, 2, 0, 2)));

        var result = await Run("Practice loops: 4 bars, each once");

        var parts = result.Files.Single(file => file.RelativePath == "loop.gp").Parts;
        Assert.Equal(["1-4", "5-8"], parts.Select(part => part.OriginalBars));
        Assert.Equal([FileStatus.Success, FileStatus.Skipped], parts.Select(part => part.Status));
        Assert.Equal("", parts[0].RemovedDuplicates);
    }

    [Fact]
    public async Task TrackWithoutNotes_IsSkippedWithAClearReason()
    {
        var silentDrums = TrackSongs.Build("\\track \"Guitar\" :4 0.6 2.6 r r |", "\\track \"Drums\" \\instrument percussion :4 r r r r |");
        File.WriteAllBytes(Path.Combine(input, "silent.gp"), TestSongs.ToGuitarProBytes(silentDrums));

        var result = await Run("Drums only");

        var silent = result.Files.Single(file => file.RelativePath == "silent.gp");
        Assert.Equal(FileStatus.Skipped, silent.Status);
        Assert.StartsWith("Nothing to save", silent.Reason);
    }

    /// <summary>
    /// Runs the preset. Songs with an unclear key ("Move to key" presets) get their first possible key picked and are
    /// run again, like a musician would do with Choose keys; their second results replace the first ones.
    /// </summary>
    private async Task<BatchResult> Run(string preset)
    {
        var settings = BuiltInPresets.Create(preset);
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = output;
        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);
        var waiting = result.SongsNeedingKeyChoice.ToList();
        if (waiting.Count == 0)
        {
            return result;
        }

        foreach (var file in waiting)
        {
            settings.Input.KeyChoices.Add(new KeyChoice { File = file.RelativePath, Key = file.Facts!.Key.Candidates[0].Text });
        }

        var second = await new BatchProcessor().RunAsync(
            settings, false, null, CancellationToken.None, waiting.Select(file => file.RelativePath).ToList());
        result.Files = result.Files.Select(file => second.Files.FirstOrDefault(again => again.RelativePath == file.RelativePath) ?? file).ToList();
        return result;
    }

    /// <summary>Guitar, bass and drums with a 4-bar riff that repeats, so Patterns and duplicates are found.</summary>
    private static Score Band()
    {
        string guitar = Bars(bar => $":4 {bar % 4}.6 {bar % 4 + 2}.6 {bar % 4 + 3}.5 r");
        string bass = Bars(bar => $":4 {bar % 4}.4 {bar % 4}.4 r r");
        string drums = Bars(_ => ":4 36 38 42 38");
        return TrackSongs.Build(
            $"\\track \"Guitar\" {guitar}",
            $"{TrackSongs.BassTrack} {bass}",
            $"\\track \"Drums\" \\instrument percussion {drums}");
    }

    private static string Bars(Func<int, string> barText) =>
        string.Join(" | ", Enumerable.Range(0, BarCount).Select(barText)) + " |";

    private const string LowNoteSentence = "A song with a note lower than the new lowest string fails and is not written; most songs in lower tunings do.";
    private const string BeatHeldSentence = "where a note other than a drum hit is held over the beat, the part is longer";
    private const string BeatLeftOverSentence = "Beats left over stay with the piece before them, and at a bar line every part ends.";
    private const string SectionLengthSentence = "A section shorter than 4 bars joins its neighbour, and one longer than 32 bars is cut into shorter parts.";

    [Theory]
    [InlineData("Songs retuned to standard tuning", LowNoteSentence)]
    [InlineData("Songs retuned to Drop D", LowNoteSentence)]
    [InlineData("Guitar tracks merged into one track", "A song whose guitars need more than four voices in a bar, or do not fit on the first guitar's strings, fails.")]
    [InlineData("Songs moved to C Major", "A song with a guitar or bass note that cannot be played after the move fails.")]
    [InlineData("Practice parts of 1 beat", BeatHeldSentence)]
    [InlineData("Practice parts of 1 beat", BeatLeftOverSentence)]
    [InlineData("Practice parts of 2 beats", BeatHeldSentence)]
    [InlineData("Practice parts of 2 beats", BeatLeftOverSentence)]
    [InlineData("Practice parts of 2 beats, repeats left out", BeatHeldSentence)]
    [InlineData("Practice parts of 2 beats, repeats left out", BeatLeftOverSentence)]
    [InlineData("Practice parts by section", SectionLengthSentence)]
    [InlineData("Practice parts by section, repeats left out", SectionLengthSentence)]
    [InlineData(BuiltInPresets.PrintableSheetsPresetName, SectionLengthSentence)]
    [InlineData(BuiltInPresets.PrintableSheetsPerInstrumentPresetName, SectionLengthSentence)]
    public void PresetDescriptions_SayWhatChangesTheResult(string preset, string sentence) =>
        Assert.Contains(sentence, PresetGuide.Describe(preset).Description, StringComparison.Ordinal);

    [Theory]
    [InlineData(BuiltInPresets.PrintableSheetsPerInstrumentPresetName)]
    [InlineData(BuiltInPresets.FilesPerInstrumentPresetName)]
    public void FilesPerFamily_SavedBeforeSilentPartsWereLeftOut_OpenWithThemLeftOut(string preset)
    {
        var saved = BuiltInPresets.Create(preset);
        saved.Split.LeaveOutSilentParts = false;
        new SettingsStore(temp.Path).SaveLast(saved);

        var loaded = new SettingsStore(temp.Path).LoadLast();

        Assert.True(loaded.Split.LeaveOutSilentParts);
        Assert.Equal(preset, loaded.PresetName);
        Assert.Contains("Parts without a note are left out.", PresetGuide.Describe(preset).Description);
    }

    [Fact]
    public void CustomSettings_KeepSilentParts()
    {
        var saved = BuiltInPresets.Create(BuiltInPresets.FilesPerInstrumentPresetName);
        saved.PresetName = BuiltInPresets.CustomPresetName;
        saved.Split.LeaveOutSilentParts = false;
        new SettingsStore(temp.Path).SaveLast(saved);

        Assert.False(new SettingsStore(temp.Path).LoadLast().Split.LeaveOutSilentParts);
    }

    [Fact]
    public void TheMergedGuitarsPreset_SaysThatASlideMovesTheOtherGuitarToo()
    {
        string description = PresetGuide.Describe("Guitar tracks merged into one track").Description;

        Assert.Contains("a slide or bend of one guitar then also moves the notes of the other guitars", description, StringComparison.Ordinal);
    }
}
