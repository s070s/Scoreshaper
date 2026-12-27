using AlphaTab.Model;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>
/// SS-PR-S1-22 in the window: the Editor's own changes (<see cref="EditorScreen.Apply"/>, Undo, Redo, Withdraw) run through the roll's <see cref="RollSync"/>
/// when the window sets <see cref="EditorScreen.RollSync"/>, so no caller has to wrap them.
/// </summary>
public class PianoRollScreenSyncTests
{
    private const int Quarter = 960;
    private const int MiddleE = 52;
    private const string Song =
        "\\title \"T\" . \\track \"A\" :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 | 7.6 7.6 7.6 7.6 | 9.6 9.6 9.6 9.6 |";

    private sealed class Rig : IDisposable
    {
        public Rig(bool attachesSync = true)
        {
            // The roll is on screen, so a selection off the change can be seen and is kept.
            Screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Song), "", SongPlace.New, [], [], (AudioCheck?)null)) { ShowsScoreAlone = () => false };
            Sync = new RollSync(Screen);
            if (attachesSync)
            {
                Screen.RollSync = Sync;
            }

            Screen.BarsChanged += change => BarChanges.Add(change);
        }

        public EditorScreen Screen { get; }

        public RollSync Sync { get; }

        public List<RollBarChange> BarChanges { get; } = [];

        public Note NoteAt(int bar, int beat) => Screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat].Notes.First();

        public void Dispose()
        {
            Sync.Dispose();
            Screen.Dispose();
        }
    }

    [Fact]
    public void Apply_InsertingBars_KeepsTheSelectionOnTheSameNote_AndSaysWhereBarsCame()
    {
        using var rig = new Rig();
        var chosen = rig.NoteAt(2, 1);
        rig.Screen.Selection.SelectNote(chosen);

        Assert.True(rig.Screen.Apply(new InsertBarsCommand(1, 2)).Success);

        var item = Assert.Single(rig.Screen.Selection.Items);
        Assert.Equal(4, item.Position.Bar);
        var change = Assert.Single(rig.BarChanges);
        Assert.Equal(1, change.FirstBar);
        Assert.Equal(2, change.Delta);
    }

    [Fact]
    public void UndoAndRedo_OfInsertedBars_KeepTheSelection_AndSayWhereBarsWentAndCame()
    {
        using var rig = new Rig();
        var chosen = rig.NoteAt(2, 1);
        Assert.True(rig.Screen.Apply(new InsertBarsCommand(1, 2)).Success);
        rig.Screen.Selection.SelectNote(chosen);
        rig.BarChanges.Clear();

        Assert.True(rig.Screen.Undo().Success);
        Assert.Equal(2, Assert.Single(rig.Screen.Selection.Items).Position.Bar);
        Assert.Equal(-2, Assert.Single(rig.BarChanges).Delta);

        Assert.True(rig.Screen.Redo().Success);
        Assert.Equal(4, Assert.Single(rig.Screen.Selection.Items).Position.Bar);
        Assert.Equal(2, rig.BarChanges.Last().Delta);
    }

    [Fact]
    public void Apply_OneEdit_MakesTheRollReadOnlyTheChangedBars()
    {
        using var rig = new Rig();
        var add = new RollChangeCommand(0, 0, 0, [], [new RollNoteChange(Quarter, Quarter, Quarter, MiddleE)], "Add note", 240);

        Assert.True(rig.Screen.Apply(add).Success);

        var refresh = rig.Sync.Refresh();
        Assert.Equal(RollRefreshKind.Bars, refresh.Kind);
        Assert.Empty(rig.BarChanges);
    }

    [Fact]
    public void WithoutAKeeper_ApplyUndoAndRedoWorkAsBefore_AndSayNothingAboutBars()
    {
        using var rig = new Rig(attachesSync: false);

        Assert.True(rig.Screen.Apply(new InsertBarsCommand(1, 1)).Success);
        Assert.True(rig.Screen.Undo().Success);
        Assert.True(rig.Screen.Redo().Success);

        Assert.Empty(rig.BarChanges);
        Assert.Equal(5, rig.Screen.Score.MasterBars.Count);
    }

    [Fact]
    public void ARefusedChange_SaysNothingAboutBars()
    {
        using var rig = new Rig();

        var result = rig.Screen.Undo();

        Assert.False(result.Success);
        Assert.Empty(rig.BarChanges);
    }
}
