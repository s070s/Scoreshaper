using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Tests.Tracks;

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
    /// The song with the drum list of a new drum track (Guitar Pro's standard list, which holds the half-open hi-hat and the rim shot) on the drum tracks (all of
    /// them, or the tracks numbered), each hit kept on its own drum. An alphaTex song only lists the drums it uses.
    /// </summary>
    public static Score WithStandardDrumList(Score score, params int[] tracks)
    {
        var donor = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 5.6 |"), "", SongPlace.New, [], []));
        Assert.True(donor.Apply(new AddTrackCommand(InstrumentFamily.Drums, 0, "Donor")).Success);
        var standard = donor.Score.Tracks[1].PercussionArticulations.ToList();
        foreach (var track in score.Tracks.Where(track => track.IsPercussion && (tracks.Length == 0 || tracks.Contains((int)track.Index))))
        {
            var own = track.PercussionArticulations.ToList();
            var hits = track.Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes).ToList();
            var newPlaces = hits.Select(hit => standard.FindIndex(drum => drum.Id == own[(int)hit.PercussionArticulation].Id)).ToList();
            track.PercussionArticulations.Clear();
            standard.ForEach(track.PercussionArticulations.Add);
            for (int index = 0; index < hits.Count; index++)
            {
                hits[index].PercussionArticulation = newPlaces[index];
            }
        }

        return score;
    }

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
