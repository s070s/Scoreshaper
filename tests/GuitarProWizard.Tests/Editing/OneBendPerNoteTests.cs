using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;
using Note = AlphaTab.Model.Note;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A note has two places for a bend (the Guitar Pro bend and the exact curve): the newest edit wins, on the page, in the sound and in both files.</summary>
public sealed class OneBendPerNoteTests
{
    private const string Title = "\\title \"Bend\" . ";
    private const string OneNote = Title + ":4 5.3 r r r | r.1 |";
    private const string TwoNotes = Title + ":4 5.3 7.3 r r | r.1 |";
    private const int Semitone = RollCurves.SemitoneWheel;

    private static Score Song(string alphaTex = OneNote) => TestSongs.FromAlphaTex(alphaTex);

    private static Note First(Score score) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];

    private static List<SelectedItem> ItemsOf(Score score) => [new(BeatPosition.Of(First(score).Beat), (int)First(score).String)];

    private static void Do(Score score, IEditCommand command)
    {
        var result = command.Apply(score);
        Assert.True(result.Success, result.Message);
    }

    private static GuitarBendCommand BendWindow(Score score, int quarters = 4) => new(ItemsOf(score), new GuitarBendSettings(GuitarBendKind.Bend, quarters));

    private static RollCurvePointCommand DragTopPoint(Score score)
    {
        var points = RollCurves.PointsOf(First(score));
        return new RollCurvePointCommand(ItemsOf(score)[0], CurveEdit.Move, 1, points[1].Tick, Semitone, RollCurveLimit.Guitar);
    }

    private static RollCurveRampCommand Ramp(Score score) => new(ItemsOf(score), RollRampEnd.Start, RampCurve.Straight, RollCurveLimit.Guitar);

    private static RollVibratoCommand Vibrato(Score score) => new(ItemsOf(score), RollVibratoSettings.Default, RollCurveLimit.Guitar);

    private static List<(long Time, int Value)> WheelOf(Score score) =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetTimedEvents().Where(timed => timed.Event is PitchBendEvent)
            .Select(timed => (timed.Time, (int)((PitchBendEvent)timed.Event).PitchValue))];

    private static int WheelAt(Score score, long time) => WheelOf(score).LastOrDefault(change => change.Time <= time, (0, 8192)).Value;

    private static int StruckNotes(Score score) => MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes().Count;

    private static List<double> BendValues(Note note) => [.. (note.BendPoints ?? []).Select(point => point.Value)];

    [Fact]
    public void ADraggedPointOfABentNote_TheMidiHoldsOnlyTheDraggedCurve_AndThePageShowsIt()
    {
        var score = Song();
        Do(score, BendWindow(score));
        var saved = EditTestHelper.SavedContent(score);
        var command = DragTopPoint(score);

        Do(score, command);

        var exactOnly = Song();
        NotePerformances.Set(First(exactOnly), NotePerformances.Get(First(score))!);
        Assert.Equal(WheelOf(exactOnly), WheelOf(score));
        Assert.Equal(2, BendValues(First(score)).Max());
        command.Undo(score);
        Assert.Equal(saved, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void ARampThenTheBendWindow_KeepsTheWindowsBend_InTheGuitarProFile()
    {
        var score = Song();
        Do(score, Ramp(score));
        var saved = EditTestHelper.SavedContent(score);
        var command = BendWindow(score);

        Do(score, command);

        Assert.Empty(NotePerformances.Get(First(score))?.Wheel ?? []);
        Assert.Equal(4, BendValues(First(ScoreReader.Load(GuitarProWriter.ToBytes(score)))).Max());
        command.Undo(score);
        Assert.Equal(saved, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void TheSameBendAgainAfterADrag_IsWrittenAgain()
    {
        var score = Song();
        Do(score, BendWindow(score));
        Do(score, DragTopPoint(score));

        Do(score, BendWindow(score));

        Assert.Empty(NotePerformances.Get(First(score))?.Wheel ?? []);
    }

    [Fact]
    public void ASlide_TakesTheExactCurveOff_AndUndoBringsItBack()
    {
        var score = Song(TwoNotes);
        Do(score, Ramp(score));
        var saved = EditTestHelper.SavedContent(score);
        var command = new SlideCommand(ItemsOf(score), SlideKind.Shift);

        Do(score, command);

        Assert.Empty(NotePerformances.Get(First(score))?.Wheel ?? []);
        command.Undo(score);
        Assert.Equal(saved, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void VibratoOnABentNote_KeepsTheBendSign_AndDeleteVibratoLeavesTheBend()
    {
        var score = Song();
        Do(score, BendWindow(score));
        var bent = BendValues(First(score));
        var bentContent = EditTestHelper.SavedContent(score);
        var vibrato = Vibrato(score);

        Do(score, vibrato);

        Assert.Equal(bent, BendValues(First(score)));
        var exactOnly = Song();
        NotePerformances.Set(First(exactOnly), NotePerformances.Get(First(score))!);
        Assert.Equal(WheelOf(exactOnly), WheelOf(score));
        var reopened = First(ScoreReader.Load(GuitarProWriter.ToBytes(score)));
        Assert.Equal(4, BendValues(reopened).Max());
        Do(score, new RollCurveClearCommand(ItemsOf(score), RollCurveClear.Vibrato));
        Assert.Equal(bent, BendValues(First(score)));
        Assert.Equal(4, BendValues(First(ScoreReader.Load(GuitarProWriter.ToBytes(score)))).Max());

        var again = Song();
        Do(again, BendWindow(again));
        var once = Vibrato(again);
        Do(again, once);
        once.Undo(again);
        Assert.Equal(bentContent, EditTestHelper.SavedContent(again));
    }

    [Theory]
    [InlineData(SlideKind.Shift)]
    [InlineData(SlideKind.Legato)]
    public void ARampOnASlide_ReplacesTheSlide_SaysSo_AndUndoBringsTheLinkBack(SlideKind kind)
    {
        var score = Song(TwoNotes);
        Do(score, new SlideCommand(ItemsOf(score), kind));
        var saved = EditTestHelper.SavedContent(score);
        var target = First(score).SlideTarget;
        var command = Ramp(score);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Contains("replaced the slide on 1 note", result.Message);
        Assert.Equal(SlideOutType.None, First(score).SlideOutType);
        Assert.Equal(2, StruckNotes(score));
        var exactOnly = Song(TwoNotes);
        NotePerformances.Set(First(exactOnly), NotePerformances.Get(First(score))!);
        Assert.Equal(WheelOf(exactOnly), WheelOf(score));
        command.Undo(score);
        Assert.Equal(saved, EditTestHelper.SavedContent(score));
        Assert.Same(target, First(score).SlideTarget);
    }

    [Fact]
    public void VibratoOnALegatoSlide_KeepsTheSlide_AndItStillEndsAtThePitchOfTheTarget()
    {
        const long LateInTheSlide = 950;
        const long InTheTarget = 1500;
        var score = Song(TwoNotes);
        Do(score, new SlideCommand(ItemsOf(score), SlideKind.Legato));
        int lateInTheSlide = WheelAt(score, LateInTheSlide);
        int inTheTarget = WheelAt(score, InTheTarget);
        int struck = StruckNotes(score);

        Do(score, Vibrato(score));

        Assert.Equal(SlideOutType.Legato, First(score).SlideOutType);
        Assert.NotEqual(8192, lateInTheSlide);
        Assert.Equal(lateInTheSlide, WheelAt(score, LateInTheSlide));
        Assert.Equal(inTheTarget, WheelAt(score, InTheTarget));
        Assert.Equal(struck, StruckNotes(score));
    }

    [Theory]
    [InlineData("bend")]
    [InlineData("slide")]
    [InlineData("bend on the second note")]
    public void ATensionCurveOnABentOrSlidingNote_OneUndoGivesTheOldSong_AndRedoRepeatsIt(string shape)
    {
        var score = Song(TwoNotes);
        Do(score, shape switch
        {
            "bend" => BendWindow(score),
            "slide" => new SlideCommand(ItemsOf(score), SlideKind.Shift),
            _ => new GuitarBendCommand([SecondItem(score)], new GuitarBendSettings(GuitarBendKind.Bend, 4)),
        });
        var model = RollModel.Build(score, 0, 0);
        var command = RollTension.Make(score, model, model.NotesInBar(0).Take(2).Select(note => note.Item).ToList(), RollCurveLimit.Guitar).Command!;
        var before = EditTestHelper.SavedContent(score);
        var history = new EditHistory(score);

        var result = history.Do(command);
        Assert.True(result.Success, result.Message);
        var after = EditTestHelper.SavedContent(score);

        Assert.True(history.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.True(history.Redo().Success);
        Assert.Equal(after, EditTestHelper.SavedContent(score));
    }

    private static SelectedItem SecondItem(Score score)
    {
        var note = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Notes[0];
        return new SelectedItem(BeatPosition.Of(note.Beat), (int)note.String);
    }
}
