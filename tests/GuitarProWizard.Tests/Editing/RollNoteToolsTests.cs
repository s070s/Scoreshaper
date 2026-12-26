using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The piano roll's note operations as registered score tools (RollNoteTools): their words, keys, refusals and one undo step each.</summary>
public sealed class RollNoteToolsTests
{
    private const string Title = "\\title \"Roll\" . ";
    private const string OneNote = ":4 3.6 r r r | r.1 |";
    private const string TwoNotesOnTop = ":4 (5.5 0.4) r r r | r.1 |";
    private const string NoneSelected = "Select notes first.";
    private const int Quarter = 960;

    private static EditorScreen Open(string alphaTex) =>
        new(new EditorSong(TestSongs.FromAlphaTex(Title + alphaTex), "", SongPlace.New, [], []));

    private static EditResult Run(EditorScreen screen, string toolId, ToolValues? values = null)
    {
        var tool = EditorTools.Registry.ForId(toolId)!;
        return tool.Run(screen, values ?? ToolValues.Defaults(tool.Fields));
    }

    private static List<RollNote> NotesOf(EditorScreen screen) => [.. RollKeyEdits.EditedNotes(RollModel.Build(screen.Score, 0, 0, 0))];

    [Theory]
    [InlineData("duplicate-after", "Roll rhythm", "Ctrl+D", EditorKeyScope.Editor)]
    [InlineData("join-notes", "Roll rhythm", "J", EditorKeyScope.Roll)]
    [InlineData("split-at-grid", "Roll rhythm", "", EditorKeyScope.Roll)]
    [InlineData("legato", "Roll rhythm", "", EditorKeyScope.Roll)]
    [InlineData("shorten-overlaps", "Roll rhythm", "", EditorKeyScope.Roll)]
    [InlineData("set-length", "Roll rhythm", "", EditorKeyScope.Roll)]
    [InlineData("set-pitch", "Pitch", "", EditorKeyScope.Roll)]
    [InlineData("build-chord", "Pitch", "", EditorKeyScope.Roll)]
    [InlineData("remove-duplicates", "Edit", "", EditorKeyScope.Roll)]
    [InlineData("select-underneath", "Selection", "", EditorKeyScope.Roll)]
    public void RollTools_AreRegistered_WithTheirGroupKeyAndScope(string toolId, string group, string keyWords, EditorKeyScope scope)
    {
        var tool = EditorTools.Registry.ForId(toolId);

        Assert.NotNull(tool);
        Assert.Equal(group, tool.Group);
        Assert.Equal(keyWords, EditorKeys.ShortcutOf(tool.Action));
        Assert.Equal(scope, tool.Key.Scope);
        Assert.NotEmpty(tool.Key.Words);
    }

    [Theory]
    [InlineData("duplicate-after", "repeat-selected")]
    [InlineData("split-at-grid", "split-notes")]
    [InlineData("chop-notes", "split-notes")]
    [InlineData("legato", "lengthen-gaps")]
    [InlineData("shorten-overlaps", "remove-overlap")]
    [InlineData("fixed-length-percent", "change-durations")]
    public void TheRollsRhythmTools_NameTheirScoreTwinInTheirWords_AndTheTwinNamesTheRollTool(string rollId, string scoreId)
    {
        var roll = EditorTools.Registry.ForId(rollId)!;
        var score = EditorTools.Registry.ForId(scoreId)!;

        Assert.Equal("Roll rhythm", roll.Group);
        Assert.Contains(score.Label, roll.Key.Words, StringComparison.Ordinal);
        Assert.Contains("twin", score.Key.Words, StringComparison.Ordinal);
    }

    [Fact]
    public void RollKeyJ_JoinsNotesInTheRoll_AndTheEditorKeepsJForJoiningBeats()
    {
        Assert.Equal(EditorAction.JoinRollNotes, EditorKeys.Find("J", false, false, EditorKeyScope.Roll)?.Action);
        Assert.Equal(EditorAction.JoinNotes, EditorKeys.Find("J", false, false)?.Action);
        Assert.False(EditorKeys.IsRunByWindow(EditorAction.JoinRollNotes));
        Assert.True(EditorKeys.IsRunByWindow(EditorAction.DuplicateAfter));
    }

    [Theory]
    [InlineData("duplicate-after")]
    [InlineData("join-notes")]
    [InlineData("split-at-grid")]
    [InlineData("legato")]
    [InlineData("shorten-overlaps")]
    [InlineData("set-length")]
    [InlineData("set-pitch")]
    [InlineData("build-chord")]
    [InlineData("select-underneath")]
    public void WithNothingSelected_ARollTool_SaysSelectNotesFirst_AndChangesNothing(string toolId)
    {
        var screen = Open(OneNote);

        var result = Run(screen, toolId);

        Assert.False(result.Success);
        Assert.Equal(NoneSelected, result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void RemoveDuplicates_WithNothingSelected_WorksOnTheWholeTrack_AsOneUndoStep()
    {
        var screen = Open(TwoNotesOnTop);
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = Run(screen, "remove-duplicates");

        Assert.True(result.Success, result.Message);
        Assert.Single(NotesOf(screen));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.True(before.SequenceEqual(EditTestHelper.SavedContent(screen.Score)));
    }

    [Fact]
    public void ASelectedBeat_StandsForItsNotes_AndTheChangedNotesBecomeTheSelection()
    {
        var screen = Open(OneNote);
        screen.Selection.SelectBeat(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0]);

        var result = Run(screen, "duplicate-after");

        Assert.True(result.Success, result.Message);
        Assert.Equal(2, NotesOf(screen).Count);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.All(screen.Selection.Items, item => Assert.NotNull(item.NoteKey));
        Assert.NotEmpty(screen.Selection.Items);
    }

    [Fact]
    public void SetLength_GivesTheGridStepByDefault_AndTheChosenStepWhenOneIsChosen()
    {
        var screen = Open(OneNote);
        screen.RollGridChoice = RollChoices.GridStepNamed("1/8");
        screen.Selection.SelectSong(screen.Score);

        Assert.True(Run(screen, "set-length").Success);
        Assert.Equal(screen.RollGridChoice.Ticks, NotesOf(screen)[0].SoundTicks);

        var chosen = ToolValues.Defaults(EditorTools.Registry.ForId("set-length")!.Fields).With("length", "1/4");
        Assert.True(Run(screen, "set-length", chosen).Success);
        Assert.Equal(RollChoices.GridStepNamed("1/4").Ticks, NotesOf(screen)[0].SoundTicks);
    }

    [Fact]
    public void SetLength_ATripletStep_TellsTheLayoutToWriteATuplet_AndAStraightStepDoesNot()
    {
        var screen = Open(OneNote);
        screen.Selection.SelectSong(screen.Score);
        var model = RollModel.Build(screen.Score, 0, 0, 0);
        var selection = model.NotesInBar(0).Select(note => note.Item).ToList();
        int tripletTicks = RollChoices.GridStepNamed("1/8 triplet").Ticks;

        var triplet = RollOperations.SetLength(screen.Score, model, selection, tripletTicks, isTriplet: true);
        var straight = RollOperations.SetLength(screen.Score, model, selection, RollChoices.GridStepNamed("1/8").Ticks);

        Assert.Equal(GridTuplet.Triplet, triplet.Command!.TripletGrid);
        Assert.Equal(tripletTicks, triplet.Command.GridStepTicks);
        Assert.True(straight.Command!.TripletGrid.IsNone);
    }

    [Fact]
    public void SetLength_ATripletStepOnALoneNote_IsWrittenAsATripletNoteWithTripletRests()
    {
        var screen = Open(OneNote);
        screen.Selection.SelectSong(screen.Score);
        var chosen = ToolValues.Defaults(EditorTools.Registry.ForId("set-length")!.Fields).With("length", "1/8 triplet");

        var result = Run(screen, "set-length", chosen);

        Assert.True(result.Success, result.Message);
        var beats = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.TakeWhile(beat => beat.AbsoluteDisplayStart < Quarter).ToList();
        Assert.All(beats, beat => Assert.Equal(3, (int)beat.TupletNumerator));
        Assert.Equal(AlphaTab.Model.Duration.Eighth, beats[0].Duration);
        Assert.NotEmpty(beats[0].Notes);
        Assert.All(beats.Skip(1), beat => Assert.Empty(beat.Notes));
        Assert.Equal(Quarter, beats.Sum(beat => beat.PlaybackDuration));
    }

    [Fact]
    public void SetPitch_GivesTheTypedPitch_AndRefusesAWordThatIsNoNote()
    {
        var screen = Open(OneNote);
        screen.Selection.SelectSong(screen.Score);
        var fields = EditorTools.Registry.ForId("set-pitch")!.Fields;

        var refused = Run(screen, "set-pitch", ToolValues.Defaults(fields).With("pitch", "hello"));
        Assert.False(refused.Success);
        Assert.Equal(0, screen.History.UndoSteps);

        var result = Run(screen, "set-pitch", ToolValues.Defaults(fields).With("pitch", "E3"));
        Assert.True(result.Success, result.Message);
        Assert.Equal(52, NotesOf(screen)[0].Pitch);
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void BuildChord_TurnsTheSelectedNoteIntoTheChosenChord_AsOneUndoStep()
    {
        var screen = Open(OneNote);
        screen.Selection.SelectSong(screen.Score);
        var fields = EditorTools.Registry.ForId("build-chord")!.Fields;
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = Run(screen, "build-chord", ToolValues.Defaults(fields).With("chord", "Minor").With("voicing", "Close"));

        Assert.True(result.Success, result.Message);
        var pitches = NotesOf(screen).Select(note => note.Pitch).Order().ToList();
        Assert.Equal([pitches[0], pitches[0] + 3, pitches[0] + 7], pitches);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.True(before.SequenceEqual(EditTestHelper.SavedContent(screen.Score)));
    }

    [Fact]
    public void StampChoices_FindATypeAndAVoicingByName_AndFallBackToTheFirstChoice()
    {
        Assert.Equal("Minor 7", RollStampChoices.TypeNamed("minor 7").Name);
        Assert.Equal(RollChordStamp.DefaultType, RollStampChoices.TypeNamed("no such chord"));
        Assert.Equal(GuitarProWizard.Core.Pitch.ChordVoicing.Drop3, RollStampChoices.VoicingNamed("Drop 3"));
        Assert.Equal(GuitarProWizard.Core.Pitch.ChordVoicing.GuitarShape, RollStampChoices.VoicingNamed("nothing"));
        Assert.Equal(2, RollStampChoices.InversionNamed("2nd inversion"));
        Assert.Equal(0, RollStampChoices.InversionNamed("nothing"));
        Assert.All(RollChordStamp.Families.SelectMany(family => family.Types), type => Assert.Contains(type, RollStampChoices.AllTypes));
    }

    [Fact]
    public void SelectUnderneath_MakesTheOtherNoteOfAStackTheSelection_WithoutAnUndoStep()
    {
        var screen = Open(TwoNotesOnTop);
        var first = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        screen.Selection.SelectNote(first);
        var selectedBefore = screen.Selection.Items.Single();

        var result = Run(screen, "select-underneath");

        Assert.True(result.Success, result.Message);
        Assert.NotEqual(selectedBefore, screen.Selection.Items.Single());
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void SelectUnderneath_OfALoneNote_SaysNoOtherNoteLiesUnderIt()
    {
        var screen = Open(OneNote);
        screen.Selection.SelectSong(screen.Score);

        var result = Run(screen, "select-underneath");

        Assert.False(result.Success);
        Assert.Equal("No other note lies under this one.", result.Message);
    }

    [Theory]
    [InlineData(":4 3.6 r r r | r.1 | \\voice :4 (5.5 0.4) r r r | r.1 |", 0, 1)]
    [InlineData("\\track \"G\" \\staff{tabs} \\tuning E4 B3 G3 D3 A2 E2 :4 3.6 r r r | \\staff{tabs} \\tuning E4 B3 G3 D3 A2 E2 :4 (5.5 0.4) r r r |", 1, 0)]
    public void RemoveDuplicates_WithNothingSelected_LooksAtEveryVoiceAndStaff_AsOneUndoStep(string song, int staff, int voice)
    {
        var screen = Open(song);
        var before = EditTestHelper.SavedContent(screen.Score);
        var beat = screen.Score.Tracks[0].Staves[staff].Bars[0].Voices[voice].Beats[0];
        Assert.Equal(2, beat.Notes.Count);

        var result = Run(screen, "remove-duplicates");

        Assert.True(result.Success, result.Message);
        Assert.Single(screen.Score.Tracks[0].Staves[staff].Bars[0].Voices[voice].Beats[0].Notes);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void RemoveDuplicates_WithNotesOfVoiceTwoSelected_WorksInVoiceTwo()
    {
        var screen = Open(":4 3.6 r r r | r.1 | \\voice :4 (5.5 0.4) r r r | r.1 |");
        screen.Selection.SelectBeat(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[1].Beats[0]);

        var result = Run(screen, "remove-duplicates");

        Assert.True(result.Success, result.Message);
        Assert.Single(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[1].Beats[0].Notes);
    }

    [Fact]
    public void RemoveDuplicates_TheSameNoteOnceInEachVoice_Stays()
    {
        var screen = Open(":4 5.5 r r r | r.1 | \\voice :4 0.4 r r r | r.1 |");

        var result = Run(screen, "remove-duplicates");

        Assert.False(result.Success);
        Assert.StartsWith("No duplicate notes on this track", result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
    }
}
