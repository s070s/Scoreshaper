using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing;

[Collection(AlphaTabCollection.Name)]
public class CopiedNoteHeadTests
{
    private static Beat BeatAt(Score score, int beat, int bar = 0, int track = 0) => score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static BeatPosition At(int beat, int bar = 0) => new(0, 0, bar, 0, beat);

    private static Score WithDiamond()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 3.6 r r r |");
        BeatAt(score, 0).Notes[0].Style = new NoteStyle { NoteHead = MusicFontSymbol.NoteheadDiamondBlack, NoteHeadCenterOnStem = true };
        return score;
    }

    private static void AssertDiamond(Note note, Note original)
    {
        Assert.NotSame(original.Style, note.Style);
        Assert.Equal((MusicFontSymbol.NoteheadDiamondBlack, true), (note.Style!.NoteHead, note.Style.NoteHeadCenterOnStem));
    }

    [Fact]
    public void ACopyOfABeat_AndACopyOfANote_HaveTheHeadInAStyleOfTheirOwn()
    {
        var original = BeatAt(WithDiamond(), 0);

        AssertDiamond(BeatSnapshot.Copy(original).Notes[0], original.Notes[0]);
        AssertDiamond(NoteCopies.Clone(original.Notes[0]), original.Notes[0]);
    }

    [Fact]
    public void ThePitchChanged_AndUndone_KeepsTheHead()
    {
        var score = WithDiamond();
        var command = new SetNotePitchCommand([new SelectedItem(At(0), null)], 9, null);

        Assert.True(command.Apply(score).Success);
        command.Undo(score);
        Assert.True(command.Apply(score).Success);
        command.Undo(score);

        Assert.Equal(MusicFontSymbol.NoteheadDiamondBlack, BeatAt(score, 0).Notes[0].Style?.NoteHead);
    }

    [Fact]
    public void ANoteWithoutAHead_GetsNoStyle() =>
        Assert.Null(BeatSnapshot.Copy(BeatAt(TestSongs.FromAlphaTex("\\title \"T\" . :4 3.6 r r r |"), 0)).Notes[0].Style);
}
