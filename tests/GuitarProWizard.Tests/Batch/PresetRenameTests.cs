using System.Text.Json;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>The built-in presets are named by the result a player wants; the old names keep working with their old output.</summary>
public sealed class PresetRenameTests : IDisposable
{
    private const int ExpectedPresetCount = 40;

    /// <summary>Presets made after 1.2.2: they have no old name, so the rename table has no row for them.</summary>
    private static readonly string[] PresetsWithoutOldName = [BuiltInPresets.ConvertOnlyPresetName];
    private const int BarCount = 20;

    private const string OldGuitarBassDrums = "Split guitar, bass and drums separately";
    private const string OldEveryTrack = "Split every track separately";
    private const string OldEveryInstrument = "Split every instrument separately";
    private const string MergedPreset = "Practice parts of about 16 bars, repeats left out, one set of files per family";

    /// <summary>The rename table of the guide: old name, new name.</summary>
    public static TheoryData<string, string> RenameTable() => new()
    {
        { "Split + match + remove duplicates", "Practice parts of about 16 bars, repeats left out" },
        { "Every 4 bars", "Practice parts of 4 bars" },
        { "Every 8 bars", "Practice parts of 8 bars" },
        { "Every 16 bars", "Practice parts of 16 bars" },
        { "Every 32 bars", "Practice parts of 32 bars" },
        { "Practice loops: 4 bars, each once", "Practice parts of 4 bars, repeats left out" },
        { "Every beat", "Practice parts of 1 beat" },
        { "Every 2 beats", "Practice parts of 2 beats" },
        { "Every 2 beats, each once", "Practice parts of 2 beats, repeats left out" },
        { "Practice loops of 4 bars, repeats left out", "Practice parts of 4 bars, repeats left out" },
        { "Practice loops of 1 beat", "Practice parts of 1 beat" },
        { "Practice loops of 2 beats", "Practice parts of 2 beats" },
        { "Practice loops of 2 beats, repeats left out", "Practice parts of 2 beats, repeats left out" },
        { "By sections", "Practice parts by section" },
        { "Each section once", "Practice parts by section, repeats left out" },
        { "By repeats", "Practice parts between repeat signs" },
        { "By empty bars", "Practice parts cut at empty bars" },
        { "Equal parts", "Practice parts of equal length, 4 per song" },
        { "Printable practice sheets per instrument", "Printable practice sheets, one per family" },
        { "Printable practice sheets", "Printable practice sheets, whole band on one sheet" },
        { "1-bar riffs, each once in all songs", "1-bar riffs from all songs, repeats left out" },
        { "Remove duplicate Patterns", "Whole songs, repeats left out" },
        { "Remove duplicate Patterns in any key", "Whole songs, repeats left out in any key" },
        { "Whole song → MIDI", "Whole songs as MIDI files" },
        { "Whole song → Guitar Pro", "Whole songs as Guitar Pro files" },
        { "Whole song, repeats written out", "Whole songs, repeat signs written out" },
        { "Plain notes only", "Whole songs, plain notes only" },
        { "One file per instrument", "Whole songs, one file per family" },
        { "Whole songs, one file per instrument", "Whole songs, one file per family" },
        { "Printable practice sheets, one per instrument", "Printable practice sheets, one per family" },
        { "One file per track", "Whole songs, one file per track" },
        { OldGuitarBassDrums, MergedPreset },
        { OldEveryTrack, MergedPreset },
        { OldEveryInstrument, MergedPreset },
        { "Practice parts of about 16 bars, one set of files per instrument", MergedPreset },
        { "Practice parts of about 16 bars, repeats left out, one set of files per instrument", MergedPreset },
        { "Guitars only", "Whole songs, guitars only" },
        { "Bass only", "Whole songs, bass only" },
        { "Drums only", "Whole songs, drums only" },
        { "Backing track without guitars → MIDI", "MIDI backing track without guitars" },
        { "Backing track without bass → MIDI", "MIDI backing track without bass" },
        { "Backing track without drums → MIDI", "MIDI backing track without drums" },
        { "Split track by pitch", "Tracks split into low and high at middle C" },
        { "Merge tracks", "Guitar tracks merged into one track" },
        { "Standard track order", "Tracks in standard order" },
        { "Move every song to C/Am", "Songs moved to C Major" },
        { "Songs moved to C/Am", "Songs moved to C Major" },
        { "Retune to standard", "Songs retuned to standard tuning" },
        { "Retune to Drop D", "Songs retuned to Drop D" },
        { "Practice loops at 70, 85 and 100%", "Practice parts of 4 bars at 70, 85 and 100 percent speed" },
        { "Practice loops of 4 bars at 70, 85 and 100 percent speed", "Practice parts of 4 bars at 70, 85 and 100 percent speed" },
        { "Library catalog only", "Catalogue of all songs, no new song files" },
        { "Catalog of all songs, no new song files", "Catalogue of all songs, no new song files" },
    };

    private readonly TempFolder temp = new("presetrename");

    public void Dispose() => temp.Dispose();

    [Fact]
    public void ThreeSplitSeparatelyPresets_BecomeOne_SoTheCountIsTwoLess()
    {
        Assert.Equal(ExpectedPresetCount + PresetsWithoutOldName.Length, BuiltInPresets.Names.Count);
        Assert.Equal(ExpectedPresetCount + PresetsWithoutOldName.Length, BuiltInPresets.Names.Distinct().Count());
    }

    [Theory]
    [MemberData(nameof(RenameTable))]
    public void NewName_ResolvesAndIsDescribed(string oldName, string newName)
    {
        Assert.True(BuiltInPresets.Exists(newName), newName);
        Assert.Equal(newName, BuiltInPresets.Create(newName).PresetName);
        Assert.Equal(newName, PresetGuide.Describe(newName).Name);
        Assert.NotEqual(PresetGuide.MyPresetsGroup, PresetGuide.Describe(newName).Group);
        Assert.False(BuiltInPresets.Exists(oldName), oldName);
    }

    [Theory]
    [MemberData(nameof(RenameTable))]
    public void OldName_ResolvesToTheNewPresetWithTheOldSettings(string oldName, string newName)
    {
        Assert.Equal(newName, BuiltInPresets.RenamedTo(oldName));
        Assert.True(BuiltInPresets.IsReservedName(oldName));

        var fromOldName = BuiltInPresets.Create(oldName);

        Assert.Equal(newName, fromOldName.PresetName);
        if (newName != MergedPreset)
        {
            Assert.Equal(Json(BuiltInPresets.Create(newName)), Json(fromOldName));
        }
    }

    [Fact]
    public void NamesThatWereNeverBuiltIn_AreNotRenamed()
    {
        Assert.Null(BuiltInPresets.RenamedTo("My own preset"));
        Assert.Null(BuiltInPresets.RenamedTo(BuiltInPresets.DefaultPresetName));
        Assert.Null(BuiltInPresets.RenamedTo(BuiltInPresets.CustomPresetName));
    }

    [Fact]
    public void RenameTable_HasAnEntryForEveryOldBuiltInPreset()
    {
        var newNames = RenameTable().Select(row => (string)row[1]).Distinct().ToList();

        Assert.Equal(ExpectedPresetCount, newNames.Count);
        Assert.Equal(newNames.Order(), BuiltInPresets.Names.Except(PresetsWithoutOldName).Order());
    }

    [Fact]
    public void MergedPreset_HasOneSentence_AndTheGuideExplainsTheTwoGuitarExample()
    {
        string description = PresetGuide.Describe(MergedPreset).Description;

        Assert.StartsWith("Cuts each song into parts of about 16 bars, leaves out music that repeats, and saves a set of files for each kind of instrument (guitars, bass, drums …).", description, StringComparison.Ordinal);
        Assert.DoesNotContain("two guitar tracks", description);
    }

    [Fact]
    public void PrintAndRepeatPresets_AreDescribedOnTheirOwn()
    {
        Assert.DoesNotContain("the one above", PresetGuide.Describe(BuiltInPresets.PrintableSheetsPresetName).Description);
        Assert.DoesNotContain("the one above", PresetGuide.Describe("Whole songs, repeats left out in any key").Description);
        Assert.Contains("C major / A minor", PresetGuide.Describe("Songs moved to C Major").Description);
    }

    [Fact]
    public void DefaultPreset_SaysItLeavesOutMusicThatRepeatsInBlocksOfTwoBarsOrMore()
    {
        string description = PresetGuide.Describe(BuiltInPresets.DefaultPresetName).Description;

        Assert.Contains("leaves out music that repeats, in blocks of 2 bars or more", description);
        Assert.DoesNotContain("each riff once", description);
    }

    [Fact]
    public void WholeSongGuitarProPreset_NamesMidiAndTab()
    {
        string description = PresetGuide.Describe("Whole songs as Guitar Pro files").Description;

        Assert.Contains("MIDI", description);
        Assert.Contains("tab", description);
    }

    [Fact]
    public void DefaultPreset_KeepsItsSettings()
    {
        var settings = BuiltInPresets.Create(BuiltInPresets.DefaultPresetName);

        Assert.Equal(new WizardSettings().Split.BarsPerPart, settings.Split.BarsPerPart);
        Assert.Equal(Json(new WizardSettings { PresetName = BuiltInPresets.DefaultPresetName }), Json(settings));
    }

    [Theory]
    [InlineData(OldGuitarBassDrums)]
    [InlineData(OldEveryTrack)]
    [InlineData(OldEveryInstrument)]
    public async Task OldSplitSeparatelyName_MakesTheSameFilesAsBefore(string oldName)
    {
        string expectedOutput = Path.Combine(temp.Path, "expected");
        string actualOutput = Path.Combine(temp.Path, "actual");

        var expected = await RunTwoGuitarSong(OldSettings(oldName), expectedOutput);
        var actual = await RunTwoGuitarSong(BuiltInPresets.Create(oldName), actualOutput);

        Assert.NotEmpty(expected.Parts);
        Assert.Equal(Listing(expected, expectedOutput), Listing(actual, actualOutput));
        Assert.Equal(
            expected.Parts.Select(part => $"{part.Group}|{part.OriginalBars}"),
            actual.Parts.Select(part => $"{part.Group}|{part.OriginalBars}"));
    }

    [Fact]
    public async Task OnePerTrackAndOnePerFamilyOldNames_StillDifferOnTwoGuitars()
    {
        var perTrack = await RunTwoGuitarSong(BuiltInPresets.Create(OldEveryTrack), Path.Combine(temp.Path, "track"));
        var perFamily = await RunTwoGuitarSong(BuiltInPresets.Create(OldEveryInstrument), Path.Combine(temp.Path, "family"));

        Assert.Equal(["Bass", "Guitar", "Rhythm Guitar"], perTrack.Parts.Select(part => part.Group).Distinct().Order());
        Assert.Equal(["Bass", "Guitars"], perFamily.Parts.Select(part => part.Group).Distinct().Order());
    }

    /// <summary>The settings the three presets had before the merge, written out again so the test does not use the new code.</summary>
    private static WizardSettings OldSettings(string oldName)
    {
        var settings = new WizardSettings();
        switch (oldName)
        {
            case OldGuitarBassDrums:
                settings.Tracks.KeepTracks = "Guitars, Bass, Drums";
                settings.Tracks.OutputFiles = OutputFilesMode.OnePerFamily;
                break;
            case OldEveryTrack:
                settings.Tracks.OutputFiles = OutputFilesMode.OnePerTrack;
                break;
            default:
                settings.Tracks.OutputFiles = OutputFilesMode.OnePerFamily;
                break;
        }

        return settings;
    }

    private async Task<FileReport> RunTwoGuitarSong(WizardSettings settings, string output)
    {
        string input = Path.Combine(temp.Path, "in");
        Directory.CreateDirectory(input);
        string guitar = Bars(bar => $":4 {bar % 4}.6 {bar % 4 + 2}.6 r r");
        string rhythm = Bars(bar => $":4 {bar % 3}.5 r {bar % 3}.4 r");
        string bass = Bars(bar => $":4 {bar % 4}.4 r r r");
        var song = TrackSongs.Build($"\\track \"Guitar\" {guitar}", $"\\track \"Rhythm Guitar\" {rhythm}", $"{TrackSongs.BassTrack} {bass}");
        File.WriteAllBytes(Path.Combine(input, "two.gp"), TestSongs.ToGuitarProBytes(song));

        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = output;
        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);
        var file = result.Files.Single();
        Assert.Equal(FileStatus.Success, file.Status);
        return file;
    }

    private static List<string> Listing(FileReport file, string output) =>
        [.. file.Parts.SelectMany(part => part.Outputs).Select(path => Path.GetRelativePath(output, path)).Order()];

    private static string Json(WizardSettings settings) => JsonSerializer.Serialize(settings);

    private static string Bars(Func<int, string> barText) =>
        string.Join(" | ", Enumerable.Range(0, BarCount).Select(barText)) + " |";
}
