using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The songs and helpers of the lower-staff tests (R1-C09-006).</summary>
internal static class LowerStaffSongs
{
    public const int Upper = 0;
    public const int Lower = 1;

    // Split at middle C: each staff keeps the beats, with a rest where the other staff has the note.
    public const string Piano = "\\title \"P\" \\tempo 120 . \\track \"Piano\" \\instrument 0 :4 c5 c3 e4 g2 | c5 c3 e4 g2 |";

    public static EditorScreen OpenPiano(string song = Piano)
    {
        var score = TestSongs.FromAlphaTex(song);
        Assert.True(new SetStavesCommand(0, true).Apply(score).Success);
        return Open(score);
    }

    public static EditorScreen Open(Score score) => new(new EditorSong(score, "", SongPlace.New, [], []));

    public static Beat BeatAt(EditorScreen screen, int staff, int bar, int beat) => screen.Score.Tracks[0].Staves[staff].Bars[bar].Voices[0].Beats[beat];

    /// <summary>Puts the cursor on a beat of the lower staff, as a click does.</summary>
    public static void GoLower(EditorScreen screen, int bar = 0, int beat = 0) =>
        screen.Cursor.MoveTo(BeatAt(screen, Lower, bar, beat), StaffKind.Standard, null, null);

    /// <summary>The sounding pitches of a bar's first voice, beat by beat; "-" for a rest.</summary>
    public static string Notes(EditorScreen screen, int staff, int bar, int track = 0) =>
        string.Join(" ", screen.Score.Tracks[track].Staves[staff].Bars[bar].Voices[0].Beats
            .Select(beat => beat.Notes.Count == 0 ? "-" : string.Join("+", beat.Notes.Select(note => (int)note.RealValue))));
}
