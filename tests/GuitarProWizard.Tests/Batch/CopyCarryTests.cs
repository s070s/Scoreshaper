using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>What is kept for an exact copy goes over to the file that stays, when the copy goes to the Recycle Bin.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class CopyCarryTests : IDisposable
{
    private const string Riff = "\\title \"Riff\" . :4 7.6 10.6 7.5 9.5 | 7.4 9.4 7.3 r |";
    private const string Kept = "Alpha.gp";
    private const string Copy = "Alpha copy a.gp";
    private const string SecondCopy = "Alpha copy b.gp";

    private readonly TempFolder temp = new("copycarry");
    private readonly string input;
    private readonly string storeFolder;
    private readonly PartStore parts;
    private readonly TrackColourStore colours;
    private readonly TrackRangeStore ranges;
    private readonly BackingAudioStore audio;

    public CopyCarryTests()
    {
        input = Path.Combine(temp.Path, "in");
        storeFolder = Path.Combine(temp.Path, "stores");
        Directory.CreateDirectory(input);
        Directory.CreateDirectory(storeFolder);
        parts = new PartStore(storeFolder);
        colours = new TrackColourStore(storeFolder);
        ranges = new TrackRangeStore(storeFolder);
        audio = new BackingAudioStore(storeFolder);
    }

    public void Dispose() => temp.Dispose();

    private string SongPath(string name) => Path.Combine(input, name);

    private void AddSongs(params string[] names)
    {
        byte[] bytes = TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex(Riff));
        foreach (string name in names)
        {
            File.WriteAllBytes(SongPath(name), bytes);
        }
    }

    private void KeepEverythingFor(string name, int colour)
    {
        var score = TestSongs.FromAlphaTex(Riff);
        Assert.Equal("", SongParts.Add(score, "Lead", out _));
        TrackColours.Set(score.Tracks[0], colour);
        TrackRanges.Set(score.Tracks[0], new PitchRange(36, 80 + colour));
        parts.Save(SongPath(name), score);
        colours.Save(SongPath(name), score);
        ranges.Save(SongPath(name), score);
        audio.Save(SongPath(name), Path.Combine(temp.Path, "take.mp3"), colour);
    }

    private Score Opened(string name)
    {
        var score = TestSongs.FromAlphaTex(Riff);
        parts.Load(SongPath(name), score);
        colours.Load(SongPath(name), score);
        ranges.Load(SongPath(name), score);
        return score;
    }

    private void AssertHasEverything(string name, int colour)
    {
        var score = Opened(name);
        Assert.Equal("Lead", Assert.Single(SongParts.Of(score)).Name);
        Assert.Equal(colour, TrackColours.Of(score.Tracks[0]));
        Assert.Equal(80 + colour, TrackRanges.Custom(score.Tracks[0])!.High);
        Assert.Equal(colour, audio.Load(SongPath(name))!.OffsetSeconds);
    }

    private WizardSettings Settings(CopyMode mode = CopyMode.RecycleBin)
    {
        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");
        settings.Library.ExactCopies = mode;
        return settings;
    }

    /// <summary>A run whose moves delete the temporary file (or give the problem), so the real Recycle Bin is never touched.</summary>
    private async Task<BatchResult> RunAsync(WizardSettings settings, bool previewOnly = false, string moveProblem = "")
    {
        var processor = new BatchProcessor(
            songStores: new MovedSongs(parts, colours, ranges, audio),
            moveToRecycleBin: path =>
            {
                if (moveProblem.Length == 0)
                {
                    File.Delete(path);
                }

                return moveProblem;
            });
        using (new RecycleBinQuestion(_ => true).Use())
        {
            return await processor.RunAsync(settings, previewOnly, null, CancellationToken.None);
        }
    }

    [Fact]
    public async Task MovedCopy_GivesTheKeptFileItsPartsColoursRangesAndAudio_AndKeepsItsOwnEntries()
    {
        AddSongs(Kept, Copy);
        KeepEverythingFor(Copy, 3);

        var result = await RunAsync(Settings());

        Assert.False(File.Exists(SongPath(Copy)));
        AssertHasEverything(Kept, 3);
        AssertHasEverything(Copy, 3);
        Assert.DoesNotContain(result.Files.SelectMany(file => file.Warnings), warning => warning.StartsWith("The copy had", StringComparison.Ordinal));
    }

    [Fact]
    public async Task KeptFileWithEntriesOfItsOwn_KeepsThem_AndItsRowSaysSo()
    {
        AddSongs(Kept, Copy);
        KeepEverythingFor(Kept, 1);
        KeepEverythingFor(Copy, 3);

        var result = await RunAsync(Settings());

        AssertHasEverything(Kept, 1);
        var row = Assert.Single(result.Files, file => file.RelativePath == Kept);
        Assert.Contains("The copy had its own parts or colours; restore it from the Recycle Bin to see them.", row.Warnings);
    }

    [Fact]
    public async Task TwoCopies_TheFirstOneWithEntriesGivesThem()
    {
        AddSongs(Kept, Copy, SecondCopy);
        KeepEverythingFor(Copy, 2);
        KeepEverythingFor(SecondCopy, 5);

        await RunAsync(Settings());

        AssertHasEverything(Kept, 2);
    }

    [Theory]
    [InlineData(nameof(CopyMode.Skip), false, "")]
    [InlineData(nameof(CopyMode.Keep), false, "")]
    [InlineData(nameof(CopyMode.RecycleBin), true, "")]
    [InlineData(nameof(CopyMode.RecycleBin), false, "Windows could not move it.")]
    public async Task CopyThatIsNotMoved_ChangesNothing(string mode, bool previewOnly, string moveProblem)
    {
        AddSongs(Kept, Copy);
        KeepEverythingFor(Copy, 3);
        var settings = Settings(Enum.Parse<CopyMode>(mode));
        settings.Input.KeyChoices.Add(new KeyChoice { File = Copy, Key = "D/Bm" });

        var result = await RunAsync(settings, previewOnly, moveProblem);

        Assert.Empty(SongParts.Of(Opened(Kept)));
        Assert.Null(TrackColours.Of(Opened(Kept).Tracks[0]));
        Assert.Null(audio.Load(SongPath(Kept)));
        Assert.Empty(result.CarriedKeys);
    }

    [Fact]
    public async Task KeyOfTheMovedCopy_IsUsedInTheSameRun_AndHandedBack()
    {
        AddSongs(Kept, Copy);
        var settings = Settings();
        settings.Pitch.Mode = TransposeMode.ToKey;
        settings.Pitch.TargetKey = "A/F#m";
        settings.Input.KeyChoices.Add(new KeyChoice { File = Copy, Key = "D/Bm", Stamp = KeyChoice.StampOf(SongPath(Copy)) });

        var result = await RunAsync(settings);

        Assert.Empty(result.SongsNeedingKeyChoice);
        var carried = Assert.Single(result.CarriedKeys);
        Assert.Equal((Kept, "D/Bm"), (carried.File, carried.Key));
        Assert.True(carried.IsCurrentFor(SongPath(Kept)));
    }

    [Fact]
    public void ACopyWithoutEntries_WritesNothing()
    {
        AddSongs(Kept, Copy);

        bool isDifferent = new MovedSongs(parts, colours, ranges, audio).Carry(SongPath(Copy), SongPath(Kept));

        Assert.False(isDifferent);
        Assert.Empty(Directory.GetFiles(storeFolder));
    }
}
