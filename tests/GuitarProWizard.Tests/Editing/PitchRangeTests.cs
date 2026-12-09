using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Tests.Editing;

public sealed class PitchRangeTests : IDisposable
{
    // A guitar (standard tuning, lowest string E2 = 40), a bass (E1 = 28), a piano (program 0) and drums.
    private const string Band = "\\title \"R\" . \\track \"Guitar\" \\instrument 25 :4 0.6 2.6 3.6 0.1 | "
        + "\\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4 3.4 2.3 0.3 | "
        + "\\track \"Piano\" \\instrument 0 :4 c4 d4 e4 f4 | "
        + "\\track \"Drums\" \\instrument percussion :4 36 42 38 46 |";

    private readonly TempFolder folder = new("pitchrange");

    public PitchRangeTests() => TrackRanges.Store = new TrackRangeStore(folder.Path);

    public void Dispose() => folder.Dispose();

    private static Score Song() => TestSongs.FromAlphaTex(Band);

    // The Recycle Bin is faked: an old file is deleted.
    private static SongSaver Saver() => new(path => { File.Delete(path); return ""; }, _ => true, null, false);

    private static EditorScreen Open(Score score, string path = "") => new(new EditorSong(score, path, SongPlace.New, [], []));

    // The app reads a Guitar Pro file back as it was written; a MIDI file comes back as the same tracks (a new read of the song stands in for it).
    private static Score Reread(string path) => path.EndsWith(".mid", StringComparison.Ordinal) ? Song() : ScoreReader.LoadFile(path);

    [Fact]
    public void Default_ComesFromTheInstrumentFamily_AStringedTrackReachesItsLowestOpenString_ADrumTrackHasNone()
    {
        var score = Song();

        Assert.Equal(new PitchRange(40, 88), TrackRanges.Of(score.Tracks[0]));
        Assert.Equal(new PitchRange(28, 67), TrackRanges.Of(score.Tracks[1]));
        Assert.Equal(new PitchRange(21, 108), TrackRanges.Of(score.Tracks[2]));
        Assert.Null(TrackRanges.Of(score.Tracks[3]));

        Assert.True(new SetTuningCommand(0, [36, 43, 48, 53, 57, 62], 0, TuningKeep.Frets).Apply(score).Success);
        Assert.Equal(new PitchRange(36, 88), TrackRanges.Of(score.Tracks[0]));
    }

    [Fact]
    public void Set_StoresTheRangeAndUndoGivesTheDefaultBack_RedoSetsItAgain()
    {
        var screen = Open(Song());
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = screen.Apply(new SetPitchRangeCommand(0, new PitchRange(45, 76)));

        Assert.True(result.Success, result.Message);
        Assert.Equal(new PitchRange(45, 76), TrackRanges.Of(screen.Score.Tracks[0]));
        Assert.Equal("E2 to E6", TrackRanges.DefaultOf(screen.Score.Tracks[0])!.Words);
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Null(TrackRanges.Custom(screen.Score.Tracks[0]));
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.True(screen.Redo().Success);
        Assert.Equal(new PitchRange(45, 76), TrackRanges.Custom(screen.Score.Tracks[0]));
    }

    [Fact]
    public void Set_RefusesALowAboveTheHigh_ADrumTrack_AndARangeThatIsAlreadySet()
    {
        var score = Song();

        Assert.False(new SetPitchRangeCommand(0, new PitchRange(80, 40)).Apply(score).Success);
        Assert.False(new SetPitchRangeCommand(0, new PitchRange(-1, 40)).Apply(score).Success);
        Assert.Equal("A drum track has no pitch range.", new SetPitchRangeCommand(3, new PitchRange(30, 60)).Apply(score).Message);
        Assert.Equal("The track already has its default range.", new SetPitchRangeCommand(0, null).Apply(score).Message);
        Assert.True(new SetPitchRangeCommand(0, new PitchRange(30, 60)).Apply(score).Success);
        Assert.Equal("The range is already F#1 to C4.", new SetPitchRangeCommand(0, new PitchRange(30, 60)).Apply(score).Message);
    }

    [Theory]
    [InlineData("song.gp")]
    [InlineData("song.mid")]
    public void SavedRange_SurvivesSaveAndReopenOfTheFile_AndTheDefaultLeavesNoEntry(string fileName)
    {
        var screen = Open(Song());
        Assert.True(screen.Apply(new SetPitchRangeCommand(0, new PitchRange(45, 76))).Success);
        string path = Path.Combine(folder.Path, fileName);

        Assert.Equal("", Saver().Save(screen.Score, path));
        var reopened = Open(Reread(path), path);

        Assert.Equal(new PitchRange(45, 76), TrackRanges.Custom(reopened.Score.Tracks[0]));
        Assert.Null(TrackRanges.Custom(reopened.Score.Tracks[1]));

        Assert.True(screen.Undo().Success);
        Assert.Equal("", Saver().Save(screen.Score, path));
        Assert.Null(TrackRanges.Custom(Open(Reread(path), path).Score.Tracks[0]));
    }
}
