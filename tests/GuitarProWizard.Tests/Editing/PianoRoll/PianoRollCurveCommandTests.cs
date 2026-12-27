using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using SkiaSharp;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>
/// The roll's curve commands and vibrato (SS-PR-S2-07): remove bends and make a plain note (FR-E28, E31), copy and paste a curve (F15), ramp into or out of a
/// note (F17), a saved bend preset (F19), the tension curve between two notes (F23), vibrato pulled up, its quick key, settings and delete (G01, G02, G03, G12).
/// The tools keep a bend preset store and a copied curve in static places, so these tests run one at a time.
/// </summary>
[Collection(PatternStoreCollection.Name)]
public sealed class PianoRollCurveCommandTests : IDisposable
{
    private const int Quarter = 960;
    private const int Semitone = RollCurves.SemitoneWheel;
    private const string NoneSelected = "Select notes first.";
    private const string Header = "\\title \"T\" . ";
    private const string OneNote = Header + ":4 3.5 r r r | r.1 |";
    private const string Chord = Header + ":4 (3.5 5.4) r r r | r.1 |";
    private const string Tied = Header + ":4 3.5{b (0 4)} -.5 5.5 5.5 | r.1 |";
    private const string Whammy = Header + ":4 3.5{tb (0 0 30 -4 60 0)} r r r | r.1 |";
    private const string Both = Header + ":4 3.5 5.5{b (0 4)} 7.5{v} r | r.1 |";
    private const string Mixed = Header + ":4 3.5 5.5 7.5 r | r.1 |";
    private const string QuarterThenHalf = Header + ":4 3.5 :2 5.5 :4 r | r.1 |";
    private const string TwoNotes = Header + ":4 0.6 2.6 r r | r.1 |";
    private const string Drums = Header + "\\track \"Drums\" \\instrument percussion :4 36 42 38 42 |";

    private readonly TempFolder folder = new("curvecommands");
    private readonly BendPresetStore bendStore = BendTool.Store;

    public PianoRollCurveCommandTests()
    {
        BendTool.Store = new BendPresetStore(folder.Path);
        RollCurveClipboard.Clear();
    }

    public void Dispose()
    {
        BendTool.Store = bendStore;
        RollCurveClipboard.Clear();
        folder.Dispose();
    }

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

    private static EditorTool Tool(EditorAction action) => EditorTools.Registry.ForAction(action)!;

    private static EditResult Run(EditorScreen screen, EditorAction action) => Tool(action).Run(screen, ToolValues.Defaults(Tool(action).Fields));

    private static EditResult Run(EditorScreen screen, EditorAction action, params (string Key, string Text)[] settings)
    {
        var values = settings.Aggregate(ToolValues.Defaults(Tool(action).Fields), (current, setting) => current.With(setting.Key, setting.Text));
        return Tool(action).Run(screen, values);
    }

    private static void SetWheel(Note note, params (int Tick, int Value)[] points) =>
        NotePerformances.Set(note, new NotePerformance(PitchWheel: [.. points.Select(point => new PitchWheelPoint(point.Tick, point.Value))]));

    private static List<(int Tick, int Value)> Wheel(Note note) =>
        [.. (NotePerformances.Get(note)?.Wheel ?? []).Select(point => (point.Tick, point.Value))];

    private static RollNote RollNoteOf(EditorScreen screen, int index) => RollModel.Build(screen.Score, 0, 0).NotesInBar(0)[index];

    private static IReadOnlyList<SelectedItem> ItemsOf(EditorScreen screen, params int[] noteIndexes) =>
        [.. noteIndexes.Select(index => RollNoteOf(screen, index).Item)];

    /// <summary>Runs the action, checks it was one undo step that changed the song, and that Undo gives back exactly the saved content it had.</summary>
    private static EditResult RunAndUndo(EditorScreen screen, Func<EditResult> run, Action? afterRun = null)
    {
        var before = EditTestHelper.SavedContent(screen.Score);
        var result = run();
        Assert.True(result.Success, result.Message);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.False(SameContent(before, EditTestHelper.SavedContent(screen.Score)), "the command changed nothing");
        afterRun?.Invoke();
        Assert.True(screen.Undo().Success);
        Assert.True(SameContent(before, EditTestHelper.SavedContent(screen.Score)), "undo did not give the song back");
        return result;
    }

    private static bool SameContent(Dictionary<string, string> first, Dictionary<string, string> second) =>
        first.Count == second.Count && first.All(entry => second.TryGetValue(entry.Key, out string? value) && value == entry.Value);

    private static void AssertRefusedWithoutChange(EditorScreen screen, EditResult result, string sentence)
    {
        Assert.False(result.Success);
        Assert.Equal(sentence, result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    // ----- Remove bends (FR-E28) and a plain note (FR-E31) -----

    [Fact]
    public void RemoveBends_TakesAnExactCurve_AGuitarProBend_AndAWhammyDip_ButKeepsAVibrato_AsOneUndoStep()
    {
        var screen = OpenSelected(Both, 0, 1, 2);
        SetWheel(Notes(screen)[0], (0, 0), (480, Semitone));

        RunAndUndo(screen, () => Run(screen, EditorAction.RemoveBends), () =>
        {
            var after = Notes(screen);
            Assert.Null(RollCurves.Of(after[0]));
            Assert.Null(RollCurves.Of(after[1]));
            Assert.Equal(RollCurveKind.Vibrato, RollCurves.Of(after[2])!.Kind);
        });
    }

    [Fact]
    public void RemoveBends_OnAWhammyDip_MakesTheBeatStraight()
    {
        var screen = OpenSelected(Whammy);

        RunAndUndo(screen, () => Run(screen, EditorAction.RemoveBends), () => Assert.Null(RollCurves.Of(Notes(screen)[0])));
    }

    [Fact]
    public void BentToPlain_TakesEveryCurve_AVibratoToo_AndTheNoteKeepsItsPitchAndRhythm()
    {
        var screen = OpenSelected(Both, 0, 1, 2);
        SetWheel(Notes(screen)[0], (0, 0), (480, Semitone));
        var facts = EditTestHelper.NoteFacts(screen.Score);

        RunAndUndo(screen, () => Run(screen, EditorAction.BentToPlain), () =>
        {
            Assert.All(Notes(screen).Take(3), note => Assert.Null(RollCurves.Of(note)));
            Assert.Equal(facts, EditTestHelper.NoteFacts(screen.Score));
        });
    }

    [Fact]
    public void RemoveBends_OnAChord_ChangesOnlyTheSelectedNote()
    {
        var screen = OpenSelected(Chord, 0);
        var notes = Notes(screen);
        SetWheel(notes[0], (0, 0), (480, Semitone));
        SetWheel(notes[1], (0, 0), (480, Semitone));

        RunAndUndo(screen, () => Run(screen, EditorAction.RemoveBends), () =>
        {
            var after = Notes(screen);
            Assert.Null(RollCurves.Of(after[0]));
            Assert.NotNull(RollCurves.Of(after[1]));
        });
    }

    [Fact]
    public void RemoveBends_OnATiedNote_TakesTheBendOfTheWholeTie_AndUndoGivesItBack()
    {
        var screen = OpenSelected(Tied, 0, 1);

        RunAndUndo(screen, () => Run(screen, EditorAction.RemoveBends), () =>
        {
            Assert.Null(RollCurves.Of(Notes(screen)[0]));
            Assert.Equal(BendType.None, Notes(screen)[0].BendType);
        });
    }

    [Fact]
    public void RemoveBends_BentToPlain_AndDeleteVibrato_SayWhyWhenThereIsNothingToTake()
    {
        var screen = OpenSelected(OneNote);

        AssertRefusedWithoutChange(screen, Run(screen, EditorAction.RemoveBends), "The selected notes have no bend.");
        AssertRefusedWithoutChange(screen, Run(screen, EditorAction.BentToPlain), "The selected notes have no pitch curve.");
        AssertRefusedWithoutChange(screen, Run(screen, EditorAction.DeleteVibrato), "The selected notes have no vibrato.");
        screen.Selection.Clear();
        AssertRefusedWithoutChange(screen, Run(screen, EditorAction.RemoveBends), NoneSelected);
    }

    // ----- Delete vibrato (FR-G12) -----

    [Fact]
    public void DeleteVibrato_TakesAGuitarProMarkAndADrawnVibrato_ButKeepsABend()
    {
        var screen = OpenSelected(Header + ":4 3.5{v} 5.5 7.5{v b (0 4)} r | r.1 |", 0, 1, 2);
        var notes = Notes(screen);
        NotePerformances.Set(notes[1], new NotePerformance(PitchWheel: RollVibratoSettings.Default.Wave(Quarter)));

        RunAndUndo(screen, () => Run(screen, EditorAction.DeleteVibrato), () =>
        {
            var after = Notes(screen);
            Assert.Null(RollCurves.Of(after[0]));
            Assert.Null(RollCurves.Of(after[1]));
            Assert.Equal(VibratoType.None, after[2].Vibrato);
            Assert.Equal(RollCurveKind.Bend, RollCurves.Of(after[2])!.Kind);
        });
    }

    /// <summary>
    /// Each shape with a ramp of a semitone, a full bend and a dive: the shape, the height and the ticks of the rise. The bend under a swing is read where
    /// the swing crosses it, so the two big ones rise slower than the swing falls.
    /// </summary>
    public static TheoryData<BendShape, int, int> BentVibratos()
    {
        var data = new TheoryData<BendShape, int, int>();
        foreach (var shape in new[] { BendShape.Sine, BendShape.Triangle, BendShape.Square, BendShape.Saw })
        {
            data.Add(shape, Semitone, 240);
            data.Add(shape, 2 * Semitone, 480);
            data.Add(shape, -Semitone, 480);
        }

        return data;
    }

    /// <summary>A note that ramps to the height, with a drawn vibrato of the shape on top.</summary>
    private static EditorScreen OpenBentVibrato(BendShape shape, int top, int rise)
    {
        var screen = OpenSelected(OneNote, 0);
        SetWheel(Notes(screen)[0], (0, 0), (rise, top), (Quarter, top));
        var vibrato = new RollVibratoCommand(ItemsOf(screen, 0), new RollVibratoSettings(shape), new RollCurveLimit(4, 4));
        Assert.True(vibrato.Apply(screen.Score).Success);
        screen.Selection.SelectNotes(Notes(screen));
        return screen;
    }

    // A saw jumps at the swing's end, so the bend read under it can be a few wheel units off: nothing that is heard.
    private const int Unheard = 8;

    private static void AssertBendWithTop(Note note, int top)
    {
        var points = RollCurves.PointsOf(note);
        int reached = top > 0 ? points.Max(point => point.Value) : points.Min(point => point.Value);
        Assert.InRange(reached, top - Unheard, top + Unheard);
        Assert.InRange(points[^1].Value, top - Unheard, top + Unheard);
        Assert.NotEqual(RollCurveKind.Vibrato, RollCurves.KindOf(points));
    }

    private static void AssertPlainVibrato(Note note, BendShape shape)
    {
        var wheel = NotePerformances.Get(note)!.Wheel;
        var wave = new RollVibratoSettings(shape).Wave(Quarter);
        Assert.All(wave, point => Assert.InRange(RollCurves.ValueAt(wheel, point.Tick), point.Value - Unheard, point.Value + Unheard));
    }

    [Theory]
    [MemberData(nameof(BentVibratos))]
    public void DeleteVibrato_OnABentNote_LeavesTheBend(BendShape shape, int top, int rise)
    {
        var screen = OpenBentVibrato(shape, top, rise);

        RunAndUndo(screen, () => Run(screen, EditorAction.DeleteVibrato), () => AssertBendWithTop(Notes(screen)[0], top));
    }

    [Theory]
    [MemberData(nameof(BentVibratos))]
    public void RemoveBends_OnABentNoteWithVibrato_LeavesThePlainVibrato(BendShape shape, int top, int rise)
    {
        var screen = OpenBentVibrato(shape, top, rise);

        RunAndUndo(screen, () => Run(screen, EditorAction.RemoveBends), () => AssertPlainVibrato(Notes(screen)[0], shape));
    }

    [Theory]
    [MemberData(nameof(BentVibratos))]
    public void GuitarProSave_OfABentNoteWithVibrato_KeepsTheBend_AndASlightVibrato(BendShape shape, int top, int rise)
    {
        var screen = OpenBentVibrato(shape, top, rise);

        NotePerformanceRounding.Apply(screen.Score);
        var reopened = TestSongs.RoundTrip(screen.Score).Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];

        Assert.Equal(VibratoType.Slight, reopened.Vibrato);
        // A Guitar Pro bend cannot go below the note, so a dive is left out.
        double highest = (reopened.BendPoints ?? []).Select(point => point.Value).DefaultIfEmpty(0).Max();
        Assert.Equal(Math.Max(0, top) / (Semitone / 2), highest);
    }

    [Theory]
    [InlineData(VibratoType.None)]
    [InlineData(VibratoType.Slight)]
    public void VibratoButton_OnABentNoteWithVibrato_KeepsTheBend(VibratoType target)
    {
        var screen = OpenBentVibrato(BendShape.Sine, Semitone, 240);
        var command = new VibratoMarkCommand(ItemsOf(screen, 0), target);

        RunAndUndo(screen, () => screen.Apply(command), () =>
        {
            Assert.Equal(target, Notes(screen)[0].Vibrato);
            AssertBendWithTop(Notes(screen)[0], Semitone);
        });
    }

    [Fact]
    public void RemoveBends_OnAPlainVibrato_SaysThereIsNoBend()
    {
        var screen = OpenSelected(OneNote, 0);
        NotePerformances.Set(Notes(screen)[0], new NotePerformance(PitchWheel: RollVibratoSettings.Default.Wave(Quarter)));

        AssertRefusedWithoutChange(screen, Run(screen, EditorAction.RemoveBends), "The selected notes have no bend.");
    }

    [Fact]
    public void DeleteVibrato_OfAnOlderSquareVibrato_ThatStartsOnItsPeak_LeavesNoBend()
    {
        var screen = OpenSelected(OneNote, 0);
        SetWheel(Notes(screen)[0], (0, 256), (119, 256), (120, -256), (239, -256), (240, 256), (359, 256), (360, -256), (479, -256), (480, 0));

        RunAndUndo(screen, () => Run(screen, EditorAction.DeleteVibrato), () => Assert.Null(RollCurves.Of(Notes(screen)[0])));
    }

    [Fact]
    public void Vibrato_OnABentNote_KeepsTheBendHeight_AndAddsTheSwing_InsideTheLimit()
    {
        var screen = OpenSelected(OneNote, 0);
        SetWheel(Notes(screen)[0], (0, Semitone), (Quarter, Semitone));
        var command = new RollVibratoCommand(ItemsOf(screen, 0), RollVibratoSettings.Default, RollCurveLimit.Guitar);

        var result = command.Apply(screen.Score);

        Assert.True(result.Success, result.Message);
        var wheel = Wheel(Notes(screen)[0]);
        Assert.Equal(RollCurveKind.Vibrato, RollCurves.KindOf([.. wheel.Select(point => new PitchWheelPoint(point.Tick, point.Value))]));
        Assert.InRange(wheel.Average(point => point.Value), Semitone * 0.9, Semitone * 1.1);
        Assert.True(wheel.Max(point => point.Value) > Semitone && wheel.Min(point => point.Value) < Semitone);
        Assert.All(wheel, point => Assert.True(RollCurveLimit.Guitar.Allows(point.Value)));
    }

    [Fact]
    public void Vibrato_PressedTwiceOnABentNote_KeepsTheBend_AndHasOneSwing()
    {
        var screen = OpenSelected(OneNote, 0);
        SetWheel(Notes(screen)[0], (0, Semitone), (Quarter, Semitone));
        Assert.True(new RollVibratoCommand(ItemsOf(screen, 0), RollVibratoSettings.Default, RollCurveLimit.Guitar).Apply(screen.Score).Success);
        var once = Wheel(Notes(screen)[0]);

        new RollVibratoCommand(ItemsOf(screen, 0), RollVibratoSettings.Default, RollCurveLimit.Guitar).Apply(screen.Score);

        var twice = Wheel(Notes(screen)[0]);
        Assert.InRange(twice.Average(point => point.Value), Semitone * 0.9, Semitone * 1.1);
        Assert.InRange(twice.Max(point => point.Value) - twice.Min(point => point.Value), (once.Max(point => point.Value) - once.Min(point => point.Value)) * 0.9, (once.Max(point => point.Value) - once.Min(point => point.Value)) * 1.1);
        Assert.Equal(once.Count, twice.Count);
    }

    // ----- Copy curve (FR-F15) -----

    private static EditResult Copy(EditorScreen screen) => Run(screen, EditorAction.CopyCurve, ("action", "Copy the curve of the selected note"));

    private static EditResult Paste(EditorScreen screen) => Run(screen, EditorAction.CopyCurve, ("action", "Paste the curve onto the selected notes"));

    [Fact]
    public void CopyThenPaste_PutsTheCurveOnOtherNotes_StretchedToTheirLength_AsOneUndoStep()
    {
        var screen = OpenSelected(QuarterThenHalf, 0);
        SetWheel(Notes(screen)[0], (0, 0), (480, Semitone), (Quarter, Semitone));

        var copied = Copy(screen);
        Assert.True(copied.Success, copied.Message);
        Assert.Equal(0, screen.History.UndoSteps);

        screen.Selection.SelectNotes([Notes(screen)[1]]);
        RunAndUndo(screen, () => Paste(screen), () => Assert.Equal([(0, 0), (Quarter, Semitone), (2 * Quarter, Semitone)], Wheel(Notes(screen)[1])));
    }

    [Fact]
    public void Paste_GoesOnEveryNoteOfAChord_AndTheCopiedCurveStaysForAnotherPaste()
    {
        var screen = OpenSelected(Chord, 0);
        SetWheel(Notes(screen)[0], (0, 0), (480, Semitone));
        Assert.True(Copy(screen).Success);

        screen.Selection.SelectNotes(Notes(screen));
        Assert.True(Paste(screen).Success);
        Assert.Equal([(0, 0), (480, Semitone)], Wheel(Notes(screen)[1]));
        Assert.True(screen.Undo().Success);
        Assert.True(Paste(screen).Success);
    }

    [Fact]
    public void Copy_NeedsOneNoteWithACurve_AndPasteNeedsACopy()
    {
        var screen = OpenSelected(Mixed);
        SetWheel(Notes(screen)[0], (0, 0), (480, Semitone));

        AssertRefusedWithoutChange(screen, Copy(screen), "Select one note to copy its curve.");
        screen.Selection.SelectNotes([Notes(screen)[1]]);
        AssertRefusedWithoutChange(screen, Copy(screen), "That note has no pitch curve to copy.");
        AssertRefusedWithoutChange(screen, Paste(screen), "Copy the curve of a note first.");
    }

    // ----- Ramp note (FR-F17) -----

    [Fact]
    public void Ramp_AtTheStart_RisesIntoTheNoteFromASemitoneBelow_AndHoldsItsPitch()
    {
        var screen = OpenSelected(OneNote);

        RunAndUndo(screen, () => Run(screen, EditorAction.RampNote), () =>
            Assert.Equal([(0, -512), (120, -384), (240, -256), (360, -128), (480, 0), (Quarter, 0)], Wheel(Notes(screen)[0])));
    }

    [Fact]
    public void Ramp_AtTheEnd_FallsAwayFromTheNote_AndTheShapeChangesTheGlide()
    {
        var straight = OpenSelected(OneNote);
        var slow = OpenSelected(OneNote);

        Assert.True(Run(straight, EditorAction.RampNote, ("where", "End of the note")).Success);
        Assert.True(Run(slow, EditorAction.RampNote, ("where", "End of the note"), ("shape", "Slow start")).Success);

        Assert.Equal([(0, 0), (480, 0), (600, -128), (720, -256), (840, -384), (Quarter, -512)], Wheel(Notes(straight)[0]));
        Assert.Equal([(0, 0), (480, 0), (600, -32), (720, -128), (840, -288), (Quarter, -512)], Wheel(Notes(slow)[0]));
    }

    [Fact]
    public void Ramp_IsAddedToTheCurveTheNoteHas_AndKeptInsideTheBendLimit_AndGoesOnEveryNoteOfAChord()
    {
        var screen = OpenSelected(Chord);
        SetWheel(Notes(screen)[0], (0, 0), (Quarter, Semitone));

        Assert.True(Run(screen, EditorAction.RampNote).Success);

        var bent = Wheel(Notes(screen)[0]);
        Assert.Equal((0, -Semitone), bent[0]);
        Assert.Contains((120, (Semitone / 8) - 384), bent);
        Assert.Equal((Quarter, Semitone), bent[^1]);
        Assert.Equal(-Semitone, Wheel(Notes(screen)[1])[0].Value);
    }

    [Fact]
    public void WindowSentences_UseTheWordsOfTheirFields()
    {
        var screen = OpenSelected(OneNote);
        var ramp = Tool(EditorAction.RampNote);
        var vibrato = Tool(EditorAction.VibratoSettings);
        var copy = Tool(EditorAction.CopyCurve);

        Assert.StartsWith("1 note gets a slow-start glide into the note. ", ramp.Preview!(screen, ToolValues.Defaults(ramp.Fields).With("shape", "Slow start")), StringComparison.Ordinal);
        Assert.StartsWith("1 note gets a straight glide out of the note. ", ramp.Preview!(screen, ToolValues.Defaults(ramp.Fields).With("where", "End of the note")), StringComparison.Ordinal);
        Assert.Equal("1 note gets a quarter-tone sine vibrato, 4 swings in a beat.", vibrato.Preview!(screen, ToolValues.Defaults(vibrato.Fields)));
        // Only a note with a curve can be copied.
        SetWheel(Notes(screen)[0], (0, 0), (Quarter, Semitone));
        Assert.Equal("The curve of this note is copied.", copy.Preview!(screen, ToolValues.Defaults(copy.Fields)));
        Assert.Equal("Leave out bends", RollMidiExportTool.Fields.Single(field => field.Kind == ToolFieldKind.Toggle).Label);
    }

    [Fact]
    public void VibratoSentence_NamesTheBendLimitOnlyWhenTheDepthIsCutByIt()
    {
        var screen = OpenSelected(OneNote);
        var vibrato = Tool(EditorAction.VibratoSettings);

        string quarterTone = vibrato.Preview!(screen, ToolValues.Defaults(vibrato.Fields));
        string wholeTone = vibrato.Preview!(screen, ToolValues.Defaults(vibrato.Fields).With("depth", "Whole tone"));

        Assert.DoesNotContain("bend limit", quarterTone, StringComparison.Ordinal);
        Assert.EndsWith("The swing is cut at the bend limit of this track (2 semitones up, 1 semitone down).", wholeTone, StringComparison.Ordinal);
    }

    [Fact]
    public void CopyCurve_WindowSentenceAsksForJustOneNote_WhenSeveralAreSelected()
    {
        var screen = OpenSelected(Both, 0, 1);
        var copy = Tool(EditorAction.CopyCurve);

        Assert.Equal("Select one note to copy its curve.", copy.Preview!(screen, ToolValues.Defaults(copy.Fields)));
    }

    [Fact]
    public void Ramp_WindowSentenceSaysAGpSaveDropsAGlideBelowTheNote()
    {
        var tool = Tool(EditorAction.RampNote);
        var screen = OpenSelected(OneNote);

        string sentence = tool.Preview!(screen, ToolValues.Defaults(tool.Fields));

        Assert.EndsWith("A curve that only goes below the note (a ramp, a slide down) is kept by a .mid save; a .gp save drops it.", sentence, StringComparison.Ordinal);
    }

    [Fact]
    public void Ramp_SettingsAreKeptByTheToolRunner_AndStartWithTheDefaults()
    {
        var tool = Tool(EditorAction.RampNote);
        var defaults = ToolValues.Defaults(tool.Fields);
        Assert.Equal(("Start of the note", "Straight"), (defaults.Text("where"), defaults.Text("shape")));

        var screen = OpenSelected(OneNote);
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values.With("where", "End of the note").With("shape", "Fast start"));
        Assert.True(runner.Run(tool, screen).Success);

        var reopened = new ToolSettingsStore(folder.Path).Load(tool);
        Assert.Equal(("End of the note", "Fast start"), (reopened.Text("where"), reopened.Text("shape")));
        Assert.Equal("R", EditorKeys.ShortcutOf(EditorAction.RampNote));
    }

    // ----- Bend presets (FR-F19) -----

    [Fact]
    public void BendPreset_GivesTheNotesTheSavedCurve_AndSaysSoWhenThePresetIsMissing()
    {
        var settings = new BendSettings(BendDirection.Up, 2, 100, BendShape.Triangle, 480);
        Assert.Equal("", BendTool.Store.Save("Slow bend", settings));
        var screen = OpenSelected(OneNote);

        AssertRefusedWithoutChange(screen, Run(screen, EditorAction.ApplyBendPreset, ("presetName", "Nothing")), "There is no saved preset called Nothing.");
        AssertRefusedWithoutChange(screen, Run(screen, EditorAction.ApplyBendPreset), "Choose a saved bend preset.");

        RunAndUndo(screen, () => Run(screen, EditorAction.ApplyBendPreset, ("presetName", "slow bend")), () =>
            Assert.Equal(BendCurve.Points(settings, Quarter).Select(point => (point.Tick, point.Value)), Wheel(Notes(screen)[0])));
    }

    // ----- Tension curve (FR-F23) -----

    [Fact]
    public void Tension_TurnsTwoNeighbouringNotesIntoOneSlidingNote_AsOneUndoStep()
    {
        var screen = OpenSelected(TwoNotes);
        int firstPitch = RollNoteOf(screen, 0).Pitch;

        RunAndUndo(screen, () => Run(screen, EditorAction.TensionCurve), () =>
        {
            var notes = RollModel.Build(screen.Score, 0, 0).NotesInBar(0);
            var slider = Assert.Single(notes);
            Assert.Equal((firstPitch, 2 * Quarter), (slider.Pitch, slider.SoundTicks));
            Assert.Equal([(0, 0), (Quarter, 0), (Quarter + 480, 2 * Semitone), (2 * Quarter, 2 * Semitone)], Wheel(Notes(screen)[0]));
            Assert.Single(screen.Selection.Items);
        });
    }

    [Fact]
    public void Tension_AcrossABarLine_KeepsTheGlideWhereTheSecondNoteBegan_AndTheWholeSoundLength()
    {
        // The joined note starts on beat 4 of bar 1 and is written as two tied pieces; the first piece alone is only one quarter long.
        var screen = OpenSelected(Header + ":4 r r r 0.6 | :4 2.6 r r r |");

        Assert.True(Run(screen, EditorAction.TensionCurve).Success);

        var slider = Notes(screen).First(note => !note.IsTieDestination);
        Assert.Equal([(0, 0), (Quarter, 0), (Quarter + 480, 2 * Semitone), (2 * Quarter, 2 * Semitone)], Wheel(slider));
        Assert.Equal(2 * Quarter, NotePerformances.Get(slider)!.LengthTicks);

        // The sound is exactly the written tied chain, so a Guitar Pro save adds no let ring and names no longer sound.
        string warning = NotePerformances.RoundingWarning(screen.Score);
        Assert.DoesNotContain("let ring", warning);
        Assert.Contains("pitch wheel became bend or vibrato (1 note)", warning);
    }

    [Fact]
    public void Tension_GoesDownToo_ButNotBeyondTheBendLimit_AndNeedsTwoDifferentNotesOneAfterTheOther()
    {
        var down = OpenSelected(Header + ":4 2.6 1.6 r r | r.1 |");
        Assert.True(Run(down, EditorAction.TensionCurve).Success);
        Assert.Equal(-Semitone, Wheel(Notes(down)[0])[^1].Value);

        var far = OpenSelected(Header + ":4 0.6 5.6 r r | r.1 |");
        AssertRefusedWithoutChange(far, Run(far, EditorAction.TensionCurve), RollCurveLimit.Guitar.Sentence);

        var same = OpenSelected(Header + ":4 3.6 3.6 r r | r.1 |");
        AssertRefusedWithoutChange(same, Run(same, EditorAction.TensionCurve), "The two notes have the same pitch. Join notes makes them one note.");

        var chord = OpenSelected(Chord);
        AssertRefusedWithoutChange(chord, Run(chord, EditorAction.TensionCurve), "Select two notes one after the other, not a chord.");

        var one = OpenSelected(TwoNotes, 0);
        AssertRefusedWithoutChange(one, Run(one, EditorAction.TensionCurve), "Select two neighbouring notes.");
    }

    [Fact]
    public void Ramp_WithBendDownAtZero_IsRefusedWithTheLimitSentence_AndWritesNoFlatCurve()
    {
        var screen = OpenSelected(OneNote, 0);
        var noBendDown = new RollCurveLimit(2, 0);

        var result = new RollCurveRampCommand(ItemsOf(screen, 0), RollRampEnd.Start, RampCurve.Straight, noBendDown).Apply(screen.Score);

        Assert.False(result.Success);
        Assert.Equal(noBendDown.Sentence, result.Message);
        Assert.Null(RollCurves.Of(Notes(screen)[0]));
    }

    [Fact]
    public void Tension_And_Ramp_KeepInsideTheBendLimitOfTheActiveTrack()
    {
        var askedFor = new List<string>();
        var oldLimits = RollBendLimits.OfTrack;
        RollBendLimits.OfTrack = name =>
        {
            askedFor.Add(name);
            return new RollCurveLimit(12, 12);
        };
        try
        {
            var far = OpenSelected(Header + ":4 0.6 5.6 r r | r.1 |");
            Assert.True(Run(far, EditorAction.TensionCurve).Success);
            Assert.Equal(5 * Semitone, Wheel(Notes(far)[0])[^1].Value);

            var ramp = OpenSelected(OneNote);
            Assert.True(Run(ramp, EditorAction.RampNote).Success);
            Assert.Equal([far.Score.Tracks[far.ActiveTrack].Name, ramp.Score.Tracks[ramp.ActiveTrack].Name], askedFor);
        }
        finally
        {
            RollBendLimits.OfTrack = oldLimits;
        }
    }

    // ----- Drums are refused (every command) -----

    [Fact]
    public void EveryCurveCommand_IsRefusedOnADrumStaff_WithoutAnUndoStep()
    {
        Assert.Equal("", BendTool.Store.Save("Any", new BendSettings()));
        RollCurveClipboard.Hold([new PitchWheelPoint(0, 0), new PitchWheelPoint(480, Semitone)], Quarter);
        EditorAction[] actions =
        [
            EditorAction.RemoveBends, EditorAction.BentToPlain, EditorAction.RampNote, EditorAction.TensionCurve, EditorAction.DeleteVibrato,
        ];

        foreach (var action in actions)
        {
            var screen = OpenSelected(Drums);
            AssertRefusedWithoutChange(screen, Run(screen, action), RollCurveCommand.DrumRefusal);
        }

        var preset = OpenSelected(Drums);
        AssertRefusedWithoutChange(preset, Run(preset, EditorAction.ApplyBendPreset, ("presetName", "Any")), RollCurveCommand.DrumRefusal);
        var vibrato = OpenSelected(Drums);
        AssertRefusedWithoutChange(vibrato, Run(vibrato, EditorAction.VibratoSettings), RollCurveCommand.DrumRefusal);
        var paste = OpenSelected(Drums);
        AssertRefusedWithoutChange(paste, Paste(paste), RollCurveCommand.DrumRefusal);
        var copy = OpenSelected(Drums, 0);
        AssertRefusedWithoutChange(copy, Copy(copy), RollCurveCommand.DrumRefusal);
    }

    // ----- Vibrato settings and quick key (FR-G02, G03) -----

    [Fact]
    public void VibratoSettings_StartAsASineOfAQuarterToneWith4SwingsInABeat_AndGiveTheNotesThatWave()
    {
        var values = ToolValues.Defaults(Tool(EditorAction.VibratoSettings).Fields);
        Assert.Equal(("Sine", "Quarter tone", 4, "No fade"), (values.Text("shape"), values.Text("depth"), values.Int("speed"), values.Text("fade")));

        var screen = OpenSelected(OneNote);
        RunAndUndo(screen, () => Run(screen, EditorAction.VibratoSettings), () =>
        {
            var wheel = Wheel(Notes(screen)[0]);
            Assert.Equal((0, 0), wheel[0]);
            Assert.Equal((Semitone / 2, -Semitone / 2), (wheel.Max(point => point.Value), wheel.Min(point => point.Value)));
            Assert.Equal(60, wheel.First(point => point.Value == Semitone / 2).Tick);
            Assert.Equal(RollCurveKind.Vibrato, RollCurves.Of(Notes(screen)[0])!.Kind);
        });
    }

    [Fact]
    public void VibratoFade_GrowsFromNothingOrDiesAway()
    {
        var growing = (RollVibratoSettings.Default with { Fade = VibratoFade.In }).Wave(Quarter);
        var dying = (RollVibratoSettings.Default with { Fade = VibratoFade.Out }).Wave(Quarter);

        Assert.True(growing.Take(growing.Count / 2).Max(point => Math.Abs(point.Value)) < growing.Skip(growing.Count / 2).Max(point => Math.Abs(point.Value)));
        Assert.True(dying.Take(dying.Count / 2).Max(point => Math.Abs(point.Value)) > dying.Skip(dying.Count / 2).Max(point => Math.Abs(point.Value)));
    }

    [Fact]
    public void VibratoQuickKey_UsesTheSettingsOfTheLastDialog_AndTheDefaultsBefore_AndTheSettingsAreKept()
    {
        var settingsTool = Tool(EditorAction.VibratoSettings);
        var quickTool = Tool(EditorAction.VibratoQuick);
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values.With("shape", "Triangle").With("depth", "Semitone").With("speed", "2"));

        var first = OpenSelected(OneNote);
        Assert.True(runner.RunSaved(quickTool, first).Success);
        Assert.Equal(Semitone / 2, Wheel(Notes(first)[0]).Max(point => point.Value));

        var dialog = OpenSelected(OneNote);
        Assert.True(runner.Run(settingsTool, dialog).Success);
        var second = OpenSelected(OneNote);
        Assert.True(runner.Run(quickTool, second).Success);

        var wheel = Wheel(Notes(second)[0]);
        Assert.Equal((Semitone, -Semitone), (wheel.Max(point => point.Value), wheel.Min(point => point.Value)));
        Assert.Contains((Quarter / 8, Semitone), wheel);
        Assert.Equal(wheel, Wheel(Notes(dialog)[0]));

        var reopened = new ToolSettingsStore(folder.Path).Load(settingsTool);
        Assert.Equal(("Triangle", "Semitone", 2), (reopened.Text("shape"), reopened.Text("depth"), reopened.Int("speed")));
    }

    [Fact]
    public void VibratoOnAChordAndATiedNote_GivesEveryNoteItsOwnWave()
    {
        var chord = OpenSelected(Chord);
        Assert.True(Run(chord, EditorAction.VibratoSettings).Success);
        Assert.Equal(Wheel(Notes(chord)[0]), Wheel(Notes(chord)[1]));

        var tied = OpenSelected(Tied, 0, 1);
        Assert.True(Run(tied, EditorAction.VibratoSettings).Success);
        Assert.Single(Notes(tied), note => NotePerformances.Get(note) is not null);
    }

    [Fact]
    public void ACurveWrittenByTheCommands_IsRoundedInAGuitarProSave_WithOneWarning()
    {
        var vibrato = OpenSelected(OneNote);
        var bend = OpenSelected(OneNote);
        Assert.True(Run(vibrato, EditorAction.VibratoSettings).Success);
        Assert.Equal("", BendTool.Store.Save("Up", new BendSettings(BendDirection.Up, 2, 100, BendShape.Triangle, 480)));
        Assert.True(Run(bend, EditorAction.ApplyBendPreset, ("presetName", "Up")).Success);

        Assert.Contains("pitch wheel became bend or vibrato (1 note)", NotePerformances.RoundingWarning(vibrato.Score));
        Assert.Contains("pitch wheel became bend or vibrato (1 note)", NotePerformances.RoundingWarning(bend.Score));
    }

    // ----- Keys -----

    [Fact]
    public void Keys_RLAndShiftL_AreTheRollsOwn_WhileTheEditorKeepsRestAndTie()
    {
        Assert.Equal(EditorAction.RampNote, EditorKeys.Find("R", false, false, EditorKeyScope.Roll)?.Action);
        Assert.Equal(EditorAction.VibratoQuick, EditorKeys.Find("L", false, false, EditorKeyScope.Roll)?.Action);
        Assert.Equal(EditorAction.VibratoSettings, EditorKeys.Find("L", false, true, EditorKeyScope.Roll)?.Action);
        Assert.Equal(("R", "L", "Shift+L"), (EditorKeys.ShortcutOf(EditorAction.RampNote), EditorKeys.ShortcutOf(EditorAction.VibratoQuick), EditorKeys.ShortcutOf(EditorAction.VibratoSettings)));
        Assert.Equal(EditorAction.Rest, EditorKeys.Find("R", false, false)?.Action);
        Assert.Equal(EditorAction.Tie, EditorKeys.Find("L", false, false)?.Action);
        Assert.Equal(EditorAction.SelectAlternating, EditorKeys.Find("L", true, true)?.Action);

        EditorAction[] withoutKey =
        [
            EditorAction.RemoveBends, EditorAction.BentToPlain, EditorAction.CopyCurve, EditorAction.ApplyBendPreset, EditorAction.TensionCurve, EditorAction.DeleteVibrato,
        ];
        Assert.All(withoutKey, action => Assert.Equal("", EditorKeys.ShortcutOf(action)));
    }

    // ----- Draw vibrato by pulling up (FR-G01) -----

    [Theory]
    [InlineData(-10, 0)]
    [InlineData(0, 0)]
    [InlineData(3, 25)]
    [InlineData(7, 25)]
    [InlineData(14, 50)]
    [InlineData(21, 75)]
    [InlineData(28, 100)]
    [InlineData(200, 100)]
    public void PullDepth_GrowsWithTheHeight_InStepsOfAnEighthTone_UpToTheBendLimit(double pixelsUp, int cents)
    {
        var view = new RollViewport { RowHeight = 14 };

        Assert.Equal(cents, RollVibratoHandle.DepthOf(pixelsUp, view, RollCurveLimit.Guitar));
    }

    private sealed class PullRig
    {
        public PullRig(string alphaTex, RollTool tool = RollTool.Select, bool isDrums = false)
        {
            Screen = Open(alphaTex);
            Model = RollModel.Build(Screen.Score, 0, 0);
            View = new RollViewport { Width = 900, Height = 400 };
            if (Screen.Score.Tracks[0].Staves[0].IsPercussion)
            {
                View.DrumRows = RollDrumRows.Build(Screen.Score.Tracks[0].Staves[0], Model, false);
            }

            View.SetSong(Model.Time);
            View.BeatWidth = 96;
            View.RowHeight = 14;
            if (!isDrums)
            {
                View.TopPitch = 70;
            }

            Gestures = new RollGestures(Model, View) { Tool = tool, IsDrumStaff = isDrums, Selection = new HashSet<SelectedItem> { Model.NotesInBar(0)[0].Item } };
        }

        public EditorScreen Screen { get; }

        public RollModel Model { get; }

        public RollViewport View { get; }

        public RollGestures Gestures { get; }

        public RollNote Note => Model.NotesInBar(0)[0];

        /// <summary>The place on the amber line above the first note.</summary>
        public (double X, double Y) OnLine => (View.XOf(Note.Start) + 10, RollVibratoHandle.LineY(View, Note));

        public RollAction? Pull(double pixelsUp, (double X, double Y)? from = null)
        {
            var (x, y) = from ?? OnLine;
            Gestures.Press(x, y, RollButton.Left, RollModifiers.None, 1);
            Gestures.Move(x, y - pixelsUp, RollModifiers.None);
            Gestures.Release(x, y - pixelsUp);
            return Gestures.Finished;
        }
    }

    [Fact]
    public void Pull_OnTheLineAboveASelectedNote_AddsVibratoThatIsDeeperTheHigherItGoes_AsOneUndoStep()
    {
        var shallow = new PullRig(OneNote);
        var deep = new PullRig(OneNote);

        var shallowEdit = Assert.IsType<RollVibratoEdit>(shallow.Pull(14));
        var deepEdit = Assert.IsType<RollVibratoEdit>(deep.Pull(28));
        Assert.True(shallow.Screen.Apply(shallowEdit.Command).Success);
        Assert.True(deep.Screen.Apply(deepEdit.Command).Success);

        Assert.Equal(Semitone / 2, Wheel(Notes(shallow.Screen)[0]).Max(point => point.Value));
        Assert.Equal(Semitone, Wheel(Notes(deep.Screen)[0]).Max(point => point.Value));
        Assert.Equal(1, deep.Screen.History.UndoSteps);

        var undoRig = new PullRig(OneNote);
        EditTestHelper.AssertUndoRestoresBytes(undoRig.Screen.Score, Assert.IsType<RollVibratoEdit>(undoRig.Pull(14)).Command);
    }

    [Fact]
    public void Pull_ShowsTheDepthWhileDragging_UsesTheGesturesVibratoSettings_AndGoesOnEverySelectedNote()
    {
        var rig = new PullRig(Mixed);
        rig.Gestures.Selection = new HashSet<SelectedItem>(rig.Model.NotesInBar(0).Take(2).Select(note => note.Item));
        rig.Gestures.VibratoSettings = new RollVibratoSettings(BendShape.Triangle, 50, 2, VibratoFade.None);
        var (x, y) = rig.OnLine;

        rig.Gestures.Press(x, y, RollButton.Left, RollModifiers.None, 1);
        rig.Gestures.Move(x, y - 28, RollModifiers.None);
        Assert.Equal("Vibrato 100 cents", rig.Gestures.Feedback.Status);
        rig.Gestures.Release(x, y - 28);

        var edit = Assert.IsType<RollVibratoEdit>(rig.Gestures.Finished);
        Assert.True(rig.Screen.Apply(edit.Command).Success);
        var notes = Notes(rig.Screen);
        Assert.Contains((Quarter / 8, Semitone), Wheel(notes[0]));
        Assert.Equal(Wheel(notes[0]), Wheel(notes[1]));
        Assert.Empty(Wheel(notes[2]));
    }

    [Fact]
    public void Pull_UsesTheShapeSpeedAndFadeTheVibratoSettingsToolKept_AndTheDepthOfThePull()
    {
        var settingsTool = Tool(EditorAction.VibratoSettings);
        var dialog = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values.With("shape", "Triangle").With("depth", "Whole tone").With("speed", "2").With("fade", "Fade in"));
        Assert.True(dialog.Run(settingsTool, OpenSelected(OneNote)).Success);

        // What the Editor hands the roll: the kept settings read from a store opened again, as after a restart.
        var kept = RollCurveTools.VibratoOf(new ToolRunner(new ToolSettingsStore(folder.Path), request => null).SavedValues(settingsTool));
        Assert.Equal(new RollVibratoSettings(BendShape.Triangle, 200, 2, VibratoFade.In), kept);

        var rig = new PullRig(OneNote);
        rig.Gestures.VibratoSettings = kept;
        var edit = Assert.IsType<RollVibratoEdit>(rig.Pull(14));
        Assert.True(rig.Screen.Apply(edit.Command).Success);

        // A pull of 14 pixels is a quarter tone (50 cents), the first test of the pull above; the kept whole tone is not used.
        const int QuarterToneCents = 50;
        var expected = (kept with { DepthCents = QuarterToneCents }).Wave(Quarter).Select(point => (point.Tick, point.Value));
        Assert.Equal(expected, Wheel(Notes(rig.Screen)[0]));
    }

    [Fact]
    public void Pull_DoesNothingWithoutADrag_WhenPulledDown_ForAnUnselectedNote_WithOtherToolsOrOnDrums()
    {
        var click = new PullRig(OneNote);
        var (x, y) = click.OnLine;
        click.Gestures.Press(x, y, RollButton.Left, RollModifiers.None, 1);
        click.Gestures.Release(x, y);
        Assert.Null(click.Gestures.Finished);

        Assert.Null(new PullRig(OneNote).Pull(-30));
        Assert.IsNotType<RollVibratoEdit>(new PullRig(OneNote, RollTool.Point).Pull(28));
        Assert.IsNotType<RollVibratoEdit>(new PullRig(OneNote, RollTool.Pencil).Pull(28));

        var unselected = new PullRig(OneNote);
        unselected.Gestures.Selection = new HashSet<SelectedItem>();
        Assert.IsNotType<RollVibratoEdit>(unselected.Pull(28));

        var drums = new PullRig(Drums, isDrums: true);
        Assert.IsNotType<RollVibratoEdit>(drums.Pull(28, (drums.View.XOf(drums.Note.Start), drums.View.YOf(drums.Note.Pitch) - RollVibratoHandle.Gap)));
    }

    [Fact]
    public void TheAmberLine_IsDrawnAboveASelectedNote_AndNotAboveAnUnselectedOne()
    {
        var rig = new PullRig(OneNote);
        var amber = new SKColor(0x9A, 0x51, 0x00); // the dark amber of a light sheet
        var (x, y) = rig.OnLine;

        using var selected = RollPainter.Render(new RollPaintInput(rig.Model, rig.View, RollColours.Light, new HashSet<SelectedItem> { rig.Note.Item }, 0, RollRulerMarks.None));
        using var plain = RollPainter.Render(new RollPaintInput(rig.Model, rig.View, RollColours.Light, new HashSet<SelectedItem>(), 0, RollRulerMarks.None));

        Assert.Equal(amber, selected.GetPixel((int)x, (int)y));
        Assert.NotEqual(amber, plain.GetPixel((int)x, (int)y));
    }

    // ----- A held note is one long note -----

    private const string HeldOverTheBar = Header + ":2 r 3.5 | -.5 r |";
    private const string HeldInATriplet = Header + ":2 r :4 r :8 r {tu 3} r {tu 3} 3.5 {tu 3} | :4 -.5 r r r |";
    private const string HeldInVoiceTwo = "\\title \"T\" . \\voice :1 r | r | \\voice :2 r 3.5 | -.5 r |";

    [Theory]
    [InlineData(HeldOverTheBar, 3840)]
    [InlineData(HeldInATriplet, 1280)]
    [InlineData(HeldInVoiceTwo, 3840)]
    public void VibratoARampAndAPoint_CoverTheWholeHeldNote(string song, int ticks)
    {
        var vibrato = OpenSelected(song, 0);
        RunAndUndo(vibrato, () => Run(vibrato, EditorAction.VibratoSettings), () => Assert.True(Wheel(Notes(vibrato)[0])[^1].Tick > ticks * 3 / 4));

        var ramp = OpenSelected(song, 0);
        var glide = new RollCurveRampCommand(ramp.Selection.Items, RollRampEnd.End, default, RollCurveLimit.Guitar);
        RunAndUndo(ramp, () => ramp.Apply(glide), () => Assert.Equal((ticks, -Semitone), Wheel(Notes(ramp)[0])[^1]));

        var point = OpenSelected(song, 0);
        var add = new RollCurvePointCommand(point.Selection.Items[0], CurveEdit.Add, 0, ticks * 3 / 4, 0, RollCurveLimit.Guitar);
        RunAndUndo(point, () => point.Apply(add), () => Assert.Equal((ticks, 0), Wheel(Notes(point)[0])[^1]));
    }

    [Fact]
    public void AGuitarProBendOnAHeldNote_IsStillDrawnOverItsOwnWrittenPart()
    {
        var screen = Open(Header + ":2 r 3.5{b (0 4)} | -.5 r |");

        Assert.Equal(1920, RollCurves.Of(Notes(screen)[0])!.Points[^1].Tick);
    }

    // ----- A vibrato on a bend keeps the bend, also at the bend limit and as a square wave -----

    private static double AverageAfter(BendShape shape, VibratoFade fade, int bend, params int[] depths)
    {
        var screen = OpenSelected(OneNote, 0);
        if (bend != 0)
        {
            SetWheel(Notes(screen)[0], (0, bend), (Quarter, bend));
        }

        foreach (int depth in depths)
        {
            var settings = new RollVibratoSettings(shape, depth, 4, fade);
            new RollVibratoCommand(ItemsOf(screen, 0), settings, RollCurveLimit.Guitar).Apply(screen.Score);
        }

        var wheel = NotePerformances.Get(Notes(screen)[0])!.Wheel!;
        return Enumerable.Range(0, Quarter).Average(tick => RollCurves.ValueAt(wheel, tick));
    }

    public static TheoryData<BendShape, VibratoFade, int> SwungBends()
    {
        var cases = new TheoryData<BendShape, VibratoFade, int>();
        foreach (var shape in new[] { BendShape.Sine, BendShape.Triangle, BendShape.Square, BendShape.Saw })
        {
            foreach (var fade in Enum.GetValues<VibratoFade>())
            {
                foreach (int bend in new[] { 0, 2 * Semitone / 2, 7 * Semitone / 4, 2 * Semitone })
                {
                    cases.Add(shape, fade, bend);
                }
            }
        }

        return cases;
    }

    [Theory]
    [MemberData(nameof(SwungBends))]
    public void Vibrato_PressedAgain_KeepsTheHeightOfTheBend(BendShape shape, VibratoFade fade, int bend)
    {
        double once = AverageAfter(shape, fade, bend, 50);
        double afterAWholeTone = AverageAfter(shape, fade, bend, 200, 50);
        double threeTimes = AverageAfter(shape, fade, bend, 50, 50, 50);

        double tenCents = Semitone / 10.0;
        double allowed = shape == BendShape.Sine && fade != VibratoFade.None ? 2.5 * tenCents : tenCents;
        Assert.InRange(afterAWholeTone, once - allowed, once + allowed);
        Assert.InRange(threeTimes, once - allowed, once + allowed);
    }

    [Fact]
    public void Vibrato_PressedTwiceOnARisingBend_KeepsItsRise()
    {
        var screen = OpenSelected(OneNote, 0);
        SetWheel(Notes(screen)[0], (0, 0), (Quarter, Semitone));
        for (int press = 0; press < 2; press++)
        {
            new RollVibratoCommand(ItemsOf(screen, 0), RollVibratoSettings.Default, RollCurveLimit.Guitar).Apply(screen.Score);
        }

        var wheel = NotePerformances.Get(Notes(screen)[0])!.Wheel!;
        double start = Enumerable.Range(0, Quarter / 4).Average(tick => RollCurves.ValueAt(wheel, tick));
        double end = Enumerable.Range(3 * Quarter / 4, Quarter / 4).Average(tick => RollCurves.ValueAt(wheel, tick));
        Assert.True(end - start > Semitone / 2, $"{start} to {end}");
    }

    // ----- A dive or a bend that is past the limit already -----

    public static TheoryData<int, string> PastTheLimit()
    {
        var data = new TheoryData<int, string>();
        foreach (var tool in new[] { "vibrato", "ramp in", "ramp out" })
        {
            data.Add(-8 * Semitone, tool);
            data.Add(3 * Semitone, tool);
        }

        return data;
    }

    private static RollCurveCommand AddedTo(EditorScreen screen, string tool) => tool == "vibrato"
        ? new RollVibratoCommand(ItemsOf(screen, 0), RollVibratoSettings.Default, RollCurveLimit.Guitar)
        : new RollCurveRampCommand(ItemsOf(screen, 0), tool == "ramp in" ? RollRampEnd.Start : RollRampEnd.End, RampCurve.Straight, RollCurveLimit.Guitar);

    [Theory]
    [MemberData(nameof(PastTheLimit))]
    public void ATool_OnACurvePastTheLimit_KeepsItsDepth_AndGoesNoFurther(int top, string tool)
    {
        var screen = OpenSelected(OneNote, 0);
        SetWheel(Notes(screen)[0], (0, 0), (Quarter / 2, top), (Quarter, top));
        var old = NotePerformances.Get(Notes(screen)[0])!.Wheel;
        var command = AddedTo(screen, tool);

        EditTestHelper.AssertUndoRestoresBytes(screen.Score, command);
        Assert.True(command.Apply(screen.Score).Success);

        var points = RollCurves.PointsOf(Notes(screen)[0]);
        Assert.All(points, point =>
        {
            int before = RollCurves.ValueAt(old, point.Tick);
            Assert.InRange(point.Value, Math.Min(-Semitone, before), Math.Max(2 * Semitone, before));
        });
        Assert.Equal(top, top < 0 ? points.Min(point => point.Value) : points.Max(point => point.Value));

        // Where a ramp adds nothing the old curve is as it was.
        int untouched = tool == "ramp in" ? 3 * Quarter / 4 : Quarter / 4;
        if (tool != "vibrato")
        {
            Assert.Equal(RollCurves.ValueAt(old, untouched), RollCurves.ValueAt(points, untouched));
        }
    }

    [Fact]
    public void Vibrato_PressedTwiceOnADeepDive_KeepsTheDepthOfTheDive()
    {
        var screen = OpenSelected(OneNote, 0);
        SetWheel(Notes(screen)[0], (0, 0), (Quarter / 2, -8 * Semitone), (Quarter, -8 * Semitone));

        Assert.True(AddedTo(screen, "vibrato").Apply(screen.Score).Success);
        AddedTo(screen, "vibrato").Apply(screen.Score);

        var points = RollCurves.PointsOf(Notes(screen)[0]);
        Assert.Equal(-8 * Semitone, points.Min(point => point.Value));
        Assert.InRange(RollCurves.ValueAt(points, 3 * Quarter / 4), -8 * Semitone, -7 * Semitone);
    }

    // ----- A mark of the whole beat (R1-C10-017) -----

    [Theory]
    [InlineData(EditorAction.RemoveBends)]
    [InlineData(EditorAction.BentToPlain)]
    public void Clearing_OneNoteOfAChordWithAWhammyDip_SaysThatTheBeatChanged(EditorAction action)
    {
        var screen = OpenSelected(Header + ":4 (3.5 5.4){tb (0 0 30 -4 60 0)} r r r | r.1 |", 0);

        var result = Run(screen, action);

        Assert.True(result.Success, result.Message);
        Assert.Contains("notes of that beat that were not selected changed as well", result.Message);
    }

    [Fact]
    public void RemoveBends_OnAllNotesOfTheChord_SaysNothing()
    {
        var screen = OpenSelected(Header + ":4 (3.5 5.4){tb (0 0 30 -4 60 0)} r r r | r.1 |", 0, 1);

        var result = Run(screen, EditorAction.RemoveBends);

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message);
    }

    [Fact]
    public void DeleteVibrato_OnOneNoteOfAChordWithABeatVibrato_SaysThatTheBeatChanged()
    {
        var screen = OpenSelected(Chord, 0);
        Notes(screen)[0].Beat.Vibrato = VibratoType.Slight;

        var result = Run(screen, EditorAction.DeleteVibrato);

        Assert.True(result.Success, result.Message);
        Assert.Contains("notes of that beat that were not selected changed as well", result.Message);
    }

    // ----- Ramp note a second time (R6-G15-004) -----

    [Theory]
    [InlineData(RollRampEnd.Start)]
    [InlineData(RollRampEnd.End)]
    public void Ramp_ASecondTimeWithTheSameSettings_IsRefusedAndMakesNoUndoStep(RollRampEnd end)
    {
        var screen = OpenSelected(OneNote, 0);
        var ramp = new RollCurveRampCommand(ItemsOf(screen, 0), end, RampCurve.Straight, RollCurveLimit.Guitar);
        Assert.True(screen.Apply(ramp).Success);
        var once = Wheel(Notes(screen)[0]);

        var again = screen.Apply(new RollCurveRampCommand(ItemsOf(screen, 0), end, RampCurve.Straight, RollCurveLimit.Guitar));

        Assert.False(again.Success);
        Assert.Equal("The selected notes are too short for a ramp, or have this ramp already.", again.Message);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal(once, Wheel(Notes(screen)[0]));
    }

    [Theory]
    [InlineData(RollRampEnd.Start, RampCurve.SlowStart)]
    [InlineData(RollRampEnd.End, RampCurve.Straight)]
    public void Ramp_OfAnotherShapeOrAtTheOtherEnd_IsStillAdded(RollRampEnd end, RampCurve shape)
    {
        var screen = OpenSelected(OneNote, 0);
        Assert.True(screen.Apply(new RollCurveRampCommand(ItemsOf(screen, 0), RollRampEnd.Start, RampCurve.Straight, RollCurveLimit.Guitar)).Success);

        var second = screen.Apply(new RollCurveRampCommand(ItemsOf(screen, 0), end, shape, RollCurveLimit.Guitar));

        Assert.True(second.Success, second.Message);
        Assert.Equal(2, screen.History.UndoSteps);
    }

    // ----- The held part of a tied note (R17-W20-001) -----

    private const string PlainTie = Header + ":4 3.5 -.5 r r | r.1 |";

    private static void AssertNoVibrato(EditorScreen screen) => Assert.All(Notes(screen), note =>
    {
        Assert.Equal(VibratoType.None, note.Vibrato);
        Assert.Equal(VibratoType.None, note.Beat.Vibrato);
    });

    [Theory]
    [InlineData("tied part", false)]
    [InlineData("both parts", false)]
    [InlineData("beat of the tied part", false)]
    [InlineData("tied part", true)]
    [InlineData("both parts", true)]
    [InlineData("beat of the tied part", true)]
    public void DeleteVibrato_AndAPlainNote_TakeTheMarkOfTheHeldPart(string place, bool makesPlain)
    {
        var screen = OpenSelected(PlainTie, 0, 1);
        var notes = Notes(screen);
        notes[0].Vibrato = place == "both parts" ? VibratoType.Slight : VibratoType.None;
        notes[1].Vibrato = place == "beat of the tied part" ? VibratoType.None : VibratoType.Slight;
        notes[1].Beat.Vibrato = place == "beat of the tied part" ? VibratoType.Slight : VibratoType.None;

        RunAndUndo(screen, () => Run(screen, makesPlain ? EditorAction.BentToPlain : EditorAction.DeleteVibrato), () => AssertNoVibrato(screen));
    }

    [Fact]
    public void DeleteVibrato_OnTheHeldPartOfABentNote_KeepsTheBend()
    {
        var screen = OpenSelected(Header + ":4 3.5{b (0 4)} -.5 r r | r.1 |", 0, 1);
        Notes(screen)[1].Vibrato = VibratoType.Slight;

        RunAndUndo(screen, () => Run(screen, EditorAction.DeleteVibrato), () =>
        {
            AssertNoVibrato(screen);
            Assert.True(BendSlideExclusion.HasGuitarProBend(Notes(screen)[0]));
        });
    }

    [Fact]
    public void RemoveBends_TakesAWhammyMoveOfTheHeldPartOnly()
    {
        var screen = OpenSelected(Header + ":4 3.5 -.5{tb (0 0 30 -4 60 0)} r r | r.1 |", 0, 1);

        RunAndUndo(screen, () => Run(screen, EditorAction.RemoveBends), () => Assert.Equal(WhammyType.None, Notes(screen)[1].Beat.WhammyBarType));
    }

    [Fact]
    public void DeleteVibrato_OnAChainOfThreeTiedPieces_LeavesTheNoteBeforeAndBehind()
    {
        var screen = OpenSelected(Header + ":4 1.5 3.5 -.5 -.5 | 7.5 r r r |", 1);
        foreach (var note in Notes(screen))
        {
            note.Vibrato = VibratoType.Slight;
        }

        RunAndUndo(screen, () => Run(screen, EditorAction.DeleteVibrato), () =>
        {
            VibratoType[] expected = [VibratoType.Slight, VibratoType.None, VibratoType.None, VibratoType.None, VibratoType.Slight];
            Assert.Equal(expected, Notes(screen).Select(note => note.Vibrato));
        });
    }

    [Fact]
    public void ATieWithoutAnyMark_IsRefusedWithTheSameSentences()
    {
        var screen = OpenSelected(PlainTie, 0, 1);

        AssertRefusedWithoutChange(screen, Run(screen, EditorAction.RemoveBends), "The selected notes have no bend.");
        AssertRefusedWithoutChange(screen, Run(screen, EditorAction.BentToPlain), "The selected notes have no pitch curve.");
        AssertRefusedWithoutChange(screen, Run(screen, EditorAction.DeleteVibrato), "The selected notes have no vibrato.");
    }

    [Theory]
    [InlineData(BendDirection.Up, 3)]
    [InlineData(BendDirection.Down, 2)]
    public void BendPreset_OverTheBendLimit_IsRefusedWithTheSentence_AndGoesOnWithAWiderLimit(BendDirection direction, int semitones)
    {
        var settings = new BendSettings(direction, semitones, semitones * 100, BendShape.Triangle, 480);
        Assert.Equal("", BendTool.Store.Save("Big", settings));
        var screen = OpenSelected(OneNote);
        var tool = Tool(EditorAction.ApplyBendPreset);
        string sentence = RollCurveLimit.Guitar.Sentence;

        Assert.Equal(sentence, tool.Preview!(screen, ToolValues.Defaults(tool.Fields).With("presetName", "Big")));
        AssertRefusedWithoutChange(screen, Run(screen, EditorAction.ApplyBendPreset, ("presetName", "Big")), sentence);
        Assert.Empty(Wheel(Notes(screen)[0]));

        Assert.True(screen.Apply(new RollBendPresetCommand(ItemsOf(screen, 0), settings, new RollCurveLimit(3, 2))).Success);
        Assert.NotEmpty(Wheel(Notes(screen)[0]));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(-2)]
    public void PasteCurve_OverTheBendLimit_IsRefusedWithTheSentence(int semitones)
    {
        RollCurveClipboard.Hold([new(0, 0), new(Quarter / 2, semitones * Semitone)], Quarter);
        var screen = OpenSelected(OneNote);
        var tool = Tool(EditorAction.CopyCurve);
        var paste = ("action", "Paste the curve onto the selected notes");
        string sentence = RollCurveLimit.Guitar.Sentence;

        Assert.Equal(sentence, tool.Preview!(screen, ToolValues.Defaults(tool.Fields).With(paste.Item1, paste.Item2)));
        AssertRefusedWithoutChange(screen, Run(screen, EditorAction.CopyCurve, paste), sentence);
        Assert.Empty(Wheel(Notes(screen)[0]));
    }

    [Fact]
    public void PasteCurve_AtTheBendLimit_IsPastedUnchanged()
    {
        RollCurveClipboard.Hold([new(0, -Semitone), new(Quarter / 2, 2 * Semitone)], Quarter);
        var screen = OpenSelected(OneNote);

        var result = Run(screen, EditorAction.CopyCurve, ("action", "Paste the curve onto the selected notes"));

        Assert.True(result.Success, result.Message);
        Assert.Equal([(0, -Semitone), (Quarter / 2, 2 * Semitone)], Wheel(Notes(screen)[0]));
    }

    private const string TooShort = "The selected notes are too short for a vibrato, or have this vibrato already.";

    [Theory]
    [InlineData(":32", "Sine")]
    [InlineData(":16", "Square")]
    public void Vibrato_OnANoteTooShortToSwingTwice_IsRefused(string length, string shape)
    {
        var screen = OpenSelected(Header + length + " 3.5 r r r |");

        AssertRefusedWithoutChange(screen, Run(screen, EditorAction.VibratoSettings, ("shape", shape)), TooShort);
        Assert.Empty(Wheel(Notes(screen)[0]));
    }

    [Theory]
    [InlineData(":16", "Sine")]
    [InlineData(":16", "Triangle")]
    [InlineData(":16", "Saw")]
    [InlineData(":8", "Square")]
    public void Vibrato_OnAShortNoteThatSwingsTwice_IsWrittenOnce(string length, string shape)
    {
        var screen = OpenSelected(Header + length + " 3.5 r r r |");

        var first = Run(screen, EditorAction.VibratoSettings, ("shape", shape));
        Assert.True(first.Success, first.Message);
        var written = Wheel(Notes(screen)[0]);
        var second = Run(screen, EditorAction.VibratoSettings, ("shape", shape));

        Assert.Equal(TooShort, second.Message);
        Assert.Equal(written, Wheel(Notes(screen)[0]));
    }

    [Theory]
    [InlineData(Mixed, 1, 1, false, "That note has no pitch curve to copy.")]
    [InlineData(Both, 0, 2, false, "Select one note to copy its curve.")]
    [InlineData(OneNote, 0, 1, true, "Copy the curve of a note first.")]
    [InlineData(Drums, 0, 1, false, "")]
    public void CopyAndPasteCurve_SayUnderTheSettingsWhatOkRefuses(string song, int firstNote, int count, bool isPaste, string sentence)
    {
        var screen = OpenSelected(song, Enumerable.Range(firstNote, count).ToArray());
        var tool = Tool(EditorAction.CopyCurve);
        string action = isPaste ? "Paste the curve onto the selected notes" : "Copy the curve of the selected note";

        string preview = tool.Preview!(screen, ToolValues.Defaults(tool.Fields).With("action", action));
        var result = Run(screen, EditorAction.CopyCurve, ("action", action));

        Assert.False(result.Success);
        Assert.Equal(result.Message, preview);
        Assert.Equal(sentence.Length > 0 ? sentence : result.Message, preview);
    }

    [Fact]
    public void BendPresetPreview_SaysWhyTheRunWouldRefuse_AndThenTheSavedPresets()
    {
        var screen = OpenSelected(OneNote);
        var tool = Tool(EditorAction.ApplyBendPreset);
        string Preview(string name) => tool.Preview!(screen, ToolValues.Defaults(tool.Fields).With("presetName", name));

        string nothingChosen = Run(screen, EditorAction.ApplyBendPreset, ("presetName", "")).Message;
        Assert.Equal($"{nothingChosen} No bend preset is saved yet.", Preview(""));

        Assert.Equal("", BendTool.Store.Save("Slow", new BendSettings(BendDirection.Up, 2, 100, BendShape.Triangle, 480)));
        string unknown = Run(screen, EditorAction.ApplyBendPreset, ("presetName", "Fast")).Message;
        Assert.Equal($"{unknown} Saved presets: Slow.", Preview("Fast"));
        Assert.Equal("1 note gets the preset. Saved presets: Slow.", Preview("Slow"));
        Assert.True(Run(screen, EditorAction.ApplyBendPreset, ("presetName", "Slow")).Success);
    }
}
