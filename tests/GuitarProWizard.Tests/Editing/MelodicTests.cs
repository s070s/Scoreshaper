using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Editing;

public class MelodicTests
{
    // Standard tuning: G2 A2 B2 C3 in the first bar, then C3 B2 A2 G2.
    private const string InC = "\\title \"R\" . :4 3.6 5.6 7.6 8.6 | 8.6 7.6 5.6 3.6 |";

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static Bar BarOf(EditorScreen screen, int bar) => screen.Score.Tracks[0].Staves[0].Bars[bar];

    private static int[] PitchesOfBar(EditorScreen screen, int bar) =>
        BarOf(screen, bar).Voices[0].Beats.SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue).ToArray();

    private static int[][] PitchSetsOfBar(EditorScreen screen, int bar) =>
        BarOf(screen, bar).Voices[0].Beats.Select(beat => beat.Notes.Select(note => (int)note.RealValue).Order().ToArray()).ToArray();

    private static Duration[] LengthsOfBar(EditorScreen screen, int bar) => BarOf(screen, bar).Voices[0].Beats.Select(beat => beat.Duration).ToArray();

    private static void SelectBar(EditorScreen screen, int bar) => screen.Selection.SelectBars(screen.Score, 0, 0, bar, bar);

    private static EditorTool Tool(EditorAction action) => EditorTools.Registry.ForAction(action)!;

    private static ScaleChoice CMajor() => new(ScaleTable.Find("Major")!, 0);

    [Fact]
    public void Invert_Chromatic_MirrorsEveryPitchAroundTheAxis_KeepsTheRhythm_AndUndoPutsTheNotesBack()
    {
        var screen = Open(InC);
        SelectBar(screen, 0);
        var lengths = LengthsOfBar(screen, 0);

        var result = screen.Apply(new InvertIntervalsCommand(screen.Selection.Items, 52, null, OutsideDirection.Up));

        Assert.True(result.Success, result.Message);
        Assert.Equal([61, 59, 57, 56], PitchesOfBar(screen, 0));
        Assert.Equal([48, 47, 45, 43], PitchesOfBar(screen, 1));
        Assert.Equal(lengths, LengthsOfBar(screen, 0));
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal([43, 45, 47, 48], PitchesOfBar(screen, 0));
    }

    [Fact]
    public void Invert_Diatonic_MirrorsByScaleStepsAroundTheAxis()
    {
        var screen = Open(InC);
        SelectBar(screen, 0);

        // E3 is the axis in C major: G2 is five scale steps below it, so it goes five steps above (C4).
        var result = screen.Apply(new InvertIntervalsCommand(screen.Selection.Items, 52, CMajor(), OutsideDirection.Up));

        Assert.True(result.Success, result.Message);
        Assert.Equal([60, 59, 57, 55], PitchesOfBar(screen, 0));
    }

    [Fact]
    public void Invert_Diatonic_NotesAndAxisOutsideTheScaleFirstMoveInTheStatedDirection()
    {
        // G#2 is outside C major: up it snaps to A2 (45), down to G2 (43). The axis E3 (52) is in the scale.
        var screen = Open("\\title \"R\" . :4 4.6 4.6 4.6 4.6 |");
        SelectBar(screen, 0);

        Assert.True(screen.Apply(new InvertIntervalsCommand(screen.Selection.Items, 52, CMajor(), OutsideDirection.Up)).Success);
        Assert.Equal([59, 59, 59, 59], PitchesOfBar(screen, 0));

        Assert.True(screen.Undo().Success);
        Assert.True(screen.Apply(new InvertIntervalsCommand(screen.Selection.Items, 52, CMajor(), OutsideDirection.Down)).Success);
        Assert.Equal([60, 60, 60, 60], PitchesOfBar(screen, 0));
    }

    [Fact]
    public void Invert_ChordsInvertNoteByNote()
    {
        var screen = Open("\\title \"R\" . :4 (3.6 5.5) 0.6 0.6 0.6 |");
        SelectBar(screen, 0);

        var result = screen.Apply(new InvertIntervalsCommand(screen.Selection.Items, 52, null, OutsideDirection.Up));

        Assert.True(result.Success, result.Message);
        var chord = BarOf(screen, 0).Voices[0].Beats[0].Notes.Select(note => (int)note.RealValue).Order().ToArray();
        Assert.Equal([54, 61], chord);
        Assert.Equal([64, 64, 64], BarOf(screen, 0).Voices[0].Beats.Skip(1).Select(beat => (int)beat.Notes[0].RealValue).ToArray());
    }

    [Fact]
    public void Reverse_WritesThePitchesBackwardsOntoTheSameRhythm_InOneUndoStep_AndUndoPutsTheNotesBack()
    {
        var screen = Open("\\title \"R\" . :4 3.6 :8 5.6 7.6 :4 8.6 :8 0.6 0.6 |");
        SelectBar(screen, 0);
        var lengths = LengthsOfBar(screen, 0);

        var result = Tool(EditorAction.ReversePitchOnly).Run(screen, ToolValues.Defaults([]));

        Assert.True(result.Success, result.Message);
        Assert.Equal([40, 40, 48, 47, 45, 43], PitchesOfBar(screen, 0));
        Assert.Equal(lengths, LengthsOfBar(screen, 0));
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal([43, 45, 47, 48, 40, 40], PitchesOfBar(screen, 0));
    }

    [Fact]
    public void Reverse_ChordsMoveAsUnits()
    {
        // Beats 1 and 3 are chords of two notes and swap; beat 2 is its own mirror (the pitches stay).
        var screen = Open("\\title \"R\" . :4 (3.6 5.5) 5.6 (0.6 2.5) |");
        SelectBar(screen, 0);
        Assert.True(screen.Apply(new ReversePitchesCommand(screen.Selection.Items)).Success);
        var beats = BarOf(screen, 0).Voices[0].Beats;
        Assert.Equal([[40, 47], [45], [43, 50]], beats.Select(beat => beat.Notes.Select(note => (int)note.RealValue).Order().ToArray()).ToArray());
    }

    [Fact]
    public void Reverse_AChordAgainstASingleNote_MovesTheWholeChord_AndEveryPitchMovesOnce()
    {
        var other = Open("\\title \"R\" . :4 (3.6 5.5) 5.6 7.6 0.6 |");
        SelectBar(other, 0);
        Assert.True(other.Apply(new ReversePitchesCommand(other.Selection.Items)).Success);
        Assert.Equal([[40], [47], [45], [43, 50]], PitchSetsOfBar(other, 0));
        Assert.Equal(1, other.History.UndoSteps);

        Assert.True(other.Undo().Success);
        Assert.Equal([[43, 50], [45], [47], [40]], PitchSetsOfBar(other, 0));
    }

    [Fact]
    public void Rotate_AChordAmongSingleNotes_MovesTheWholeChord_AndNoPitchIsLost()
    {
        var screen = Open("\\title \"R\" . :4 8.6 10.6 (0.6 2.5) 13.6 |");
        SelectBar(screen, 0);
        var result = screen.Apply(new RotatePitchesCommand(screen.Selection.Items, 1));

        Assert.True(result.Success, result.Message);
        Assert.Equal([[53], [48], [50], [40, 47]], PitchSetsOfBar(screen, 0));
    }

    [Fact]
    public void Reverse_IsInTheToolsMenuAndTheRightClickWithCtrlShiftY()
    {
        using var folder = new TempFolder("reversepitch");
        var screen = Open(InC);
        SelectBar(screen, 0);
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Reverse pitch only");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == "Melodic").Children!.Single(item => item.Label == "Reverse pitch only");

        Assert.Equal("Ctrl+Shift+Y", barLine.KeyText);
        Assert.Equal(EditorAction.ReversePitchOnly, EditorKeys.Find("Y", true, true)!.Action);
        Assert.Equal("Ctrl+Shift+Y", line.Shortcut);

        Assert.True(line.Run!().Success);
        Assert.Equal([48, 47, 45, 43], PitchesOfBar(screen, 0));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void Invert_SkipsAndNamesTheBeatWithAnUnplayableNote_AndStillMovesTheOthers()
    {
        // Axis 44: E2 (40) goes to 48, B3... A beat at 50 would go to 38, below the lowest string.
        var screen = Open("\\title \"R\" . :4 0.6 10.6 0.6 0.6 |");
        SelectBar(screen, 0);

        var result = screen.Apply(new InvertIntervalsCommand(screen.Selection.Items, 44, null, OutsideDirection.Up));

        Assert.True(result.Success, result.Message);
        Assert.Equal("Skipped 1 beat with a note that cannot be played there: bar 1, beat 2. Choose a smaller step or another octave, or a track whose strings reach that pitch.", result.Message);
        Assert.Equal([48, 50, 48, 48], PitchesOfBar(screen, 0));
    }

    private static Note NoteAt(Score score, int beat) => BarsOf(score)[0].Voices[0].Beats[beat].Notes[0];

    private static IList<Bar> BarsOf(Score score) => score.Tracks[0].Staves[0].Bars;

    private static Score Turned(string bar) => TestSongs.FromAlphaTex("\\title \"R\" . :4 " + bar);

    private static RetrogradeCommand TurnBar(Score score) =>
        new([.. Enumerable.Range(0, BarsOf(score)[0].Voices[0].Beats.Count).Select(beat => Item(0, beat))]);

    [Theory]
    [InlineData("3.6.4 -.6.2 5.6.4 |", 0)]
    [InlineData("3.6.4 -.6.4 -.6.4 5.6.4 |", 0)]
    public void Retrograde_MovesWhatBelongsToTheAttackToTheStruckPart(string bar, int firstBeat)
    {
        var score = Turned(bar);
        var first = NoteAt(score, firstBeat);
        first.Accentuated = AccentuationType.Normal;
        first.IsStaccato = true;
        first.IsGhost = true;
        NotePerformances.Set(first, new NotePerformance(Velocity: 40, LengthTicks: 2000));

        var result = TurnBar(score).Apply(score);

        Assert.True(result.Success, result.Message);
        var struck = NoteAt(score, 1);
        Assert.Equal((false, AccentuationType.Normal, true, true), (struck.IsTieDestination, struck.Accentuated, struck.IsStaccato, struck.IsGhost));
        Assert.Equal((40, 2000), (NotePerformances.Get(struck)?.Velocity, NotePerformances.Get(struck)?.LengthTicks));
        var held = NoteAt(score, 2);
        Assert.Equal((true, AccentuationType.None, false, false), (held.IsTieDestination, held.Accentuated, held.IsStaccato, held.IsGhost));
        Assert.Null(NotePerformances.Get(held));
    }

    [Theory]
    [InlineData("3.6.4 -.6.2 5.6.4 |", DynamicValue.F, DynamicValue.PP)]
    [InlineData("(3.6 5.5).4 (-.6 -.5).2 5.6.4 |", DynamicValue.F, DynamicValue.PP)]
    [InlineData("3.6.4 (-.6 5.5).2 5.6.4 |", DynamicValue.PP, DynamicValue.F)]
    public void Retrograde_MovesTheLoudnessMarkOfBeatsThatHoldOnlyTies(string bar, DynamicValue struck, DynamicValue held)
    {
        var score = Turned(bar);
        var beats = BarsOf(score)[0].Voices[0].Beats;
        beats[0].Dynamics = DynamicValue.F;
        beats[1].Dynamics = DynamicValue.PP;

        var result = TurnBar(score).Apply(score);

        Assert.True(result.Success, result.Message);
        foreach (var song in new[] { score, TestSongs.RoundTrip(score) })
        {
            var turned = BarsOf(song)[0].Voices[0].Beats;
            Assert.Equal((struck, held), (turned[1].Dynamics, turned[2].Dynamics));
        }
    }

    [Fact]
    public void Retrograde_Twice_GivesTheStartAgain_AlsoWithASwungTie_AndUndoToo()
    {
        const int Swing = 160;
        var score = TestSongs.FromAlphaTex("\\title \"R\" . :8 1.6 2.6 -.6 3.6 4.6 5.6 6.6 7.6 |");
        foreach (int beat in new[] { 1, 3, 5, 7 })
        {
            NotePerformances.Set(NoteAt(score, beat), new NotePerformance(Velocity: 40, OffsetTicks: Swing, SwingTicks: Swing));
        }

        NoteAt(score, 1).Accentuated = AccentuationType.Normal;
        var before = EditTestHelper.SavedContent(score);

        EditTestHelper.AssertUndoRestoresBytes(score, TurnBar(score));
        Assert.True(TurnBar(score).Apply(score).Success);
        Assert.Equal(Swing, NotePerformances.Get(NoteAt(score, 5))?.SwingTicks);
        Assert.True(TurnBar(score).Apply(score).Success);

        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Retrograde_ATurnedNoteThatIsCutAtABarLine_HasOneAccent()
    {
        var score = TestSongs.FromAlphaTex("\\title \"R\" . :4 1.6 2.6 3.6 4.6 | :2 5.6 :4 6.6 7.6 |");
        var note = BarsOf(score)[1].Voices[0].Beats[0].Notes[0];
        note.Accentuated = AccentuationType.Normal;
        note.IsStaccato = true;

        var result = new RetrogradeCommand([Item(0, 3), Item(1, 0)]).Apply(score);

        Assert.True(result.Success, result.Message);
        var first = BarsOf(score)[0].Voices[0].Beats[3].Notes[0];
        var rest = BarsOf(score)[1].Voices[0].Beats[0].Notes[0];
        Assert.Equal((AccentuationType.Normal, true), (first.Accentuated, first.IsStaccato));
        Assert.Equal((true, AccentuationType.None, false), (rest.IsTieDestination, rest.Accentuated, rest.IsStaccato));
    }

    private static SelectedItem Item(int bar, int beat) => new(NoteCommandTests.Beat(bar, beat), null);

    [Fact]
    public void Retrograde_MirrorsPitchesAndLengthsNoteByNote_InOneBar_AndUndoPutsTheNotesBack()
    {
        var screen = Open("\\title \"R\" . :4 3.6 :8 5.6 7.6 :4 8.6 :8 0.6 0.6 |");
        SelectBar(screen, 0);

        var result = screen.Apply(new RetrogradeCommand(screen.Selection.Items));

        Assert.True(result.Success, result.Message);
        Assert.Equal([40, 40, 48, 47, 45, 43], PitchesOfBar(screen, 0));
        Assert.Equal([Duration.Eighth, Duration.Eighth, Duration.Quarter, Duration.Eighth, Duration.Eighth, Duration.Quarter], LengthsOfBar(screen, 0));
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal([43, 45, 47, 48, 40, 40], PitchesOfBar(screen, 0));
        Assert.Equal([Duration.Quarter, Duration.Eighth, Duration.Eighth, Duration.Quarter, Duration.Eighth, Duration.Eighth], LengthsOfBar(screen, 0));
    }

    [Fact]
    public void Retrograde_AcrossBars_KeepsTheBarLinesAndTheLength_RestsAndChordsMirrorToo()
    {
        const string song = "\\title \"R\" . :4 3.6 5.6 7.6 8.6 | :2 0.6 :4 2.6 3.6 |";
        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(song), new RetrogradeCommand([Item(0, 0), Item(1, 2)]), NoteCommandTests.Song("3.6 2.6 0.6.2 | 8.6.4 7.6 5.6 3.6 |"));
        EditTestHelper.AssertSavesAsMidi(TestSongs.FromAlphaTex(song), new RetrogradeCommand([Item(0, 0), Item(1, 2)]));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), new RetrogradeCommand([Item(0, 0), Item(1, 2)]));

        const string withRest = "\\title \"R\" . :4 r (0.6 3.5) 2.6 3.6 |";
        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(withRest), new RetrogradeCommand([Item(0, 0), Item(0, 3)]), NoteCommandTests.Song("3.6 2.6 (0.6 3.5) r |"));
    }

    [Fact]
    public void Retrograde_NotesBeforeTwoRests_PutsTheRestsFirst_AndFinishes()
    {
        // The rests used to keep their old links to each other, and alphaTab walked back over them for ever.
        const string song = "\\title \"R\" . :4 3.6 5.6 r r |";
        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(song), new RetrogradeCommand([Item(0, 0), Item(0, 3)]), NoteCommandTests.Song("r r 5.6 3.6 |"));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), new RetrogradeCommand([Item(0, 0), Item(0, 3)]));
    }

    [Fact]
    public void Retrograde_TurnsATieRound_AlsoAcrossTheBarLine()
    {
        const string inBar = "\\title \"R\" . :4 0.6 -.6 3.6 0.6 |";
        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(inBar), new RetrogradeCommand([Item(0, 0), Item(0, 3)]), NoteCommandTests.Song("0.6 3.6 0.6 -.6 |"));

        const string acrossBars = "\\title \"R\" . :4 0.6 2.6 3.6 5.6 | -.6 2.6 3.6 0.6 |";
        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(acrossBars), new RetrogradeCommand([Item(0, 0), Item(1, 3)]), NoteCommandTests.Song("0.6 3.6 2.6 5.6 | -.6 3.6 2.6 0.6 |"));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(acrossBars), new RetrogradeCommand([Item(0, 0), Item(1, 3)]));
    }

    [Fact]
    public void Retrograde_KeepsATripletTogether()
    {
        const string song = "\\title \"R\" . :4 0.6.8 {tu 3} 2.6.8 {tu 3} 3.6.8 {tu 3} 0.6.2 0.6.4 |";
        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(song), new RetrogradeCommand([Item(0, 0), Item(0, 4)]), NoteCommandTests.Song("0.6.4 0.6.2 3.6.8 {tu 3} 2.6.8 {tu 3} 0.6.8 {tu 3} |"));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), new RetrogradeCommand([Item(0, 0), Item(0, 4)]));
    }

    [Fact]
    public void Retrograde_CutsABeatAtTheBarLineIntoTiedPieces_WhenTheRangeStartsInTheMiddleOfABar()
    {
        // From beat 3 of bar 1 to beat 2 of bar 2 the bars hold 2 and 3 quarters; the half note lands across the bar line.
        const string song = "\\title \"R\" . :4 0.6 2.6 3.6 5.6 | :2 7.6 :4 8.6 0.6 |";
        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(song), new RetrogradeCommand([Item(0, 2), Item(1, 1)]), NoteCommandTests.Song("0.6 2.6 8.6 7.6 | -.6 5.6 3.6 0.6 |"));
        EditTestHelper.AssertSavesAsMidi(TestSongs.FromAlphaTex(song), new RetrogradeCommand([Item(0, 2), Item(1, 1)]));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), new RetrogradeCommand([Item(0, 2), Item(1, 1)]));
    }

    [Fact]
    public void Retrograde_BarLineCutThenUndoAndRedo_GivesTheSameSongAndNextNoteId()
    {
        const string song = "\\title \"R\" . :4 0.6 2.6 3.6 5.6 | :2 7.6 :4 8.6 0.6 |";
        EditTestHelper.AssertRedoRepeatsApply(TestSongs.FromAlphaTex(song), new RetrogradeCommand([Item(0, 2), Item(1, 1)]));
    }

    [Fact]
    public void Retrograde_RefusesATieToANoteOutsideTheRange_AndATupletThatWouldCrossABarLine()
    {
        NoteCommandTests.AssertRefused("\\title \"R\" . :4 0.6 -.6 3.6 0.6 |", new RetrogradeCommand([Item(0, 1), Item(0, 3)]), "A tied note reaches out of the selection, so nothing was changed.");
        NoteCommandTests.AssertRefused("\\title \"R\" . :4 0.6 2.6 3.6 5.6 |", new RetrogradeCommand([Item(0, 1)]), "Select at least two beats to play backwards.");
        NoteCommandTests.AssertRefused(
            "\\title \"R\" . :4 0.6 2.6 3.6 :8 5.6 5.6 | :4 0.6 2.6 3.6 0.6.8 {tu 3} 2.6.8 {tu 3} 3.6.8 {tu 3} |",
            new RetrogradeCommand([Item(0, 4), Item(1, 5)]),
            "A tuplet would land across a bar line, so nothing was changed.");
    }

    // A quarter, two bars of quarters and a bar with a 7:4 group on beat 1 and on beat 4. alphaTab cuts such a sixteenth to 137 ticks.
    private const string SevenTupletSong = "\\title \"R\" . :4 1.6 2.6 3.6 5.6 | 7.6 8.6 10.6 12.6 | 1.5 2.5 3.5 5.5 | " +
        ":16 0.6 {tu 7} 1.6 {tu 7} 2.6 {tu 7} 3.6 {tu 7} 4.6 {tu 7} 5.6 {tu 7} 6.6 {tu 7} :4 2.6 3.6 " +
        ":16 6.6 {tu 7} 5.6 {tu 7} 4.6 {tu 7} 3.6 {tu 7} 2.6 {tu 7} 1.6 {tu 7} 0.6 {tu 7} |";

    // A loop that does not end must fail the test, not block the run.
    private static Task WithinTimeLimit(Action test) => Task.Run(test).WaitAsync(TimeSpan.FromSeconds(30));

    // With whole-tick lengths these groups of seven left no room in the last bar; with exact lengths every bar is full again.
    private static void AssertTurnsTheSevenTupletSong(IEditCommand command)
    {
        var score = TestSongs.FromAlphaTex(SevenTupletSong);
        var before = EditTestHelper.SavedContent(score);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.All(score.Tracks[0].Staves[0].Bars, bar => Assert.InRange(bar.Voices[0].Beats.Sum(TupletTime.ExactDuration), 3839, 3841));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public Task Retrograde_OfGroupsOfSevenOverFourBars_EndsWithFullBars() => WithinTimeLimit(() =>
        AssertTurnsTheSevenTupletSong(new RetrogradeCommand([Item(0, 3), Item(3, 15)])));

    [Fact]
    public Task RetrogradeInversion_OfGroupsOfSevenOverFourBars_EndsWithFullBars() => WithinTimeLimit(() =>
        AssertTurnsTheSevenTupletSong(new RetrogradeInversionCommand([Item(0, 3), Item(3, 15)], 52, null, OutsideDirection.Up)));

    [Fact]
    public void Retrograde_MovesEachNotesMidiValuesWithTheNote()
    {
        var screen = Open("\\title \"R\" . :4 3.6 5.6 7.6 8.6 |");
        var notes = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes).ToList();
        NotePerformances.Set(notes[0], new NotePerformance(Velocity: 20, OffsetTicks: 12));
        SelectBar(screen, 0);

        Assert.True(screen.Apply(new RetrogradeCommand(screen.Selection.Items)).Success);
        var last = BarOf(screen, 0).Voices[0].Beats[3].Notes[0];
        Assert.Equal(43, (int)last.RealValue);
        Assert.Equal(new NotePerformance(Velocity: 20, OffsetTicks: 12), NotePerformances.Get(last));

        Assert.True(screen.Undo().Success);
        Assert.Equal(new NotePerformance(Velocity: 20, OffsetTicks: 12), NotePerformances.Get(BarOf(screen, 0).Voices[0].Beats[0].Notes[0]));
    }

    [Fact]
    public void Retrograde_DropsSlidesHammerOnsAndBends_NamesThemInTheMessage_AndTurnsACrescendoRound()
    {
        const string song = "\\title \"R\" . :4 3.6{ss} 5.6 7.6{h} 8.6{b (0 4) cre} |";
        var screen = Open(song);
        SelectBar(screen, 0);

        var result = screen.Apply(new RetrogradeCommand(screen.Selection.Items));

        Assert.True(result.Success, result.Message);
        Assert.Equal("Dropped 1 slide, 1 hammer-on or pull-off, 1 bend: they only work forward.", result.Message);
        Assert.Equal([48, 47, 45, 43], PitchesOfBar(screen, 0));
        var beats = BeatsOfFirstBar(screen);
        Assert.All(beats.SelectMany(beat => beat.Notes), note =>
        {
            Assert.Equal(SlideOutType.None, note.SlideOutType);
            Assert.False(note.IsHammerPullOrigin);
            Assert.Empty(note.BendPoints ?? []);
        });
        Assert.Equal(CrescendoType.Decrescendo, beats[0].Crescendo);

        Assert.True(screen.Undo().Success);
        var restored = BeatsOfFirstBar(screen);
        Assert.Equal(SlideOutType.Shift, restored[0].Notes[0].SlideOutType);
        Assert.True(restored[2].Notes[0].IsHammerPullOrigin);
        Assert.Single(restored[3].Notes[0].BendPoints!, point => point.Value == 4);
        Assert.Equal(CrescendoType.Crescendo, restored[3].Crescendo);
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), new RetrogradeCommand([Item(0, 0), Item(0, 3)]));
    }

    [Fact]
    public void Retrograde_DropsALinkFromTheBeatBeforeTheRange()
    {
        var screen = Open("\\title \"R\" . :4 3.6{h} 5.6 7.6 8.6 |");
        var result = screen.Apply(new RetrogradeCommand([Item(0, 1), Item(0, 3)]));

        Assert.True(result.Success, result.Message);
        Assert.Equal("Dropped 1 hammer-on or pull-off: they only work forward.", result.Message);
        Assert.False(BeatsOfFirstBar(screen)[0].Notes[0].IsHammerPullOrigin);
        Assert.Equal([43, 48, 47, 45], PitchesOfBar(screen, 0));
    }

    [Fact]
    public void Retrograde_IsInTheToolsMenuAndTheRightClickWithCtrlShiftG_AndRunsAsOneUndoStep()
    {
        using var folder = new TempFolder("retrograde");
        var screen = Open(InC);
        SelectBar(screen, 0);
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Retrograde");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == "Melodic").Children!.Single(item => item.Label == "Retrograde");

        Assert.Equal("Ctrl+Shift+G", barLine.KeyText);
        Assert.Equal(EditorAction.Retrograde, EditorKeys.Find("G", true, true)!.Action);
        Assert.Equal("Ctrl+Shift+G", line.Shortcut);

        Assert.True(line.Run!().Success);
        Assert.Equal([48, 47, 45, 43], PitchesOfBar(screen, 0));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void RetrogradeInversion_MirrorsThePitchesAndThenPlaysThemBackwards_InOneUndoStep()
    {
        var screen = Open(InC);
        SelectBar(screen, 0);

        var result = screen.Apply(new RetrogradeInversionCommand(screen.Selection.Items, 52, null, OutsideDirection.Up));

        Assert.True(result.Success, result.Message);
        Assert.Equal([56, 57, 59, 61], PitchesOfBar(screen, 0));
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal([43, 45, 47, 48], PitchesOfBar(screen, 0));
    }

    [Fact]
    public void RetrogradeInversion_SkipsAndNamesAnUnplayableBeat_AndStillPlaysTheRangeBackwards()
    {
        var screen = Open("\\title \"R\" . :4 0.6 10.6 0.6 :8 0.6 0.6 |");
        SelectBar(screen, 0);

        var result = screen.Apply(new RetrogradeInversionCommand(screen.Selection.Items, 44, null, OutsideDirection.Up));

        Assert.True(result.Success, result.Message);
        Assert.Equal("Skipped 1 beat with a note that cannot be played there: bar 1, beat 2. Choose a smaller step or another octave, or a track whose strings reach that pitch.", result.Message);
        Assert.Equal([48, 48, 48, 50, 48], PitchesOfBar(screen, 0));
        Assert.Equal([Duration.Eighth, Duration.Eighth, Duration.Quarter, Duration.Quarter, Duration.Quarter], LengthsOfBar(screen, 0));
    }

    [Fact]
    public void RetrogradeInversion_IsInTheToolsMenuWithTheInvertSettingsAndCtrlShiftU()
    {
        var screen = Open("\\title \"R\" . :4 8.6 7.6 5.6 3.6 |");
        SelectBar(screen, 0);
        var tool = Tool(EditorAction.RetrogradeInversion);

        Assert.Equal(InvertTool.Fields, tool.Fields);
        Assert.Equal("Ctrl+Shift+U", EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Retrograde inversion…").KeyText);
        Assert.Equal(EditorAction.RetrogradeInversion, EditorKeys.Find("U", true, true)!.Action);

        // The first selected note (C3) is the axis, so the notes mirror upwards from it, then play backwards.
        Assert.True(tool.Run(screen, ToolValues.Defaults(InvertTool.Fields)).Success);
        Assert.Equal([53, 51, 49, 48], PitchesOfBar(screen, 0));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void Rotate_MovesEveryPitchByNPlacesOverTheSameRhythm_AndWrapsAround_AndUndoPutsTheNotesBack()
    {
        var screen = Open("\\title \"R\" . :4 3.6 :8 5.6 7.6 :4 8.6 :8 0.6 0.6 |");
        SelectBar(screen, 0);
        var lengths = LengthsOfBar(screen, 0);

        Assert.True(screen.Apply(new RotatePitchesCommand(screen.Selection.Items, 1)).Success);
        Assert.Equal([40, 43, 45, 47, 48, 40], PitchesOfBar(screen, 0));
        Assert.Equal(lengths, LengthsOfBar(screen, 0));
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal([43, 45, 47, 48, 40, 40], PitchesOfBar(screen, 0));

        Assert.True(screen.Apply(new RotatePitchesCommand(screen.Selection.Items, -2)).Success);
        Assert.Equal([47, 48, 40, 40, 43, 45], PitchesOfBar(screen, 0));
        Assert.True(screen.Undo().Success);

        // Seven places over six beats is one place.
        Assert.True(screen.Apply(new RotatePitchesCommand(screen.Selection.Items, 7)).Success);
        Assert.Equal([40, 43, 45, 47, 48, 40], PitchesOfBar(screen, 0));
        Assert.Equal(lengths, LengthsOfBar(screen, 0));
    }

    [Fact]
    public void Rotate_ChordsMoveAsUnits_AcrossBars()
    {
        var screen = Open("\\title \"R\" . :4 (3.6 5.5) (0.6 2.5) (7.6 5.5) 0.6 | 0.6 0.6 0.6 0.6 |");
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        Assert.True(screen.Apply(new RotatePitchesCommand([Item(0, 0), Item(0, 1), Item(0, 2)], 1)).Success);

        var beats = BarOf(screen, 0).Voices[0].Beats;
        Assert.Equal([[47, 50], [43, 50], [40, 47], [40]], beats.Select(beat => beat.Notes.Select(note => (int)note.RealValue).Order().ToArray()).ToArray());
    }

    [Fact]
    public void Rotate_IsInTheToolsMenuWithTheNumberOfPlacesAndCtrlShiftQ()
    {
        var screen = Open(InC);
        SelectBar(screen, 0);
        var tool = Tool(EditorAction.RotatePitches);

        Assert.Equal(RotateTool.Fields, tool.Fields);
        Assert.Equal("Ctrl+Shift+Q", EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Rotate pitches…").KeyText);
        Assert.Equal(EditorAction.RotatePitches, EditorKeys.Find("Q", true, true)!.Action);

        Assert.True(tool.Run(screen, ToolValues.Defaults(RotateTool.Fields)).Success);
        Assert.Equal([48, 43, 45, 47], PitchesOfBar(screen, 0));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void Rotate_SentenceSaysThePitchesMoveLaterOrEarlier()
    {
        var screen = Open(InC);
        SelectBar(screen, 0);
        var tool = Tool(EditorAction.RotatePitches);
        var defaults = ToolValues.Defaults(RotateTool.Fields);

        Assert.Equal("The pitches of 4 beats move 1 place later.", tool.Preview!(screen, defaults));
        Assert.Equal("The pitches of 4 beats move 2 places earlier.", tool.Preview!(screen, defaults.With("places", "-2")));
    }

    private static List<Beat> BeatsOfFirstBar(EditorScreen screen) => BarOf(screen, 0).Voices[0].Beats.ToList();

    [Theory]
    [InlineData("3.6{tb (0 -4)} 5.6{tb (0 -4)} 7.6 8.6", 0, 2)]
    [InlineData("3.6{tb (0 -4)} 5.6{tb (0 -4)} 7.6{tb (0 -4)} 8.6", 0, 3)]
    [InlineData("3.6 5.6{tb (0 -4)} 7.6{tb (0 -4)} 8.6", 1, 2)]
    [InlineData("3.6{tb (0 -4)} 5.6{tb (0 -4)} 7.6{tb (0 -4)} 8.6", 1, 2)]
    public void Retrograde_OverWhammyNotesInARow_DropsThem_AndOneUndoGivesTheOldSong(string bar, int firstSelected, int dropped)
    {
        for (int inversion = 0; inversion < 2; inversion++)
        {
            var screen = Open("\\title \"R\" . :4 " + bar + " |");
            SelectedItem[] items = [.. Enumerable.Range(firstSelected, 4 - firstSelected).Select(beat => new SelectedItem(new BeatPosition(0, 0, 0, 0, beat), null))];
            var before = EditTestHelper.SavedContent(screen.Score);
            IEditCommand command = inversion == 0 ? new RetrogradeCommand(items) : new RetrogradeInversionCommand(items, 45, null, OutsideDirection.Up);

            var result = screen.Apply(command);

            Assert.True(result.Success, result.Message);
            Assert.Contains($"Dropped {dropped} bends", result.Message);
            screen.Draw().Dispose();
            Assert.Equal("", screen.DrawProblem);
            Assert.True(screen.Undo().Success);
            Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        }
    }

    private const string KeptSentence = "They kept their own pitches; the other notes changed places among themselves.";

    private static int[] StruckPitches(EditorScreen screen) =>
        [.. BarOf(screen, 0).Voices[0].Beats.SelectMany(beat => beat.Notes).Where(note => !note.IsTieDestination).Select(note => (int)note.RealValue).Order()];

    private static EditResult ApplyAndKeepEveryPitch(EditorScreen screen, IEditCommand command, params int[][] expected)
    {
        var before = StruckPitches(screen);
        var sets = PitchSetsOfBar(screen, 0);

        var result = screen.Apply(command);

        Assert.True(result.Success, result.Message);
        Assert.Equal(expected, PitchSetsOfBar(screen, 0));
        Assert.Equal(before, StruckPitches(screen));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(sets, PitchSetsOfBar(screen, 0));
        return result;
    }

    // 0 = reverse, else the places to rotate by.
    private static IEditCommand ReorderCommand(IReadOnlyList<SelectedItem> items, int places) =>
        places == 0 ? new ReversePitchesCommand(items) : new RotatePitchesCommand(items, places);

    [Theory]
    [InlineData(0, 52, 50, 48)]
    [InlineData(1, 52, 48, 50)]
    [InlineData(-1, 50, 52, 48)]
    public void ReorderPitches_AHeldNoteIsOneNote(int places, int first, int second, int held)
    {
        var screen = Open("\\title \"R\" . :4 3.5 5.5 7.5 -.5 |");
        SelectBar(screen, 0);

        var result = ApplyAndKeepEveryPitch(screen, ReorderCommand(screen.Selection.Items, places), [first], [second], [held], [held]);

        Assert.Equal("", result.Message);
    }

    [Theory]
    [InlineData(0, 48, 45, 43)]
    [InlineData(1, 48, 43, 45)]
    [InlineData(-1, 45, 48, 43)]
    public void ReorderPitches_AHarmonicKeepsItsPlace_AndTheOthersTurnRound(int places, int first, int second, int last)
    {
        var screen = Open("\\title \"R\" . :4 3.6 5.6 12.6{nh} 8.6 |");
        SelectBar(screen, 0);
        int harmonic = PitchesOfBar(screen, 0)[2];

        var result = ApplyAndKeepEveryPitch(screen, ReorderCommand(screen.Selection.Items, places), [first], [second], [harmonic], [last]);

        Assert.EndsWith(KeptSentence, result.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void ReorderPitches_AUnitWithNoPlayablePlace_KeepsItsPitch_AndNoOtherBeatGetsIt(int places)
    {
        var screen = Open("\\title \"R\" . :4 (0.6 7.5) 10.5 0.6 r |");
        SelectedItem[] items = [new(NoteCommandTests.Beat(0, 0), NoteCommandTests.SecondLowestString), Item(0, 1), Item(0, 2)];

        var result = ApplyAndKeepEveryPitch(screen, ReorderCommand(items, places), [40, 52], [40], [55], []);

        Assert.Contains("bar 1, beat 1", result.Message, StringComparison.Ordinal);
        Assert.EndsWith(KeptSentence, result.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void ReorderPitches_AChordAgainstAHeldSingleNote_LosesNoPitch(int places)
    {
        var screen = Open("\\title \"R\" . :4 (3.6 3.5) 7.5 -.5 5.5 |");
        SelectBar(screen, 0);

        ApplyAndKeepEveryPitch(screen, ReorderCommand(screen.Selection.Items, places), [50], [52], [52], [43, 48]);
    }

    [Fact]
    public void ReorderPitches_ATieThatIsNotSelectedOrHeldWhole_StaysAsItIs()
    {
        var partlyHeld = Open("\\title \"R\" . :4 (3.5 5.4) (-.5 7.4) 8.5 10.5 |");
        SelectBar(partlyHeld, 0);
        ApplyAndKeepEveryPitch(partlyHeld, new ReversePitchesCommand(partlyHeld.Selection.Items), [48, 55], [48, 57], [55], [53]);

        var partlySelected = Open("\\title \"R\" . :4 3.5 5.5 7.5 -.5 |");
        ApplyAndKeepEveryPitch(partlySelected, new ReversePitchesCommand([Item(0, 0), Item(0, 1), Item(0, 2)]), [50], [48], [52], [52]);
    }

    [Fact]
    public void ReorderPitches_AMutedNoteStays_AndADrumTrackIsRefused()
    {
        var muted = Open("\\title \"R\" . :4 3.5 5.5{x} 7.5 r |");
        SelectBar(muted, 0);
        int dead = PitchesOfBar(muted, 0)[1];
        ApplyAndKeepEveryPitch(muted, new ReversePitchesCommand(muted.Selection.Items), [52], [dead], [48], []);

        var drums = Open("\\title \"R\" . \\track \"D\" \\instrument percussion :4 42 38 42 38 |");
        SelectBar(drums, 0);
        var result = drums.Apply(new ReversePitchesCommand(drums.Selection.Items));
        Assert.False(result.Success);
        Assert.Contains("drum", result.Message, StringComparison.Ordinal);
    }

    private const string NothingMirrored = "No note could be mirrored, so the notes were only played backwards. ";

    [Fact]
    public void RetrogradeInversion_WithEveryMirroredNoteTooLow_SaysThatItOnlyPlayedBackwards()
    {
        var screen = Open("\\title \"R\" . :2 1.6 3.6 |");
        SelectBar(screen, 0);

        var result = screen.Apply(new RetrogradeInversionCommand(screen.Selection.Items, 40, null, OutsideDirection.Up));

        Assert.True(result.Success, result.Message);
        Assert.StartsWith(NothingMirrored + "Skipped 2 beats with a note that cannot be played there", result.Message);
        Assert.Equal([43, 41], PitchesOfBar(screen, 0));
        Assert.True(screen.Undo().Success);
        Assert.Equal([41, 43], PitchesOfBar(screen, 0));
    }

    [Fact]
    public void RetrogradeInversion_OnADrumTrack_SaysThatItOnlyPlayedBackwards()
    {
        var screen = Open("\\title \"R\" . \\track \"D\" \\instrument percussion :4 36 42 38 42 |");
        SelectBar(screen, 0);
        var hits = PitchesOfBar(screen, 0);

        var result = screen.Apply(new RetrogradeInversionCommand(screen.Selection.Items, hits[0], null, OutsideDirection.Up));

        Assert.True(result.Success, result.Message);
        Assert.StartsWith(NothingMirrored + "Skipped 3 beats on a drum track:", result.Message);
        Assert.Equal(Enumerable.Reverse(hits), PitchesOfBar(screen, 0));
        Assert.True(screen.Undo().Success);
        Assert.Equal(hits, PitchesOfBar(screen, 0));
    }

    [Fact]
    public void RetrogradeInversion_WithAnAxisThatChangesNoPitch_SaysNothingAboutTheMirror()
    {
        var screen = Open("\\title \"R\" . :4 3.6 3.6 3.6 r |");
        SelectBar(screen, 0);

        var result = screen.Apply(new RetrogradeInversionCommand(screen.Selection.Items, 43, null, OutsideDirection.Up));

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message);
        Assert.True(screen.Undo().Success);
        Assert.Equal([43, 43, 43], PitchesOfBar(screen, 0));
    }

    private static readonly PitchWheelPoint[] DrawnBend = [new(0, 0), new(480, 4096), new(960, 4096)];

    [Fact]
    public void Retrograde_TakesOffBothKindsOfBend_KeepsTheVelocity_AndUndoBringsThemBack()
    {
        using var folder = new TempFolder("retrobend");
        var screen = Open("\\title \"R\" . :4 3.6 5.6{b (0 4)} 7.6 8.6 |");
        var drawn = BarOf(screen, 0).Voices[0].Beats[0].Notes[0];
        NotePerformances.Set(drawn, new NotePerformance(Velocity: 90, PitchWheel: DrawnBend));
        SelectBar(screen, 0);

        var result = screen.Apply(new RetrogradeCommand(screen.Selection.Items));

        Assert.True(result.Success, result.Message);
        Assert.Equal("Dropped 2 bends: they only work forward.", result.Message);
        Assert.Empty(NotePerformances.Get(drawn)!.Wheel);
        Assert.Equal(90, NotePerformances.Get(drawn)!.Velocity);
        string midi = Path.Combine(folder.Path, "song.mid");
        Assert.Equal("", VelocityTestSong.SaveAs(screen.Score, midi, out _));
        Assert.All(Melanchall.DryWetMidi.Core.MidiFile.Read(midi).Chunks.OfType<Melanchall.DryWetMidi.Core.TrackChunk>().SelectMany(chunk => chunk.Events).OfType<Melanchall.DryWetMidi.Core.PitchBendEvent>(),
            bend => Assert.Equal(8192, (int)bend.PitchValue));
        Assert.True(screen.Undo().Success);
        Assert.Equal(DrawnBend, NotePerformances.Get(BarOf(screen, 0).Voices[0].Beats[0].Notes[0])!.Wheel);
    }

    [Fact]
    public void Retrograde_KeepsADrawnVibrato()
    {
        var screen = Open("\\title \"R\" . :4 3.6 5.6 7.6 8.6 |");
        var swinging = BarOf(screen, 0).Voices[0].Beats[0].Notes[0];
        var wave = RollVibratoSettings.Default.Wave(960);
        NotePerformances.Set(swinging, new NotePerformance(PitchWheel: wave));
        SelectBar(screen, 0);

        var result = screen.Apply(new RetrogradeCommand(screen.Selection.Items));

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message);
        Assert.Equal(wave, NotePerformances.Get(swinging)!.Wheel);
    }

    [Theory]
    [InlineData("tu (9 8)", 9, "16")]
    [InlineData("tu (11 8)", 11, "16")]
    [InlineData("tu (13 8)", 13, "16")]
    [InlineData("tu (7 4)", 7, "8")]
    public void Retrograde_TurnsTwoBarsWithALongGroup_TheGroupInEitherBar(string tuplet, int notes, string length)
    {
        string group = string.Join(" ", Enumerable.Repeat($"3.6.{length}{{{tuplet}}}", notes)) + " 5.6.2";
        const string quarters = "5.6.4 5.6.4 5.6.4 5.6.4";
        foreach (string bars in new[] { $"{group} | {quarters}", $"{quarters} | {group}" })
        {
            AssertTurnedWithFullBars($"\\title \"R\" . {bars} |", 0);
        }
    }

    [Theory]
    [InlineData("3.6.16{tu (7 4)} 3.6.16{tu (7 4)} 3.6.16{tu (7 4)} 3.6.16{tu (7 4)} 3.6.16{tu (7 4)} 3.6.16{tu (7 4)} 3.6.16{tu (7 4)} 5.6.4 5.6.4 5.6.4")]
    [InlineData("5.6.4 5.6.4 5.6.4 3.6.16{tu (7 4)} 3.6.16{tu (7 4)} 3.6.16{tu (7 4)} 3.6.16{tu (7 4)} 3.6.16{tu (7 4)} 3.6.16{tu (7 4)} 3.6.16{tu (7 4)}")]
    public void Retrograde_FromAQuarterOverAWholeBarAndASeptupletBar_KeepsFullBars(string last)
    {
        AssertTurnedWithFullBars($"\\title \"R\" . :4 3.6 3.6 3.6 3.6 | 5.6 5.6 5.6 5.6 | {last} |", 3);
    }

    /// <summary>Turns everything from beat <paramref name="firstBeat"/> of bar 1 to the end; every bar stays full and undo gives the same bytes.</summary>
    private static void AssertTurnedWithFullBars(string song, int firstBeat)
    {
        var score = TestSongs.FromAlphaTex(song);
        var bars = score.Tracks[0].Staves[0].Bars;
        var lastPlace = new BeatPosition(0, 0, bars.Count - 1, 0, bars[^1].Voices[0].Beats.Count - 1);
        var before = EditTestHelper.SavedContent(score);
        var command = new RetrogradeCommand([new(new BeatPosition(0, 0, 0, 0, firstBeat), null), new(lastPlace, null)]);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.All(bars, bar => Assert.InRange(bar.Voices[0].Beats.Sum(TupletTime.ExactDuration), 3839, 3841));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Retrograde_AGroupThatWouldReallyCrossABarLine_IsStillRefused()
    {
        const string song = "\\title \"R\" . :4 3.6 3.6 3.6 3.6 | 5.6.8{tu 3} 5.6.8{tu 3} 5.6.8{tu 3} 7.6.8 r.2 r.8 |";

        NoteCommandTests.AssertRefused(song, new RetrogradeCommand([Item(0, 3), Item(1, 3)]), "A tuplet would land across a bar line, so nothing was changed.");
    }
}
