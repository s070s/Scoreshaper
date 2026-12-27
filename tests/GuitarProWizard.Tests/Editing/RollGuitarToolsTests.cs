using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The piano roll's guitar and bass operations and view commands as registered score tools (RollGuitarTools, RollViewTools): words, keys, refusals and one undo step each.</summary>
public sealed class RollGuitarToolsTests
{
    private const string Title = "\\title \"Roll\" . ";
    private const string NoteOnAString = ":4 5.5 r r r | r.1 |";
    private const string TwoNotesOnAString = ":4 5.5 7.5 r r | r.1 |";
    private const string TwoSamePitchNotes = ":4 5.5 5.5 r r | r.1 |";
    private const int MostStrings = 12;
    private const string DrumNote = "\\track \"Drums\" \\instrument percussion :4 36 r r r |";

    private static EditorScreen Open(string alphaTex) =>
        new(new EditorSong(TestSongs.FromAlphaTex(Title + alphaTex), "", SongPlace.New, [], []));

    private static EditResult Run(EditorScreen screen, string toolId, ToolValues? values = null)
    {
        var tool = EditorTools.Registry.ForId(toolId)!;
        return tool.Run(screen, values ?? ToolValues.Defaults(tool.Fields));
    }

    private static List<RollNote> NotesOf(EditorScreen screen) => [.. RollKeyEdits.EditedNotes(RollModel.Build(screen.Score, 0, 0, 0))];

    private static void SelectFirstNote(EditorScreen screen) =>
        screen.Selection.SelectNote(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0]);

    [Theory]
    [InlineData("change-string-up", "Guitar techniques")]
    [InlineData("change-string-down", "Guitar techniques")]
    [InlineData("move-to-string", "Guitar techniques")]
    [InlineData("set-fret", "Pitch")]
    [InlineData("hammer-pull-off", "Guitar techniques")]
    [InlineData("roll-slide", "Guitar techniques")]
    [InlineData("tie-to-next", "Roll rhythm")]
    [InlineData("untie", "Roll rhythm")]
    [InlineData("loop-time-selection", "Piano roll playback")]
    [InlineData("clear-loop", "Piano roll playback")]
    [InlineData("stop-all-sound", "Piano roll playback")]
    [InlineData("hide-empty-drum-rows", "Piano roll view")]
    public void RollTools_AreRegistered_WithNoKey_InTheirGroup_AndNeedOnlyASong(string toolId, string group)
    {
        var tool = EditorTools.Registry.ForId(toolId);

        Assert.NotNull(tool);
        Assert.Equal(group, tool.Group);
        Assert.Equal("", EditorKeys.ShortcutOf(tool.Action));
        Assert.Equal(EditorKeyScope.Roll, tool.Key.Scope);
        Assert.Equal(ToolNeeds.Song, tool.Needs);
        Assert.NotEmpty(tool.Key.Words);
    }

    [Theory]
    [InlineData("change-string-up")]
    [InlineData("change-string-down")]
    [InlineData("move-to-string")]
    [InlineData("set-fret")]
    [InlineData("hammer-pull-off")]
    [InlineData("palm-mute")]
    [InlineData("let-ring")]
    [InlineData("dead-note")]
    [InlineData("tie-to-next")]
    [InlineData("untie")]
    public void WithNothingSelected_AGuitarTool_SaysSoInPlainWords_AndChangesNothing(string toolId)
    {
        var screen = Open(NoteOnAString);

        var result = Run(screen, toolId);

        Assert.False(result.Success);
        Assert.NotEmpty(result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void ChangeStringUp_MovesTheNoteToTheNextStringAbove_KeepingItsPitch_AsOneUndoStep()
    {
        var screen = Open(NoteOnAString);
        SelectFirstNote(screen);
        var before = NotesOf(screen)[0];
        var saved = EditTestHelper.SavedContent(screen.Score);

        var result = Run(screen, "change-string-up");

        Assert.True(result.Success, result.Message);
        var after = NotesOf(screen)[0];
        Assert.Equal(before.Pitch, after.Pitch);
        Assert.Equal(before.StringNumber + 1, after.StringNumber);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.True(saved.SequenceEqual(EditTestHelper.SavedContent(screen.Score)));
    }

    [Fact]
    public void ChangeStringDown_GoesBack_AndRefusesWhenNoLowerStringCanPlayTheNote()
    {
        var screen = Open(NoteOnAString);
        SelectFirstNote(screen);
        Assert.True(Run(screen, "change-string-up").Success);
        SelectFirstNote(screen);
        Assert.True(Run(screen, "change-string-down").Success);

        // Each press goes one string lower until none can play the note (there are only six strings).
        var result = EditResult.Done([]);
        for (int press = 0; press < MostStrings && result.Success; press++)
        {
            SelectFirstNote(screen);
            result = Run(screen, "change-string-down");
        }

        Assert.False(result.Success);
        Assert.Contains("no lower string", result.Message);
    }

    [Theory]
    [InlineData("5.1", "change-string-up", "The note A4 has no higher string that can play it. Change string down moves it to string 2.")]
    [InlineData("5.6", "change-string-down", "The note A2 has no lower string that can play it. Change string up moves it to string 5.")]
    [InlineData("0.6", "change-string-down", "The note E2 has no other string that can play it.")]
    [InlineData("0.6", "change-string-up", "The note E2 has no other string that can play it.")]
    public void ChangeString_WithNoStringOnThatSide_NamesTheOtherWayWhenThereIsOne(string note, string toolId, string expected)
    {
        var screen = Open($":4 {note} r r r | r.1 |");
        SelectFirstNote(screen);

        var result = Run(screen, toolId);

        Assert.False(result.Success);
        Assert.Equal(expected, result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void MoveToString_UsesGuitarProsNumber_AndSaysWhenTheTrackHasFewerStrings()
    {
        var screen = Open(NoteOnAString);
        SelectFirstNote(screen);
        var fields = EditorTools.Registry.ForId("move-to-string")!.Fields;
        var pitch = NotesOf(screen)[0].Pitch;

        var tooHigh = Run(screen, "move-to-string", ToolValues.Defaults(fields).With("string", "9"));
        Assert.False(tooHigh.Success);
        Assert.Contains("only 6 strings", tooHigh.Message);

        var result = Run(screen, "move-to-string", ToolValues.Defaults(fields).With("string", "4"));

        Assert.True(result.Success, result.Message);
        var note = NotesOf(screen)[0];
        Assert.Equal(pitch, note.Pitch);
        Assert.Equal(0, note.Fret);
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void SetFret_PutsTheNoteOnTheTypedFret_OfItsOwnString()
    {
        var screen = Open(NoteOnAString);
        SelectFirstNote(screen);
        var fields = EditorTools.Registry.ForId("set-fret")!.Fields;
        var note = NotesOf(screen)[0];

        var result = Run(screen, "set-fret", ToolValues.Defaults(fields).With("fret", "7"));

        Assert.True(result.Success, result.Message);
        var moved = NotesOf(screen)[0];
        Assert.Equal(note.StringNumber, moved.StringNumber);
        Assert.Equal(7, moved.Fret);
        Assert.Equal(note.Pitch + 2, moved.Pitch);
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Theory]
    [InlineData("palm-mute")]
    [InlineData("let-ring")]
    [InlineData("dead-note")]
    public void ATechniqueTool_TurnsOnThenOff_EachAsOneUndoStep(string toolId)
    {
        var screen = Open(NoteOnAString);
        SelectFirstNote(screen);

        Assert.True(Run(screen, toolId).Success);
        Assert.True(HasTechnique(NotesOf(screen)[0], toolId));
        SelectFirstNote(screen);
        Assert.True(Run(screen, toolId).Success);

        Assert.False(HasTechnique(NotesOf(screen)[0], toolId));
        Assert.Equal(2, screen.History.UndoSteps);
    }

    private static bool HasTechnique(RollNote note, string toolId) => toolId switch
    {
        "palm-mute" => note.IsPalmMute,
        "let-ring" => note.IsLetRing,
        _ => note.IsDead,
    };

    [Fact]
    public void HammerPullOff_NeedsANoteAfterIt_AndLinksTheNoteToTheNextOne()
    {
        var alone = Open(NoteOnAString);
        SelectFirstNote(alone);
        Assert.False(Run(alone, "hammer-pull-off").Success);

        var pair = Open(TwoNotesOnAString);
        SelectFirstNote(pair);
        var result = Run(pair, "hammer-pull-off");

        Assert.True(result.Success, result.Message);
        Assert.True(NotesOf(pair)[0].IsHammerPullOrigin);
        Assert.Equal(1, pair.History.UndoSteps);
    }

    [Fact]
    public void HammerPullOff_OnSeveralNotesInARowOnOneString_LinksThemToEachOther_AndLeavesTheLastOneUnmarked_AndTogglesOff()
    {
        var screen = Open(":4 5.5 7.5 5.5 r | r.1 |");
        screen.Selection.SelectNotes([.. screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Take(3).Select(beat => beat.Notes[0])]);

        var on = Run(screen, "hammer-pull-off");

        Assert.True(on.Success, on.Message);
        Assert.Equal([true, true, false], NotesOf(screen).Take(3).Select(note => note.IsHammerPullOrigin));
        var off = Run(screen, "hammer-pull-off");
        Assert.True(off.Success, off.Message);
        Assert.Equal([false, false, false], NotesOf(screen).Take(3).Select(note => note.IsHammerPullOrigin));
    }

    [Fact]
    public void ATechniqueTool_OnATrackWithoutStrings_RefusesInPlainWords()
    {
        var screen = Open(DrumNote);
        screen.Selection.SelectSong(screen.Score);

        var result = Run(screen, "palm-mute");

        Assert.False(result.Success);
        Assert.Equal("A drum hit takes no guitar techniques, accents or trills.", result.Message);
    }

    [Fact]
    public void Slide_RunsTheSlidesCommand_AsOneUndoStep()
    {
        var screen = Open(TwoNotesOnAString);
        SelectFirstNote(screen);

        var result = Run(screen, "roll-slide");

        Assert.True(result.Success, result.Message);
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void TieToNext_TiesTwoNotesOfOnePitch_AndUntieBreaksThemApart()
    {
        var screen = Open(TwoSamePitchNotes);
        SelectFirstNote(screen);

        var tied = Run(screen, "tie-to-next");

        Assert.True(tied.Success, tied.Message);
        Assert.True(NotesOf(screen)[0].IsTiedChain);
        SelectFirstNote(screen);
        var untied = Run(screen, "untie");
        Assert.True(untied.Success, untied.Message);
        Assert.All(NotesOf(screen), note => Assert.False(note.IsTiedChain));
        Assert.Equal(2, screen.History.UndoSteps);
    }

    [Fact]
    public void TieToNext_WithTwoSelectedNotesOfAChord_TiesOnlyThoseAndLeavesTheBassAlone()
    {
        var screen = Open(":4 (5.6 7.5 7.4) (3.6 7.5 7.4) r r | r.1 |");
        var firstChord = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        screen.Selection.SelectNotes(firstChord.Notes.Where(note => note.Fret == 7).ToList());

        var result = Run(screen, "tie-to-next");

        Assert.True(result.Success, result.Message);
        var secondChord = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1];
        var bass = secondChord.Notes.Single(note => note.Fret == 3);
        Assert.Equal(3, bass.Fret);
        Assert.False(bass.IsTieDestination);
        Assert.All(secondChord.Notes.Where(note => note.Fret == 7), note => Assert.True(note.IsTieDestination));
    }

    [Fact]
    public void TieToNext_WithNoSamePitchNoteAfter_SaysSo()
    {
        var screen = Open(TwoNotesOnAString);
        SelectFirstNote(screen);

        var result = Run(screen, "tie-to-next");

        Assert.False(result.Success);
        Assert.Contains("no note of the same pitch", result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void AStringTool_OnADrumTrack_RefusesBecauseItHasNoStrings()
    {
        var screen = Open(DrumNote);
        screen.Selection.SelectSong(screen.Score);

        var result = Run(screen, "change-string-up");

        Assert.False(result.Success);
        Assert.Equal("This track has no strings.", result.Message);
    }

    [Theory]
    [InlineData("loop-time-selection")]
    [InlineData("clear-loop")]
    [InlineData("stop-all-sound")]
    [InlineData("hide-empty-drum-rows")]
    [InlineData("key-detection-top-three")]
    [InlineData("out-of-scale-notes")]
    [InlineData("fold-to-scale")]
    [InlineData("show-hide-curve-points")]
    public void AViewTool_WithoutARoll_RefusesInPlainWords_AndMakesNoUndoStep(string toolId)
    {
        var screen = Open(NoteOnAString);

        var result = Run(screen, toolId);

        Assert.False(result.Success);
        Assert.Equal("Show the piano roll first (F3).", result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Theory]
    [InlineData("loop-time-selection", "LoopTimeSelection")]
    [InlineData("clear-loop", "ClearLoop")]
    [InlineData("stop-all-sound", "StopAllSound")]
    [InlineData("hide-empty-drum-rows", "ToggleHideEmptyDrumRows")]
    [InlineData("key-detection-top-three", "ShowKeyGuesses")]
    [InlineData("out-of-scale-notes", "ShowOutOfScaleList")]
    [InlineData("fold-to-scale", "ToggleFoldToScale")]
    [InlineData("show-hide-curve-points", "ToggleCurvePoints")]
    public void AViewTool_AsksTheRoll_AndChangesNoMusic(string toolId, string expectedCall)
    {
        var screen = Open(NoteOnAString);
        var roll = new FakeRoll();
        screen.RollView = roll;
        var saved = EditTestHelper.SavedContent(screen.Score);

        var result = Run(screen, toolId);

        Assert.True(result.Success, result.Message);
        Assert.Equal([expectedCall], roll.Calls);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.True(saved.SequenceEqual(EditTestHelper.SavedContent(screen.Score)));
    }

    [Fact]
    public void AViewTool_ShowsTheRollsOwnRefusal()
    {
        var screen = Open(NoteOnAString);
        screen.RollView = new FakeRoll { Refusal = "Drag on the ruler to choose a stretch of time first." };

        var result = Run(screen, "loop-time-selection");

        Assert.False(result.Success);
        Assert.Equal("Drag on the ruler to choose a stretch of time first.", result.Message);
    }

    [Fact]
    public void AMoveThatBreaksAHammerOn_SaysWhichTechniquesWereDropped()
    {
        var screen = Open(":4 5.5 {h} 7.5 r r | r.1 |");
        SelectFirstNote(screen);

        var result = Run(screen, "change-string-up");

        Assert.True(result.Success, result.Message);
        Assert.NotEmpty(result.Message);
    }

    private sealed class FakeRoll : IRollViewHost
    {
        public List<string> Calls { get; } = [];

        public string Refusal { get; init; } = "";

        public EditResult LoopTimeSelection() => Answer(nameof(LoopTimeSelection));

        public EditResult ClearLoop() => Answer(nameof(ClearLoop));

        public EditResult StopAllSound() => Answer(nameof(StopAllSound));

        public EditResult ToggleHideEmptyDrumRows() => Answer(nameof(ToggleHideEmptyDrumRows));

        public EditResult ShowKeyGuesses() => Answer(nameof(ShowKeyGuesses));

        public EditResult ShowOutOfScaleList() => Answer(nameof(ShowOutOfScaleList));

        public EditResult ToggleFoldToScale() => Answer(nameof(ToggleFoldToScale));

        public EditResult ToggleCurvePoints() => Answer(nameof(ToggleCurvePoints));

        private EditResult Answer(string call)
        {
            Calls.Add(call);
            return Refusal.Length == 0 ? EditResult.Done([]) : EditResult.Refused(Refusal);
        }
    }

    // ----- Hammer-on over a tie -----

    private const string HeldThenHigher = ":4 5.3 -.3 7.3 r |";

    private static List<Beat> BeatsOf(EditorScreen screen) =>
        [.. screen.Score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats)];

    private static List<bool> HammerMarks(EditorScreen screen) =>
        [.. BeatsOf(screen).Where(beat => beat.Notes.Count > 0).Select(beat => beat.Notes[0].IsHammerPullOrigin)];

    private static EditResult HammerOn(EditorScreen screen, int beat)
    {
        screen.Selection.SelectNote(BeatsOf(screen)[beat].Notes[0]);
        return Run(screen, "hammer-pull-off");
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    public void HammerOn_OnAHeldNote_GoesOnItsLastPart_AndComesOffFromEitherPart(int first, int second)
    {
        var screen = Open(HeldThenHigher);
        var saved = EditTestHelper.SavedContent(screen.Score);

        var on = HammerOn(screen, first);

        Assert.True(on.Success, on.Message);
        Assert.Equal([false, true, false], HammerMarks(screen));
        Assert.Same(BeatsOf(screen)[2].Notes[0], BeatsOf(screen)[1].Notes[0].HammerPullDestination);
        Assert.True(NotesOf(screen)[0].IsHammerPullOrigin);
        var off = HammerOn(screen, second);
        Assert.True(off.Success, off.Message);
        Assert.Equal([false, false, false], HammerMarks(screen));
        Assert.True(screen.Undo().Success);
        Assert.True(screen.Undo().Success);
        Assert.Equal(saved, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void HammerOn_ThatAFileHasOnTheFirstPart_ShowsInTheRoll_AndIsTakenOff()
    {
        var screen = Open(":4 5.3{h} -.3 7.3 r |");
        Assert.True(NotesOf(screen)[0].IsHammerPullOrigin);

        var result = HammerOn(screen, 1);

        Assert.True(result.Success, result.Message);
        Assert.Equal([false, false, false], HammerMarks(screen));
    }

    [Fact]
    public void HammerOn_OnATieOverTheBarLine_LeadsFromTheLastPart()
    {
        var screen = Open(":4 r r r 5.3 | -.3 7.3 r r |");

        var result = HammerOn(screen, 3);

        Assert.True(result.Success, result.Message);
        Assert.Equal([false, true, false], HammerMarks(screen));
    }

    [Fact]
    public void HammerOn_OnAHeldNoteWithNoNoteAfterIt_IsSkippedAndNamed()
    {
        var screen = Open(":4 5.3 -.3 r r | r.1 |");

        var result = HammerOn(screen, 0);

        Assert.False(result.Success);
        Assert.Contains("Skipped", result.Message);
        Assert.Equal([false, false], HammerMarks(screen));
    }

    [Fact]
    public void MoveToString_ToTheStringTheNoteIsOn_SaysSoAndAddsNoUndoStep()
    {
        var screen = Open(NoteOnAString);
        SelectFirstNote(screen);
        var fields = EditorTools.Registry.ForId("move-to-string")!.Fields;
        Assert.True(Run(screen, "move-to-string", ToolValues.Defaults(fields).With("string", "4")).Success);
        SelectFirstNote(screen);

        var again = Run(screen, "move-to-string", ToolValues.Defaults(fields).With("string", "4"));

        Assert.False(again.Success);
        Assert.Equal("The selected notes are on string 4 already.", again.Message);
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void MoveToString_OfTwoNotesWithOneThereAlready_MovesOnlyTheOther()
    {
        // The A on string 3 (fret 2) stays; the same A on string 4 (fret 7) a beat later moves to string 3.
        var screen = Open(":4 2.3 7.4 r r |");
        var voice = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0];
        var stays = voice.Beats[0].Notes[0];
        screen.Selection.SelectNotes([stays, voice.Beats[1].Notes[0]]);
        var fields = EditorTools.Registry.ForId("move-to-string")!.Fields;

        var result = Run(screen, "move-to-string", ToolValues.Defaults(fields).With("string", "3"));

        Assert.True(result.Success, result.Message);
        var beats = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Same(stays, beats[0].Notes[0]);
        Assert.Equal(2, beats[1].Notes[0].Fret);
    }

    // ----- Time selection and heights without the mouse (R5-U09-004) -----

    [Theory]
    [InlineData("time-selection-starts-here", "time start")]
    [InlineData("time-selection-ends-here", "time end")]
    [InlineData("taller-rows", "rows taller")]
    [InlineData("lower-rows", "rows lower")]
    [InlineData("taller-velocity-lane", "lane taller")]
    [InlineData("lower-velocity-lane", "lane lower")]
    public void ATimeOrHeightTool_AsksTheRoll_AndChangesNoMusic(string toolId, string expectedCall)
    {
        var screen = Open(NoteOnAString);
        var roll = new HeightRoll();
        screen.RollView = roll;

        var result = Run(screen, toolId);

        Assert.True(result.Success, result.Message);
        Assert.Equal(expectedCall, roll.Call);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    /// <summary>A roll that says what it was asked for.</summary>
    private sealed class HeightRoll : IRollViewHost
    {
        public string Call { get; private set; } = "";

        public EditResult SetTimeSelectionEnd(bool isStart) => Asked(isStart ? "time start" : "time end");

        public EditResult ChangeRowHeight(bool isTaller) => Asked(isTaller ? "rows taller" : "rows lower");

        public EditResult ChangeLaneHeight(bool isTaller) => Asked(isTaller ? "lane taller" : "lane lower");

        public EditResult LoopTimeSelection() => EditResult.Done([]);

        public EditResult ClearLoop() => EditResult.Done([]);

        public EditResult StopAllSound() => EditResult.Done([]);

        public EditResult ToggleHideEmptyDrumRows() => EditResult.Done([]);

        public EditResult ShowKeyGuesses() => EditResult.Done([]);

        public EditResult ShowOutOfScaleList() => EditResult.Done([]);

        public EditResult ToggleFoldToScale() => EditResult.Done([]);

        private EditResult Asked(string call)
        {
            Call = call;
            return EditResult.Done([]);
        }
    }

    [Theory]
    [InlineData(":4 36 36 r r |")]
    [InlineData(":4 36 r r r |")]
    public void TieToNext_OnADrumTrack_SaysThatDrumHitsDoNotTie(string bar)
    {
        var screen = Open("\\track \"Drums\" \\instrument percussion " + bar);
        SelectFirstNote(screen);

        var result = Run(screen, "tie-to-next");

        Assert.False(result.Success);
        Assert.Equal("Drum hits do not tie.", result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
    }

}
