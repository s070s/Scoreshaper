using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Loading;
using SkiaSharp;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>Chop notes (FR-H11), Groove and swing (FR-H08), arpeggio swing (FR-J03), grace notes shown (FR-H19) and added (FR-Q20).</summary>
public class PianoRollRhythmGraceTests
{
    private const int Quarter = 960;
    private const int Eighth = 480;
    private const int LowE = 40;
    private const int TripletSwingDelayOfEighths = 153;
    private const int GraceTicks = 120;
    private const int FeelTicks = 30;

    private const string Header = "\\title \"T\" . ";
    private const string OneQuarter = Header + ":4 0.6 r r r |";
    private const string Eighths = Header + ":8 0.6 2.6 3.6 5.6 0.6 2.6 3.6 5.6 |";
    private const string ChordHalf = Header + "\\track \"A\" :4 (0.6 2.5 2.4).2 3.6.4 5.6.4 |";
    private const string TwoSamePitch = Header + ":4 0.6 0.6 r r |";
    private const string TiedPair = Header + ":4 3.5 3.5 r r |";
    private const string GraceBeforeSecondBeat = Header + ":4 r 3.5.8 {gr} 5.4 r r |";
    private const string NoteOnBeatTwo = Header + ":4 r 3.5 r r |";
    private const string OpenAStringOnBeatTwo = Header + ":4 r 0.5 r r |";
    private const string OpenLowEOnBeatTwo = Header + ":4 r 0.6 r r |";
    private const string Drums = Header + "\\track \"Drums\" \\instrument percussion :4 36 38 42 49 |";

    private static EditorScreen Open(string alphaTex) => new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    private static EditResult Run(EditorScreen screen, string toolId, params (string Key, string Text)[] settings)
    {
        var tool = EditorTools.Registry.ForId(toolId)!;
        var values = settings.Aggregate(ToolValues.Defaults(tool.Fields), (current, setting) => current.With(setting.Key, setting.Text));
        return tool.Run(screen, values);
    }

    private static RollModel ModelOf(EditorScreen screen) => RollModel.Build(screen.Score, 0, 0);

    /// <summary>Every note of the first voice as "start+soundLength:pitch", in time order.</summary>
    private static string Text(EditorScreen screen) =>
        string.Join(" ", AllNotes(ModelOf(screen)).Where(note => !note.IsGrace).Select(note => $"{note.Start}+{note.SoundTicks}:{note.Pitch}"));

    private static List<RollNote> AllNotes(RollModel model) =>
        [.. Enumerable.Range(0, model.Time.BarCount).SelectMany(model.NotesInBar).OrderBy(note => note.Start).ThenBy(note => note.Pitch)];

    private static List<Beat> Beats(EditorScreen screen) => screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.ToList();

    private static int[] OffsetsOf(EditorScreen screen) => [.. AllNotes(ModelOf(screen)).Select(note => (int)(note.Start - note.WrittenStart))];

    private static void SelectFirstBeatNote(EditorScreen screen, int beatIndex = 0) =>
        screen.Selection.SelectNote(Beats(screen)[beatIndex].Notes[0]);

    private static string SaveAs(Score score, string path, out string warning) =>
        new SongSaver(file => { File.Delete(file); return ""; }, _ => true, null, false).Save(score, path, null, out warning);

    // ----- Chop notes (FR-H11) -----

    [Fact]
    public void Chop_CutsANoteIntoEvenParts_AsOneUndoStep_AndTheNewPartsAreTheSelection()
    {
        var screen = Open(OneQuarter);
        var before = EditTestHelper.SavedContent(screen.Score);
        SelectFirstBeatNote(screen);

        var result = Run(screen, "chop-notes", ("parts", "4"));

        Assert.True(result.Success, result.Message);
        Assert.Equal($"0+240:{LowE} 240+240:{LowE} 480+240:{LowE} 720+240:{LowE}", Text(screen));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal(4, screen.Selection.Items.Count);

        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void Chop_StartsOnTwoParts_HasTheKeyK_AndTheRangeIs2To256()
    {
        var tool = EditorTools.Registry.ForId("chop-notes")!;
        var parts = tool.Fields.Single(field => field.Key == "parts");

        Assert.Equal("2", parts.Default);
        Assert.Equal("", parts.Problem("256"));
        Assert.NotEqual("", parts.Problem("1"));
        Assert.NotEqual("", parts.Problem("257"));
        Assert.Equal(EditorAction.ChopNotes, EditorKeys.Find("K", false, false, EditorKeyScope.Roll)?.Action);
        Assert.Equal("Roll rhythm", tool.Group);
    }

    [Fact]
    public void Chop_APartShorterThanTheShortestWrittenValue_IsRefusedInPlainWords_AndTheSongIsUntouched()
    {
        var screen = Open(Header + ":8 0.6 r r r r r r r |");
        var before = EditTestHelper.SavedContent(screen.Score);
        SelectFirstBeatNote(screen);

        var result = Run(screen, "chop-notes", ("parts", "17"));

        Assert.False(result.Success);
        Assert.Contains("1/64", result.Message, StringComparison.Ordinal);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void Chop_The64thNoteLimitItself_IsAllowed()
    {
        var screen = Open(OneQuarter);
        SelectFirstBeatNote(screen);

        var result = Run(screen, "chop-notes", ("parts", "16"));

        Assert.True(result.Success, result.Message);
        Assert.Equal(16, AllNotes(ModelOf(screen)).Count);
    }

    [Fact]
    public void Chop_WithNothingSelected_SaysSelectNotesFirst_AndOutOfRangePartsAreRefused()
    {
        var screen = Open(OneQuarter);

        var result = Run(screen, "chop-notes", ("parts", "2"));
        Assert.False(result.Success);
        Assert.Equal("Select notes first.", result.Message);

        SelectFirstBeatNote(screen);
        Assert.False(RollOperations.Chop(screen.Score, ModelOf(screen), screen.Selection.Items, 1).Command is not null);
        Assert.False(RollOperations.Chop(screen.Score, ModelOf(screen), screen.Selection.Items, 257).Command is not null);
    }

    [Fact]
    public void Chop_AChordIsCutWhole_EachNoteOnItsOwn()
    {
        var screen = Open(ChordHalf);
        screen.Selection.SelectBeat(Beats(screen)[0]);

        var result = Run(screen, "chop-notes", ("parts", "2"));

        Assert.True(result.Success, result.Message);
        var chopped = AllNotes(ModelOf(screen)).Where(note => note.WrittenStart < 2 * Quarter).ToList();
        Assert.Equal(6, chopped.Count);
        Assert.Equal([0, 0, 0, Quarter, Quarter, Quarter], chopped.Select(note => note.Start));
        Assert.All(chopped, note => Assert.Equal(Quarter, note.SoundTicks));
    }

    [Fact]
    public void Chop_ATiedChainIsOneNote_SoItsWholeLengthIsCut()
    {
        var screen = Open(TwoSamePitch);
        SelectFirstBeatNote(screen);
        Assert.True(Run(screen, "tie-to-next").Success);
        var chain = ModelOf(screen).NotesInBar(0).Single(note => note.IsTiedChain);
        Assert.Equal(2 * Quarter, chain.SoundTicks);
        screen.Selection.Clear();
        screen.Selection.Combine(screen.Score, [chain.Item], SelectionCombine.Add);

        var result = Run(screen, "chop-notes", ("parts", "4"));

        Assert.True(result.Success, result.Message);
        Assert.Equal($"0+{Eighth}:{LowE} {Eighth}+{Eighth}:{LowE} {2 * Eighth}+{Eighth}:{LowE} {3 * Eighth}+{Eighth}:{LowE}", Text(screen));
    }

    [Fact]
    public void Chop_ALengthThatDoesNotDivideEvenly_KeepsTheTotalAndTheStarts()
    {
        var screen = Open(OneQuarter);
        SelectFirstBeatNote(screen);

        var result = Run(screen, "chop-notes", ("parts", "3"));

        Assert.True(result.Success, result.Message);
        var notes = AllNotes(ModelOf(screen));
        Assert.Equal([0, 320, 640], notes.Select(note => note.Start));
        Assert.Equal(Quarter, notes[^1].Start + notes[^1].SoundTicks);
    }

    [Fact]
    public void Chop_AQuarterInThreeParts_IsWrittenAsATripletOfEighths()
    {
        var screen = Open(OneQuarter);
        SelectFirstBeatNote(screen);

        var result = Run(screen, "chop-notes", ("parts", "3"));

        Assert.True(result.Success, result.Message);
        var beats = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal(3, beats.Count(beat => beat.TupletNumerator == 3 && beat.Notes.Count == 1));
    }

    // ----- Groove and swing (FR-H08) -----

    [Fact]
    public void Groove_Swing_DelaysTheOffBeatEighths_OverTheWholeTrackWhenNothingIsSelected_AsOneUndoStep()
    {
        var screen = Open(Eighths);
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = Run(screen, "groove-and-swing", ("swingAmount", "66"));

        Assert.True(result.Success, result.Message);
        int delay = TripletSwingDelayOfEighths;
        Assert.Equal([0, delay, 0, delay, 0, delay, 0, delay], OffsetsOf(screen));
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal([0, 0, 0, 0, 0, 0, 0, 0], OffsetsOf(screen));
    }

    [Fact]
    public void Groove_StartsStraight_AndAllOffIsRefusedWithNothingChanged()
    {
        var tool = EditorTools.Registry.ForId("groove-and-swing")!;
        var defaults = ToolValues.Defaults(tool.Fields);
        var screen = Open(Eighths);

        Assert.Equal("50", defaults.Text("swingAmount"));
        Assert.All(tool.Fields, field => Assert.Equal("", field.Problem(field.Default)));
        var result = tool.Run(screen, defaults);

        Assert.False(result.Success);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal(EditorKeys.NoKey + EditorAction.GrooveAndSwing, EditorTools.Registry.ForAction(EditorAction.GrooveAndSwing)!.Key.Keys);
    }

    [Fact]
    public void Groove_AtFiftyWithAnAccent_KeepsTheSwingAndDoesNotSpeakOfIt()
    {
        var screen = Open(Eighths);
        Assert.True(Run(screen, "groove-and-swing", ("swingAmount", "66")).Success);
        var tool = EditorTools.Registry.ForId("groove-and-swing")!;
        var values = ToolValues.Defaults(tool.Fields).With("accent", "20");

        Assert.Equal("8 notes of the whole track get accent 20 and the feel: on the beat.", RollRhythmTools.PreviewGroove(screen, values));
        Assert.Equal("50 leaves the swing as it is.", tool.Fields.Single(field => field.Key == "swingAmount").Explanation);
        Assert.True(tool.Run(screen, values).Success);

        Assert.Equal([0, TripletSwingDelayOfEighths, 0, TripletSwingDelayOfEighths, 0, TripletSwingDelayOfEighths, 0, TripletSwingDelayOfEighths], OffsetsOf(screen));
    }

    [Fact]
    public void Groove_OnlyTheSelectedNotesChange()
    {
        var screen = Open(Eighths);
        SelectFirstBeatNote(screen, 1);

        var result = Run(screen, "groove-and-swing", ("swingAmount", "66"));

        Assert.True(result.Success, result.Message);
        Assert.Equal([0, TripletSwingDelayOfEighths, 0, 0, 0, 0, 0, 0], OffsetsOf(screen));
    }

    [Fact]
    public void Groove_AccentRaisesTheNotesOnTheBeat_AndFeelMovesEveryNote()
    {
        var screen = Open(Eighths);
        var velocitiesBefore = AllNotes(ModelOf(screen)).Select(note => note.Velocity).ToList();

        Assert.True(Run(screen, "groove-and-swing", ("accent", "20"), ("feel", "Laid back")).Success);

        var after = AllNotes(ModelOf(screen));
        Assert.Equal(Enumerable.Range(0, 8).Select(index => index % 2 == 0 ? Math.Min(127, velocitiesBefore[index] + 20) : velocitiesBefore[index]), after.Select(note => note.Velocity));
        Assert.All(OffsetsOf(screen), offset => Assert.Equal(FeelTicks, offset));

        var pushed = Open(Eighths);
        Assert.True(Run(pushed, "groove-and-swing", ("feel", "Pushing")).Success);
        Assert.All(OffsetsOf(pushed), offset => Assert.Equal(-FeelTicks, offset));
    }

    [Theory]
    [InlineData("\\ts 6 8 :8 0.6 2.6 3.6 5.6 0.6 2.6 |", new[] { 0, 3 })]
    [InlineData("\\ts 3 8 :8 0.6 2.6 3.6 |", new[] { 0, 1, 2 })]
    [InlineData("\\ts 2 2 :4 0.6 2.6 3.6 5.6 |", new[] { 0, 2 })]
    public void Groove_AccentFallsOnTheBeatsOfTheBarsTimeSignature(string bar, int[] accentedNotes)
    {
        var screen = Open(Header + bar);
        var velocitiesBefore = AllNotes(ModelOf(screen)).Select(note => note.Velocity).ToList();

        Assert.True(Run(screen, "groove-and-swing", ("accent", "20")).Success);

        var after = AllNotes(ModelOf(screen)).Select(note => note.Velocity).ToList();
        Assert.Equal(velocitiesBefore.Select((velocity, index) => accentedNotes.Contains(index) ? Math.Min(127, velocity + 20) : velocity), after);
    }

    [Fact]
    public void Groove_IsMidiOnly_AGuitarProSaveRoundsItAndWarnsOnce_AndRedoRepeatsTheApply()
    {
        using var folder = new TempFolder("groovegp");
        var screen = Open(Eighths);
        Assert.True(Run(screen, "groove-and-swing", ("swingAmount", "60"), ("accent", "10")).Success);

        Assert.Equal("", SaveAs(screen.Score, Path.Combine(folder.Path, "groove.gp"), out string warning));

        Assert.Equal(1, warning.Split("rounded").Length - 1);
        Assert.NotEqual("", NotePerformances.RoundingWarning(screen.Score));
        EditTestHelper.AssertRedoRepeatsApply(TestSongs.FromAlphaTex(Eighths), new GrooveCommand(AllBeats(8), SwingUnit.Eighth, 60, 10, GrooveFeel.LaidBack));
    }

    private static List<SelectedItem> AllBeats(int count) => [.. Enumerable.Range(0, count).Select(beat => new SelectedItem(NoteCommandTests.Beat(0, beat), null))];

    // ----- Arpeggio swing (FR-J03) -----

    [Fact]
    public void ArpeggioSwing_DelaysTheSecondNoteOfEachPair_AndStartsAtZero()
    {
        var tool = EditorTools.Registry.ForAction(EditorAction.Arpeggio)!;
        var swingField = tool.Fields.Single(field => field.Key == "swingAmount");
        Assert.Equal("50", swingField.Default);
        Assert.Equal("", swingField.Problem("75"));
        Assert.NotEqual("", swingField.Problem("76"));
        Assert.NotEqual("", swingField.Problem("49"));

        var straight = Open(ChordHalf);
        straight.Selection.SelectBars(straight.Score, 0, 0, 0, 0);
        Assert.True(tool.Run(straight, ToolValues.Defaults(tool.Fields).With("subdivision", "1/8")).Success);
        Assert.All(OffsetsOf(straight), offset => Assert.Equal(0, offset));

        var swung = Open(ChordHalf);
        var before = EditTestHelper.SavedContent(swung.Score);
        swung.Selection.SelectBars(swung.Score, 0, 0, 0, 0);
        var result = tool.Run(swung, ToolValues.Defaults(tool.Fields).With("subdivision", "1/8").With("swingAmount", "66"));

        Assert.True(result.Success, result.Message);
        Assert.Equal([0, TripletSwingDelayOfEighths, 0, TripletSwingDelayOfEighths, 0, 0], OffsetsOf(swung));
        Assert.Equal(1, swung.History.UndoSteps);
        Assert.True(swung.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(swung.Score));
    }

    [Fact]
    public void ArpeggioSwing_MoreThan75Percent_IsRefused()
    {
        var score = TestSongs.FromAlphaTex(ChordHalf);
        var command = new ArpeggioCommand([new SelectedItem(NoteCommandTests.Beat(0, 0), null)], ArpeggioPattern.Up, ArpeggioSubdivision.Eighth, [], 0, null, 76);

        var result = command.Apply(score);

        Assert.False(result.Success);
        Assert.Contains("75", result.Message, StringComparison.Ordinal);
    }

    // ----- Grace notes shown (FR-H19) -----

    [Fact]
    public void GraceNote_IsReadAsAShortNoteJustBeforeItsMainNote()
    {
        var screen = Open(GraceBeforeSecondBeat);

        var notes = AllNotes(ModelOf(screen));

        var grace = Assert.Single(notes, note => note.IsGrace);
        var main = Assert.Single(notes, note => note.Start == Quarter && !note.IsGrace);
        Assert.Equal(Quarter - GraceTicks, grace.Start);
        Assert.Equal(GraceTicks, grace.SoundTicks);
        Assert.Equal(Quarter, grace.WrittenStart);
        Assert.True(grace.Start + grace.SoundTicks <= main.Start);
    }

    [Fact]
    public void GraceNote_IsPaintedAsASlimmerBar_AndIsNotHitSoItCannotBeDragged()
    {
        var model = ModelOf(Open(GraceBeforeSecondBeat));
        var view = new RollViewport { Width = 848, Height = 424 };
        view.FitTo(AllNotes(model), model.Time);
        var grace = AllNotes(model).Single(note => note.IsGrace);
        var main = AllNotes(model).Single(note => !note.IsGrace && note.Start == Quarter);
        var input = new RollPaintInput(model, view, RollColours.Light, new HashSet<SelectedItem>(), 0, RollRulerMarks.None, false, null);

        using var bitmap = RollPainter.Render(input);

        int graceX = (int)(view.XOf(grace.Start) + (grace.SoundTicks * view.PixelsPerTick * 0.8));
        int graceMiddle = (int)(view.YOf(grace.Pitch) + (view.RowHeight / 2));
        int graceEdge = (int)(view.YOf(grace.Pitch) + 1);
        Assert.True(Distance(bitmap.GetPixel(graceX, graceMiddle), RollColours.Light.Sheet) > 40, "The middle of the grace note is a bar.");
        Assert.True(Distance(bitmap.GetPixel(graceX, graceEdge), RollColours.Light.Sheet) < 40, "A grace note is slimmer than a full note.");
        int mainX = (int)(view.XOf(main.Start) + (main.SoundTicks * view.PixelsPerTick * 0.8));
        Assert.True(Distance(bitmap.GetPixel(mainX, (int)(view.YOf(main.Pitch) + 1)), RollColours.Light.Sheet) > 40, "A full note reaches the edge of its row.");

        var hit = RollHitTest.At(model, view, graceX, graceMiddle);
        Assert.Null(hit.Note);
    }

    private static double Distance(SKColor first, SKColor second) =>
        Math.Sqrt(Math.Pow(first.Red - second.Red, 2) + Math.Pow(first.Green - second.Green, 2) + Math.Pow(first.Blue - second.Blue, 2));

    // ----- Add grace note (FR-Q20) -----

    [Fact]
    public void AddGraceNote_PutsAGraceBeatWithANoteASemitoneBelowBeforeTheSelectedNote_AsOneUndoStep()
    {
        var screen = Open(NoteOnBeatTwo);
        var before = EditTestHelper.SavedContent(screen.Score);
        SelectFirstBeatNote(screen, 1);

        var result = Run(screen, "add-grace-note");

        Assert.True(result.Success, result.Message);
        var beats = Beats(screen);
        Assert.Equal(5, beats.Count);
        Assert.Equal(GraceType.BeforeBeat, beats[1].GraceType);
        Assert.Equal((2, 2), ((int)beats[1].Notes[0].String, (int)beats[1].Notes[0].Fret));
        Assert.Equal(0, beats[1].DisplayDuration);
        var notes = AllNotes(ModelOf(screen));
        var grace = Assert.Single(notes, note => note.IsGrace);
        var main = Assert.Single(notes, note => !note.IsGrace);
        Assert.Equal(main.Pitch - 1, grace.Pitch);
        Assert.Equal((Quarter - GraceTicks, GraceTicks), (grace.Start, grace.SoundTicks));
        Assert.Equal(Quarter, main.Start);
        Assert.Equal(grace.Item, Assert.Single(screen.Selection.Items));
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(4, Beats(screen).Count);
    }

    [Fact]
    public void AddGraceNote_IsWrittenAsAGuitarProGraceBeat_ThatSurvivesASaveAndReopen()
    {
        var screen = Open(NoteOnBeatTwo);
        SelectFirstBeatNote(screen, 1);
        Assert.True(Run(screen, "add-grace-note").Success);

        var reopened = TestSongs.RoundTrip(screen.Score);

        var beats = reopened.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Contains(beats, beat => beat.GraceType != GraceType.None && beat.Notes.Count == 1);
        Assert.Equal(4, beats.Count(beat => beat.GraceType == GraceType.None));
    }

    [Fact]
    public void AddGraceNote_OnAnOpenString_ChoosesAnotherStringForTheSemitoneBelow()
    {
        var screen = Open(OpenAStringOnBeatTwo);
        SelectFirstBeatNote(screen, 1);

        var result = Run(screen, "add-grace-note");

        Assert.True(result.Success, result.Message);
        var grace = AllNotes(ModelOf(screen)).Single(note => note.IsGrace);
        Assert.Equal(44, grace.Pitch);
        Assert.NotEqual(5, grace.StringNumber);
    }

    [Fact]
    public void AddGraceNote_WithNoPitchBelow_IsRefusedAndNothingChanges()
    {
        var screen = Open(OpenLowEOnBeatTwo);
        var before = EditTestHelper.SavedContent(screen.Score);
        SelectFirstBeatNote(screen, 1);

        var result = Run(screen, "add-grace-note");

        Assert.False(result.Success);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void AddGraceNote_AChordGetsOneGraceBeatWithANotePerNoteThatHasASemitoneBelow_AndRedoRepeatsTheApply()
    {
        var screen = Open(ChordHalf);
        screen.Selection.SelectBeat(Beats(screen)[0]);

        var result = Run(screen, "add-grace-note");

        Assert.True(result.Success, result.Message);
        Assert.Equal(2, Beats(screen)[0].Notes.Count);
        Assert.Equal(GraceType.OnBeat, Beats(screen)[0].GraceType);
        Assert.Equal(3, Beats(screen)[1].Notes.Count);
        Assert.Equal(2, screen.Selection.Items.Count);
        Assert.Contains("Left 1 note", result.Message, StringComparison.Ordinal);
        EditTestHelper.AssertRedoRepeatsApply(TestSongs.FromAlphaTex(ChordHalf), new GraceNoteCommand([new SelectedItem(NoteCommandTests.Beat(0, 0), null)]));
    }

    [Fact]
    public void AddGraceNote_ATiedNoteGetsItBeforeTheFirstNoteOfItsTie()
    {
        var screen = Open(TiedPair);
        SelectFirstBeatNote(screen);
        Assert.True(Run(screen, "tie-to-next").Success);
        var chain = ModelOf(screen).NotesInBar(0).Single(note => note.IsTiedChain);
        screen.Selection.Clear();
        screen.Selection.Combine(screen.Score, [chain.Item], SelectionCombine.Add);

        var result = Run(screen, "add-grace-note");

        Assert.True(result.Success, result.Message);
        Assert.Equal(GraceType.OnBeat, Beats(screen)[0].GraceType);
        Assert.True(Beats(screen)[2].Notes[0].IsTieDestination);
    }

    [Fact]
    public void AddGraceNote_OnADrumTrack_IsRefused_AndWithNothingSelectedSaysSelectNotesFirst()
    {
        var drums = Open(Drums);
        drums.Selection.SelectNote(Beats(drums)[0].Notes[0]);
        Assert.False(Run(drums, "add-grace-note").Success);
        Assert.Equal(0, drums.History.UndoSteps);

        var empty = Open(NoteOnBeatTwo);
        var result = Run(empty, "add-grace-note");
        Assert.False(result.Success);
        Assert.Equal("Select notes first.", result.Message);
    }

    // ----- The tools in the lists -----

    [Theory]
    [InlineData("chop-notes", "Roll rhythm", EditorAction.ChopNotes)]
    [InlineData("groove-and-swing", "Roll rhythm", EditorAction.GrooveAndSwing)]
    [InlineData("add-grace-note", "Pitch", EditorAction.AddGraceNote)]
    public void Tools_AreRegisteredInTheirGroupWithOneAction(string id, string group, EditorAction action)
    {
        var tool = EditorTools.Registry.ForId(id)!;

        Assert.Equal(group, tool.Group);
        Assert.Same(tool, EditorTools.Registry.ForAction(action));
        Assert.Equal(EditorKeyScope.Roll, tool.Key.Scope);
    }

    private const string ChordWhole = Header + "\\track \"A\" :1 (0.6 2.5 2.4) |";

    private static int[] ArpeggioOffsets(EditorScreen screen) => [.. ScoreFacts.AllNotes(screen.Score).Select(note => NotePerformances.Get(note)?.OffsetTicks ?? 0)];

    private static void SwingFirstBar(EditorScreen screen, int amount)
    {
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        screen.Apply(new SwingCommand(screen.Selection.Items, SwingUnit.Eighth, amount));
    }

    [Fact]
    public void ArpeggioSwing_IsKeptAsSwing_SoAGuitarProSaveHasTheFeel_AndApplySwingReplacesIt()
    {
        using var folder = new TempFolder("arpeggioswing");
        var screen = Open(ChordWhole);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        Assert.True(Run(screen, "arpeggio", ("subdivision", "1/8"), ("swingAmount", "66")).Success);
        int[] swung = ArpeggioOffsets(screen);
        Assert.Equal([0, 153, 0, 153, 0, 153, 0, 153], swung);

        string path = Path.Combine(folder.Path, "arpeggio.gp");
        Assert.Equal("", SaveAs(screen.Score, path, out _));
        Assert.Equal(AlphaTab.Model.TripletFeel.Triplet8th, ScoreReader.LoadFile(path).MasterBars[0].TripletFeel);

        SwingFirstBar(screen, 66);
        Assert.Equal(swung, ArpeggioOffsets(screen));
        SwingFirstBar(screen, 50);
        Assert.Equal(new int[8], ArpeggioOffsets(screen));
    }

    [Fact]
    public void ArpeggioSwing_CountsThePairsFromTheBar_NotFromTheChord()
    {
        var screen = Open(Header + "\\track \"A\" :8 r (0.6 2.5 2.4).4{d} r.2 |");
        var before = EditTestHelper.SavedContent(screen.Score);
        screen.Selection.SelectNote(Beats(screen)[1].Notes[0]);

        Assert.True(Run(screen, "arpeggio", ("subdivision", "1/8"), ("swingAmount", "66")).Success);

        Assert.Equal([153, 0, 153], ArpeggioOffsets(screen));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    // ----- Groove and swing over every voice and staff -----

    private const string TwoVoices = Header + "\\track \"G\" :8 0.6 2.6 3.6 5.6 0.6 2.6 3.6 5.6 | r.1 | \\voice :8 5.2 6.2 5.2 6.2 5.2 6.2 5.2 6.2 | r.1 |";
    private const string PianoStaves = Header + "\\track \"P\" \\instrument piano \\staff {score} \\tuning piano :8 c4 d4 e4 f4 c4 d4 e4 f4 | \\staff {score} \\tuning piano :8 c2 d2 e2 f2 c2 d2 e2 f2 |";

    private static int[] OffsetsIn(EditorScreen screen, int staff, int voice) =>
        [.. RollKeyEdits.EditedNotes(RollModel.Build(screen.Score, 0, staff, voice)).OrderBy(note => note.Start).Select(note => (int)(note.Start - note.WrittenStart))];

    [Theory]
    [InlineData(TwoVoices, 0, 1)]
    [InlineData(PianoStaves, 1, 0)]
    public void Groove_WithNothingSelected_SwingsEveryVoiceAndStaff_AsOneUndoStep(string song, int otherStaff, int otherVoice)
    {
        var screen = Open(song);
        var before = EditTestHelper.SavedContent(screen.Score);
        var tool = EditorTools.Registry.ForId("groove-and-swing")!;
        var values = ToolValues.Defaults(tool.Fields).With("swingAmount", "66");

        Assert.StartsWith("16 notes of the whole track", RollRhythmTools.PreviewGroove(screen, values));
        var result = tool.Run(screen, values);

        Assert.True(result.Success, result.Message);
        int delay = TripletSwingDelayOfEighths;
        int[] swung = [0, delay, 0, delay, 0, delay, 0, delay];
        Assert.Equal(swung, OffsetsIn(screen, 0, 0));
        Assert.Equal(swung, OffsetsIn(screen, otherStaff, otherVoice));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void Groove_WithOneNoteOfVoiceTwoSelected_ChangesOnlyThatNote()
    {
        var screen = Open(TwoVoices);
        screen.Selection.SelectNote(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[1].Beats[1].Notes[0]);

        var result = Run(screen, "groove-and-swing", ("swingAmount", "66"));

        Assert.True(result.Success, result.Message);
        Assert.Equal([0, 0, 0, 0, 0, 0, 0, 0], OffsetsIn(screen, 0, 0));
        Assert.Equal([0, TripletSwingDelayOfEighths, 0, 0, 0, 0, 0, 0], OffsetsIn(screen, 0, 1));
    }

    [Fact]
    public void Groove_WithOnlyAGraceNoteSelected_SaysToSelectTheMainNotes()
    {
        const string sentence = "Select the main notes: a grace note follows its main note.";
        var screen = Open(GraceBeforeSecondBeat);
        SelectFirstBeatNote(screen, beatIndex: 1);
        var tool = EditorTools.Registry.ForId("groove-and-swing")!;
        var values = ToolValues.Defaults(tool.Fields).With("swingAmount", "66");

        Assert.Equal(sentence, RollRhythmTools.PreviewGroove(screen, values));
        var result = tool.Run(screen, values);

        Assert.Equal((false, sentence), (result.Success, result.Message));
        Assert.Equal(0, screen.History.UndoSteps);
    }
}
