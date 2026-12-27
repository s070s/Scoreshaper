using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

[Collection(AlphaTabCollection.Name)]
public class DeadSlapNoteTests
{
    private static Beat BeatAt(Score score, int beat, int bar = 0, int track = 0) => score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static BeatPosition At(int beat, int bar = 0) => new(0, 0, bar, 0, beat);

    private static Score Slapped(string song, int beat = 0)
    {
        var score = TestSongs.FromAlphaTex(song);
        BeatAt(score, beat).DeadSlapped = true;
        return score;
    }

    private const string Rests = "\\title \"T\" . :4 r r r r |";

    private static void AssertGoneAndBack(Score score, IEditCommand command, int beat = 0)
    {
        var result = command.Apply(score);
        Assert.True(result.Success, result.Message);
        Assert.False(BeatAt(score, beat).DeadSlapped);
        command.Undo(score);
        Assert.True(BeatAt(score, beat).DeadSlapped);
    }

    [Fact]
    public void ATypedFret_TakesTheSlapOff() => AssertGoneAndBack(Slapped(Rests), new SetFretCommand(At(0), 1, 5));

    [Fact]
    public void RestOnASlap_AndDeleteOnOneInATriplet_LeaveASilentRest()
    {
        const string triplet = "\\title \"T\" . :8 r{tu 3} r{tu 3} r{tu 3} :4 r r r |";

        AssertGoneAndBack(Slapped(Rests), DeleteBeatsCommand.LeaveRests([At(0)]));
        AssertGoneAndBack(Slapped(triplet), new DeleteSelectionCommand([new SelectedItem(At(0), null)]));
    }

    [Fact]
    public void DeleteOutsideATuplet_ClearsTheSlapOfTheEmptySpace() =>
        AssertGoneAndBack(Slapped(Rests), new DeleteSelectionCommand([new SelectedItem(At(0), null)]));

    [Fact]
    public void Tie_OnASlapAfterANote_HoldsTheNote() =>
        AssertGoneAndBack(Slapped("\\title \"T\" . :4 3.6 r r r |", 1), new TieCommand([At(1)]), 1);

    [Fact]
    public void TheRestKeyAtTheCursor_SilencesASlap()
    {
        var screen = new EditorScreen(new EditorSong(Slapped(Rests), "", SongPlace.New, [], []));

        Assert.True(screen.Entry.EnterRest().Success);
        Assert.False(BeatAt(screen.Score, 0).DeadSlapped);
    }

    [Fact]
    public void ASlapNobodyTouches_Stays()
    {
        var score = Slapped(Rests);

        Assert.True(new SetFretCommand(At(1), 1, 5).Apply(score).Success);
        Assert.True(BeatAt(score, 0).DeadSlapped);
    }

    [Fact]
    public void MergeVoices_LeavesASlapOfVoiceOne_AndTheNoteOfVoiceTwo()
    {
        var score = Slapped("\\title \"T\" . \\voice :4 r r r r | \\voice :4 5.5 r r r |");

        var result = new MergeVoicesCommand([new SelectedItem(At(0), null)]).Apply(score);

        Assert.Contains("1", result.Message);
        Assert.True(BeatAt(score, 0).DeadSlapped);
        Assert.Empty(BeatAt(score, 0).Notes);
        Assert.Single(score.Tracks[0].Staves[0].Bars[0].Voices[1].Beats[0].Notes);
    }
}
