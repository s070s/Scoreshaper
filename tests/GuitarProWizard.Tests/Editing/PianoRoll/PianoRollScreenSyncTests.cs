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

    // ----- The selection after Undo and Redo of a step of the roll (R18-VX08-001) -----

    // Four quarters on the G string, frets 5, 7, 8 and 7 (pitch 60 is fret 5).
    private const string FourQuarters = "\\title \"T\" . :4 5.3 7.3 8.3 7.3 | r r r r |";
    private const int FretFive = 60;
    private const int Sixteenth = 240;
    private const int BarTicks = 4 * Quarter;

    private static EditorScreen Quarters() =>
        new(new EditorSong(TestSongs.FromAlphaTex(FourQuarters), "", SongPlace.New, [], [])) { ShowsScoreAlone = () => false };

    private static SelectedItem QuarterItem(int beat) => new(new BeatPosition(0, 0, 0, 0, beat), 4);

    // As the window does it: the notes the edit wrote are selected afterwards.
    private static void ApplyInRoll(EditorScreen screen, RollChangeCommand command)
    {
        var result = screen.Apply(command);
        Assert.True(result.Success, result.Message);
        screen.Selection.Restore(command.Placed, null);
    }

    private static RollChangeCommand Drag(SelectedItem item, long to) =>
        new(0, 0, 0, [item], [new RollNoteChange(to, Quarter, Quarter, FretFive, item)], "Move notes", Sixteenth);

    /// <summary>The selected notes as "start in the bar:fret".</summary>
    private static string SelectedOf(EditorScreen screen) => string.Join(" ", screen.Selection.Items.Select(item =>
    {
        var beat = Selection.Find(screen.Score, item.Position)!;
        return $"{TupletTime.StartInBar(beat)}:{Selection.NoteByKey(beat, item.NoteKey!.Value)!.Fret}";
    }));

    [Fact]
    public void UndoAndRedo_OfADrag_SelectTheNoteThatWasDragged()
    {
        using var screen = Quarters();
        var saved = EditTestHelper.SavedContent(screen.Score);
        screen.Selection.Restore([QuarterItem(0)], null);
        ApplyInRoll(screen, Drag(QuarterItem(0), Sixteenth));
        var dragged = EditTestHelper.SavedContent(screen.Score);

        Assert.True(screen.Undo().Success);
        Assert.Equal("0:5", SelectedOf(screen));
        Assert.Equal(saved, EditTestHelper.SavedContent(screen.Score));

        Assert.True(screen.Redo().Success);
        Assert.Equal("240:5", SelectedOf(screen));
        Assert.Equal(dragged, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void TwoUndos_OfTwoDrags_GoBackToTheFirstSelection()
    {
        using var screen = Quarters();
        screen.Selection.Restore([QuarterItem(0)], null);
        ApplyInRoll(screen, Drag(QuarterItem(0), Sixteenth));
        ApplyInRoll(screen, Drag(Assert.Single(screen.Selection.Items), 2 * Sixteenth));

        Assert.True(screen.Undo().Success);
        Assert.Equal("240:5", SelectedOf(screen));
        Assert.True(screen.Undo().Success);
        Assert.Equal("0:5", SelectedOf(screen));
    }

    [Theory]
    [InlineData(true, "0:5")]
    [InlineData(false, "")]
    public void Undo_OfAPaste_SelectsWhatWasSelectedBeforeIt(bool hasSelection, string expected)
    {
        using var screen = Quarters();
        screen.Selection.Restore(hasSelection ? [QuarterItem(0)] : [], null);
        ApplyInRoll(screen, new RollChangeCommand(0, 0, 0, [], [new RollNoteChange(BarTicks, Quarter, Quarter, FretFive)], "Paste notes", Sixteenth));

        Assert.True(screen.Undo().Success);

        Assert.Equal(expected, SelectedOf(screen));
    }

    [Fact]
    public void Undo_KeepsANoteClickedAfterTheDrag_AlthoughItsNumberInTheBarChanges()
    {
        using var screen = Quarters();
        screen.Selection.Restore([QuarterItem(0)], null);
        ApplyInRoll(screen, Drag(QuarterItem(0), Sixteenth));
        var third = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes).Single(note => (int)note.Fret == 8);
        screen.Selection.SelectNote(third);

        Assert.True(screen.Undo().Success);
        Assert.Equal("1920:8", SelectedOf(screen));
        Assert.True(screen.Redo().Success);
        Assert.Equal("1920:8", SelectedOf(screen));
    }

    [Fact]
    public void UndoAndRedo_OfAPitchChange_KeepTheNoteSelected()
    {
        using var screen = Quarters();
        var item = QuarterItem(0);
        screen.Selection.Restore([item], null);
        ApplyInRoll(screen, new RollChangeCommand(0, 0, 0, [item], [new RollNoteChange(0, Quarter, Quarter, FretFive + 1, item)], "Move notes", Sixteenth));

        Assert.True(screen.Undo().Success);
        Assert.Equal("0:5", SelectedOf(screen));
        Assert.True(screen.Redo().Success);
        // The roll's choice of string for the higher note: fret 2 on the B string.
        Assert.Equal("0:2", SelectedOf(screen));
    }

    [Fact]
    public void FortyThousandSelectedBeats_AreFoundByTheirTime_InUnderASecond()
    {
        string bar = ":16 " + string.Join(" ", Enumerable.Repeat("0.6", 16)) + " |";
        var score = TestSongs.FromAlphaTex("\\title \"T\" . " + string.Join(" ", Enumerable.Repeat(bar, 2500)));
        var selection = new Selection();
        selection.SelectSong(score);

        // The best of three: another program at work on the PC must not decide.
        double fastest = double.MaxValue;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var found = TimedSelection.Find(score, TimedSelection.Capture(score, selection.Items));
            fastest = Math.Min(fastest, watch.Elapsed.TotalSeconds);
            Assert.Equal(40000, found.Count);
        }

        Assert.InRange(fastest, 0, 1);
    }

    [Fact]
    public void UndoAndRedo_OfAPasteThatAddedABar_SelectWhatWasThere_ThenWhatWasPasted()
    {
        using var screen = Quarters();
        screen.Selection.Restore([QuarterItem(0)], null);
        var paste = new RollNoteChange(2 * BarTicks, Quarter, Quarter, FretFive);
        ApplyInRoll(screen, new RollChangeCommand(0, 0, 0, [], [paste], "Paste notes", Sixteenth, addsBarsAtEnd: true));
        Assert.Equal(3, screen.Score.MasterBars.Count);

        Assert.True(screen.Undo().Success);
        Assert.Equal(2, screen.Score.MasterBars.Count);
        Assert.Equal(QuarterItem(0), Assert.Single(screen.Selection.Items));

        Assert.True(screen.Redo().Success);
        Assert.Equal(2, Assert.Single(screen.Selection.Items).Position.Bar);
        Assert.Equal("0:5", SelectedOf(screen));
    }
}
