using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Tests.Editing.Stage2;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A chosen drum hit stays chosen when Kit map orders the drums anew; a harmonic that changes the pitch of a trilled note takes the trill off.</summary>
[Collection(AlphaTabCollection.Name)]
public class DrumPickAndTrillTests
{
    private const int DrumTrack = 1;
    private const int Kick = 36;
    private const int ClosedHiHat = 42;

    private static Note KickNote(EditorScreen screen) => screen.Score.Tracks[DrumTrack].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];

    private static void AssertTheKickIsChosen(EditorScreen screen, Note kick)
    {
        var item = Assert.Single(screen.Selection.Items);
        var beat = Selection.Find(screen.Score, item.Position)!;
        var chosen = Selection.NoteByKey(beat, item.NoteKey!.Value);
        Assert.Same(kick, chosen);
        Assert.Equal(Kick, (int)screen.Score.Tracks[DrumTrack].PercussionArticulations[(int)kick.PercussionArticulation].OutputMidiNumber);
    }

    [Fact]
    public void TheChosenHit_StaysTheSame_ThroughStandardKit_OkUndoAndRedo()
    {
        var screen = KitMapWindowTests.OpenNewDrums(Kick, ClosedHiHat);
        var kick = KickNote(screen);
        screen.Selection.SelectNote(kick);
        var state = new KitMapWindowState(screen, DrumTrack);

        state.UseStandardKit();
        Assert.Equal("", state.Show());
        AssertTheKickIsChosen(screen, kick);
        Assert.True(state.Commit().Success);
        AssertTheKickIsChosen(screen, kick);
        Assert.True(screen.Undo().Success);
        AssertTheKickIsChosen(screen, kick);
        Assert.True(screen.Redo().Success);
        AssertTheKickIsChosen(screen, kick);
    }

    [Fact]
    public void TheChosenHit_StaysTheSame_AfterCancel()
    {
        var screen = KitMapWindowTests.OpenNewDrums(Kick, ClosedHiHat);
        var kick = KickNote(screen);
        screen.Selection.SelectNote(kick);
        var state = new KitMapWindowState(screen, DrumTrack);

        state.UseStandardKit();
        Assert.Equal("", state.Show());
        state.Cancel();

        AssertTheKickIsChosen(screen, kick);
    }

    [Theory]
    [InlineData("7.5{tr 8 16} 3.5 r.2 |", false)]
    [InlineData("15.5{tr 16 16} 3.5 r.2 |", true)]
    public void AHarmonic_KeepsATrillOnlyWhereThePitchStays(string bar, bool keepsTheTrill)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 " + bar);
        var note = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        var command = new RollMarkCommand([new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), null)], RollMark.ArtificialHarmonic, true);
        var before = EditTestHelper.SavedContent(score);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(HarmonicType.Artificial, note.HarmonicType);
        Assert.Equal(keepsTheTrill, note.IsTrill);
        Assert.Equal(!keepsTheTrill, result.Message.Contains("1 trill was taken off", StringComparison.Ordinal));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.True(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0].IsTrill);
    }
}
