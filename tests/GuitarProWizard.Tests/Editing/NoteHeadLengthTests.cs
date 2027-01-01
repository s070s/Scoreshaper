using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A special head is the sign for one length: a new length gives the sign of the same kind for it, and Undo gives the old one back.</summary>
[Collection(AlphaTabCollection.Name)]
public class NoteHeadLengthTests
{
    private const string OneQuarter = "\\title \"T\" . :4 3.6 r r r |";
    private const string OneHalf = "\\title \"T\" . :2 3.6 r |";
    private const string TwoQuarters = "\\title \"T\" . :4 3.6 3.6 r r |";
    private const string FullBar = "\\title \"T\" . :4 3.6 3.6 3.6 3.6 | 5.6 5.6 5.6 5.6 |";

    private static Beat BeatAt(Score score, int beat, int bar = 0) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static BeatPosition At(int beat, int bar = 0) => new(0, 0, bar, 0, beat);

    private static Score With(string song, MusicFontSymbol head, int beats = 1)
    {
        var score = TestSongs.FromAlphaTex(song);
        for (int beat = 0; beat < beats; beat++)
        {
            BeatAt(score, beat).Notes[0].Style = new NoteStyle { NoteHead = head };
        }

        return score;
    }

    private static List<MusicFontSymbol?> Heads(Score score) => score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats)
        .SelectMany(beat => beat.Notes).Select(note => note.Style?.NoteHead).ToList();

    [Theory]
    [InlineData(OneQuarter, MusicFontSymbol.NoteheadDiamondBlack, Duration.Half, MusicFontSymbol.NoteheadDiamondHalf)]
    [InlineData(OneQuarter, MusicFontSymbol.NoteheadXBlack, Duration.Whole, MusicFontSymbol.NoteheadXWhole)]
    [InlineData(OneQuarter, MusicFontSymbol.NoteheadBlack, Duration.Half, MusicFontSymbol.NoteheadHalf)]
    [InlineData(OneHalf, MusicFontSymbol.NoteheadXHalf, Duration.Quarter, MusicFontSymbol.NoteheadXBlack)]
    [InlineData(OneQuarter, MusicFontSymbol.NoteheadNull, Duration.Half, MusicFontSymbol.NoteheadNull)]
    public void ANewLength_GivesTheSignOfTheSameKind_AndUndoTheOldOne(string song, MusicFontSymbol head, Duration length, MusicFontSymbol expected)
    {
        var score = With(song, head);
        var command = new SetLengthCommand([At(0)], length);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal([expected], Heads(score));
        command.Undo(score);
        Assert.Equal([head], Heads(score));
    }

    [Fact]
    public void ADotAlone_LeavesTheHeadAsItIs()
    {
        var score = With(OneQuarter, MusicFontSymbol.NoteheadXHalf);

        Assert.True(new DotCommand([At(0)], 1).Apply(score).Success);

        Assert.Equal([MusicFontSymbol.NoteheadXHalf], Heads(score));
    }

    [Fact]
    public void ALongerNoteThatPushesTheMusic_HasTheNewSign_AndUndoGivesTheOldOne()
    {
        var score = With(FullBar, MusicFontSymbol.NoteheadDiamondBlack);
        var command = new SetLengthCommand([At(0)], Duration.Half);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(MusicFontSymbol.NoteheadDiamondHalf, Heads(score)[0]);
        command.Undo(score);
        Assert.Equal(MusicFontSymbol.NoteheadDiamondBlack, Heads(score)[0]);
    }

    [Fact]
    public void SplittingAHalfNote_GivesBothHalvesTheShorterSign()
    {
        var score = With(OneHalf, MusicFontSymbol.NoteheadDiamondHalf);
        var command = new SplitCommand([At(0)]);

        Assert.True(command.Apply(score).Success);

        Assert.Equal([MusicFontSymbol.NoteheadDiamondBlack, MusicFontSymbol.NoteheadDiamondBlack], Heads(score));
        command.Undo(score);
        Assert.Equal([MusicFontSymbol.NoteheadDiamondHalf], Heads(score));
    }

    [Fact]
    public void JoiningTwoQuarters_GivesTheHalfSign()
    {
        var score = With(TwoQuarters, MusicFontSymbol.NoteheadDiamondBlack, beats: 2);
        var command = new JoinCommand([At(0), At(1)]);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal([MusicFontSymbol.NoteheadDiamondHalf], Heads(score));
        command.Undo(score);
        Assert.Equal([MusicFontSymbol.NoteheadDiamondBlack, MusicFontSymbol.NoteheadDiamondBlack], Heads(score));
    }

    [Fact]
    public void ANoteMadeLongerInThePianoRoll_HasTheNewSign_AndUndoGivesTheOldOne()
    {
        var screen = new EditorScreen(new EditorSong(With(OneQuarter, MusicFontSymbol.NoteheadDiamondBlack), "", SongPlace.New, [], []));
        var model = RollModel.Build(screen.Score, 0, 0);
        var command = RollOperations.SetLength(screen.Score, model, [model.NotesInBar(0)[0].Item], 1920).Command!;

        var result = screen.Apply(command);

        Assert.True(result.Success, result.Message);
        Assert.Equal([MusicFontSymbol.NoteheadDiamondHalf], Heads(screen.Score));
        screen.History.Undo();
        Assert.Equal([MusicFontSymbol.NoteheadDiamondBlack], Heads(screen.Score));
    }
}
