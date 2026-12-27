using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Loading;
using SkiaSharp;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>
/// The roll's drum, keyboard and several-track capabilities (SS-PR-S2-15): Fill drum row (FR-R08), flams (FR-R10), drum rolls (FR-R11),
/// Copy to track (FR-S09), the sustain pedal shown and edited (FR-S01, S02), the two hands (FR-S03), the track list (FR-S07), Move notes to another
/// track (FR-S08) and written pitch (FR-S11). Song changes are checked with exact undo; view-only state without it.
/// </summary>
public class PianoRollTracksTests
{
    private const int Quarter = 960;
    private const int BarTicks = 4 * Quarter;
    private const int Kick = 36;
    private const int Snare = 38;
    private const int MiddleC = 60;
    private const int LowE = 40;
    private const double Close = 40;

    private const string Header = "\\title \"T\" . ";
    private const string EmptyDrums = Header + "\\track \"Drums\" \\instrument percussion :4 r r r r | r r r r |";
    private const string OneBarEmptyDrums = Header + "\\track \"Drums\" \\instrument percussion :4 r r r r |";
    private const string SnareOnTwo = Header + "\\track \"Drums\" \\instrument percussion :4 r 38 r r |";
    private const string SnareOnOne = Header + "\\track \"Drums\" \\instrument percussion :4 38 r r r |";
    private const string KickOnOne = Header + "\\track \"Drums\" \\instrument percussion :4 36 r r r |";
    private const string QuarterSnare = Header + "\\track \"Drums\" \\instrument percussion :4 38 r r r |";
    private const string SixteenthSnare = Header + "\\track \"Drums\" \\instrument percussion :16 38 r r r r r r r r r r r r r r r |";
    private const string Guitar = Header + "\\track \"Guitar\" :4 0.6 2.6 3.6 0.6 | r r r r |";
    private const string Keys = Header + "\\track \"Keys\" \\instrument 0 :4 c4 d4 e4 f4 | c4 d4 e4 f4 |";
    private const string TwoGuitars = Header + "\\track \"A\" :4 0.6 2.6 3.6 0.6 | r r r r | \\track \"B\" :4 r r r r | r r r r |";
    private const string GuitarAndDrums = Header + "\\track \"A\" :4 0.6 2.6 3.6 0.6 | r r r r | \\track \"D\" \\instrument percussion :4 36 38 r r | r r r r |";
    private const string HandsKeys = Header + "\\track \"Keys\" \\instrument 0 :4 c3 c4 r r |";
    private const string ThreeTracks = Header + "\\track \"A\" :4 0.6 r r r | \\track \"B\" :4 r r r r | \\track \"C\" :4 r r r r |";

    private static readonly RollColours Colours = RollColours.Light;

    private static EditorScreen Open(string alphaTex, string? gridName = "1/8") =>
        new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], [])) { RollGridChoice = RollChoices.GridStepNamed(gridName) };

    private static EditResult Run(EditorScreen screen, string toolId, params (string Key, string Text)[] settings)
    {
        var tool = EditorTools.Registry.ForId(toolId)!;
        var values = settings.Aggregate(ToolValues.Defaults(tool.Fields), (current, setting) => current.With(setting.Key, setting.Text));
        return tool.Run(screen, values);
    }

    private static RollModel ModelOf(EditorScreen screen, int track = 0) => RollModel.Build(screen.Score, track, 0);

    // Voice 2 of track A has a note; track B has a voice 2 with rests only, track C none.
    private const string SecondVoices =
        Header + "\\track \"A\" :4 0.6 r r r | r.1 | \\voice :4 3.5 r r r | r.1 | \\track \"B\" :4 0.4 r r r | r.1 | \\voice r.1 | r.1 | \\track \"C\" :4 r r r r | r.1 |";

    private static List<double> FretsOf(EditorScreen screen, int track, int voice) =>
        [.. screen.Score.Tracks[track].Staves[0].Bars[0].Voices[voice].Beats.SelectMany(beat => beat.Notes).Select(note => note.RealValue)];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NotesOfVoiceTwo_MovedOrCopiedToAnotherTrack_KeepTheirVoice(bool isCopy)
    {
        var screen = Open(SecondVoices);
        var saved = Content(screen);
        screen.Selection.SelectNote(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[1].Beats[0].Notes[0]);
        var model = RollModel.Build(screen.Score, 0, 0, 1);
        var sounding = FretsOf(screen, 0, 1);
        var firstVoiceThere = FretsOf(screen, 1, 0);

        IEditCommand command = isCopy
            ? RollOperations.CopyToTracks(screen.Score, model, screen.Selection.Items, [1]).Command!
            : RollOperations.MoveToTrack(screen.Score, model, screen.Selection.Items, 1).Command!;
        var result = screen.Apply(command);

        Assert.True(result.Success, result.Message);
        Assert.Equal(sounding, FretsOf(screen, 1, 1));
        Assert.Equal(firstVoiceThere, FretsOf(screen, 1, 0));
        screen.Undo();
        Assert.Equal(saved, Content(screen));
    }

    [Fact]
    public void NotesOfVoiceTwo_ToATrackWithoutThatVoice_GetTheVoice()
    {
        var screen = Open(SecondVoices);
        var saved = Content(screen);
        screen.Selection.SelectNote(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[1].Beats[0].Notes[0]);
        var model = RollModel.Build(screen.Score, 0, 0, 1);
        var sounding = FretsOf(screen, 0, 1);
        var firstVoiceThere = FretsOf(screen, 2, 0);

        var result = screen.Apply(RollOperations.MoveToTrack(screen.Score, model, screen.Selection.Items, 2).Command!);

        Assert.True(result.Success, result.Message);
        Assert.Equal(sounding, FretsOf(screen, 2, 1));
        Assert.Equal(firstVoiceThere, FretsOf(screen, 2, 0));
        Assert.True(screen.Score.Tracks[2].Staves[0].Bars[1].Voices[1].IsEmpty);
        screen.Undo();
        Assert.Equal(saved, Content(screen));
    }

    private static List<RollNote> AllNotes(RollModel model) =>
        [.. Enumerable.Range(0, model.Time.BarCount).SelectMany(model.NotesInBar).OrderBy(note => note.Start).ThenBy(note => note.Pitch)];

    private static List<long> HitTicks(EditorScreen screen, int sound) =>
        [.. AllNotes(ModelOf(screen)).Where(note => note.Pitch == sound && !note.IsGrace).Select(note => note.Start)];

    private static List<Beat> Beats(EditorScreen screen, int track = 0, int bar = 0) => screen.Score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats.ToList();

    private static void SelectBeatNote(EditorScreen screen, int beatIndex, int track = 0, int bar = 0) =>
        screen.Selection.SelectNote(Beats(screen, track, bar)[beatIndex].Notes[0]);

    private static void SelectBeatNotes(EditorScreen screen, params int[] beatIndexes) =>
        screen.Selection.SelectNotes(beatIndexes.Select(index => Beats(screen)[index].Notes[0]));

    private static Dictionary<string, string> Content(EditorScreen screen) => EditTestHelper.SavedContent(screen.Score);

    private static Beat DrumBeat(Score score, int beatIndex, int bar = 0) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beatIndex];

    /// <summary>A roll host that has a time selection and counts the written-pitch switch; the other commands do nothing.</summary>
    private sealed class FakeRoll(RollTimeRange? range) : IRollViewHost
    {
        public int WrittenPitchSwitches { get; private set; }

        public RollTimeRange? TimeSelection => range;

        public EditResult LoopTimeSelection() => EditResult.Done([]);

        public EditResult ClearLoop() => EditResult.Done([]);

        public EditResult StopAllSound() => EditResult.Done([]);

        public EditResult ToggleHideEmptyDrumRows() => EditResult.Done([]);

        public EditResult ShowKeyGuesses() => EditResult.Done([]);

        public EditResult ShowOutOfScaleList() => EditResult.Done([]);

        public EditResult ToggleFoldToScale() => EditResult.Done([]);

        public EditResult ToggleWrittenPitchRows()
        {
            WrittenPitchSwitches++;
            return EditResult.Done([]);
        }
    }

    // ----- Fill drum row (FR-R08) -----

    [Fact]
    public void FillDrumRow_EveryTwoEighths_PutsAHitOnEveryBeat_AsOneUndoStep_AndTheNewHitsAreTheSelection()
    {
        var screen = Open(EmptyDrums);
        var before = Content(screen);

        var result = Run(screen, "fill-drum-row", ("drum", "Kick"), ("every", "2"));

        Assert.True(result.Success, result.Message);
        Assert.Equal([0, 960, 1920, 2880, 3840, 4800, 5760, 6720], HitTicks(screen, Kick));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal(8, screen.Selection.Items.Count);

        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Content(screen));
    }

    [Fact]
    public void FillDrumRow_OfOneStep_SaysEveryGridStep_InThePreviewAndTheRefusal()
    {
        var screen = Open(KickOnOne, "1/4");
        var tool = EditorTools.Registry.ForId("fill-drum-row")!;
        var values = ToolValues.Defaults(tool.Fields).With("drum", "Kick").With("every", "1");

        Assert.Equal("A kick hit on every grid step in the whole song.", tool.Preview!(screen, values));
        Assert.True(Run(screen, "fill-drum-row", ("drum", "Kick"), ("every", "1")).Success);
        var again = Run(screen, "fill-drum-row", ("drum", "Kick"), ("every", "1"));

        Assert.Equal("Nothing to fill. Every grid step in the song already has a kick.", again.Message);
    }

    [Fact]
    public void FillDrumRow_StartsOnEveryTwoSteps_IsOnTheRollMenu_AndHasNoKey()
    {
        var tool = EditorTools.Registry.ForId("fill-drum-row")!;

        Assert.Equal("2", tool.Fields.Single(field => field.Key == "every").Default);
        Assert.Equal(TrackTools.Group, tool.Group);
        Assert.Equal(EditorKeyScope.Roll, tool.Key.Scope);
        Assert.StartsWith(EditorKeys.NoKey, tool.Key.Keys, StringComparison.Ordinal);
    }

    [Fact]
    public void FillDrumRow_WithNoDrumChosen_FillsTheRowOfTheSelectedHit()
    {
        var screen = Open(SnareOnTwo);
        SelectBeatNote(screen, 1);

        var result = Run(screen, "fill-drum-row", ("every", "4"));

        Assert.True(result.Success, result.Message);
        Assert.Equal([0, 960, 1920], HitTicks(screen, Snare));
    }

    [Fact]
    public void FillDrumRow_WithNothingSelectedAndNoDrumChosen_AsksForAHit()
    {
        var screen = Open(OneBarEmptyDrums);

        var result = Run(screen, "fill-drum-row");

        Assert.False(result.Success);
        Assert.Contains("Select a hit", result.Message, StringComparison.Ordinal);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void FillDrumRow_LeavesTheHitsThatAreThere_AndASecondRunHasNothingToDo()
    {
        var screen = Open(KickOnOne, "1/4");

        var first = Run(screen, "fill-drum-row", ("drum", "Kick"), ("every", "1"));
        var second = Run(screen, "fill-drum-row", ("drum", "Kick"), ("every", "1"));

        Assert.True(first.Success, first.Message);
        Assert.Equal([0, 960, 1920, 2880], HitTicks(screen, Kick));
        Assert.False(second.Success);
        Assert.Contains("Nothing to fill", second.Message, StringComparison.Ordinal);
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void FillDrumRow_InTheTimeSelection_FillsOnlyThere()
    {
        var screen = Open(OneBarEmptyDrums, "1/4");
        screen.RollView = new FakeRoll(new RollTimeRange(Quarter, 3 * Quarter));

        var result = Run(screen, "fill-drum-row", ("drum", "Snare"), ("every", "1"));

        Assert.True(result.Success, result.Message);
        Assert.Equal([960, 1920], HitTicks(screen, Snare));
    }

    [Fact]
    public void FillDrumRow_CountsStepsFromTheStartOfEachBar_SoTheHitsStayOnTheBeat()
    {
        var screen = Open(EmptyDrums, "1/8");

        Assert.True(Run(screen, "fill-drum-row", ("drum", "Kick"), ("every", "3")).Success);

        Assert.Equal([0, 1440, 2880, 3840, 5280, 6720], HitTicks(screen, Kick));
    }

    [Fact]
    public void FillDrumRow_OnAPitchedTrack_IsRefusedInPlainWords()
    {
        var screen = Open(Guitar);

        var result = Run(screen, "fill-drum-row", ("drum", "Kick"));

        Assert.False(result.Success);
        Assert.Contains("drum track", result.Message, StringComparison.Ordinal);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void FillDrumRow_EveryOutsideOneTo64_IsAFieldProblem()
    {
        var every = EditorTools.Registry.ForId("fill-drum-row")!.Fields.Single(field => field.Key == "every");

        Assert.Equal("", every.Problem("64"));
        Assert.NotEqual("", every.Problem("0"));
        Assert.NotEqual("", every.Problem("65"));
    }

    // ----- Flams (FR-R10) -----

    [Fact]
    public void Flam_PutsAGraceHitOfTheSameDrumBeforeTheHit_AsOneUndoStep_AndTheGraceHitIsTheSelection()
    {
        var screen = Open(SnareOnTwo);
        var before = Content(screen);
        SelectBeatNote(screen, 1);

        var result = Run(screen, "flam");

        Assert.True(result.Success, result.Message);
        Assert.Equal(5, Beats(screen).Count);
        Assert.Equal(GraceType.BeforeBeat, Beats(screen)[1].GraceType);
        var notes = AllNotes(ModelOf(screen));
        Assert.Single(notes, note => note.IsGrace && note.Pitch == Snare);
        Assert.Single(notes, note => !note.IsGrace && note.Pitch == Snare && note.Start == Quarter);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Single(screen.Selection.Items);

        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Content(screen));
    }

    [Fact]
    public void Flam_OnTheFirstHitOfABar_IsAGraceOnTheBeat_SoTheBarKeepsItsLength()
    {
        var screen = Open(SnareOnOne);
        SelectBeatNote(screen, 0);

        var result = Run(screen, "flam");

        Assert.True(result.Success, result.Message);
        Assert.Equal(GraceType.OnBeat, Beats(screen)[0].GraceType);
        Assert.Equal(BarTicks, ModelOf(screen).Time.SongEnd);
    }

    [Fact]
    public void Flam_RunAgainOnTheHit_TakesTheFlamAway_AndUndoPutsItBack()
    {
        var screen = Open(SnareOnTwo);
        SelectBeatNote(screen, 1);
        Assert.True(Run(screen, "flam").Success);
        var withFlam = Content(screen);
        screen.Selection.SelectNote(Beats(screen)[2].Notes[0]);

        var result = Run(screen, "flam");

        Assert.True(result.Success, result.Message);
        Assert.Equal(4, Beats(screen).Count);
        Assert.DoesNotContain(AllNotes(ModelOf(screen)), note => note.IsGrace);
        Assert.Equal(2, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal(withFlam, Content(screen));
        Assert.Equal(5, Beats(screen).Count);
    }

    [Fact]
    public void Flam_RunOnTheSelectedGraceHit_TakesItAway()
    {
        var screen = Open(SnareOnTwo);
        SelectBeatNote(screen, 1);
        Assert.True(Run(screen, "flam").Success);

        var result = Run(screen, "flam");

        Assert.True(result.Success, result.Message);
        Assert.Equal(4, Beats(screen).Count);
    }

    [Fact]
    public void Flam_IsStoredInTheGuitarProFile()
    {
        var screen = Open(SnareOnTwo);
        SelectBeatNote(screen, 1);
        Assert.True(Run(screen, "flam").Success);

        var reopened = TestSongs.RoundTrip(screen.Score);

        var beats = reopened.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal(5, beats.Count);
        Assert.NotEqual(GraceType.None, beats[1].GraceType);
    }

    [Fact]
    public void Flam_OnAPitchedTrack_IsSkippedAndNamed()
    {
        var screen = Open(Guitar);
        SelectBeatNote(screen, 0);

        var result = Run(screen, "flam");

        Assert.False(result.Success);
        Assert.Contains("drum", result.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void Flam_WithNothingSelected_SaysSelectNotesFirst()
    {
        var screen = Open(SnareOnTwo);

        var result = Run(screen, "flam");

        Assert.False(result.Success);
        Assert.Equal("Select notes first.", result.Message);
    }

    [Fact]
    public void Flam_GraceHitIsDrawnSmallerThanTheMainHit()
    {
        var screen = Open(SnareOnTwo);
        SelectBeatNote(screen, 1);
        Assert.True(Run(screen, "flam").Success);
        var model = ModelOf(screen);
        var view = new RollViewport { Width = 848, Height = 424 };
        view.FitTo(AllNotes(model), model.Time);
        var rows = RollDrumRows.Build(screen.Score.Tracks[0].Staves[0], model);
        view.DrumRows = rows;

        using var bitmap = RollPainter.Render(new RollPaintInput(model, view, Colours, new HashSet<SelectedItem>(), 0, RollRulerMarks.None, IsDrumStaff: true));

        var grace = AllNotes(model).Single(note => note.IsGrace);
        var main = AllNotes(model).Single(note => !note.IsGrace);
        double graceReach = InkWidth(bitmap, view, grace);
        double mainReach = InkWidth(bitmap, view, main);
        Assert.True(graceReach > 0);
        Assert.True(graceReach < mainReach, $"Grace {graceReach}, main {mainReach}.");
    }

    /// <summary>How many pixels of the hit's own column, within 45 pixels above and below its row's middle, are bluish: the hit's fill and border (the grid lines are grey).</summary>
    private static int InkWidth(SKBitmap bitmap, RollViewport view, RollNote hit)
    {
        int centerX = (int)view.XOf(hit.Start);
        int middleY = (int)(view.YOf(hit.Pitch) + (view.RowHeight / 2));
        return Enumerable.Range(middleY - 45, 91).Count(y => bitmap.GetPixel(centerX, y) is { } pixel && pixel.Blue > pixel.Red + 30);
    }

    // ----- Drum rolls (FR-R11) -----

    [Fact]
    public void DrumRoll_GivesTheHitATremoloMark_AsOneUndoStep_AndTheRollIsRead()
    {
        var screen = Open(QuarterSnare);
        var before = Content(screen);
        SelectBeatNote(screen, 0);

        var result = Run(screen, "drum-roll");

        Assert.True(result.Success, result.Message);
        Assert.Equal(2, (int)DrumBeat(screen.Score, 0).TremoloPicking!.Marks);
        Assert.Equal(2, AllNotes(ModelOf(screen)).Single().RollStrokes);
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Content(screen));
        Assert.Equal(0, AllNotes(ModelOf(screen)).Single().RollStrokes);
    }

    [Fact]
    public void DrumRoll_RunAgainOnTheSameHit_TakesTheRollAway()
    {
        var screen = Open(QuarterSnare);
        SelectBeatNote(screen, 0);
        Assert.True(Run(screen, "drum-roll").Success);
        var withRoll = Content(screen);

        var result = Run(screen, "drum-roll");

        Assert.True(result.Success, result.Message);
        Assert.Null(DrumBeat(screen.Score, 0).TremoloPicking);
        Assert.Equal(2, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal(withRoll, Content(screen));
    }

    [Fact]
    public void DrumRoll_SpeedChoiceSetsTheStrokes_AndIsInTheTimingGroup()
    {
        var screen = Open(QuarterSnare);
        SelectBeatNote(screen, 0);

        Assert.True(Run(screen, "drum-roll", ("speed", "1/32")).Success);

        Assert.Equal(3, (int)DrumBeat(screen.Score, 0).TremoloPicking!.Marks);
        Assert.Equal(TrackTools.Group, EditorTools.Registry.ForId("drum-roll")!.Group);
    }

    [Fact]
    public void DrumRoll_OnAHitAsShortAsTheSpeed_IsSkippedAndNamed()
    {
        var screen = Open(SixteenthSnare);
        SelectBeatNote(screen, 0);

        var result = Run(screen, "drum-roll", ("speed", "1/16"));

        Assert.False(result.Success);
        Assert.Contains("length does not fit", result.Message, StringComparison.Ordinal);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void DrumRoll_OnAPitchedTrack_IsSkippedAndNamed()
    {
        var screen = Open(Guitar);
        SelectBeatNote(screen, 0);

        var result = Run(screen, "drum-roll");

        Assert.False(result.Success);
        Assert.Contains("not on a drum track", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DrumRoll_IsStoredInTheGuitarProFile()
    {
        var screen = Open(QuarterSnare);
        SelectBeatNote(screen, 0);
        Assert.True(Run(screen, "drum-roll").Success);

        var reopened = TestSongs.RoundTrip(screen.Score);

        Assert.Equal(2, (int)DrumBeat(reopened, 0).TremoloPicking!.Marks);
    }

    [Fact]
    public void DrumRoll_IsDrawnAsStrokesAboveTheHit()
    {
        var screen = Open(QuarterSnare);
        SelectBeatNote(screen, 0);
        Assert.True(Run(screen, "drum-roll", ("speed", "1/32")).Success);
        var model = ModelOf(screen);
        var plainScreen = Open(QuarterSnare);
        var plainModel = ModelOf(plainScreen);

        int withRoll = InkAboveHit(model, screen);
        int without = InkAboveHit(plainModel, plainScreen);

        Assert.True(withRoll > without, $"With the roll {withRoll}, without {without}.");
    }

    private static int InkAboveHit(RollModel model, EditorScreen screen)
    {
        var view = new RollViewport { Width = 848, Height = 424 };
        view.FitTo(AllNotes(model), model.Time);
        view.DrumRows = RollDrumRows.Build(screen.Score.Tracks[0].Staves[0], model);
        using var bitmap = RollPainter.Render(new RollPaintInput(model, view, Colours, new HashSet<SelectedItem>(), 0, RollRulerMarks.None, IsDrumStaff: true));
        var hit = AllNotes(model).Single();
        int centerX = (int)view.XOf(hit.Start);
        int top = (int)view.YOf(hit.Pitch);
        int inkPixels = 0;
        for (int y = top - 14; y < top + 2; y++)
        {
            for (int x = centerX - 6; x <= centerX + 6; x++)
            {
                inkPixels += Distance(bitmap.GetPixel(x, y), Colours.Sheet) > Close ? 1 : 0;
            }
        }

        return inkPixels;
    }

    // ----- Sustain pedal (FR-S01, FR-S02) -----

    [Fact]
    public void SustainPedal_SetBeforeAnEarlierStretch_KeepsAllMarksInTimeOrder_AlsoAfterSaveAndOpen()
    {
        var screen = Open(Keys);
        screen.RollView = new FakeRoll(new RollTimeRange(3 * Quarter, 5 * Quarter));
        Assert.True(Run(screen, "set-sustain-pedal").Success);
        var before = Content(screen);
        screen.RollView = new FakeRoll(new RollTimeRange(0, Quarter));

        Assert.True(Run(screen, "set-sustain-pedal").Success);

        Assert.Equal([0.0, 0.25, 0.75], Pedals(screen).Select(mark => mark.RatioPosition));
        var reopened = ScoreCopier.LoadBytes(ScoreCopier.SnapshotBytes(screen.Score));
        Assert.Equal(3, reopened.Tracks[0].Staves[0].Bars[0].SustainPedals.Count);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Content(screen));
    }


    private static List<SustainPedalMarker> Pedals(EditorScreen screen, int bar = 0) => screen.Score.Tracks[0].Staves[0].Bars[bar].SustainPedals.ToList();

    private static List<RollPedalSpan> Spans(EditorScreen screen) => RollSustainPedals.SpansOf(screen.Score, 0, 0, RollTimeMap.From(screen.Score));

    [Fact]
    public void SustainPedal_SetOverSelectedNotes_PutsADownMarkAtTheFirstAndAnUpMarkAtTheEndOfTheLast_AsOneUndoStep()
    {
        var screen = Open(Keys);
        var before = Content(screen);
        SelectBeatNotes(screen, 0, 1);

        var result = Run(screen, "set-sustain-pedal");

        Assert.True(result.Success, result.Message);
        var marks = Pedals(screen);
        Assert.Equal([SustainPedalMarkerType.Down, SustainPedalMarkerType.Up], marks.Select(mark => mark.PedalType));
        Assert.Equal([0.0, 0.5], marks.Select(mark => mark.RatioPosition));
        var span = Assert.Single(Spans(screen));
        Assert.Equal((0, 2 * Quarter), (span.Start, span.End!.Value));
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Empty(Pedals(screen));
        Assert.Equal(before, Content(screen));
    }

    [Fact]
    public void SustainPedal_SetOverATimeSelection_UsesTheTimeSelection_AndAcrossABarLine()
    {
        var screen = Open(Keys);
        screen.RollView = new FakeRoll(new RollTimeRange(3000, 5000));

        var result = Run(screen, "set-sustain-pedal");

        Assert.True(result.Success, result.Message);
        var span = Assert.Single(Spans(screen));
        Assert.Equal((3000, 5000), (span.Start, span.End!.Value));
        Assert.Single(Pedals(screen, 0));
        Assert.Single(Pedals(screen, 1));
    }

    [Fact]
    public void SustainPedal_AStretchThatTouchesAPedalJoinsIt_SoNoMarksPileUp()
    {
        var screen = Open(Keys);
        SelectBeatNotes(screen, 0, 1);
        Assert.True(Run(screen, "set-sustain-pedal").Success);
        screen.Selection.SelectNotes([Beats(screen)[2].Notes[0], Beats(screen)[3].Notes[0]]);

        var result = Run(screen, "set-sustain-pedal");

        Assert.True(result.Success, result.Message);
        var span = Assert.Single(Spans(screen));
        Assert.Equal((0, BarTicks), (span.Start, span.End!.Value));
        Assert.Equal(2, Pedals(screen).Count);
    }

    [Fact]
    public void SustainPedal_SetAgainOverTheSameNotes_SaysTheyHaveItAlready()
    {
        var screen = Open(Keys);
        SelectBeatNotes(screen, 0, 1);
        Assert.True(Run(screen, "set-sustain-pedal").Success);

        var result = Run(screen, "set-sustain-pedal");

        Assert.False(result.Success);
        Assert.Contains("already", result.Message, StringComparison.Ordinal);
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void SustainPedal_RemoveTakesEveryOverlappingStretchAway_AndUndoPutsItBack()
    {
        var screen = Open(Keys);
        SelectBeatNotes(screen, 0, 1);
        Assert.True(Run(screen, "set-sustain-pedal").Success);
        var withPedal = Content(screen);
        SelectBeatNote(screen, 1);

        var result = Run(screen, "remove-sustain-pedal");

        Assert.True(result.Success, result.Message);
        Assert.Empty(Pedals(screen));
        Assert.Empty(Spans(screen));

        Assert.True(screen.Undo().Success);
        Assert.Equal(2, Pedals(screen).Count);
        Assert.Equal(withPedal, Content(screen));
    }

    [Fact]
    public void SustainPedal_RemoveWhereThereIsNone_IsRefused()
    {
        var screen = Open(Keys);
        SelectBeatNote(screen, 0);

        var result = Run(screen, "remove-sustain-pedal");

        Assert.False(result.Success);
        Assert.Contains("No sustain pedal", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void SustainPedal_OnAGuitarTrack_IsRefused_AndWithNothingChosenAsksForNotes()
    {
        var guitar = Open(Guitar);
        SelectBeatNote(guitar, 0);
        var keys = Open(Keys);

        var onGuitar = Run(guitar, "set-sustain-pedal");
        var nothing = Run(keys, "set-sustain-pedal");

        Assert.False(onGuitar.Success);
        Assert.Contains("keyboard", onGuitar.Message, StringComparison.Ordinal);
        Assert.False(nothing.Success);
        Assert.Contains("Select notes", nothing.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void SustainPedal_IsStoredInTheGuitarProFile()
    {
        var screen = Open(Keys);
        SelectBeatNotes(screen, 0, 1);
        Assert.True(Run(screen, "set-sustain-pedal").Success);

        var reopened = TestSongs.RoundTrip(screen.Score);

        var marks = reopened.Tracks[0].Staves[0].Bars[0].SustainPedals;
        Assert.Equal([SustainPedalMarkerType.Down, SustainPedalMarkerType.Up], marks.Select(mark => mark.PedalType));
    }

    [Fact]
    public void SustainPedal_IsDrawnAsABarUnderTheNotes_OfAKeyboardTrackOnly()
    {
        var screen = Open(Keys);
        SelectBeatNotes(screen, 0, 1);
        Assert.True(Run(screen, "set-sustain-pedal").Success);
        var model = ModelOf(screen);
        var view = new RollViewport { Width = 848, Height = 424 };
        view.FitTo(AllNotes(model), model.Time);
        var spans = Spans(screen);
        using var with = RollPainter.Render(new RollPaintInput(model, view, Colours, new HashSet<SelectedItem>(), 0, RollRulerMarks.None, Pedals: spans));
        using var without = RollPainter.Render(new RollPaintInput(model, view, Colours, new HashSet<SelectedItem>(), 0, RollRulerMarks.None));

        int x = (int)view.XOf(Quarter);
        int y = (int)(RollViewport.RulerHeight + view.GridHeight) - 4;

        Assert.True(Distance(with.GetPixel(x, y), Colours.Pedal) < Close, $"Pedal bar pixel {with.GetPixel(x, y)}.");
        Assert.True(Distance(without.GetPixel(x, y), Colours.Pedal) > Close, $"Pixel without the pedal {without.GetPixel(x, y)}.");
        Assert.Empty(RollSustainPedals.SpansOf(TestSongs.FromAlphaTex(Guitar), 0, 0, model.Time));
    }

    // ----- Two hands in two colours (FR-S03) -----

    [Fact]
    public void Hands_NotesBelowMiddleCAreTheLeftHand_OnKeyboardTracksOnly()
    {
        Assert.True(RollHands.IsLeftHand(MiddleC - 1));
        Assert.False(RollHands.IsLeftHand(MiddleC));
        var screen = Open(Keys);
        Assert.True(RollHands.IsKeyboard(screen.Score.Tracks[0]));
        Assert.False(RollHands.IsKeyboard(TestSongs.FromAlphaTex(Guitar).Tracks[0]));
        Assert.False(RollHands.IsKeyboard(TestSongs.FromAlphaTex(OneBarEmptyDrums).Tracks[0]));
    }

    [Fact]
    public void Hands_AreDrawnInTwoColours_WhenTheRollColoursThem_AndInOneWhenNot()
    {
        var model = RollModel.Build(TestSongs.FromAlphaTex(HandsKeys), 0, 0);
        var view = new RollViewport { Width = 848, Height = 424 };
        view.FitTo(AllNotes(model), model.Time);
        var left = AllNotes(model).Single(note => note.Pitch < MiddleC);
        var right = AllNotes(model).Single(note => note.Pitch >= MiddleC);
        using var twoHands = RollPainter.Render(new RollPaintInput(model, view, Colours, new HashSet<SelectedItem>(), 0, RollRulerMarks.None, ShowsHands: true));
        using var oneHand = RollPainter.Render(new RollPaintInput(model, view, Colours, new HashSet<SelectedItem>(), 0, RollRulerMarks.None));

        var leftColour = Inside(twoHands, view, left);
        var rightColour = Inside(twoHands, view, right);

        Assert.True(leftColour.Red > leftColour.Blue + 20, $"Left hand pixel {leftColour}.");
        Assert.True(rightColour.Blue > rightColour.Red + 30, $"Right hand pixel {rightColour}.");
        Assert.True(Inside(oneHand, view, left).Blue > Inside(oneHand, view, left).Red + 30);
    }

    private static SKColor Inside(SKBitmap bitmap, RollViewport view, RollNote note) =>
        bitmap.GetPixel((int)(view.XOf(note.Start) + (note.SoundTicks * view.PixelsPerTick * 0.8)), (int)(view.YOf(note.Pitch) + (view.RowHeight / 2)));

    private static double Distance(SKColor first, SKColor second) =>
        Math.Sqrt(Math.Pow(first.Red - second.Red, 2) + Math.Pow(first.Green - second.Green, 2) + Math.Pow(first.Blue - second.Blue, 2));

    // ----- Track list (FR-S07) -----

    [Fact]
    public void TrackList_HasALinePerTrack_WithTheEyeOpenOnTheShownTracksAndTheActiveTrack()
    {
        var screen = Open(ThreeTracks);

        var rows = RollTrackList.RowsOf(screen.Score, [0], activeTrack: 1);

        Assert.Equal(["A", "B", "C"], rows.Select(row => row.Name));
        Assert.Equal([true, true, false], rows.Select(row => row.IsShown));
        Assert.Equal([false, true, false], rows.Select(row => row.IsActive));
    }

    [Fact]
    public void TrackList_AnEyeShowsAHiddenTrackAndHidesAShownOne_ButTheActiveTrackStaysShown()
    {
        Assert.Equal([0, 1, 2], RollTrackList.Toggled([0, 1], track: 2, activeTrack: 0, trackCount: 3));
        Assert.Equal([0], RollTrackList.Toggled([0, 1], track: 1, activeTrack: 0, trackCount: 3));
        Assert.Equal([0, 1], RollTrackList.Toggled([0, 1], track: 0, activeTrack: 0, trackCount: 3));
        Assert.Equal([1], RollTrackList.Toggled([], track: 7, activeTrack: 1, trackCount: 3));
    }

    [Fact]
    public void TrackList_HiddenTracksAreLeftOutOfTheFaintNotes()
    {
        var screen = Open(ThreeTracks);
        var others = new RollOtherTracks();
        var shown = RollTrackList.Toggled(screen.ShownTracks, track: 1, activeTrack: 0, trackCount: 3);

        others.Refresh(screen.Score, shown, 0, 0, new RollRefresh(RollRefreshKind.Whole, []));

        Assert.Equal([2], others.Models.Select(model => model.TrackIndex));
    }

    // ----- Move to track (FR-S08) -----

    [Fact]
    public void MoveToTrack_TakesTheSelectedNotesToTheOtherTrack_AtTheSameTimeAndPitch_AsOneUndoStep()
    {
        var screen = Open(TwoGuitars);
        var before = Content(screen);
        SelectBeatNotes(screen, 0, 1);

        var result = Run(screen, "move-to-track", ("track", "2"));

        Assert.True(result.Success, result.Message);
        Assert.Equal([(0L, LowE), (Quarter, LowE + 2)], AllNotes(ModelOf(screen, 1)).Select(note => (note.Start, note.Pitch)));
        Assert.Equal([(2L * Quarter, LowE + 3), (3L * Quarter, LowE)], AllNotes(ModelOf(screen, 0)).Select(note => (note.Start, note.Pitch)));
        Assert.All(screen.Selection.Items, item => Assert.Equal(1, item.Position.Track));
        Assert.Equal(2, screen.Selection.Items.Count);
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Content(screen));
    }

    [Fact]
    public void MoveToTrack_KeepsTheStringWhenThePitchPlaysThere()
    {
        var screen = Open(TwoGuitars);
        SelectBeatNote(screen, 1);
        int? stringBefore = AllNotes(ModelOf(screen, 0))[1].StringNumber;

        Assert.True(Run(screen, "move-to-track", ("track", "2")).Success);

        var moved = AllNotes(ModelOf(screen, 1)).Single();
        Assert.Equal(stringBefore, moved.StringNumber);
        Assert.Equal(2, moved.Fret);
    }

    [Fact]
    public void MoveToTrack_IsStoredInTheGuitarProFile()
    {
        var screen = Open(TwoGuitars);
        SelectBeatNote(screen, 0);
        Assert.True(Run(screen, "move-to-track", ("track", "2")).Success);

        var reopened = TestSongs.RoundTrip(screen.Score);

        Assert.Equal([LowE], AllNotes(RollModel.Build(reopened, 1, 0)).Select(note => note.Pitch));
        Assert.Equal(3, AllNotes(RollModel.Build(reopened, 0, 0)).Count);
    }

    [Fact]
    public void MoveToTrack_ToTheSameTrackOrNoTrackOrADrumTrack_IsRefusedAndNothingChanges()
    {
        var screen = Open(GuitarAndDrums);
        SelectBeatNote(screen, 0);
        var before = Content(screen);

        var sameTrack = Run(screen, "move-to-track", ("track", "1"));
        var noTrack = Run(screen, "move-to-track", ("track", "9"));
        var toDrums = Run(screen, "move-to-track", ("track", "2"));

        Assert.Contains("already", sameTrack.Message, StringComparison.Ordinal);
        Assert.Contains("no track 9", noTrack.Message, StringComparison.Ordinal);
        Assert.Contains("Drum notes", toDrums.Message, StringComparison.Ordinal);
        Assert.All(new[] { sameTrack, noTrack, toDrums }, result => Assert.False(result.Success));
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal(before, Content(screen));
    }

    [Fact]
    public void MoveToTrack_OffersTheOtherPitchedTracksByNumberAndName_StartingAtTheFirstOne()
    {
        var tool = EditorTools.Registry.ForId("move-to-track")!;
        var threeTracks = Open(ThreeTracks);
        threeTracks.Cursor.GoToTrack(1);
        var withDrums = Open(GuitarAndDrums);

        Assert.Equal(["1: A", "3: C"], tool.SongChoices!(threeTracks)["track"]);
        Assert.Equal([("track", "1: A")], tool.StartWith!(threeTracks));
        Assert.Empty(tool.SongChoices!(withDrums)["track"]);
        Assert.Empty(tool.StartWith!(withDrums));

        var twoGuitars = Open(TwoGuitars);
        SelectBeatNotes(twoGuitars, 0, 1);
        Assert.Equal("Choose the track the notes move to.", tool.Preview!(twoGuitars, ToolValues.Defaults(tool.Fields)));
        Assert.Equal("2 notes move to track 2 (B).", tool.Preview!(twoGuitars, ToolValues.Defaults(tool.Fields).With("track", "2: B")));
        Assert.True(Run(twoGuitars, "move-to-track", ("track", "2: B")).Success);
    }

    [Fact]
    public void MoveToTrack_FromADrumTrack_IsRefused_AndWithNothingSelectedAsksForNotes()
    {
        var drums = Open(GuitarAndDrums);
        drums.Cursor.GoToTrack(1);
        var pitched = Open(TwoGuitars);

        var fromDrums = Run(drums, "move-to-track", ("track", "1"));
        var nothing = Run(pitched, "move-to-track", ("track", "2"));

        Assert.False(fromDrums.Success);
        Assert.Contains("Drum notes", fromDrums.Message, StringComparison.Ordinal);
        Assert.Equal("Select notes first.", nothing.Message);
    }

    [Fact]
    public void MoveToTrack_PreviewNamesTheCountAndTheTrack()
    {
        var screen = Open(TwoGuitars);
        SelectBeatNotes(screen, 0, 1);
        var tool = EditorTools.Registry.ForId("move-to-track")!;

        string preview = tool.Preview!(screen, ToolValues.Defaults(tool.Fields).With("track", "2"));

        Assert.Equal("2 notes move to track 2 (B).", preview);
        Assert.Equal(TrackTools.Group, tool.Group);
    }

    // ----- New track in the roll (FR-S09) -----

    [Fact]
    public void NewTrack_WhileTheRollIsOpen_MakesANewTrackWithTheSelectedNotes_AsOneUndoStep_AndTheCopiesAreTheSelection()
    {
        var screen = Open(Guitar);
        screen.RollView = new OpenRoll();
        var before = Content(screen);
        SelectBeatNotes(screen, 0, 1);

        var result = Run(screen, "new-track");

        Assert.True(result.Success, result.Message);
        Assert.Equal(2, screen.Score.Tracks.Count);
        Assert.Equal([LowE, LowE + 2], AllNotes(ModelOf(screen, 1)).Select(note => note.Pitch));
        Assert.Equal(4, AllNotes(ModelOf(screen, 0)).Count);
        Assert.All(screen.Selection.Items, item => Assert.Equal(1, item.Position.Track));
        Assert.Equal(2, screen.Selection.Items.Count);
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Single(screen.Score.Tracks);
        Assert.Equal(before, Content(screen));
    }

    [Fact]
    public void NewTrack_WhileTheRollIsOpen_WithNothingSelected_SaysSelectNotesFirst()
    {
        var screen = Open(Guitar);
        screen.RollView = new OpenRoll();

        var result = Run(screen, "new-track");

        Assert.False(result.Success);
        Assert.Equal("Select notes first.", result.Message);
        Assert.Single(screen.Score.Tracks);
    }

    [Theory]
    [InlineData("\\tuning E4 B3 G3 D3 A2 E2")]
    [InlineData("\\instrument piano \\tuning E4 B3 G3 D3 A2 E2")]
    public void NewTrack_WhileTheRollIsOpen_CopiesAHeldNoteWithEveryPiece_AndSelectsThemAll(string sound)
    {
        var screen = Open(Header + "\\track \"A\" " + sound + " :4 1.1 1.1 1.1 5.3 | :1 -.3 | :4 -.3 1.1 1.1 1.1 |");
        screen.RollView = new OpenRoll();
        SelectBeatNote(screen, 3);

        var result = Run(screen, "new-track");

        Assert.True(result.Success, result.Message);
        Assert.True(Beats(screen, 1, 1)[0].Notes[0].IsTieDestination);
        Assert.True(Beats(screen, 1, 2)[0].Notes[0].IsTieDestination);
        Assert.Equal(3, screen.Selection.Items.Count);
        Assert.All(screen.Selection.Items, item => Assert.Equal(1, item.Position.Track));
    }

    // ----- Transposing instruments (FR-S11) -----

    [Fact]
    public void WrittenPitch_IsTheStaffTranspositionLessItsDisplayShift_AndZeroOnDrums()
    {
        var staff = TestSongs.FromAlphaTex(Guitar).Tracks[0].Staves[0];
        staff.TranspositionPitch = -2;
        staff.DisplayTranspositionPitch = 0;
        Assert.Equal(-2, RollWrittenPitch.ShiftOf(staff));

        staff.DisplayTranspositionPitch = -12;
        Assert.Equal(10, RollWrittenPitch.ShiftOf(staff));

        Assert.Equal(0, RollWrittenPitch.ShiftOf(TestSongs.FromAlphaTex(OneBarEmptyDrums).Tracks[0].Staves[0]));
    }

    [Fact]
    public void WrittenPitch_MovesTheNamesOfTheKeyColumn_NotTheNotes()
    {
        var model = RollModel.Build(TestSongs.FromAlphaTex(HandsKeys), 0, 0);
        var view = new RollViewport { Width = 848, Height = 424 };
        view.FitTo(AllNotes(model), model.Time);
        using var sounding = RollPainter.Render(new RollPaintInput(model, view, Colours, new HashSet<SelectedItem>(), 0, RollRulerMarks.None));
        using var sameAgain = RollPainter.Render(new RollPaintInput(model, view, Colours, new HashSet<SelectedItem>(), 0, RollRulerMarks.None, PitchLabelShift: 0));
        using var written = RollPainter.Render(new RollPaintInput(model, view, Colours, new HashSet<SelectedItem>(), 0, RollRulerMarks.None, PitchLabelShift: 2));

        Assert.Equal(0, DifferingPixels(sounding, sameAgain, 0, (int)RollViewport.KeyColumnWidth));
        Assert.True(DifferingPixels(sounding, written, 0, (int)RollViewport.KeyColumnWidth) > 0);
        Assert.Equal([MiddleC - 12, MiddleC], AllNotes(model).Select(note => note.Pitch));
    }

    private static int DifferingPixels(SKBitmap first, SKBitmap second, int fromX, int toX)
    {
        int differing = 0;
        for (int y = 0; y < first.Height; y++)
        {
            for (int x = fromX; x < toX; x++)
            {
                differing += first.GetPixel(x, y) != second.GetPixel(x, y) ? 1 : 0;
            }
        }

        return differing;
    }

    [Fact]
    public void WrittenPitch_StartsOnSoundingPitch()
    {
        Assert.False(new GuitarProWizard.Core.Settings.EditorSettings().RollShowsWrittenPitch);
    }

    [Fact]
    public void WrittenPitch_ToolAsksTheRoll_AndWithoutARollSaysSo()
    {
        var screen = Open(Keys);
        var withoutRoll = Run(screen, "written-pitch-rows");
        var roll = new FakeRoll(null);
        screen.RollView = roll;

        var withRoll = Run(screen, "written-pitch-rows");

        Assert.False(withoutRoll.Success);
        Assert.True(withRoll.Success);
        Assert.Equal(1, roll.WrittenPitchSwitches);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal(RollViewTools.ViewGroup, EditorTools.Registry.ForId("written-pitch-rows")!.Group);
    }

    [Fact]
    public void NewTools_AreOnTheRollMenuAndFindATool_WithNoKey()
    {
        string[] ids = ["fill-drum-row", "flam", "drum-roll", "move-to-track", "set-sustain-pedal", "remove-sustain-pedal", "written-pitch-rows"];

        foreach (string id in ids)
        {
            var tool = EditorTools.Registry.ForId(id);
            Assert.NotNull(tool);
            Assert.Equal(EditorKeyScope.Roll, tool.Key.Scope);
            Assert.StartsWith(EditorKeys.NoKey, tool.Key.Keys, StringComparison.Ordinal);
        }
    }

    /// <summary>A roll that is open and does nothing else.</summary>
    private sealed class OpenRoll : IRollViewHost
    {
        public EditResult LoopTimeSelection() => EditResult.Done([]);

        public EditResult ClearLoop() => EditResult.Done([]);

        public EditResult StopAllSound() => EditResult.Done([]);

        public EditResult ToggleHideEmptyDrumRows() => EditResult.Done([]);

        public EditResult ShowKeyGuesses() => EditResult.Done([]);

        public EditResult ShowOutOfScaleList() => EditResult.Done([]);

        public EditResult ToggleFoldToScale() => EditResult.Done([]);
    }

    [Theory]
    [InlineData(false, 76, 0)]
    [InlineData(false, -40, 0)]
    [InlineData(false, -40, 40)]
    [InlineData(true, 76, 0)]
    [InlineData(true, -40, 0)]
    [InlineData(true, -40, 40)]
    public void NotesOffTheirPlace_InTheOtherTrack_KeepWrittenStartsSoundingStartsAndOffsets(bool isCopy, int firstOffset, int secondOffset)
    {
        var screen = Open(Header + "\\track \"A\" :4 r (0.6 2.5) r r | r.1 | \\track \"B\" :4 r r r r | r.1 |");
        var notes = ScoreFacts.AllNotes(screen.Score).ToList();
        NotePerformances.Set(notes[0], new NotePerformance(OffsetTicks: firstOffset));
        NotePerformances.Set(notes[1], new NotePerformance(OffsetTicks: secondOffset));
        screen.Selection.SelectNotes(notes);
        string Places(int track) => string.Join(" ", ModelOf(screen, track).NotesInBar(0).OrderBy(note => note.Pitch).Select(note => $"{note.WrittenStart}+{note.Start - note.WrittenStart}"));
        string before = Places(0);
        var model = ModelOf(screen);

        IEditCommand command = isCopy
            ? RollOperations.CopyToTracks(screen.Score, model, screen.Selection.Items, [1]).Command!
            : RollOperations.MoveToTrack(screen.Score, model, screen.Selection.Items, 1).Command!;
        var result = screen.Apply(command);

        Assert.True(result.Success, result.Message);
        Assert.Equal(before, Places(1));
    }

    // ----- Strings kept between basses and guitars with more or fewer low strings -----

    private const string FourStrings = "\\tuning G2 D2 A1 E1";
    private const string FiveStrings = "\\tuning G2 D2 A1 E1 B0";
    private const string SixStrings = "\\tuning C3 G2 D2 A1 E1 B0";

    /// <summary>A bass line with a hammer-on on the D string, then empty basses with five, six and four strings.</summary>
    private const string Basses =
        Header + "\\track \"A\" " + FourStrings + " :4 3.2{h} 5.2 0.3 r | \\track \"B\" " + FiveStrings + " :4 r r r r | \\track \"C\" "
        + SixStrings + " :4 r r r r | \\track \"D\" " + FourStrings + " :4 r r r r |";

    // D2 string fret 3 and 5 (the first hammered on to the second), then the open A1 string.
    private static readonly string[] BassLine = ["38:3h", "38:5", "33:0"];

    /// <summary>Every note of the first bar as "open string:fret", with an h after a hammer-on.</summary>
    private static string[] Places(EditorScreen screen, int track)
    {
        var tuning = screen.Score.Tracks[track].Staves[0].Tuning;
        return [.. Beats(screen, track).SelectMany(beat => beat.Notes.OrderBy(note => note.String))
            .Select(note => $"{(int)tuning[tuning.Count - (int)note.String]}:{(int)note.Fret}{(note.IsHammerPullOrigin ? "h" : "")}")];
    }

    private static List<SelectedItem> ItemsOf(EditorScreen screen, int track) => [.. AllNotes(ModelOf(screen, track)).Select(note => note.Item)];

    private static void Apply(EditorScreen screen, IEditCommand command)
    {
        var result = screen.Apply(command);
        Assert.True(result.Success, result.Message);
    }

    [Theory]
    [InlineData("move")]
    [InlineData("copy")]
    [InlineData("paste")]
    public void BassLine_ToFiveAndSixStringsAndBack_KeepsEveryStringFretAndHammerOn(string way)
    {
        var screen = Open(Basses);
        Assert.Equal(BassLine, Places(screen, 0));

        foreach (var (from, to) in new[] { (0, 1), (1, 2), (2, 3) })
        {
            var model = ModelOf(screen, from);
            var items = ItemsOf(screen, from);
            var before = Content(screen);
            IEditCommand command = way switch
            {
                "move" => RollOperations.MoveToTrack(screen.Score, model, items, to).Command!,
                "copy" => RollOperations.CopyToTracks(screen.Score, model, items, [to]).Command!,
                _ => RollOperations.PasteAt(ModelOf(screen, to), RollOperations.Copy(screen.Score, model, items), 0).Command!,
            };

            Apply(screen, command);

            Assert.Equal(BassLine, Places(screen, to));
            Assert.True(screen.Undo().Success);
            Assert.Equal(before, Content(screen));
            Assert.True(screen.Redo().Success);
        }
    }

    [Fact]
    public void Chord_OfSixStrings_MovedToSevenStrings_KeepsEveryStringAndFret()
    {
        var screen = Open(Header + "\\track \"A\" :1 (3.6 5.3 5.2) | \\track \"B\" \\tuning E4 B3 G3 D3 A2 E2 B1 :1 r |");
        var expected = Places(screen, 0);

        Apply(screen, RollOperations.MoveToTrack(screen.Score, ModelOf(screen), ItemsOf(screen, 0), 1).Command!);

        Assert.Equal(expected, Places(screen, 1));
    }

    [Theory]
    [InlineData("move")]
    [InlineData("copy")]
    [InlineData("paste")]
    public void CChordOfAGuitar_ToAUkulele_TakesTheThreeOpenStrings(string way)
    {
        // The G has fret 3 on an E string of both tracks, but the E needs that string on the ukulele.
        var screen = Open(Header + "\\track \"A\" :1 (5.3 5.2 3.1) | \\track \"B\" \\tuning A4 E4 C4 G4 :1 r |");
        var before = Content(screen);
        var model = ModelOf(screen, 0);
        var items = ItemsOf(screen, 0);
        IEditCommand command = way switch
        {
            "move" => RollOperations.MoveToTrack(screen.Score, model, items, 1).Command!,
            "copy" => RollOperations.CopyToTracks(screen.Score, model, items, [1]).Command!,
            _ => RollOperations.PasteAt(ModelOf(screen, 1), RollOperations.Copy(screen.Score, model, items), 0).Command!,
        };

        Apply(screen, command);

        Assert.Equal(["60:0", "64:0", "67:0"], Places(screen, 1).Order());
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Content(screen));
    }

    [Fact]
    public void LowB_MovedToFourStrings_IsRefused()
    {
        var screen = Open(Header + "\\track \"A\" " + FiveStrings + " :4 0.5 r r r | \\track \"B\" " + FourStrings + " :4 r r r r |");
        var before = Content(screen);

        var move = RollOperations.MoveToTrack(screen.Score, ModelOf(screen), ItemsOf(screen, 0), 1);
        var result = move.Command is null ? EditResult.Refused(move.Refusal) : screen.Apply(move.Command);

        Assert.False(result.Success);
        Assert.Contains("string", result.Message);
        Assert.Equal(before, Content(screen));
    }

    [Fact]
    public void HammerOn_WhoseNotesLandOnTwoStrings_IsTakenOffAndCounted_NotJoinedToAThirdNote()
    {
        // In drop D the two hammered notes go to different strings, and the low F would be the next note on the first one's string.
        var screen = Open(Header + "\\track \"A\" " + FourStrings + " :4 3.4{h} 5.4 1.4 r | \\track \"B\" \\tuning G2 D2 A1 D1 :4 r r r r |");
        var before = Content(screen);

        var result = screen.Apply(RollOperations.MoveToTrack(screen.Score, ModelOf(screen), ItemsOf(screen, 0), 1).Command!);

        Assert.True(result.Success, result.Message);
        var notes = Beats(screen, 1).SelectMany(beat => beat.Notes).ToList();
        Assert.NotEqual(notes[0].String, notes[1].String);
        Assert.False(notes[0].IsHammerPullOrigin);
        Assert.Null(notes[0].HammerPullDestination);
        Assert.Contains("Dropped 1 slide or hammer-on that lost its next note.", result.Message);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Content(screen));
    }

    [Fact]
    public void NaturalHarmonic_MovedFromFourToFiveStrings_StaysAHarmonic()
    {
        var screen = Open(Header + "\\track \"A\" " + FourStrings + " :4 12.2{nh} r r r | \\track \"B\" " + FiveStrings + " :4 r r r r |");

        Apply(screen, RollOperations.MoveToTrack(screen.Score, ModelOf(screen), ItemsOf(screen, 0), 1).Command!);

        Assert.Equal(["38:12"], Places(screen, 1));
        Assert.Equal(HarmonicType.Natural, Beats(screen, 1)[0].Notes[0].HarmonicType);
    }

    [Fact]
    public void PagePaste_FromFourToFiveStrings_KeepsEveryStringAndFret()
    {
        var screen = Open(Basses);
        List<SelectedItem> beats = [.. Enumerable.Range(0, 3).Select(beat => new SelectedItem(new BeatPosition(0, 0, 0, 0, beat), null))];
        var copied = ClipboardContent.Copy(screen.Score, beats, out _);

        Apply(screen, new PasteCommand(copied!, new BeatPosition(1, 0, 0, 0, 0)));

        Assert.Equal(BassLine, Places(screen, 1));
    }

    [Theory]
    [InlineData(0, "")]
    [InlineData(1, "Dropped 1 slide or hammer-on that lost its next note.")]
    [InlineData(3, "Dropped 3 slides or hammer-ons that lost their next note.")]
    public void LooseJoins_SayHowManyMarksWereTakenOff(int count, string sentence) => Assert.Equal(sentence, LooseJoins.Sentence(count));

    [Fact]
    public void LooseJoins_ANoteWhoseHammerOnNoteWasTakenOut_ForgetsIt()
    {
        var screen = Open(Basses);
        var first = Beats(screen)[0].Notes[0];
        var second = Beats(screen)[1].Notes[0];
        Assert.Same(first, second.HammerPullOrigin);
        first.Beat.RemoveNote(first);

        LooseJoins.TakeOff([(first, second)]);

        Assert.Null(second.HammerPullOrigin);
    }

    // ----- Sustain pedal and tension curve -----

    [Fact]
    public void SustainPedal_RemovedFromAStretchItOnlyTouches_IsRefusedWithoutAnUndoStep()
    {
        var screen = Open(Keys);
        Apply(screen, new SustainPedalCommand(0, 0, 0, BarTicks, isOn: true));

        var result = screen.Apply(new SustainPedalCommand(0, 0, BarTicks, 2 * BarTicks, isOn: false));

        Assert.False(result.Success);
        Assert.Equal("No sustain pedal in that stretch of time.", result.Message);
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Theory]
    [InlineData(":4 3.3 5.3 7.3 r |", 0, 2)]
    [InlineData(":4 3.3 (5.3 5.2) r r |", 0, 1)]
    public void TensionCurve_OnNotesThatAreNotNeighbours_IsRefused(string bars, int first, int second)
    {
        var screen = Open(Header + bars);
        var notes = AllNotes(ModelOf(screen));

        var tension = RollTension.Make(screen.Score, ModelOf(screen), [notes[first].Item, notes[second].Item], RollCurveLimit.Guitar);

        Assert.Null(tension.Command);
        Assert.Equal("Select two neighbouring notes.", tension.Refusal);
    }

    // ----- Drum roll with another speed -----

    private const string EighthSnare = Header + "\\track \"Drums\" \\instrument percussion :8 38 r r r r r r r |";
    private const string ThreeSnares = Header + "\\track \"Drums\" \\instrument percussion :4 38 38 38 r |";

    private static string? DrumRollPreview(EditorScreen screen, string speed)
    {
        var tool = EditorTools.Registry.ForId("drum-roll")!;
        return tool.Preview?.Invoke(screen, ToolValues.Defaults(tool.Fields).With("speed", speed));
    }

    [Fact]
    public void DrumRoll_AtAnotherSpeed_ChangesTheRoll_AndAtThatSpeedAgainTakesItAway()
    {
        var screen = Open(QuarterSnare);
        SelectBeatNote(screen, 0);
        Assert.True(Run(screen, "drum-roll", ("speed", "1/16")).Success);

        Assert.True(Run(screen, "drum-roll", ("speed", "1/32")).Success);
        Assert.Equal(3, (int)DrumBeat(screen.Score, 0).TremoloPicking!.Marks);

        Assert.True(Run(screen, "drum-roll", ("speed", "1/32")).Success);
        Assert.Null(DrumBeat(screen.Score, 0).TremoloPicking);
    }

    [Fact]
    public void DrumRoll_AtASpeedNoSelectedHitIsLongEnoughFor_KeepsTheRoll_AndSaysSo()
    {
        var screen = Open(EighthSnare);
        SelectBeatNote(screen, 0);
        Assert.True(Run(screen, "drum-roll", ("speed", "1/16")).Success);

        var result = Run(screen, "drum-roll", ("speed", "1/8"));

        Assert.False(result.Success);
        Assert.Contains("length does not fit", result.Message, StringComparison.Ordinal);
        Assert.Equal(2, (int)DrumBeat(screen.Score, 0).TremoloPicking!.Marks);
        Assert.Equal("No selected hit is long enough for a roll of 1/8.", DrumRollPreview(screen, "1/8"));
    }

    [Fact]
    public void DrumRoll_PreviewCountsTheHitsThatGetARollOrLoseIt()
    {
        var screen = Open(ThreeSnares);
        SelectBeatNotes(screen, 0, 1, 2);

        Assert.Equal("3 hits get a roll of 1/32.", DrumRollPreview(screen, "1/32"));
        Assert.True(Run(screen, "drum-roll", ("speed", "1/32")).Success);
        SelectBeatNotes(screen, 0, 1, 2);
        Assert.Equal("3 hits lose their roll.", DrumRollPreview(screen, "1/32"));
    }

    [Fact]
    public void CopyToTracks_PutsMutedNotesOnTheirStringsOfAGuitarWithoutTheLowD()
    {
        var screen = Open(Header + "\\track \"A\" \\tuning E4 B3 G3 D3 A2 D2 :4 0.6{x} (5.6 0.4{x}) (0.5{x} 0.6{x}) r | \\track \"B\" :4 r r r r |");
        var saved = Content(screen);
        var made = RollOperations.CopyToTracks(screen.Score, ModelOf(screen), RollKeyEdits.SelectAll(ModelOf(screen)), [1]);

        var result = screen.Apply(made.Command!);

        Assert.True(result.Success, result.Message);
        var places = screen.Score.Tracks[1].Staves[0].Bars[0].Voices[0].Beats.Take(3)
            .Select(beat => string.Join(" ", beat.Notes.OrderBy(note => note.String).Select(note => $"{note.String}/{note.Fret}{(note.IsDead ? "x" : "")}")));
        Assert.Equal(["1/0x", "1/3 3/0x", "1/0x 2/0x"], places.ToList());
        screen.Undo();
        Assert.Equal(saved, Content(screen));
    }

    // ----- The notes of the beat that were not chosen (R16-T05-001) -----

    private const string SnareWithKick = Header + "\\track \"Drums\" \\instrument percussion :4 (38 36) r r r |";
    private const string TheKickRolls = "The roll is for the whole beat: the kick in bar 1 rolls too.";

    private static Note HitOf(EditorScreen screen, int sound, int beat = 0, int bar = 0) =>
        Beats(screen, 0, bar)[beat].Notes.Single(note => EditorCursor.SoundOf(note) == sound);

    private static string PreviewOfDrumRoll(EditorScreen screen) =>
        RollDrumTools.PreviewDrumRoll(screen, ToolValues.Defaults(RollDrumTools.RollFields));

    [Fact]
    public void DrumRoll_OnOneHitOfABeat_SaysInThePreviewAndAfterwardsWhichDrumRollsToo()
    {
        var screen = Open(SnareWithKick);
        var before = Content(screen);
        screen.Selection.SelectNote(HitOf(screen, Snare));

        Assert.Equal($"1 hit gets a roll of 1/16. {TheKickRolls}", PreviewOfDrumRoll(screen));
        var result = Run(screen, "drum-roll");

        Assert.True(result.Success, result.Message);
        Assert.Equal(TheKickRolls, result.Message);
        Assert.Equal(2, (int)DrumBeat(screen.Score, 0).TremoloPicking!.Marks);
        var reopened = TestSongs.RoundTrip(screen.Score);
        Assert.NotNull(reopened.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].TremoloPicking);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Content(screen));
    }

    [Fact]
    public void DrumRoll_InTheScore_SaysWhichDrumRollsToo()
    {
        var screen = Open(SnareWithKick);
        screen.Selection.SelectNote(HitOf(screen, Snare));
        var command = new DrumRollCommand(screen.Selection.Items, Duration.Sixteenth, isOn: true);

        var result = screen.Apply(command);

        Assert.True(result.Success, result.Message);
        Assert.Equal(TheKickRolls, result.Message);
    }

    [Fact]
    public void DrumRoll_OnAWholeBeat_OrTakenAway_SaysNothingAboutOtherDrums()
    {
        var screen = Open(SnareWithKick);
        screen.Selection.SelectBeat(Beats(screen)[0]);

        var on = Run(screen, "drum-roll");
        screen.Selection.SelectNote(HitOf(screen, Snare));
        string preview = PreviewOfDrumRoll(screen);
        var off = Run(screen, "drum-roll");

        Assert.Equal("", on.Message);
        Assert.Equal("1 hit loses its roll.", preview);
        Assert.True(off.Success, off.Message);
        Assert.Equal("", off.Message);
    }

    [Fact]
    public void DrumRoll_OnManyBeats_NamesThreePlacesAndCountsTheOtherHits()
    {
        var screen = Open(Header + "\\track \"Drums\" \\instrument percussion :4 (38 36) (38 36 49) (38 36) r | (38 36) r r r | (38 36 49) r r r |");
        screen.Selection.SelectNotes([HitOf(screen, Snare), HitOf(screen, Snare, 1), HitOf(screen, Snare, 2), HitOf(screen, Snare, 0, 1), HitOf(screen, Snare, 0, 2)]);

        var result = Run(screen, "drum-roll");

        Assert.True(result.Success, result.Message);
        Assert.Equal("The roll is for the whole beat: the kick in bar 1, the crash in bar 1, the kick in bar 2 and 2 more hits roll too.", result.Message);
    }

    [Fact]
    public void Tremolo_OnOneNoteOfAChord_SaysHowManyMoreRepeat_AndNothingForTheWholeChordOrTakingItOff()
    {
        var screen = Open(Header + "\\track \"Guitar\" :4 (0.6 2.5 2.4) r r r |");
        screen.Selection.SelectNote(Beats(screen)[0].Notes[0]);

        var one = Run(screen, "tremolo");
        screen.Selection.SelectNote(Beats(screen)[0].Notes[0]);
        var picking = Run(screen, "roll-tremolo-picking", ("speed", "1/32"));
        screen.Selection.SelectNote(Beats(screen)[0].Notes[0]);
        Run(screen, "tremolo", ("speed", "1/16"));
        screen.Selection.SelectNote(Beats(screen)[0].Notes[0]);
        var last = Run(screen, "tremolo-picking-last", ("speed", "1/32")); // the App hands it the speed its dialog had last
        screen.Selection.SelectNote(Beats(screen)[0].Notes[0]);
        var off = Run(screen, "roll-tremolo-picking", ("speed", "None"));
        screen.Selection.SelectBeat(Beats(screen)[0]);
        var whole = Run(screen, "tremolo", ("speed", "1/32"));

        const string sentence = "The tremolo is for the whole chord: 2 more notes in bar 1 repeat too.";
        Assert.Equal(sentence, one.Message);
        Assert.True(off.Success, off.Message);
        Assert.Equal("", off.Message);
        Assert.Equal(sentence, picking.Message);
        Assert.Equal(sentence, last.Message);
        Assert.True(whole.Success, whole.Message);
        Assert.Equal("", whole.Message);
    }

    private static List<int> DrumsOf(Beat beat) => [.. beat.Notes.Select(note => (int)note.PercussionArticulation).Order()];

    [Fact]
    public void Flam_OnAHitBehindAGraceHitOfAnotherDrum_AddsItsOwn_AndAgainTakesOnlyItsOwn()
    {
        var screen = Open(Header + "\\track \"Drums\" \\instrument percussion :4 r (36 38) r r |");
        var kick = Beats(screen)[1].Notes.Single(note => screen.Score.Tracks[0].PercussionArticulations[(int)note.PercussionArticulation].OutputMidiNumber == Kick);
        screen.Selection.SelectNote(kick);
        Assert.True(Run(screen, "flam").Success);
        var kickOnly = DrumsOf(Beats(screen)[1]);
        var before = Content(screen);
        var snare = Beats(screen)[2].Notes.Single(note => !kickOnly.Contains((int)note.PercussionArticulation));
        screen.Selection.SelectNote(snare);

        var added = Run(screen, "flam");

        Assert.True(added.Success, added.Message);
        Assert.Equal(5, Beats(screen).Count);
        Assert.Equal(2, Beats(screen)[1].Notes.Count);

        screen.Selection.SelectNote(Beats(screen)[2].Notes.Single(note => !kickOnly.Contains((int)note.PercussionArticulation)));
        var taken = Run(screen, "flam");

        Assert.True(taken.Success, taken.Message);
        Assert.Equal(kickOnly, DrumsOf(Beats(screen)[1]));
        Assert.True(screen.Undo().Success);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Content(screen));
    }

    [Fact]
    public void Flam_TakesAwayEveryGraceHitOfTheDrumInFrontOfTheHit()
    {
        var screen = Open(Header + "\\track \"Drums\" \\instrument percussion :4 r 38 r r |");
        SelectBeatNote(screen, 1);
        Assert.True(Run(screen, "flam").Success);
        var voice = Beats(screen)[0].Voice;
        for (int copy = 0; copy < 2; copy++)
        {
            var grace = BeatSnapshot.Copy(voice.Beats[1]);
            grace.Voice = voice;
            voice.Beats.Insert(1, grace);
        }

        RhythmCommand.Renumber(voice, 0);
        BarRules.Finish([voice.Bar]);
        var before = Content(screen);
        screen.Selection.SelectNote(Beats(screen)[^3].Notes[0]);

        var result = Run(screen, "flam");

        Assert.True(result.Success, result.Message);
        Assert.Equal(4, Beats(screen).Count);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Content(screen));
    }

    [Fact]
    public void FillDrumRow_WhenNoStepLiesInTheTimeSelection_SaysThat_InThePreviewAndTheRefusal()
    {
        const string noStep = "No step to fill lies in the time selection: the steps are counted from the start of the bar. Make the selection longer or choose a smaller number.";
        var screen = Open(OneBarEmptyDrums, "1/16");
        screen.RollView = new FakeRoll(new RollTimeRange(Quarter, 2 * Quarter));
        var tool = EditorTools.Registry.ForId("fill-drum-row")!;
        var values = ToolValues.Defaults(tool.Fields).With("drum", "Kick").With("every", "8");

        Assert.Equal(noStep, tool.Preview!(screen, values));
        var result = Run(screen, "fill-drum-row", ("drum", "Kick"), ("every", "8"));

        Assert.Equal(noStep, result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
    }


    [Fact]
    public void SustainPedal_OverNotesThatSoundEarlyAndLate_GoesByTheirWrittenPlaces()
    {
        var screen = Open(Keys);
        var beats = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        NotePerformances.Set(beats[0].Notes[0], new NotePerformance(OffsetTicks: -20));
        NotePerformances.Set(beats[3].Notes[0], new NotePerformance(OffsetTicks: 12));
        SelectBeatNotes(screen, 0, 1, 2, 3);

        var result = Run(screen, "set-sustain-pedal");

        Assert.True(result.Success, result.Message);
        var span = Assert.Single(Spans(screen));
        Assert.Equal((0, BarTicks), (span.Start, span.End!.Value));
    }

    [Fact]
    public void SustainPedal_RemovedOnTheNextBarWithAnEarlyFirstNote_LeavesThePedalOfTheBarBefore()
    {
        var screen = Open(Keys);
        screen.RollView = new FakeRoll(new RollTimeRange(0, BarTicks));
        Assert.True(Run(screen, "set-sustain-pedal").Success);
        screen.RollView = null;
        var secondBar = screen.Score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats;
        NotePerformances.Set(secondBar[0].Notes[0], new NotePerformance(OffsetTicks: -20));
        screen.Selection.SelectNotes([.. secondBar.Select(beat => beat.Notes[0])]);

        var result = Run(screen, "remove-sustain-pedal");

        Assert.False(result.Success);
        var span = Assert.Single(Spans(screen));
        Assert.Equal((0, BarTicks), (span.Start, span.End!.Value));
    }
}
