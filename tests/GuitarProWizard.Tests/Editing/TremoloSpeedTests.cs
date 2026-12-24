using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Tremolo marks 1, 2 and 3 are fixed speeds (eighth, sixteenth, thirty-second notes), as Guitar Pro plays them, whatever the length of the note.</summary>
public sealed class TremoloSpeedTests
{
    private const int Quarter = 960;
    private const int Eighth = Quarter / 2;
    private const int Sixteenth = Quarter / 4;
    private const int ThirtySecond = Quarter / 8;

    private static Beat BeatAt(Score score, int beat) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[beat];

    private static List<SelectedItem> Items(params int[] beats) => [.. beats.Select(beat => new SelectedItem(Beat(0, beat), null))];

    private static List<Melanchall.DryWetMidi.Interaction.Note> Strokes(Score score, long from, long to) =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes().Where(note => note.Time >= from && note.Time < to).OrderBy(note => note.Time)];

    /// <summary>Strokes every <paramref name="step"/> ticks from the start of the note; the last one ends where the note ends.</summary>
    private static void AssertStrokes(Score score, long start, long length, long step)
    {
        var strokes = Strokes(score, start, start + length);
        var expected = Enumerable.Range(0, (int)((length + step - 1) / step)).Select(index => start + (index * step)).ToList();

        Assert.Equal(expected, strokes.Select(note => note.Time));
        Assert.Equal(start + length, strokes[^1].Time + strokes[^1].Length);
    }

    private static Score Marked(string bars, int marks, int beat = 0)
    {
        var score = TestSongs.FromAlphaTex(Song(bars));
        BeatAt(score, beat).TremoloPicking = new TremoloPickingEffect { Marks = marks };
        return score;
    }

    [Theory]
    [InlineData("5.6.1 |", 4 * Quarter)]
    [InlineData("5.6.2 r.2 |", 2 * Quarter)]
    [InlineData("5.6.4 r r r |", Quarter)]
    [InlineData("5.6.8 r.8 r.4 r.2 |", Eighth)]
    public void SixteenthTremolo_WritesTheSameMarkOnEveryLength_AndPlaysSixteenths(string bars, int length)
    {
        var score = TestSongs.FromAlphaTex(Song(bars));

        var result = new TremoloCommand(Items(0), Duration.Sixteenth).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(2, BeatAt(score, 0).TremoloPicking!.Marks);
        AssertStrokes(score, 0, length, Sixteenth);
        var reopened = TestSongs.RoundTrip(score);
        Assert.Equal(2, BeatAt(reopened, 0).TremoloPicking!.Marks);
        AssertStrokes(reopened, 0, length, Sixteenth);
    }

    [Fact]
    public void AFileWithAQuarterMarkOnAWholeNote_PlaysSixteenStrokes_AndKeepsTheMark()
    {
        var score = TestSongs.RoundTrip(Marked("5.6.1 |", marks: 2));

        Assert.Equal(16, Strokes(score, 0, 4 * Quarter).Count);
        Assert.Equal(2, BeatAt(score, 0).TremoloPicking!.Marks);
    }

    [Theory]
    [InlineData("5.6.2{d} r.4 |", 2, 3 * Quarter, Sixteenth)]
    [InlineData("5.6.2{d} r.4 |", 3, 3 * Quarter, ThirtySecond)]
    [InlineData("5.6.4{d} r.8 r.2 |", 2, Quarter + Eighth, Sixteenth)]
    [InlineData("5.6.4{d} r.8 r.2 |", 3, Quarter + Eighth, ThirtySecond)]
    [InlineData("5.6.8{tu 3} r.8{tu 3} r.8{tu 3} r.4 r.2 |", 3, Quarter / 3, ThirtySecond)]
    // Longer than one stroke but shorter than two: two strokes.
    [InlineData("5.6.8{tu 3} r.8{tu 3} r.8{tu 3} r.4 r.2 |", 2, Quarter / 3, Quarter / 6)]
    public void DottedAndTripletNotes_AreStruckAtTheSpeed_AndTheLastStrokeEndsWithTheNote(string bars, int marks, int length, int step)
    {
        var score = Marked(bars, marks);

        AssertStrokes(score, 0, length, step);
        Assert.Equal(marks, BeatAt(score, 0).TremoloPicking!.Marks);
    }

    [Fact]
    public void ANoteAsShortAsTheSpeed_IsOnePlainStroke_AndTheNextNoteOfTheSamePitchStays()
    {
        var score = Marked("5.6.8 5.6.8 r.4 r.2 |", marks: 1);

        var notes = Strokes(score, 0, Quarter);

        Assert.Equal([(0L, (long)Eighth), (Eighth, Eighth)], notes.Select(note => (note.Time, note.Length)));
    }

    [Fact]
    public void InASwungBar_TheStrokesFillTheLongAndTheShortNote()
    {
        var score = TestSongs.FromAlphaTex(Song("5.6.8 5.6.8 r.4 r.2 |"));
        score.MasterBars[0].TripletFeel = TripletFeel.Triplet8th;
        BeatAt(score, 0).TremoloPicking = new TremoloPickingEffect { Marks = 3 };
        BeatAt(score, 1).TremoloPicking = new TremoloPickingEffect { Marks = 3 };

        AssertStrokes(score, 0, 2 * Quarter / 3, ThirtySecond);
        AssertStrokes(score, 2 * Quarter / 3, Quarter / 3, ThirtySecond);
    }

    [Fact]
    public void Tremolo_OnAGraceNoteSelectedWithItsMainNote_MarksTheMainNoteOnly()
    {
        var score = TestSongs.FromAlphaTex(Song("3.6{gr} 5.6.4 r r r |"));
        var before = EditTestHelper.SavedContent(score);
        var command = new TremoloCommand(Items(0, 1), Duration.Sixteenth);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.True(string.IsNullOrEmpty(result.Message), result.Message);
        Assert.Null(BeatAt(score, 0).TremoloPicking);
        Assert.Equal(2, BeatAt(score, 1).TremoloPicking!.Marks);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Tremolo_OnAGraceNoteAlone_IsRefused()
    {
        var score = TestSongs.FromAlphaTex(Song("3.6{gr} 5.6.4 r r r |"));

        var result = new TremoloCommand(Items(0), Duration.Sixteenth).Apply(score);

        Assert.False(result.Success);
        Assert.Contains("grace note", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DrumRoll_OnABarWithAFlam_MarksTheBigHitsOnly()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 38{gr} 38 38 r r |");
        var all = Items(0, 1, 2);

        var result = new DrumRollCommand(all, Duration.Sixteenth, isOn: true).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal([false, true, true], Enumerable.Range(0, 3).Select(beat => BeatAt(score, beat).TremoloPicking is not null));
    }

    [Theory]
    [InlineData("8", 1)]
    [InlineData("8", 3)]
    [InlineData("2", 1)]
    [InlineData("2", 2)]
    [InlineData("1", 3)]
    public void PianoRollEdits_KeepTheMarks_SoTheStrokesKeepTheirSpeed(string length, int marks)
    {
        string bars = length switch
        {
            "8" => "5.6.8 7.6.8 r.4 r.2 | r.1 |",
            "2" => "5.6.2 7.6.4 r.4 | r.1 |",
            _ => "5.6.1 | 7.6.4 r r r |",
        };
        var screen = new EditorScreen(new EditorSong(Marked(bars, marks), "", SongPlace.New, [], []));
        var context = new RollKeyContext(0, 0, 0, false, Sixteenth, false);
        int step = Eighth >> (marks - 1);

        for (int round = 0; round < 3; round++)
        {
            var other = Model(screen).NotesInBar(length == "1" ? 1 : 0).Last(note => note.Pitch != 45);
            Done(screen, RollOperations.Transpose(screen.Score, Model(screen), [other.Item], 1).Command!);
        }

        AssertStillMarked(screen, marks, step);

        if (length != "1")
        {
            var picked = Model(screen).NotesInBar(0).Single(note => note.Pitch == 45);
            Done(screen, RollOperations.SetLength(screen.Score, Model(screen), [picked.Item], length == "8" ? Sixteenth : Eighth).Command!);
            AssertStillMarked(screen, marks, step);
        }

        var moved = Model(screen).NotesInBar(0).First(note => note.Pitch == 45);
        Done(screen, RollKeyEdits.MoveInTime(Model(screen), [moved.Item], context, 1, byBeat: false).Command!);
        AssertStillMarked(screen, marks, step);
        TestSongs.RoundTrip(screen.Score);
    }

    private static RollModel Model(EditorScreen screen) => RollModel.Build(screen.Score, 0, 0);

    private static void Done(EditorScreen screen, IEditCommand command)
    {
        var result = screen.Apply(command);
        Assert.True(result.Success, result.Message);
    }

    /// <summary>Every beat of the tremolo note has the marks it had, and its strokes are <paramref name="step"/> ticks apart.</summary>
    private static void AssertStillMarked(EditorScreen screen, int marks, int step)
    {
        var beats = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Where(beat => beat.Notes.Any(note => note.RealValue == 45)).ToList();
        Assert.All(beats, beat => Assert.Equal(marks, beat.TremoloPicking?.Marks));
        var strokes = Strokes(screen.Score, 0, 4 * Quarter).Where(note => note.NoteNumber == 45).ToList();
        Assert.NotEmpty(strokes);
        Assert.All(strokes.SkipLast(1), note => Assert.Equal(step, note.Length));
    }
}
