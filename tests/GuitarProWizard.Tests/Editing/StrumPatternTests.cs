using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

public class StrumPatternTests
{
    // A quarter-note chord of E2, B2 and E3, a single note, then a half-note rest.
    private const string Chord = "(0.6 2.5 2.4).4 3.6.4 r.2 |";

    private static List<SelectedItem> Items(params int[] beats) => [.. beats.Select(beat => new SelectedItem(Beat(0, beat), null))];

    private static StrumSettings Settings(StrumDirection direction, int speed = StrumSettings.MediumTicks, LetRingChoice ring = LetRingChoice.Leave) => new(direction, speed, ring);

    private static Beat BeatOf(Score score, int beat) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[beat];

    [Theory]
    [InlineData(StrumDirection.Down, BrushType.BrushDown)]
    [InlineData(StrumDirection.Up, BrushType.BrushUp)]
    public void Brush_IsSetOnTheChordWithItsSpeed_AndOtherBeatsAreLeft(StrumDirection direction, BrushType expected)
    {
        var score = TestSongs.FromAlphaTex(Song(Chord));

        var result = new StrumCommand(Items(0, 1, 2), Settings(direction, StrumSettings.SlowTicks)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(expected, BeatOf(score, 0).BrushType);
        Assert.Equal(StrumSettings.SlowTicks, (int)BeatOf(score, 0).BrushDuration);
        Assert.Equal(BrushType.None, BeatOf(score, 1).BrushType);
        Assert.Equal(BrushType.None, BeatOf(score, 2).BrushType);
    }

    [Fact]
    public void Brush_StaysInAGuitarProSave_AndNoBrushTakesItOff()
    {
        var score = TestSongs.FromAlphaTex(Song(Chord));
        Assert.True(new StrumCommand(Items(0), Settings(StrumDirection.Up)).Apply(score).Success);

        var reopened = ScoreReader.Load(GuitarProWriter.ToBytes(score));
        Assert.Equal(BrushType.BrushUp, BeatOf(reopened, 0).BrushType);

        Assert.True(new StrumCommand(Items(0), Settings(StrumDirection.None)).Apply(score).Success);
        Assert.Equal(BrushType.None, BeatOf(score, 0).BrushType);
    }

    [Fact]
    public void LetRing_TurnsOnAndOff_OnEveryNoteOfTheBeat_AndASingleNoteTakesIt()
    {
        var score = TestSongs.FromAlphaTex(Song(Chord));

        Assert.True(new StrumCommand(Items(0, 1), Settings(StrumDirection.Keep, ring: LetRingChoice.On)).Apply(score).Success);
        Assert.All(BeatOf(score, 0).Notes, note => Assert.True(note.IsLetRing));
        Assert.True(BeatOf(score, 1).Notes[0].IsLetRing);
        Assert.Equal(BrushType.None, BeatOf(score, 0).BrushType);

        Assert.True(new StrumCommand(Items(0, 1), Settings(StrumDirection.Keep, ring: LetRingChoice.Off)).Apply(score).Success);
        Assert.All(BeatOf(score, 0).Notes, note => Assert.False(note.IsLetRing));
        Assert.False(BeatOf(score, 1).Notes[0].IsLetRing);
    }

    [Fact]
    public void Strum_IsRefusedWhenNothingChanges_AndUndoRestoresTheSongExactly()
    {
        AssertRefused(Song(Chord), new StrumCommand(Items(1, 2), Settings(StrumDirection.Down)), "Nothing changes: the selected beats have this strum already, or have no chord.");

        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(Song(Chord)), new StrumCommand(Items(0), Settings(StrumDirection.Down, ring: LetRingChoice.On)));
    }
}
