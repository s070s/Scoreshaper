using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>What every stage 2 mark test shares: a song with a guitar and a drum track, selections of beats, and "apply, save, reopen, undo, same file".</summary>
public static class Stage2MarkHelper
{
    public const int GuitarTrack = 0;
    public const int DrumTrack = 1;

    /// <summary>One guitar bar of four notes (string 6, frets 5 to 8) and one drum bar of four hits.</summary>
    public const string GuitarAndDrums =
        "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | \\track \"D\" \\instrument percussion :4 42 38 42 38 |";

    public static Score Song() => TestSongs.FromAlphaTex(GuitarAndDrums);

    public static SelectedItem Beat(int track, int bar, int beat) => new(new BeatPosition(track, 0, bar, 0, beat), null);

    public static List<SelectedItem> Beats(int track, params int[] beats) => [.. beats.Select(beat => Beat(track, 0, beat))];

    public static Note NoteAt(Score score, int track, int beat) => score.Tracks[track].Staves[0].Bars[0].Voices[0].Beats[beat].Notes[0];

    /// <summary>
    /// Applies the command, saves as Guitar Pro and reopens: <paramref name="read"/> must give the same text for the song and the reopened song (the mark
    /// survives a save). Then undoes it: the saved content must be as before the apply. The ids of notes and chord diagrams come from alphaTab's shared
    /// counters, so the reopened song is compared by what <paramref name="read"/> reads, and the undo by the entries of a save of the same song object.
    /// Returns what <paramref name="read"/> gave after the apply.
    /// </summary>
    public static string AssertKeptByASaveAndUndoneByUndo(Score score, IEditCommand command, Func<Score, string> read)
    {
        var before = EditTestHelper.SavedContent(score);
        var result = command.Apply(score);
        Assert.True(result.Success, result.Message);

        string applied = read(score);
        Assert.Equal(applied, read(TestSongs.RoundTrip(score)));

        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        return applied;
    }
}
