using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>The same drum twice in one beat (or one pitch twice in a piano chord) does not block its bar or the bars beside it (R6-U05-002, R6-U05-003).</summary>
public class RollDoubleHitTests
{
    private const int Quarter = 960;
    private const int Eighth = 480;
    private const int BarTicks = 4 * Quarter;
    private const int Kick = 36;
    private const int Snare = 38;
    private const string Drums = "\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 (36 36) r (36 36) r | r r r r | 38 r r r |";
    private const string Triple = "\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 (36 36 36) r r r | r r r r |";
    private const string Keys = "\\title \"T\" . \\track \"Keys\" \\instrument 0 :4 (c4 c4) r r r | r r r r |";

    private static EditorScreen Open(string alphaTex) => new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    private static RollModel ModelOf(EditorScreen screen) => RollModel.Build(screen.Score, 0, 0);

    private static List<RollNote> Notes(EditorScreen screen) =>
        [.. ModelOf(screen).NotesIn(0, ModelOf(screen).Time.SongEnd, 0, 127).OrderBy(note => note.Start).ThenBy(note => note.Pitch)];

    private static string Text(EditorScreen screen) => string.Join(" ", Notes(screen).Select(note => $"{note.Start}+{note.WrittenTicks}:{note.Pitch}"));

    private static EditResult Change(EditorScreen screen, IReadOnlyList<SelectedItem> removals, params RollNoteChange[] additions)
    {
        var command = new RollChangeCommand(0, 0, 0, removals, additions, "Change", Eighth);
        var result = command.Apply(screen.Score);
        if (result.Success)
        {
            command.Undo(screen.Score);
            EditTestHelper.AssertUndoRestoresBytes(screen.Score, command);
            Assert.True(screen.Apply(command).Success);
        }

        return result;
    }

    private static RollNoteChange New(long start, int pitch) => new(start, Quarter, Quarter, pitch);

    private static int KicksAt(EditorScreen screen, long start) => Notes(screen).Count(note => note.Start == start && note.Pitch == Kick);

    [Theory]
    [InlineData(Eighth)]
    [InlineData(BarTicks)]
    public void AddingAnotherHit_Works_AndBothKicksStay(long start)
    {
        var screen = Open(Drums);

        var result = Change(screen, [], New(start, Snare));

        Assert.True(result.Success, result.Message);
        Assert.Equal(2, KicksAt(screen, 0));
        Assert.Equal(2, KicksAt(screen, 2 * Quarter));
        Assert.Single(Notes(screen), note => note.Pitch == Snare && note.Start == start && note.Start < 2 * BarTicks);
    }

    [Fact]
    public void MovingAndDeletingAnotherHit_Works()
    {
        var screen = Open(Drums);
        Assert.True(Change(screen, [], New(Quarter, Snare)).Success);
        var snare = Notes(screen).Single(note => note.Pitch == Snare && note.Start < BarTicks);

        var moved = Change(screen, [snare.Item], new RollNoteChange(3 * Quarter, Quarter, Quarter, Snare, snare.Item));

        Assert.True(moved.Success, moved.Message);
        var deleted = Change(screen, [Notes(screen).Single(note => note.Pitch == Snare && note.Start < BarTicks).Item]);
        Assert.True(deleted.Success, deleted.Message);
        Assert.Equal(4, Notes(screen).Count(note => note.Pitch == Kick));
    }

    [Fact]
    public void AKickDrawnOnAKick_IsStillRefused()
    {
        var screen = Open(Drums);

        var result = Change(screen, [], New(0, Kick));

        Assert.False(result.Success);
        Assert.Contains("hits of the same drum", result.Message);
        Assert.Contains("Remove duplicate notes", result.Message);
    }

    [Fact]
    public void AKickAddedWhileBothLongKicksRing_ShortensThem()
    {
        var screen = Open(Drums);
        var ringing = Notes(screen).Where(note => note.Start == 0).ToList();
        var shortened = ringing.Select(note => new RollNoteChange(0, Eighth, Eighth, note.Pitch, note.Item, WrittenStart: 0));

        // What every tool does to the notes a new one of their pitch runs into: both are shortened where they stand.
        var result = Change(screen, [.. ringing.Select(note => note.Item)], [New(Eighth, Kick), .. shortened]);

        Assert.True(result.Success, result.Message);
        Assert.Equal(2, KicksAt(screen, 0));
        Assert.Equal(1, KicksAt(screen, Eighth));
    }

    [Fact]
    public void OnAPiano_OnePitchTwiceInAChord_DoesNotBlockTheBar()
    {
        var screen = Open(Keys);

        var result = Change(screen, [], New(Eighth, 64));

        Assert.True(result.Success, result.Message);
        Assert.Equal($"0+{Eighth}:60 0+{Eighth}:60 {Eighth}+{Quarter}:64", Text(screen));
    }

    [Fact]
    public void RemoveDuplicates_OfThreeEqualHits_LeavesTheLoudest()
    {
        var screen = Open(Triple);
        var hits = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes;
        NotePerformances.Set(hits[0], new NotePerformance(Velocity: 60));
        NotePerformances.Set(hits[1], new NotePerformance(Velocity: 120));
        NotePerformances.Set(hits[2], new NotePerformance(Velocity: 90));

        var result = RollOperations.RemoveDuplicates(screen.Score, ModelOf(screen), []);

        Assert.False(result.IsRefused, result.Refusal);
        EditTestHelper.AssertUndoRestoresBytes(screen.Score, result.Command!);
        var applied = screen.Apply(result.Command!);
        Assert.True(applied.Success, applied.Message);
        Assert.Equal(120, Assert.Single(Notes(screen)).Velocity);
    }

    [Theory]
    [InlineData(35, 0, 110, 0)] // after Quantize: a loud hit and the soft bounce that is the longer one, on one place
    [InlineData(100, -60, 100, 0)] // equally loud: the hit that sounds where it is written stays
    public void RemoveDuplicates_AfterAPadFiredTwice_LeavesTheHitThatCounts(int firstVelocity, int firstOffset, int secondVelocity, int secondOffset)
    {
        var screen = Open(Triple);
        var hits = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes;
        NotePerformances.Set(hits[0], new NotePerformance(Velocity: firstVelocity, OffsetTicks: firstOffset, LengthTicks: Quarter));
        NotePerformances.Set(hits[1], new NotePerformance(Velocity: secondVelocity, OffsetTicks: secondOffset));
        NotePerformances.Set(hits[2], new NotePerformance(Velocity: 1));

        var result = RollOperations.RemoveDuplicates(screen.Score, ModelOf(screen), []);

        Assert.True(screen.Apply(result.Command!).Success);
        var left = Assert.Single(Notes(screen));
        Assert.Equal((secondVelocity, (long)secondOffset), (left.Velocity, left.Start - left.WrittenStart));
    }

    [Fact]
    public void RemoveDuplicates_OfASelectedDoubleHit_LeavesOne()
    {
        var screen = Open(Drums);

        var result = RollOperations.RemoveDuplicates(screen.Score, ModelOf(screen), [Notes(screen)[0].Item]);

        Assert.False(result.IsRefused, result.Refusal);
        Assert.True(screen.Apply(result.Command!).Success);
        Assert.Equal(1, KicksAt(screen, 0));
        Assert.Equal(2, KicksAt(screen, 2 * Quarter));
    }

    [Fact]
    public void ALineInTheLane_ThatCrossesBothHits_PaintsAndSetsThem()
    {
        var screen = Open(Drums);
        var model = ModelOf(screen);
        var view = new RollViewport { Width = 900, Height = 400, LaneHeight = 100 };
        view.SetSong(model.Time);
        var item = Notes(screen)[0].Item;
        (SelectedItem, int)[] preview = [(item, 30), (item, 30)];

        var input = new RollPaintInput(model, view, RollColours.Light, new HashSet<SelectedItem>(), 0, RollRulerMarks.None, LanePreview: preview);
        using var picture = RollPainter.Render(input);
        var result = screen.Apply(new SetVelocitiesCommand(preview));

        Assert.True(result.Success, result.Message);
        Assert.Equal([30, 30], Notes(screen).Where(note => note.Start == 0).Select(note => note.Velocity));
    }

    [Fact]
    public void SnapToScale_OnAChordWithOnePitchTwice_DoesNotFail()
    {
        var screen = Open(Keys);
        var scale = new RollScaleView(RollScaleMode.Chosen, RollScale.MajorOn(2));

        var result = RollOperations.SnapToScale(screen.Score, ModelOf(screen), [.. Notes(screen).Select(note => note.Item)], scale);

        Assert.False(result.IsRefused, result.Refusal);
        Assert.True(screen.Apply(result.Command!).Success);
    }
}
