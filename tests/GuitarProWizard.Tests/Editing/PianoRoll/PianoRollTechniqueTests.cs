using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using SkiaSharp;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>
/// The roll's guitar techniques and marks (SS-PR-S2-14): natural harmonics (FR-Q15), artificial, pinch and tapped harmonics (Q16), tapping (Q17), tremolo
/// picking (Q18), trills (Q19), accents (Q21), staccato (Q22), pick strokes (Q23), slap and pop (Q25), showing only notes with a technique (Q31) and the
/// wide stretch mark (Q34). Each tool is run as the menus run it, on the selected notes of the roll.
/// </summary>
public sealed class PianoRollTechniqueTests
{
    private const string Header = "\\title \"T\" . ";
    private const string HighHarmonicNote = Header + ":4 14.3 r r r |";
    private const string NaturalSong = Header + ":4 19.6 12.6 1.6 r |";
    private const string Chord = Header + ":4 (14.3 3.5) r r r |";
    private const string TappedNote = Header + ":4 3.5{tt} r r r |";
    private const string Plain = Header + ":4 3.5 5.5 7.5 r |";
    private const string Tied = Header + ":2 14.3 -.3 |";
    private const string Drums = Header + "\\track \"Drums\" \\instrument percussion :4 36 42 38 42 |";
    private const string Keys = Header + "\\track \"Keys\" \\instrument 0 :4 c4 d4 e4 f4 |";
    private const string WideChord = Header + ":4 (1.2 7.1) r r r |";
    private const string NarrowChord = Header + ":4 (1.2 6.1) r r r |";
    private const string OpenStringChord = Header + ":4 (0.2 9.1) r r r |";
    private const string DrumRefusal = "A drum hit takes no guitar techniques, accents or trills.";
    private const string NoStrings = "This track has no strings.";

    // ----- Helpers -----

    private static EditorScreen Open(string alphaTex) => new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    private static List<Note> Notes(EditorScreen screen) => [.. ScoreFacts.AllNotes(screen.Score)];

    private static EditorScreen OpenSelected(string alphaTex, params int[] noteIndexes)
    {
        var screen = Open(alphaTex);
        var notes = Notes(screen);
        screen.Selection.SelectNotes(noteIndexes.Length == 0 ? notes : noteIndexes.Select(index => notes[index]));
        return screen;
    }

    /// <summary>Selects the notes on one string, counted the way Guitar Pro numbers them (1 is the highest); alphaTab counts from the lowest.</summary>
    private static EditorScreen OpenSelectedOnString(string alphaTex, int guitarProString)
    {
        var screen = Open(alphaTex);
        double alphaTabString = 7 - guitarProString;
        screen.Selection.SelectNotes(Notes(screen).Where(note => note.String == alphaTabString));
        return screen;
    }

    private static EditorTool Tool(EditorAction action) => EditorTools.Registry.ForAction(action)!;

    private static EditResult Run(EditorScreen screen, EditorAction action, params (string Key, string Text)[] settings)
    {
        var values = settings.Aggregate(ToolValues.Defaults(Tool(action).Fields), (current, setting) => current.With(setting.Key, setting.Text));
        return Tool(action).Run(screen, values);
    }

    private static List<RollNote> RollNotes(EditorScreen screen) => [.. RollModel.Build(screen.Score, 0, 0).NotesInBar(0)];

    private static RollMark MarksOf(EditorScreen screen, int index) => RollNotes(screen)[index].Marks;

    private static bool SameContent(Dictionary<string, string> first, Dictionary<string, string> second) =>
        first.Count == second.Count && first.All(entry => second.TryGetValue(entry.Key, out string? value) && value == entry.Value);

    /// <summary>Runs the tool, checks it was one undo step that changed the song, and that Undo gives back exactly the saved content it had.</summary>
    private static void RunAndUndo(EditorScreen screen, Func<EditResult> run, Action? afterRun = null)
    {
        var before = EditTestHelper.SavedContent(screen.Score);
        var result = run();
        Assert.True(result.Success, result.Message);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.False(SameContent(before, EditTestHelper.SavedContent(screen.Score)), "the tool changed nothing");
        afterRun?.Invoke();
        Assert.True(screen.Undo().Success);
        Assert.True(SameContent(before, EditTestHelper.SavedContent(screen.Score)), "undo did not give the song back");
    }

    private static void AssertRefusedWithoutChange(EditorScreen screen, EditResult result, string? sentence = null)
    {
        Assert.False(result.Success);
        if (sentence is not null)
        {
            Assert.Equal(sentence, result.Message);
        }

        Assert.Equal(0, screen.History.UndoSteps);
    }

    // ----- Natural harmonics (FR-Q15) -----

    [Fact]
    public void NaturalHarmonic_MovesTheNoteToItsHarmonicPlaceKeepingThePitch_ShowsNH_AndTurnsOffKeepingTheFret()
    {
        var screen = OpenSelected(NaturalSong, 0);
        int pitch = RollNotes(screen)[0].Pitch;

        RunAndUndo(screen, () => Run(screen, EditorAction.NaturalHarmonic), () =>
        {
            var note = RollNotes(screen)[0];
            Assert.Equal(RollMark.NaturalHarmonic, note.Marks);
            Assert.Equal((pitch, 7, true), (note.Pitch, note.Fret, note.IsHarmonic));
            Assert.Equal(["NH"], RollMarks.LettersOf(note.Marks));
        });

        Assert.True(Run(screen, EditorAction.NaturalHarmonic).Success);
        Assert.True(Run(screen, EditorAction.NaturalHarmonic).Success);
        var plain = RollNotes(screen)[0];
        Assert.Equal((RollMark.None, pitch - 12, 7, false), (plain.Marks, plain.Pitch, plain.Fret, plain.IsHarmonic));
    }

    [Fact]
    public void NaturalHarmonic_OnTheTwelfthFret_KeepsTheFretAndAFretWhereNothingRingsIsSkippedAndNamed()
    {
        var twelfth = OpenSelected(NaturalSong, 1);
        Assert.True(Run(twelfth, EditorAction.NaturalHarmonic).Success);
        Assert.Equal((12, RollMark.NaturalHarmonic), (RollNotes(twelfth)[1].Fret, MarksOf(twelfth, 1)));

        var none = OpenSelected(NaturalSong, 2);
        var result = Run(none, EditorAction.NaturalHarmonic);
        AssertRefusedWithoutChange(none, result);
        Assert.Contains("where no harmonic of this kind sounds that pitch", result.Message);
    }

    [Fact]
    public void NaturalHarmonic_TurnsEverySelectedNoteIntoOne_AlsoAHeldOne()
    {
        var chord = OpenSelected(NaturalSong, 0, 1);
        Assert.True(Run(chord, EditorAction.NaturalHarmonic).Success);
        Assert.All(RollNotes(chord).Take(2), note => Assert.Equal(RollMark.NaturalHarmonic, note.Marks));

        var tied = OpenSelected(Tied, 0);
        Assert.True(Run(tied, EditorAction.NaturalHarmonic).Success);
        Assert.Equal(RollMark.NaturalHarmonic, RollNotes(tied)[0].Marks);
    }

    // ----- Other harmonics (FR-Q16) -----

    [Theory]
    [InlineData("Artificial harmonic", RollMark.ArtificialHarmonic, HarmonicType.Artificial)]
    [InlineData("Pinch harmonic", RollMark.PinchHarmonic, HarmonicType.Pinch)]
    [InlineData("Tapped harmonic", RollMark.TappedHarmonic, HarmonicType.Tap)]
    public void OtherHarmonics_RingAnOctaveAboveAFrettedNoteAtTheSamePitch_AreShown_AndNoHarmonicLeavesTheFret(string words, RollMark mark, HarmonicType type)
    {
        var screen = OpenSelected(HighHarmonicNote, 0);
        int pitch = RollNotes(screen)[0].Pitch;

        RunAndUndo(screen, () => Run(screen, EditorAction.OtherHarmonics, ("type", words)), () =>
        {
            var note = RollNotes(screen)[0];
            Assert.Equal((mark, pitch, 2), (note.Marks, note.Pitch, note.Fret));
            Assert.Equal(type, Notes(screen)[0].HarmonicType);
        });

        Assert.True(Run(screen, EditorAction.OtherHarmonics, ("type", words)).Success);
        Assert.True(Run(screen, EditorAction.OtherHarmonics, ("type", "No harmonic")).Success);
        var plain = RollNotes(screen)[0];
        Assert.Equal((RollMark.None, pitch - 12, 2), (plain.Marks, plain.Pitch, plain.Fret));
    }

    [Fact]
    public void OtherHarmonics_OnANoteBelowTheOctaveKeepItsFret_AndInAChordOnlyTheSelectedNoteChanges()
    {
        var low = OpenSelected(Plain, 0);
        Assert.True(Run(low, EditorAction.OtherHarmonics).Success);
        Assert.Equal((3, RollMark.ArtificialHarmonic), (RollNotes(low)[0].Fret, MarksOf(low, 0)));

        var chord = OpenSelectedOnString(Chord, 3);
        var pitches = RollNotes(chord).Select(note => note.Pitch).ToList();
        Assert.True(Run(chord, EditorAction.OtherHarmonics).Success);
        Assert.Equal(pitches, RollNotes(chord).Select(note => note.Pitch));
        Assert.Equal([RollMark.None, RollMark.ArtificialHarmonic], RollNotes(chord).Select(note => note.Marks).Order());
    }

    // ----- Tapping (FR-Q17) -----

    [Fact]
    public void Tapping_IsOneToggleOnTheBeat_ShownAsTap_AndAChordTapsAsOne()
    {
        var screen = OpenSelected(Chord, 0);

        RunAndUndo(screen, () => Run(screen, EditorAction.RollTapping), () =>
        {
            Assert.All(RollNotes(screen), note => Assert.Equal(RollMark.Tapping, note.Marks));
            Assert.True(Notes(screen)[0].Beat.Tap);
            Assert.Equal(["Tap"], RollMarks.LettersOf(MarksOf(screen, 0)));
        });

        Assert.True(Run(screen, EditorAction.RollTapping).Success);
        Assert.True(Run(screen, EditorAction.RollTapping).Success);
        Assert.All(RollNotes(screen), note => Assert.Equal(RollMark.None, note.Marks));
    }

    // ----- Tremolo picking (FR-Q18) -----

    [Fact]
    public void TremoloPicking_SetsTheChosenSpeedOnTheBeat_IsShown_AndNoTremoloTakesItOff()
    {
        var screen = OpenSelected(HighHarmonicNote, 0);

        RunAndUndo(screen, () => Run(screen, EditorAction.RollTremoloPicking), () =>
        {
            Assert.Equal(RollMark.Tremolo, MarksOf(screen, 0));
            Assert.Equal(Duration.Sixteenth, Notes(screen)[0].Beat.TremoloSpeed);
        });

        Assert.True(Run(screen, EditorAction.RollTremoloPicking, ("speed", "1/8")).Success);
        Assert.Equal(Duration.Eighth, Notes(screen)[0].Beat.TremoloSpeed);
        Assert.True(Run(screen, EditorAction.RollTremoloPicking, ("speed", "No tremolo picking")).Success);
        Assert.Equal(RollMark.None, MarksOf(screen, 0));
        Assert.Null(Notes(screen)[0].Beat.TremoloPicking);
    }

    // ----- Trills (FR-Q19) -----

    [Fact]
    public void Trill_GivesTheNoteASecondNoteAndSpeed_IsShown_AndNoTrillTakesItOff()
    {
        var screen = OpenSelected(HighHarmonicNote, 0);

        RunAndUndo(screen, () => Run(screen, EditorAction.RollTrill, ("second", "Semitone down"), ("speed", "1/16")), () =>
        {
            var note = Notes(screen)[0];
            Assert.True(note.IsTrill);
            Assert.Equal((note.StringTuning + 13, Duration.Sixteenth), (note.TrillValue, note.TrillSpeed));
            Assert.Equal(RollMark.Trill, MarksOf(screen, 0));
        });

        Assert.True(Run(screen, EditorAction.RollTrill).Success);
        Assert.True(Run(screen, EditorAction.RollTrill, ("second", "No trill")).Success);
        Assert.False(Notes(screen)[0].IsTrill);
        Assert.Equal(RollMark.None, MarksOf(screen, 0));
    }

    // ----- Accents, staccato, pick strokes, slap and pop (FR-Q21, Q22, Q23, Q25) -----

    [Fact]
    public void Accent_SetsANormalOrHeavyAccentOnTheSelectedNoteOnly_AndNoAccentTakesItOff()
    {
        var screen = OpenSelectedOnString(Chord, 5);

        RunAndUndo(screen, () => Run(screen, EditorAction.RollAccent), () =>
        {
            var notes = Notes(screen);
            Assert.Equal(AccentuationType.Normal, notes.Single(note => note.String == 2).Accentuated);
            Assert.Equal(AccentuationType.None, notes.Single(note => note.String == 4).Accentuated);
        });

        Assert.True(Run(screen, EditorAction.RollAccent, ("type", "Heavy accent")).Success);
        Assert.Equal([RollMark.None, RollMark.HeavyAccent], RollNotes(screen).Take(2).Select(note => note.Marks).Order());
        Assert.Equal(["^"], RollMarks.LettersOf(RollMark.HeavyAccent));
        Assert.True(Run(screen, EditorAction.RollAccent, ("type", "No accent")).Success);
        Assert.All(RollNotes(screen), note => Assert.Equal(RollMark.None, note.Marks));
    }

    [Fact]
    public void Accent_OnATiedChainMarksTheChain_AndKeepsTheTie()
    {
        var screen = OpenSelected(Tied, 0);

        Assert.True(Run(screen, EditorAction.RollAccent).Success);

        var chain = Assert.Single(RollNotes(screen));
        Assert.Equal((RollMark.Accent, true), (chain.Marks, chain.IsTiedChain));
    }

    [Fact]
    public void Staccato_IsOneToggle_ShownAndAlsoWorksOnATrackWithoutStrings()
    {
        var screen = OpenSelected(Plain, 0, 1);

        RunAndUndo(screen, () => Run(screen, EditorAction.RollStaccato), () =>
        {
            Assert.All(RollNotes(screen).Take(2), note => Assert.Equal(RollMark.Staccato, note.Marks));
            Assert.Equal(RollMark.None, MarksOf(screen, 2));
        });

        var keys = OpenSelected(Keys, 0);
        Assert.True(Run(keys, EditorAction.RollStaccato).Success);
        Assert.Equal(RollMark.Staccato, MarksOf(keys, 0));
        Assert.True(Run(keys, EditorAction.RollStaccato).Success);
        Assert.Equal(RollMark.None, MarksOf(keys, 0));
    }

    [Fact]
    public void PickStroke_SetsDownOrUpOnTheBeat_IsShown_AndNoneTakesItOff()
    {
        var screen = OpenSelected(Chord, 0);

        RunAndUndo(screen, () => Run(screen, EditorAction.PickStroke), () =>
        {
            Assert.All(RollNotes(screen), note => Assert.Equal(RollMark.PickDown, note.Marks));
            Assert.Equal(PickStroke.Down, Notes(screen)[0].Beat.PickStroke);
        });

        Assert.True(Run(screen, EditorAction.PickStroke, ("type", "Up stroke")).Success);
        Assert.All(RollNotes(screen), note => Assert.Equal(RollMark.PickUp, note.Marks));
        Assert.True(Run(screen, EditorAction.PickStroke, ("type", "No pick stroke")).Success);
        Assert.Equal(PickStroke.None, Notes(screen)[0].Beat.PickStroke);
    }

    [Fact]
    public void SlapAndPop_SetEitherOnTheBeat_ReplaceTapping_AreShown_AndNoneTakesThemOff()
    {
        var screen = OpenSelected(TappedNote, 0);

        RunAndUndo(screen, () => Run(screen, EditorAction.SlapAndPop), () =>
        {
            Assert.Equal(RollMark.Slap, MarksOf(screen, 0));
            Assert.False(Notes(screen)[0].Beat.Tap);
        });

        Assert.True(Run(screen, EditorAction.SlapAndPop, ("type", "Pop")).Success);
        Assert.Equal((RollMark.Pop, false), (MarksOf(screen, 0), Notes(screen)[0].Beat.Slap));
        Assert.Equal(["Pop"], RollMarks.LettersOf(MarksOf(screen, 0)));
        Assert.True(Run(screen, EditorAction.SlapAndPop, ("type", "No slap or pop")).Success);
        Assert.Equal(RollMark.None, MarksOf(screen, 0));
    }

    // ----- Drums and tracks without strings -----

    [Theory]
    [InlineData(EditorAction.NaturalHarmonic)]
    [InlineData(EditorAction.OtherHarmonics)]
    [InlineData(EditorAction.RollTapping)]
    [InlineData(EditorAction.RollTremoloPicking)]
    [InlineData(EditorAction.RollTrill)]
    [InlineData(EditorAction.RollAccent)]
    [InlineData(EditorAction.RollStaccato)]
    [InlineData(EditorAction.PickStroke)]
    [InlineData(EditorAction.SlapAndPop)]
    public void EveryTechniqueTool_RefusesADrumHitWithoutChangingTheSong(EditorAction action)
    {
        var screen = OpenSelected(Drums, 0, 1);
        var before = EditTestHelper.SavedContent(screen.Score);

        AssertRefusedWithoutChange(screen, Run(screen, action), DrumRefusal);

        Assert.True(SameContent(before, EditTestHelper.SavedContent(screen.Score)));
    }

    [Theory]
    [InlineData(EditorAction.NaturalHarmonic)]
    [InlineData(EditorAction.OtherHarmonics)]
    [InlineData(EditorAction.RollTapping)]
    [InlineData(EditorAction.PickStroke)]
    [InlineData(EditorAction.SlapAndPop)]
    [InlineData(EditorAction.RollTrill)]
    public void TheStringTools_RefuseATrackWithoutStrings(EditorAction action)
    {
        var screen = OpenSelected(Keys, 0);

        AssertRefusedWithoutChange(screen, Run(screen, action), NoStrings);
    }

    [Fact]
    public void EveryTechniqueTool_SaysSelectNotesFirstWithNothingSelected()
    {
        var screen = Open(Plain);

        Assert.Equal("Select notes first.", Run(screen, EditorAction.RollAccent).Message);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    // ----- Saved in the .gp file and reopened -----

    [Theory]
    [InlineData(EditorAction.NaturalHarmonic, RollMark.NaturalHarmonic)]
    [InlineData(EditorAction.OtherHarmonics, RollMark.ArtificialHarmonic)]
    [InlineData(EditorAction.RollTapping, RollMark.Tapping)]
    [InlineData(EditorAction.RollTremoloPicking, RollMark.Tremolo)]
    [InlineData(EditorAction.RollTrill, RollMark.Trill)]
    [InlineData(EditorAction.RollAccent, RollMark.Accent)]
    [InlineData(EditorAction.RollStaccato, RollMark.Staccato)]
    [InlineData(EditorAction.PickStroke, RollMark.PickDown)]
    [InlineData(EditorAction.SlapAndPop, RollMark.Slap)]
    public void EachTechnique_SurvivesAGuitarProSaveAndReopen_WithTheSameNoteAndPitch(EditorAction action, RollMark expected)
    {
        string song = action == EditorAction.NaturalHarmonic ? NaturalSong : HighHarmonicNote;
        using var rig = new RollSaveRig(song.Replace(Header, ""));
        rig.Screen.Selection.SelectNotes([ScoreFacts.AllNotes(rig.Score).First()]);

        var result = Run(rig.Screen, action);
        Assert.True(result.Success, result.Message);
        var written = rig.Model().NotesInBar(0)[0];
        Assert.Equal(expected, written.Marks);

        Assert.Equal("", rig.Save("song.gp", out _));

        var reopened = RollModel.Build(rig.Open("song.gp").Score, 0, 0).NotesInBar(0)[0];
        Assert.Equal((written.Marks, written.Pitch, written.Fret, written.StringNumber), (reopened.Marks, reopened.Pitch, reopened.Fret, reopened.StringNumber));
    }

    // ----- Show technique only (FR-Q31) -----

    [Fact]
    public void LitRule_NothingChosenLightsEveryNote_ElseOnlyTheNotesWithOneOfTheMarks()
    {
        Assert.True(RollMarks.IsLit(RollMark.None, RollMark.None));
        Assert.True(RollMarks.IsLit(RollMark.Accent, RollMark.Accent | RollMark.Staccato));
        Assert.False(RollMarks.IsLit(RollMark.Accent, RollMark.Staccato));
        Assert.False(RollMarks.IsLit(RollMark.Any, RollMark.None));
        Assert.True(RollMarks.IsLit(RollMark.Any, RollMark.PalmMute));
        Assert.Equal(RollMark.Any, RollMarks.FromChoice(RollMarks.AnyChoice));
        Assert.Equal(RollMark.None, RollMarks.FromChoice(RollMarks.NothingChoice));
        Assert.Equal(RollMark.PickUp, RollMarks.FromChoice("Up pick stroke"));
    }

    [Fact]
    public void ShowOnlyTechnique_SendsTheChosenMarksToTheRoll_WithNoSongChangeAndNoUndoStep()
    {
        var screen = OpenSelected(Plain, 0);
        var roll = new HighlightRoll();
        screen.RollView = roll;
        var before = EditTestHelper.SavedContent(screen.Score);

        Assert.True(Run(screen, EditorAction.ShowOnlyTechnique).Success);
        Assert.Equal(RollMark.Any, roll.Marks);
        Assert.True(Run(screen, EditorAction.ShowOnlyTechnique, ("technique", "Staccato")).Success);
        Assert.Equal(RollMark.Staccato, roll.Marks);
        Assert.True(Run(screen, EditorAction.ShowOnlyTechnique, ("technique", RollMarks.NothingChoice)).Success);
        Assert.Equal(RollMark.None, roll.Marks);

        Assert.Equal(0, screen.History.UndoSteps);
        Assert.True(SameContent(before, EditTestHelper.SavedContent(screen.Score)));
    }

    [Fact]
    public void ShowOnlyTechnique_WithoutARoll_SaysSo()
    {
        var screen = Open(Plain);

        Assert.Equal("Show the piano roll first (F3).", Run(screen, EditorAction.ShowOnlyTechnique).Message);
    }

    [Fact]
    public void Paint_NotesWithoutTheChosenTechniqueStepBack_AndTheMarkLettersAreDrawn()
    {
        var screen = OpenSelected(Plain, 0);
        var plainModel = RollModel.Build(screen.Score, 0, 0);
        var view = NewView(plainModel);
        using var unmarked = Render(screen, plainModel, view);
        Assert.True(Run(screen, EditorAction.RollStaccato).Success);
        var model = RollModel.Build(screen.Score, 0, 0);
        var marked = model.NotesInBar(0)[0];
        var other = model.NotesInBar(0)[1];

        using var normal = Render(screen, model, view);
        view.HighlightMarks = RollMark.Staccato;
        using var lit = Render(screen, model, view);

        Assert.True(DifferingPixelsAbove(unmarked, normal, view, marked) > 0, "Expected the St letters over the note.");
        Assert.Equal(0, DifferingPixelsAbove(unmarked, normal, view, other));
        Assert.Equal(PixelInMiddle(normal, view, marked), PixelInMiddle(lit, view, marked));
        Assert.NotEqual(PixelInMiddle(normal, view, other), PixelInMiddle(lit, view, other));
    }

    // ----- Wide stretches (FR-Q34) -----

    [Fact]
    public void FretSpan_IsTheDistanceOfTheFrettedNotes_OpenStringsAndASingleNoteDoNotStretch()
    {
        Assert.Equal(6, RollNotes(Open(WideChord))[0].FretSpan);
        Assert.Equal(5, RollNotes(Open(NarrowChord))[0].FretSpan);
        Assert.Equal(0, RollNotes(Open(OpenStringChord))[0].FretSpan);
        Assert.Equal(0, RollNotes(Open(Plain))[0].FretSpan);
        Assert.Equal(5, RollMarks.DefaultWidestStretch);
    }

    [Fact]
    public void Paint_AChordWiderThanTheWidestStretchIsMarked_AndANarrowerOneIsNot()
    {
        var wide = Open(WideChord);
        var wideModel = RollModel.Build(wide.Score, 0, 0);
        var narrow = Open(NarrowChord);
        var narrowModel = RollModel.Build(narrow.Score, 0, 0);
        var wideView = NewView(wideModel);
        var narrowView = NewView(narrowModel);
        var wideNote = wideModel.NotesInBar(0).First(note => note.Fret == 7);
        var narrowNote = narrowModel.NotesInBar(0).First(note => note.Fret == 6);

        using var marked = Render(wide, wideModel, wideView);
        using var narrowFrame = Render(narrow, narrowModel, narrowView);
        wideView.WidestStretch = 6;
        using var allowed = Render(wide, wideModel, wideView);
        narrowView.WidestStretch = 4;
        using var tighter = Render(narrow, narrowModel, narrowView);

        Assert.True(DifferingPixelsAbove(allowed, marked, wideView, wideNote) > 0, "Expected the wide mark over a chord of 6 frets.");
        Assert.True(DifferingPixelsAbove(narrowFrame, tighter, narrowView, narrowNote) > 0, "Expected the mark once the widest stretch is 4.");
        Assert.Equal(0, DifferingPixelsAbove(narrowFrame, narrowFrame, narrowView, narrowNote));
    }

    // ----- A held note leads on from its last part (R17-W01-001) -----

    /// <summary>Fret 7 held over three bars, then the fret on beat 1 of the fourth; the mark is on the last part.</summary>
    private static (EditorScreen Screen, RollModel Model, RollViewport View) HeldOverThreeBars(int nextFret, Action<Note> mark)
    {
        var screen = Open($":1 7.3 | -.3 | -.3 | {nextFret}.3 |");
        var parts = screen.Score.Tracks[0].Staves[0].Bars.Select(bar => bar.Voices[0].Beats[0].Notes[0]).ToList();
        mark(parts[2]);
        screen.Score.Finish(new AlphaTab.Settings());
        var model = RollModel.Build(screen.Score, 0, 0);
        var view = NewView(model);
        view.SetSong(model.Time);
        view.BeatWidth = 40;
        return (screen, model, view);
    }

    [Fact]
    public void Paint_APullOffFromALaterPartOfAHeldNote_HasAP_NotAnH()
    {
        var lower = HeldOverThreeBars(5, part => part.IsHammerPullOrigin = true);
        var higher = HeldOverThreeBars(9, part => part.IsHammerPullOrigin = true);
        var held = lower.Model.NotesInBar(0)[0];

        using var pull = Render(lower.Screen, lower.Model, lower.View);
        using var hammer = Render(higher.Screen, higher.Model, higher.View);

        Assert.True(DifferingPixelsAbove(pull, hammer, lower.View, held) > 0, "Expected a P for the lower fret and an H for the higher one.");
    }

    [Fact]
    public void Paint_ASlideUpFromALaterPartOfAHeldNote_HasALineThatGoesUp()
    {
        var plain = HeldOverThreeBars(9, _ => { });
        var slide = HeldOverThreeBars(9, part => part.SlideOutType = SlideOutType.Shift);
        var held = slide.Model.NotesInBar(0)[0];

        using var without = Render(plain.Screen, plain.Model, plain.View);
        using var drawn = Render(slide.Screen, slide.Model, slide.View);

        int left = (int)slide.View.XOf(held.Start + held.SoundTicks) + 2;
        int middle = (int)(slide.View.YOf(held.Pitch) + (slide.View.RowHeight / 2));
        var changed = Enumerable.Range(left, 6)
            .SelectMany(x => Enumerable.Range(middle - 10, 21).Where(y => without.GetPixel(x, y) != drawn.GetPixel(x, y)))
            .ToList();
        Assert.NotEmpty(changed);
        Assert.True(changed.Average() < middle, "Expected the line above the middle of the row.");
    }

    // ----- Painting helpers -----

    private static RollViewport NewView(RollModel model)
    {
        var view = new RollViewport { Width = 848, Height = 424 };
        view.FitTo([.. model.NotesInBar(0)], model.Time);
        view.RowHeight = 20;
        return view;
    }

    private static SKBitmap Render(EditorScreen screen, RollModel model, RollViewport view) =>
        RollPainter.Render(new RollPaintInput(model, view, RollColours.Light, new HashSet<SelectedItem>(), 0, RollRulerMarks.None, false, null, null, null, null,
            RollStrings.ViewOf(screen.Score.Tracks[0].Staves[0])));

    private static SKColor PixelInMiddle(SKBitmap bitmap, RollViewport view, RollNote note) =>
        bitmap.GetPixel((int)view.XOf(note.Start) + 2, (int)(view.YOf(note.Pitch) + (view.RowHeight / 2)));

    /// <summary>How many pixels of the strip just above the note differ between two pictures: the small letters of its marks.</summary>
    private static int DifferingPixelsAbove(SKBitmap first, SKBitmap second, RollViewport view, RollNote note)
    {
        int left = (int)view.XOf(note.Start);
        int top = Math.Max(0, (int)view.YOf(note.Pitch) - 16);
        int count = 0;
        for (int x = left; x < left + 40; x++)
        {
            for (int y = top; y < top + 16; y++)
            {
                count += first.GetPixel(x, y) == second.GetPixel(x, y) ? 0 : 1;
            }
        }

        return count;
    }

    /// <summary>A roll that only remembers the marks it was asked to light.</summary>
    private sealed class HighlightRoll : IRollViewHost
    {
        public RollMark Marks { get; private set; }

        public EditResult LoopTimeSelection() => EditResult.Done([]);

        public EditResult ClearLoop() => EditResult.Done([]);

        public EditResult StopAllSound() => EditResult.Done([]);

        public EditResult ToggleHideEmptyDrumRows() => EditResult.Done([]);

        public EditResult ShowKeyGuesses() => EditResult.Done([]);

        public EditResult ShowOutOfScaleList() => EditResult.Done([]);

        public EditResult ToggleFoldToScale() => EditResult.Done([]);

        public EditResult HighlightTechnique(RollMark marks)
        {
            Marks = marks;
            return EditResult.Done([]);
        }
    }

    [Theory]
    [InlineData(HarmonicType.Natural)]
    [InlineData(HarmonicType.Artificial)]
    [InlineData(HarmonicType.Pinch)]
    [InlineData(HarmonicType.Tap)]
    [InlineData(HarmonicType.Semi)]
    [InlineData(HarmonicType.Feedback)]
    public void EveryKindOfHarmonic_HasARollMark_AndNoHarmonicTakesItOffAndKeepsTheFret(HarmonicType type)
    {
        var screen = Open("\\title \"T\" . :4 12.3 r r r |");
        var note = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        note.HarmonicType = type;
        note.HarmonicValue = 12;
        var before = EditTestHelper.SavedContent(screen.Score);
        Assert.NotEqual(RollMark.None, MarksOf(screen, 0));

        var result = screen.Apply(new RollMarkCommand([RollNotes(screen)[0].Item], RollMark.AnyHarmonic, false));

        Assert.True(result.Success, result.Message);
        var plain = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        Assert.Equal((HarmonicType.None, 12), (plain.HarmonicType, (int)plain.Fret));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void Marks_NameRhythmSlashesAndKeyswitches()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 3.5 5.5 r r |");
        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        beats[0].Slashed = true;
        NotePerformances.Set(beats[1].Notes[0], new NotePerformance(Keyswitch: 24));

        var notes = RollModel.Build(score, 0, 0).NotesInBar(0).OrderBy(note => note.Start).ToList();

        Assert.Equal([RollMark.Slash, RollMark.Keyswitch], notes.Select(note => note.Marks));
        Assert.Equal(["/"], RollMarks.LettersOf(notes[0].Marks));
        Assert.Equal(["KS"], RollMarks.LettersOf(notes[1].Marks));
    }

    [Fact]
    public void Ruler_TintsTheCellOfABarThatIsTooShort_AndNoOther()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . :4 3.5 r r r | 3.5 r r |"), "", SongPlace.New, [], []));
        var wrong = RollPaintInput.WrongBarsOf(screen.BarLengthMarks, 0, 0);
        // The short bar is the second one: a short first bar is a pickup, which neither the score nor the roll marks.
        Assert.Equal([1], wrong);

        var model = RollModel.Build(screen.Score, 0, 0);
        var view = new RollViewport { Width = 848, Height = 424 };
        view.SetSong(model.Time);
        var input = new RollPaintInput(model, view, RollColours.Light, new HashSet<SelectedItem>(), 0, RollRulerMarks.None);
        using var plain = RollPainter.Render(input);
        using var tinted = RollPainter.Render(input with { WrongBars = wrong });
        int y = (int)RollViewport.SectionRowHeight + 4;
        int inShortBar = (int)view.XOf(model.Time.BarStart(1) + 1440);
        int inFullBar = (int)view.XOf(1440);

        Assert.NotEqual(plain.GetPixel(inShortBar, y), tinted.GetPixel(inShortBar, y));
        Assert.Equal(plain.GetPixel(inFullBar, y), tinted.GetPixel(inFullBar, y));
        Assert.Contains(
            "WrongBars = RollPaintInput.WrongBarsOf(screen.BarLengthMarks, ModelTrack, Model!.StaffIndex)",
            AppSource.File("ViewModels", "PianoRollViewModel.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void Ruler_DoesNotTintAShortBarThatEndsARepeat()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . \\ro :4 3.5 r r r | \\rc 2 3.5 r |"), "", SongPlace.New, [], []));

        Assert.Empty(RollPaintInput.WrongBarsOf(screen.BarLengthMarks, 0, 0));
    }

    // ----- Signs on the held part of a note (R17-VW20-001) -----

    private const string TiedTwice = Header + ":4 14.3 -.3 -.3 r |";

    private static void Sign(Note note, string sign)
    {
        switch (sign)
        {
            case "accent":
                note.Accentuated = AccentuationType.Normal;
                break;
            case "staccato":
                note.IsStaccato = true;
                break;
            case "trill":
                note.TrillValue = note.RealValue + 2;
                break;
            default:
                note.IsGhost = true;
                break;
        }
    }

    private static bool HasSign(Note note, string sign) => sign switch
    {
        "accent" => note.Accentuated != AccentuationType.None,
        "staccato" => note.IsStaccato,
        "trill" => note.IsTrill,
        _ => note.IsGhost,
    };

    private static EditResult TakeOff(EditorScreen screen, string sign) => sign switch
    {
        "accent" => Run(screen, EditorAction.RollAccent, ("type", "No accent")),
        "staccato" => Run(screen, EditorAction.RollStaccato),
        "trill" => Run(screen, EditorAction.RollTrill, ("second", "No trill")),
        _ => RollLaneTools.GhostNote(screen, ToolValues.Defaults([])),
    };

    [Theory]
    [InlineData("accent", Tied, "0")]
    [InlineData("accent", Tied, "1")]
    [InlineData("accent", TiedTwice, "012")]
    [InlineData("staccato", TiedTwice, "2")]
    [InlineData("staccato", Tied, "01")]
    [InlineData("trill", TiedTwice, "2")]
    [InlineData("ghost", TiedTwice, "2")]
    [InlineData("ghost", Tied, "0")]
    public void ASignOnAnyPartOfATie_IsTakenOffTheWholeNote_WithOneUndo(string sign, string song, string parts)
    {
        var screen = OpenSelected(song, 0);
        foreach (char part in parts)
        {
            Sign(Notes(screen)[part - '0'], sign);
        }

        RunAndUndo(screen, () => TakeOff(screen, sign), () => Assert.DoesNotContain(Notes(screen), note => HasSign(note, sign)));
    }

    [Fact]
    public void AnAccentPutOnATie_StandsOnTheStruckNoteOnly_AndAGhostNoteOnEveryPart()
    {
        var accented = OpenSelected(TiedTwice, 0);
        Assert.True(Run(accented, EditorAction.RollAccent).Success);
        Assert.Equal([true, false, false], Notes(accented).Select(note => HasSign(note, "accent")));

        var ghost = OpenSelected(TiedTwice, 0);
        Assert.True(RollLaneTools.GhostNote(ghost, ToolValues.Defaults([])).Success);
        Assert.All(Notes(ghost), note => Assert.True(note.IsGhost));
    }
}
