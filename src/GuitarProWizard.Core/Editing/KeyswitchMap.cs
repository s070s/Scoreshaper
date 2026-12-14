using System.Runtime.CompilerServices;
using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// What a sample library wants as a keyswitch: for each playing technique or articulation, the MIDI note that picks its sound (<see cref="Entries"/>, in the
/// order of <see cref="NoteTechnique"/>), and the lead time (ticks before the note that the keyswitch note starts; a quarter note is 960).
/// Written as text for the tool dialog and the saved maps: "Palm Mute=C1, Staccato=D1".
/// </summary>
public sealed class KeyswitchMap
{
    /// <summary>The usual lead: a 10-tick keyswitch that ends one tick before the note (what the MIDI writer always did).</summary>
    public const int DefaultLeadTicks = 11;

    public const int ShortestLeadTicks = 2;
    public const int LongestLeadTicks = 960;

    /// <summary>The techniques a map can hold and the words for them in the text of a map (a tie plays no note of its own, so it has no keyswitch).</summary>
    public static readonly IReadOnlyList<(NoteTechnique Technique, string Words)> Techniques =
    [
        (NoteTechnique.HammerOnOrPullOff, "Hammer"),
        (NoteTechnique.Slide, "Slide"),
        (NoteTechnique.Bend, "Bend"),
        (NoteTechnique.Vibrato, "Vibrato"),
        (NoteTechnique.PalmMute, "Palm Mute"),
        (NoteTechnique.LetRing, "Let Ring"),
        (NoteTechnique.Staccato, "Staccato"),
        (NoteTechnique.Accent, "Accent"),
        (NoteTechnique.Ghost, "Ghost"),
        (NoteTechnique.Dead, "Dead"),
        (NoteTechnique.Harmonic, "Harmonic"),
    ];

    private KeyswitchMap(IReadOnlyList<(NoteTechnique Technique, int Pitch)> entries, int leadTicks)
    {
        Entries = entries;
        LeadTicks = leadTicks;
    }

    public IReadOnlyList<(NoteTechnique Technique, int Pitch)> Entries { get; }

    public int LeadTicks { get; }

    /// <summary>"Palm Mute=C1, Staccato=D1" (the lead time is not part of the text).</summary>
    public string Text => string.Join(", ", Entries.Select(entry => $"{WordsOf(entry.Technique)}={NoteNames.ToName(entry.Pitch)}"));

    /// <summary>The keyswitch note of the first technique in the map that the note has, or null when it has none of them.</summary>
    public int? PitchFor(Note note)
    {
        var has = NoteFilter.TechniquesOf(note);
        foreach (var (technique, pitch) in Entries)
        {
            if ((has & technique) != NoteTechnique.None)
            {
                return pitch;
            }
        }

        return null;
    }

    /// <summary>True when both maps give the same notes and have the same lead time.</summary>
    public bool SameAs(KeyswitchMap? other) => other is not null && other.Text == Text && other.LeadTicks == LeadTicks;

    /// <summary>Reads the text ("Palm Mute=C1, Staccato=D1"; the words in any letter case) with the lead time; the sentence says what is wrong, and an empty text is a map of no techniques.</summary>
    public static bool TryParse(string? text, int leadTicks, out KeyswitchMap map, out string error)
    {
        map = new KeyswitchMap([], leadTicks);
        error = leadTicks < ShortestLeadTicks || leadTicks > LongestLeadTicks ? $"The lead time is {ShortestLeadTicks} to {LongestLeadTicks} ticks (960 = one beat)." : "";
        var entries = new List<(NoteTechnique, int)>();
        string[] parts = error.Length > 0 ? [] : (text ?? "").Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (string part in parts)
        {
            string[] sides = part.Split('=', StringSplitOptions.TrimEntries);
            var known = Techniques.Where(entry => string.Equals(entry.Words, sides[0], StringComparison.OrdinalIgnoreCase)).ToList();
            int pitch = 0;
            bool isGood = sides.Length == 2 && known.Count > 0 && NoteNames.TryParse(sides[1], out pitch);
            if (!isGood)
            {
                error = $"\"{part}\": write a technique and a note, for example Palm Mute=C1. Techniques: {string.Join(", ", Techniques.Select(entry => entry.Words))}.";
                break;
            }

            if (entries.Exists(entry => entry.Item1 == known[0].Technique))
            {
                error = $"{known[0].Words} is in the map twice.";
                break;
            }

            entries.Add((known[0].Technique, pitch));
        }

        if (error.Length == 0)
        {
            map = new KeyswitchMap([.. entries.OrderBy(entry => entry.Item1)], leadTicks);
        }

        return error.Length == 0;
    }

    private static string WordsOf(NoteTechnique technique) => Techniques.First(entry => entry.Technique == technique).Words;
}

/// <summary>
/// The keyswitch map of each track. Like the pitch ranges and the per-note MIDI values it lives beside the notes (alphaTab's Track has no room for it): a song
/// without a map for a track has none, and the MIDI writer uses the usual lead time (<see cref="KeyswitchMap.DefaultLeadTicks"/>).
/// </summary>
public static class KeyswitchMaps
{
    private sealed class Box(KeyswitchMap value)
    {
        public KeyswitchMap Value { get; } = value;
    }

    private static readonly ConditionalWeakTable<Track, Box> Table = [];

    /// <summary>The track's map, or null when it has none.</summary>
    public static KeyswitchMap? Of(Track track) => Table.TryGetValue(track, out var box) ? box.Value : null;

    /// <summary>Gives the track this map; null takes it away.</summary>
    public static void Set(Track track, KeyswitchMap? map)
    {
        Table.Remove(track);
        if (map is not null)
        {
            Table.Add(track, new Box(map));
        }
    }

    /// <summary>The lead time the MIDI writer uses for the track's keyswitch notes.</summary>
    public static int LeadTicksOf(Track track) => Of(track)?.LeadTicks ?? KeyswitchMap.DefaultLeadTicks;
}
