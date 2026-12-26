using System.Runtime.CompilerServices;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Music;

/// <summary>
/// A track's family in the whole song. A singer is partly known by the words under the notes, and a part may hold too few of them
/// (or none, with Lyrics off), so the tracks of a part remember the song's answer; any other track is judged by itself.
/// </summary>
public static class SongFamilies
{
    private static readonly ConditionalWeakTable<Track, StrongBox<InstrumentFamily>> Families = new();

    /// <summary>Gives each track the family at the same place of the list.</summary>
    public static void Remember(Score score, IReadOnlyList<InstrumentFamily> families)
    {
        for (int index = 0; index < Math.Min(score.Tracks.Count, families.Count); index++)
        {
            Families.AddOrUpdate(score.Tracks[index], new StrongBox<InstrumentFamily>(families[index]));
        }
    }

    /// <summary>For a track that a change made into another instrument: renamed or merged.</summary>
    public static void Forget(Track track) => Families.Remove(track);

    public static InstrumentFamily Of(Track track) => Families.TryGetValue(track, out var family) ? family.Value : InstrumentFamilies.Of(track);

    /// <summary>A copy of a score has the same tracks in the same places, so what is remembered follows.</summary>
    public static void CopyTo(Score from, Score copy)
    {
        for (int index = 0; index < Math.Min(from.Tracks.Count, copy.Tracks.Count); index++)
        {
            if (Families.TryGetValue(from.Tracks[index], out var family))
            {
                Families.AddOrUpdate(copy.Tracks[index], family);
            }
        }
    }
}
