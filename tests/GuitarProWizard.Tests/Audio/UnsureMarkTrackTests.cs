using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Tests.Editing;
using static GuitarProWizard.Tests.Audio.UnsureSongs;

namespace GuitarProWizard.Tests.Audio;

/// <summary>R11-VU08-001: a mark whose note goes to another track goes with it, and Undo puts the old list back.</summary>
public class UnsureMarkTrackTests
{
    // Track A has chords on both sides of the split pitch and a second voice; track B stays.
    private const string Song = "\\title \"T\" . \\track \"A\" \\instrument 25 \\voice :2 (0.6 0.1) (2.6 3.1) | \\voice 5.5.1 | "
        + "\\track \"B\" \\instrument 25 \\voice :1 7.4 |";

    private const string TwoTunings = "\\title \"T\" . \\track \"A\" \\instrument 25 :2 3.6 5.6 | "
        + "\\track \"B\" \\instrument 33 \\tuning G2 D2 A1 E1 :2 12.4 14.4 |";

    private const int MiddleC = 60;

    /// <summary>The change keeps every mark, each on a note of the same pitch and start; Undo gives the list and the song back, Redo the new list.</summary>
    private static void AssertMarksGoAlong(EditorScreen screen, Func<EditResult> change)
    {
        var before = Marks(screen);
        var sounds = Marked(screen).Select(EditorCursor.SoundOf).Order().ToList();
        var song = EditTestHelper.SavedContent(screen.Score);

        var result = change();

        Assert.True(result.Success, result.Message);
        var after = Marks(screen);
        var marked = Marked(screen);
        Assert.Equal(sounds, marked.Select(EditorCursor.SoundOf).Order());
        Assert.Equal(before.Select(mark => (mark.Bar, mark.TickInBar)).Order(), after.Select(mark => (mark.Bar, mark.TickInBar)).Order());
        AssertNextReachesEach(screen);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Marks(screen));
        Assert.Equal(song, EditTestHelper.SavedContent(screen.Score));
        Assert.True(screen.Redo().Success);
        Assert.Equal(after, Marks(screen));
    }

    private static void AssertNextReachesEach(EditorScreen screen)
    {
        var reached = Marks(screen).Select(_ => screen.Review!.Next()!).ToList();
        Assert.Equal(reached.Count, reached.Distinct().Count());
        foreach (var mark in reached)
        {
            screen.GoToMark(mark);
            Assert.Equal(mark.Track, screen.Cursor.Track);
        }
    }

    private static List<int> TracksOfMarks(EditorScreen screen) => [.. Marks(screen).Select(mark => mark.Track).Order()];

    /// <summary>Unsure: the low and the high note of the first chord, the high one of the second, the second voice and the note of track B.</summary>
    private static EditorScreen OpenSong()
    {
        var score = TestSongs.FromAlphaTex(Song);
        var first = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes.OrderBy(note => note.RealValue).ToList();
        var secondHigh = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Notes.OrderBy(note => note.RealValue).Last();
        return Open(score, first[0], first[1], secondHigh, NoteAt(score, 0, 0, voice: 1), NoteAt(score, 0, 0, track: 1));
    }

    [Fact]
    public void SplitChordByPitch_TakesTheMarksOfTheHighNotesToTheNewTrack()
    {
        using var screen = OpenSong();

        AssertMarksGoAlong(screen, () => screen.Apply(new SplitChordByPitchCommand(0, MiddleC)));

        Assert.Equal([0, 0, 1, 1, 2], TracksOfMarks(screen));
    }

    [Fact]
    public void SplitVoicesIntoTracks_TakesTheMarkOfTheSecondVoiceAlong()
    {
        using var screen = OpenSong();

        AssertMarksGoAlong(screen, () => screen.Apply(new SplitVoicesIntoTracksCommand(0)));

        Assert.Equal([0, 0, 0, 1, 2], TracksOfMarks(screen));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void MoveToTrack_TakesTheMarkWithTheNote(int beat)
    {
        var score = TestSongs.FromAlphaTex(TwoTunings);
        using var screen = Open(score, NoteAt(score, 0, 0), NoteAt(score, 0, 1), NoteAt(score, 0, 1, track: 1));
        var moving = NoteAt(score, 0, beat);
        var model = RollModel.Build(screen.Score, 0, 0);
        var item = new SelectedItem(BeatPosition.Of(moving.Beat), Selection.NoteKey(moving));
        var move = RollOperations.MoveToTrack(screen.Score, model, [item], 1);
        Assert.True(move.Command is not null, move.Refusal);

        AssertMarksGoAlong(screen, () => screen.Apply(move.Command!));

        Assert.Equal([0, 1, 1], TracksOfMarks(screen));
    }

    [Fact]
    public void MergeTracksAsVoices_WithTwoTunings_KeepsEveryNoteUnsure()
    {
        var score = TestSongs.FromAlphaTex(TwoTunings);
        using var screen = Open(score, NoteAt(score, 0, 0), NoteAt(score, 0, 0, track: 1), NoteAt(score, 0, 1, track: 1));

        AssertMarksGoAlong(screen, () => screen.Apply(new MergeTracksAsVoicesCommand([0, 1])));

        Assert.Equal([0, 0, 0], TracksOfMarks(screen));
    }
}
