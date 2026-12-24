using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A trill's second note is a pitch of its own: it moves with the note in every edit, and an edit that leaves it no fret is refused.</summary>
[Collection(AlphaTabCollection.Name)]
public class TrillPitchTests
{
    private const string Header = "\\title \"T\" . ";
    private const string Song = Header + ":4 5.3{tr 7 16} r r r |";
    private const string LowSong = Header + ":4 5.6{tr 7 16} r r r |";
    private const string DownSong = Header + ":4 4.3{tr 2 16} r r r |";
    private const string Refusal = "The second note of the trill in bar 1 would be below fret 0 or above fret 24.";
    private const int Gap = 2;
    private const int GString = 4; // alphaTab counts strings from the lowest (1)
    private const int Quarter = 960;
    private static readonly int[] DropD = [38, 45, 50, 55, 59, 64];
    private static readonly BeatPosition First = new(0, 0, 0, 0, 0);

    private static Note NoteOf(Score score) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];

    private static int GapOf(Note note) => (int)note.TrillValue - (int)note.RealValueWithoutHarmonic;

    private static SelectedItem[] Selected => [new SelectedItem(First, null)];

    private static void AssertTrillMoves(string song, Func<IEditCommand> command, int pitch, int gap)
    {
        var score = TestSongs.FromAlphaTex(song);

        var result = command().Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(pitch, (int)NoteOf(score).RealValue);
        Assert.Equal(gap, GapOf(NoteOf(score)));
        Assert.Equal(gap, GapOf(NoteOf(TestSongs.RoundTrip(score))));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), command());
    }

    [Theory]
    [InlineData(2)]
    [InlineData(-2)]
    public void Transpose_MovesTheSecondNoteWithTheNote(int semitones)
    {
        AssertTrillMoves(Song, () => new TransposeSelectionCommand(Selected, semitones), 60 + semitones, Gap);
        AssertTrillMoves(Song, () => new TransposeNotesCommand(Selected, semitones), 60 + semitones, Gap);
    }

    [Theory]
    [InlineData(7, 62)]
    [InlineData(3, 58)]
    public void ATypedFret_MovesTheSecondNoteWithTheNote(int fret, int pitch)
    {
        AssertTrillMoves(Song, () => new SetFretCommand(First, GString, fret), pitch, Gap);
        AssertTrillMoves(Song, () => MoveNoteCommand.ToFret(First, GString, fret), pitch, Gap);
    }

    [Fact]
    public void PitchInDetails_AndATypedPitch_MoveTheSecondNoteWithTheNote()
    {
        AssertTrillMoves(Song, () => new SetNotePitchCommand(Selected, 2, null), 62, Gap);
        AssertTrillMoves(Song, () => new SetPitchCommand(First, 62, GString), 62, Gap);
    }

    [Fact]
    public void ThePianoRoll_MovesTheSecondNoteWithTheNote()
    {
        var item = new SelectedItem(First, GString);

        AssertTrillMoves(Song, () => new RollChangeCommand(0, 0, 0, [item], [new RollNoteChange(0, Quarter, Quarter, 62, item, GString)], "Move"), 62, Gap);
    }

    [Fact]
    public void KeepTheFrets_MovesTheSecondNoteWithTheString()
    {
        AssertTrillMoves(LowSong, () => new SetTuningCommand(0, DropD, 0, TuningKeep.Frets), 43, Gap);
        AssertTrillMoves(Song, () => new SetCapoCommand(0, 2, TuningKeep.Frets), 62, Gap);
    }

    [Fact]
    public void ScaleTools_GiveTheSecondNoteItsPitchByTheSameRule()
    {
        const int bFlat = 10;
        var bFlatMajor = new ScaleChoice(ScaleTable.Find("Major")!, bFlat);

        // F with a trill to G, a third up in B flat: A with a trill to B flat (one semitone, not two).
        AssertTrillMoves(Header + ":4 3.4{tr 5 16} r r r |", () => new TransposeDiatonicallyCommand(Selected, bFlatMajor, 2, OutsideDirection.Up), 57, 1);

        var major = new ScaleChoice(ScaleTable.Find("Major")!, 0);
        var minor = new ScaleChoice(ScaleTable.Find("Natural Minor")!, 0);

        // D stays D, the trill's E becomes E flat: only the second note changes.
        AssertTrillMoves(Header + ":4 7.3{tr 9 16} r r r |", () => new RemapScaleCommand(Selected, major, minor, OutOfScaleRule.Nearest), 62, 1);

        Assert.True(PitchRemap.TryParse("E>Eb", out var table, out string error), error);
        AssertTrillMoves(Header + ":4 7.3{tr 9 16} r r r |", () => new RemapPitchesCommand(Selected, table), 62, 1);
    }

    [Fact]
    public void ATrillDownFromFretFour_IsNotMovedToTheOpenStringAboveIt()
    {
        NoteCommandTests.AssertRefused(DownSong, new MoveToStringCommand(First, GString, true), Refusal);
        NoteCommandTests.AssertRefused(DownSong, MoveNoteCommand.ToOtherString(First, GString, GString + 1, 0), Refusal);
        NoteCommandTests.AssertRefused(DownSong, new SetFretCommand(First, GString, 1), Refusal);

        var score = TestSongs.FromAlphaTex(DownSong);
        var refret = new RefretCommand(Selected, 2, 2, 0, 24).Apply(score);
        Assert.False(refret.Success);
        Assert.Equal(GString, (int)NoteOf(score).String);
    }

    [Fact]
    public void ATrillThatCannotStayOnItsString_GoesToAStringThatHoldsBothNotes()
    {
        var score = TestSongs.FromAlphaTex(DownSong);

        var result = new TransposeSelectionCommand(Selected, -4).Apply(score);

        // The open G string would leave the second note below fret 0, so fret 5 of the D string takes it.
        Assert.True(result.Success, result.Message);
        Assert.Equal((3, 5), ((int)NoteOf(score).String, (int)NoteOf(score).Fret));
        Assert.Equal(-Gap, GapOf(NoteOf(score)));
    }

    [Fact]
    public void ThePianoRoll_RefusesAPlaceWithoutAFretForTheSecondNote()
    {
        var score = TestSongs.FromAlphaTex(DownSong);
        var item = new SelectedItem(First, GString);

        var result = new RollChangeCommand(0, 0, 0, [item], [new RollNoteChange(0, Quarter, Quarter, 59, item, GString + 1)], "Move").Apply(score);

        Assert.False(result.Success);
        Assert.Equal(GString, (int)NoteOf(score).String);
    }

    [Theory]
    [InlineData("\\tuning e4 b3 g3 d3 a2 d2", 0)]
    [InlineData("\\capo 2", 0)]
    [InlineData("", 2)]
    public void APasteOntoOtherStrings_MovesTheSecondNoteWithTheNote(string target, int transposition)
    {
        var score = TestSongs.FromAlphaTex(Header + $"\\track \"A\" :4 5.3{{tr 7 16}} r r r | \\track \"B\" {target} :4 r r r r |");
        score.Tracks[1].Staves[0].TranspositionPitch = transposition;
        var content = ClipboardContent.Copy(score, [new SelectedItem(First, null)], out _)!;

        var result = new PasteCommand(content, First with { Track = 1 }).Apply(score);

        Assert.True(result.Success, result.Message);
        var pasted = score.Tracks[1].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        Assert.Equal((60, 62), ((int)pasted.RealValue, (int)pasted.TrillValue - transposition));
    }

    [Fact]
    public void APasteThatLeavesTheSecondNoteNoFret_IsRefused()
    {
        // The second note (fret 2) is below the note (fret 4); the other track starts at this note's own pitch.
        var score = TestSongs.FromAlphaTex(Header + "\\track \"A\" :4 4.3{tr 2 16} r r r | \\track \"B\" \\tuning b3 :4 r r r r |");
        var content = ClipboardContent.Copy(score, [new SelectedItem(First, null)], out _)!;

        var result = new PasteCommand(content, First with { Track = 1 }).Apply(score);

        Assert.False(result.Success);
        Assert.Contains("cannot be played", result.Message);
        Assert.Empty(score.Tracks[1].Staves[0].Bars[0].Voices[0].Beats[0].Notes);
    }

    [Fact]
    public void RemapPitches_KeepsTheTrillOfANoteItSendsToVoiceTwo()
    {
        // D3 becomes E2, whose only string is taken, so it goes to voice 2; the trill's second note (E3) stays E3 by the table.
        const string song = Header + ":4 (0.6 0.4{tr 2 16}) r r r |";
        Assert.True(PitchRemap.TryParse("D3>E2", out var table, out string error), error);
        var score = TestSongs.FromAlphaTex(song);

        var result = new RemapPitchesCommand(Selected, table).Apply(score);

        Assert.True(result.Success, result.Message);
        var moved = TestSongs.RoundTrip(score).Tracks[0].Staves[0].Bars[0].Voices[1].Beats[0].Notes.Single();
        Assert.Equal((true, 40, 52), (moved.IsTrill, (int)moved.RealValue, (int)moved.TrillValue));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), new RemapPitchesCommand(Selected, table));
    }

    [Fact]
    public void AHarmonicOnATrilledNote_LeavesTheSecondNoteAsItSounds()
    {
        var score = TestSongs.FromAlphaTex(Header + ":4 19.3{tr 21 16} r r r |");

        var result = new HarmonicCommand(Selected, HarmonicType.Natural).Apply(score);

        Assert.True(result.Success, result.Message);
        var note = NoteOf(TestSongs.RoundTrip(score));
        Assert.Equal((74, 76, 7), ((int)note.RealValue, (int)note.TrillValue, (int)note.Fret));
    }
}
