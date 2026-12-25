using AlphaTab.Model;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Audio;

/// <summary>Songs with unsure notes, opened in the editor, and what the tests of the marks read from them.</summary>
internal static class UnsureSongs
{
    // Added to the pitch for "heard as", so a test sees that it moves with the pitch.
    public const int HeardAbove = 12;

    public static Note NoteAt(Score score, int bar, int beat, int track = 0, int staff = 0, int voice = 0) =>
        score.Tracks[track].Staves[staff].Bars[bar].Voices[voice].Beats[beat].Notes[0];

    public static NoteMark MarkOf(Note note)
    {
        var bar = note.Beat.Voice.Bar;
        int pitch = EditorCursor.SoundOf(note);
        int stringNumber = note.IsStringed ? (int)note.String : 0;
        return new NoteMark((int)bar.Staff.Track.Index, (int)bar.Index, (int)note.Beat.PlaybackStart, pitch, stringNumber, Sure: false, pitch + HeardAbove, AfterBend: false);
    }

    public static EditorScreen Open(Score score, params Note[] unsure)
    {
        var check = new AudioCheck(Checked: false, unsure.Select(MarkOf).ToList());
        return new EditorScreen(new EditorSong(score, "", SongPlace.New, [], [], check));
    }

    public static List<NoteMark> Marks(EditorScreen screen) => [.. screen.Review!.UnsureNotes];

    /// <summary>The note each mark stands on; every mark must stand on one, with its pitch and string.</summary>
    public static List<Note> Marked(EditorScreen screen)
    {
        var notes = new List<Note>();
        foreach (var mark in screen.Review!.UnsureNotes)
        {
            var note = AudioReview.FindNote(screen.Score, mark);
            Assert.True(note is not null, $"No note for {mark}");
            Assert.Equal(EditorCursor.SoundOf(note), mark.Pitch);
            Assert.Equal(note.IsStringed ? (int)note.String : 0, mark.String);
            Assert.Equal(mark.Pitch + HeardAbove, mark.HeardAsPitch);
            notes.Add(note);
        }

        return notes;
    }

    /// <summary>The marks stand on exactly these note objects.</summary>
    public static void AssertMarked(EditorScreen screen, params Note[] expected)
    {
        var marked = Marked(screen);
        Assert.Equal(expected.Length, marked.Count);
        Assert.All(expected, note => Assert.Contains(marked, other => ReferenceEquals(other, note)));
    }
}
