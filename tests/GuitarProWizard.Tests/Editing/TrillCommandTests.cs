using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

public class TrillCommandTests
{
    // A5 on the lowest string (fret 5), then a fret-24 note and a quarter rest.
    private const string Notes = "5.6 24.1 r.2 |";
    private const int LowEString = 40;
    private const int FretFive = 5;

    private static readonly ScaleChoice CMajor = new(ScaleTable.Find("Major")!, 0);

    internal static TrillCommand Trill(TrillSecond second, int fret = 0, Duration speed = Duration.ThirtySecond, params int[] beats) =>
        new([.. (beats.Length == 0 ? [0] : beats).Select(beat => new SelectedItem(Beat(0, beat), null))], new TrillSettings(second, speed, CMajor, fret));

    private static Note FirstNote(Score score) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];

    [Theory]
    [InlineData(TrillSecond.StepUp, 0, 47)]
    [InlineData(TrillSecond.StepDown, 0, 43)]
    [InlineData(TrillSecond.SemitoneUp, 0, 46)]
    [InlineData(TrillSecond.SemitoneDown, 0, 44)]
    [InlineData(TrillSecond.Fret, 9, 49)]
    public void Run_SetsTheTrillMark_WithTheSecondNoteOnTheNotesString(TrillSecond second, int fret, int secondPitch)
    {
        var score = TestSongs.FromAlphaTex(Song(Notes));

        Assert.True(Trill(second, fret, Duration.Sixteenth).Apply(score).Success);

        var note = FirstNote(score);
        Assert.True(note.IsTrill);
        Assert.Equal(secondPitch, note.TrillValue);
        Assert.Equal(secondPitch - LowEString, note.TrillFret);
        Assert.Equal(Duration.Sixteenth, note.TrillSpeed);
        Assert.Equal(LowEString + FretFive, note.RealValue);
    }

    // The speed, which alphaTab's Guitar Pro writer and reader pass over, is in PlayingTimeTests.
    [Fact]
    public void Run_SavesInGuitarProWithTheMarkAndTheMidiFile_AndUndoRestoresTheFile()
    {
        EditTestHelper.AssertSavesAsMidi(TestSongs.FromAlphaTex(Song(Notes)), Trill(TrillSecond.SemitoneUp));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(Song(Notes)), Trill(TrillSecond.SemitoneUp));

        var score = TestSongs.FromAlphaTex(Song(Notes));
        Assert.True(Trill(TrillSecond.StepUp).Apply(score).Success);
        var reopened = FirstNote(TestSongs.RoundTrip(score));

        Assert.True(reopened.IsTrill);
        Assert.Equal(47, reopened.TrillValue);
    }

    [Theory]
    [InlineData(Duration.OneHundredTwentyEighth, "gp", 1)]
    [InlineData(Duration.ThirtySecond, "gp", 0)]
    [InlineData(Duration.Sixteenth, "gp", 0)]
    [InlineData(Duration.OneHundredTwentyEighth, "mid", 0)]
    public void Run_GuitarProSaveWarnsOnceWhenATrillSpeedIsLost_NotForKeptSpeedsOrMidi(Duration speed, string extension, int warnings)
    {
        using var folder = new TempFolder("trillwarn");
        var score = TestSongs.FromAlphaTex(Song(Notes));
        Assert.True(Trill(TrillSecond.SemitoneUp, 0, speed).Apply(score).Success);

        string problem = new SongSaver(file => { File.Delete(file); return ""; }, _ => true, null, false)
            .Save(score, Path.Combine(folder.Path, "trill." + extension), null, out string warning);

        Assert.Equal("", problem);
        Assert.Equal(warnings, warning.Split("trill speed dropped").Length - 1);
        Assert.Equal(warnings, warning.Split("rounded").Length - 1);
    }

    [Fact]
    public void Run_SkipsABeatWhoseSecondNoteHasNoFret_AndNamesIt_WritingTheOthers()
    {
        var score = TestSongs.FromAlphaTex(Song(Notes));

        var result = Trill(TrillSecond.SemitoneUp, 0, Duration.ThirtySecond, 0, 1).Apply(score);

        Assert.True(result.Success);
        Assert.Equal("Skipped 1 beat with a note that cannot be played there: bar 1, beat 2. Choose another setting or another note, or a track whose strings reach that pitch.", result.Message);
        Assert.True(FirstNote(score).IsTrill);
        Assert.False(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Notes[0].IsTrill);
    }

    [Fact]
    public void Run_RefusesWhenNothingCanChange_AndASecondNoteOnTheSameFretIsNoTrill()
    {
        AssertRefused(Song(Notes), Trill(TrillSecond.Fret, FretFive), "Skipped 1 beat with a note that cannot be played there: bar 1, beat 1. Choose another setting or another note, or a track whose strings reach that pitch.");

        var score = TestSongs.FromAlphaTex(Song(Notes));
        Assert.True(Trill(TrillSecond.SemitoneUp).Apply(score).Success);
        Assert.False(Trill(TrillSecond.SemitoneUp).Apply(score).Success);
    }

    [Fact]
    public void ToTrillOnAnOpenString_WithSemitoneDown_AdvisesAnotherSettingOrNote()
    {
        AssertRefused("\\title \"T\" . :4 0.6 r r r |", Trill(TrillSecond.SemitoneDown),
            "Skipped 1 beat with a note that cannot be played there: bar 1, beat 1. Choose another setting or another note, or a track whose strings reach that pitch.");
    }
}
