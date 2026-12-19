using System.Runtime.CompilerServices;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The colour a person gave a track: one of the eight colours the piano roll already uses for tracks (<see cref="RollTrackColours"/>), kept as its number 0 to 7.
/// It is used in the track's name box of the strip, its row of the overview and the notes of the roll. Like the pitch ranges (<see cref="TrackRanges"/>), a colour
/// lives beside the notes and not in the song: a Guitar Pro or MIDI file does not keep it here, so it is kept in track-colours.json next to settings.json under the
/// file's path (<see cref="TrackColourStore"/>). A track that was given no colour has none (<see cref="Of"/> is null).
/// </summary>
public static class TrackColours
{
    /// <summary>The words of the eight colours, in the order of the roll's palette.</summary>
    public static IReadOnlyList<string> Names { get; } = ["Green", "Purple", "Teal", "Pink", "Olive", "Brown", "Slate", "Lime"];

    private static readonly ConditionalWeakTable<Track, Box> Table = [];

    private static TrackColourStore? store;

    /// <summary>The colours kept for saved files. Tests give it a folder of their own.</summary>
    public static TrackColourStore Store
    {
        get => store ??= new TrackColourStore();
        set => store = value;
    }

    /// <summary>The number (0 to 7) of the colour the track was given, or null when it has none.</summary>
    public static int? Of(Track track) => Table.TryGetValue(track, out var box) ? box.Colour : null;

    /// <summary>Gives the track the colour with this number; null takes the colour away. A number outside the eight throws (the caller checks it).</summary>
    public static void Set(Track track, int? colour)
    {
        if (colour is { } number && (number < 0 || number >= Names.Count))
        {
            throw new ArgumentOutOfRangeException(nameof(colour), $"A track colour is a number from 0 to {Names.Count - 1}.");
        }

        Table.Remove(track);
        if (colour is not null)
        {
            Table.Add(track, new Box(colour.Value));
        }
    }

    /// <summary>The tracks of the score that were given a colour.</summary>
    public static IEnumerable<Track> WithColour(Score score) => score.Tracks.Where(track => Of(track) is not null);

    private sealed record Box(int Colour);
}
