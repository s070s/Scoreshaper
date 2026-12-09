using System.Runtime.CompilerServices;
using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>The lowest and highest MIDI pitch a track is meant to play (both inclusive).</summary>
public sealed record PitchRange(int Low, int High)
{
    /// <summary>"" when the range is two MIDI notes in order, else the sentence that says why not.</summary>
    public string Problem() =>
        Low < MusicLimits.LowestMidiNumber || High > MusicLimits.HighestMidiNumber || Low > High
            ? $"The lowest note must not be above the highest, both between {NoteNames.ToName(MusicLimits.LowestMidiNumber)} and {NoteNames.ToName(MusicLimits.HighestMidiNumber)}."
            : "";

    public bool Contains(int pitch) => pitch >= Low && pitch <= High;

    /// <summary>"E2 to E6".</summary>
    public string Words => $"{NoteNames.ToName(Low)} to {NoteNames.ToName(High)}";
}

/// <summary>
/// The playable range of each track. A track that was given a range (<see cref="Set"/>) has it; any other pitched track has the default of its
/// instrument family (<see cref="DefaultOf"/>); a drum track has none. The range does not change the song: notes outside it are drawn red
/// (<see cref="EditorOverlay"/>) and an edit that moves notes outside it says so (<see cref="Warning"/>). Like the per-note MIDI values (<see cref="NotePerformances"/>),
/// a range lives beside the notes (alphaTab's Track has no room for it): Guitar Pro and MIDI files cannot hold it, so a save writes it to
/// track-ranges.json next to settings.json under the file's path (<see cref="TrackRangeStore"/>) and opening that file reads it again.
/// </summary>
public static class TrackRanges
{
    // Default ranges by family: low and high MIDI pitch. Drums have none; "Other" allows everything.
    private static readonly Dictionary<InstrumentFamily, PitchRange> FamilyDefaults = new()
    {
        [InstrumentFamily.Guitars] = new(40, 88),
        [InstrumentFamily.Bass] = new(28, 67),
        [InstrumentFamily.Keys] = new(21, 108),
        [InstrumentFamily.Vocals] = new(48, 84),
        [InstrumentFamily.Strings] = new(36, 96),
        [InstrumentFamily.Winds] = new(40, 96),
        [InstrumentFamily.Synth] = new(24, 108),
        [InstrumentFamily.Other] = new(MusicLimits.LowestMidiNumber, MusicLimits.HighestMidiNumber),
    };

    private sealed class Box(PitchRange? value)
    {
        public PitchRange? Value { get; } = value;
    }

    private static readonly ConditionalWeakTable<Track, Box> Table = [];

    private static TrackRangeStore? store;

    /// <summary>The ranges kept for saved files. Tests give it a folder of their own.</summary>
    public static TrackRangeStore Store
    {
        get => store ??= new TrackRangeStore();
        set => store = value;
    }

    /// <summary>The range the person gave the track, or null when it has the default.</summary>
    public static PitchRange? Custom(Track track) => Table.TryGetValue(track, out var box) ? box.Value : null;

    /// <summary>Gives the track this range; null goes back to the default. A range with a problem throws (the caller checks it first with <see cref="PitchRange.Problem"/>).</summary>
    public static void Set(Track track, PitchRange? range)
    {
        string problem = range?.Problem() ?? "";
        if (problem.Length > 0)
        {
            throw new ArgumentOutOfRangeException(nameof(range), problem);
        }

        Table.Remove(track);
        if (range is not null)
        {
            Table.Add(track, new Box(range));
        }
    }

    /// <summary>The track's range: its own, else its family's (a stringed track reaches down to its lowest open string); null for a drum track.</summary>
    public static PitchRange? Of(Track track) => Custom(track) ?? DefaultOf(track);

    /// <summary>The default range of the track's instrument family; a stringed track's low end is its lowest open string (with the capo) when that is lower.</summary>
    public static PitchRange? DefaultOf(Track track)
    {
        if (track.IsPercussion)
        {
            return null;
        }

        var family = FamilyDefaults.GetValueOrDefault(InstrumentFamilies.Of(track), FamilyDefaults[InstrumentFamily.Other]);
        var staff = track.Staves[0];
        if (!staff.IsStringed || staff.Tuning.Count == 0)
        {
            return family;
        }

        int lowestString = (int)staff.Tuning.Min() + (int)staff.Capo;
        return lowestString < family.Low ? family with { Low = Math.Max(lowestString, MusicLimits.LowestMidiNumber) } : family;
    }

    /// <summary>The custom ranges as text for a test or a log ("0:36-88;1:-"); every track in order, "-" for the default.</summary>
    public static string Describe(Score score) =>
        string.Join(";", score.Tracks.Select(track => $"{track.Index}:{(Custom(track) is { } range ? $"{range.Low}-{range.High}" : "-")}"));

    internal static IEnumerable<Track> WithCustomRange(Score score) => score.Tracks.Where(track => Custom(track) is not null);
}
