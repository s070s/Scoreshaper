using System.Runtime.CompilerServices;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Music;

/// <summary>
/// A track's number in the song, as "#N" in track rules means it. A part holds only some of the song's tracks, numbered
/// again from 1, so its tracks remember their song number here; any other track uses its own position.
/// </summary>
public static class SongTrackNumbers
{
    private static readonly ConditionalWeakTable<Track, StrongBox<int>> Numbers = new();

    public static void Remember(Track track, int songTrackNumber) => Numbers.AddOrUpdate(track, new StrongBox<int>(songTrackNumber));

    public static int Of(Track track) => Numbers.TryGetValue(track, out var number) ? number.Value : (int)track.Index + 1;
}
