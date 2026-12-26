using System.Runtime.CompilerServices;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Music;

/// <summary>
/// The tracks the "Keep tracks" rule chose in the song as it was loaded. The track changes that run before the cut may rename, remove,
/// reorder or copy tracks, so a rule matched afterwards could miss a kept track (a rename) or take another one. The kept tracks are marked
/// before the changes, a copy of a score keeps the marks (see ScoreCopier.DeepCopy), and the result is read from the marks.
/// </summary>
public static class KeptTracks
{
    private static readonly ConditionalWeakTable<Score, object> MarkedScores = new();
    private static readonly ConditionalWeakTable<Track, object> MarkedTracks = new();

    /// <summary>Marks the tracks at these indexes as kept; from now on <see cref="Select"/> answers from the marks.</summary>
    public static void Mark(Score score, IEnumerable<int> trackIndexes)
    {
        MarkedScores.AddOrUpdate(score, score);
        foreach (int index in trackIndexes)
        {
            MarkedTracks.AddOrUpdate(score.Tracks[index], score);
        }
    }

    /// <summary>Marks a track that a change made from kept tracks (for example a merge of tracks of which one is kept).</summary>
    public static void MarkTrack(Track track) => MarkedTracks.AddOrUpdate(track, track);

    public static bool IsKept(Track track) => MarkedTracks.TryGetValue(track, out _);

    /// <summary>A copy of a score has the same tracks in the same places, so the marks follow.</summary>
    public static void CopyMarks(Score from, Score copy)
    {
        // Every copy of a score comes through here, so the remembered families follow too.
        SongFamilies.CopyTo(from, copy);
        if (!MarkedScores.TryGetValue(from, out _))
        {
            return;
        }

        var kept = Enumerable.Range(0, Math.Min(from.Tracks.Count, copy.Tracks.Count)).Where(index => IsKept(from.Tracks[index]));
        Mark(copy, kept);
    }

    /// <summary>
    /// The note for a song in which a quoted name of the rule found no track while tracks are left out; nothing when every
    /// track is saved or none is (the song is skipped then, with its own reason).
    /// </summary>
    public static IEnumerable<string> NotFoundNotes(Score score, TrackRule rule)
    {
        var missing = rule.NamesWithoutTrack(score);
        var kept = rule.Select(score).ToHashSet();
        if (missing.Count == 0 || kept.Count == 0 || kept.Count == score.Tracks.Count)
        {
            yield break;
        }

        string names = string.Join(" or ", missing.Select(name => $"\"{name}\""));
        var saved = score.Tracks.Where((_, index) => kept.Contains(index)).Select(track => track.Name);
        var leftOut = score.Tracks.Where((_, index) => !kept.Contains(index)).Select(track => track.Name);
        yield return $"Keep tracks: no track here is called {names}. Saved: {string.Join(", ", saved)}. Left out: {string.Join(", ", leftOut)}.";
    }

    /// <summary>0-based indexes of the kept tracks in score order: the marked ones when the score was marked, otherwise the ones the rule matches.</summary>
    public static IReadOnlyList<int> Select(Score score, TrackRule rule)
    {
        if (!MarkedScores.TryGetValue(score, out _))
        {
            return rule.Select(score);
        }

        return Enumerable.Range(0, score.Tracks.Count).Where(index => IsKept(score.Tracks[index])).ToList();
    }
}
