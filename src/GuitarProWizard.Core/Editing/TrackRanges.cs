using System.Runtime.CompilerServices;
using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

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
    /// <summary>"E6 is above the range of this track (E2 to D6)"; with the bar of the note, its name is spelled for the bar's key.</summary>
    public static string OutsideSentence(PitchRange range, int pitch, Bar? bar = null) =>
        $"{(bar is null ? NoteNames.ToName(pitch) : KeySpelling.NameWithOctave(pitch, bar))} is {(pitch < range.Low ? "below" : "above")} the range of this track ({range.Words})";

    private const int MostPlacesListed = 5;

    private const int HighestFret = 24;

    // The one table of ranges by family (low and high MIDI pitch), for the red notes and for the change of a sound. Each holds every instrument of its family
    // (voices down to a bass, strings down to the double bass, winds from tuba to piccolo). Drums have none; "Other" allows everything.
    private static readonly Dictionary<InstrumentFamily, PitchRange> FamilyDefaults = new()
    {
        [InstrumentFamily.Guitars] = new(40, 88),
        [InstrumentFamily.Bass] = new(28, 67),
        [InstrumentFamily.Keys] = new(21, 108),
        [InstrumentFamily.Vocals] = new(36, 84),
        [InstrumentFamily.Strings] = new(28, 103),
        [InstrumentFamily.Winds] = new(26, 108),
        [InstrumentFamily.Synth] = new(MusicLimits.LowestMidiNumber, MusicLimits.HighestMidiNumber),
        [InstrumentFamily.Other] = new(MusicLimits.LowestMidiNumber, MusicLimits.HighestMidiNumber),
    };

    private sealed class Box(PitchRange? value)
    {
        public PitchRange? Value { get; } = value;
    }

    private sealed record DefaultBox((string Name, int Program, int LowestString, int HighestString) Key, PitchRange Range);

    private static readonly ConditionalWeakTable<Track, Box> Table = [];
    private static readonly ConditionalWeakTable<Track, DefaultBox> Defaults = [];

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

    /// <summary>The range of a family's instruments, without regard to a track's strings.</summary>
    internal static PitchRange OfFamily(InstrumentFamily family) => FamilyDefaults.GetValueOrDefault(family, FamilyDefaults[InstrumentFamily.Other]);

    /// <summary>
    /// The family's range, made wider when the strings reach further: down to the lowest open string (the caller adds the capo) and up to the last fret of
    /// the highest one. A track without strings gives int.MaxValue and int.MinValue, which change nothing.
    /// </summary>
    internal static PitchRange Reaching(PitchRange family, int lowestString, int highestString)
    {
        int low = Math.Max(Math.Min(family.Low, lowestString), MusicLimits.LowestMidiNumber);
        int high = Math.Min(Math.Max(family.High, highestString + HighestFret), MusicLimits.HighestMidiNumber);
        return new PitchRange(low, high);
    }

    /// <summary>The default range of the track's instrument family, widened to what a stringed track's strings reach (<see cref="Reaching"/>).</summary>
    public static PitchRange? DefaultOf(Track track)
    {
        if (track.IsPercussion)
        {
            return null;
        }

        // The range is kept until the track's name, sound, lowest or highest string changes.
        var staff = track.Staves[0];
        bool hasStrings = staff.IsStringed && staff.Tuning.Count > 0;
        int lowestString = hasStrings ? (int)staff.Tuning.Min() + (int)staff.Capo : int.MaxValue;
        // Without the capo: it does not make the neck longer.
        int highestString = hasStrings ? (int)staff.Tuning.Max() : int.MinValue;
        var key = (track.Name, (int)track.PlaybackInfo.Program, lowestString, highestString);
        if (Defaults.TryGetValue(track, out var known) && known.Key == key)
        {
            return known.Range;
        }

        // Never from the song's words: they would change the range while nothing in the key does.
        var range = Reaching(OfFamily(InstrumentFamilies.OfNameAndSound(track)), lowestString, highestString);
        Defaults.Remove(track);
        Defaults.Add(track, new DefaultBox(key, range));
        return range;
    }

    /// <summary>
    /// Every note outside the range of its track, as a key (track, bar, voice, beat, pitch) that stays the same when a command makes the note again.
    /// The track is the object, so a track that was only moved is still the same one.
    /// </summary>
    public static HashSet<(Track Track, int Bar, int Voice, int Beat, int Pitch)> OutsideKeys(Score score) =>
        [.. OutsideNotes(score).Select(note => KeyOf(note))];

    /// <summary>Every sounding note of the score outside the range of its track.</summary>
    public static IEnumerable<Note> OutsideNotes(Score score)
    {
        foreach (var track in score.Tracks)
        {
            if (Of(track) is not { } range)
            {
                continue;
            }

            foreach (var bar in track.Staves.SelectMany(staff => staff.Bars))
            {
                foreach (var note in OutsideNotesOf(bar, range))
                {
                    yield return note;
                }
            }
        }
    }

    /// <summary>Every sounding note of these bars (0-based, of every track) outside the range of its track: what an edit that names its changed bars can have made.</summary>
    public static IEnumerable<Note> OutsideNotes(Score score, IReadOnlyList<int> bars)
    {
        foreach (var track in score.Tracks)
        {
            if (Of(track) is not { } range)
            {
                continue;
            }

            foreach (var staff in track.Staves)
            {
                // A multi-track edit can name the same bar twice; its notes are counted once.
                foreach (int bar in bars.Distinct().Where(bar => bar >= 0 && bar < staff.Bars.Count))
                {
                    foreach (var note in OutsideNotesOf(staff.Bars[bar], range))
                    {
                        yield return note;
                    }
                }
            }
        }
    }

    // Plain loops, not LINQ: an edit looks at the notes of the song before and after, and a chain of SelectMany over 64,000 notes cost 7 ms each time.
    private static IEnumerable<Note> OutsideNotesOf(Bar bar, PitchRange range)
    {
        foreach (var voice in bar.Voices)
        {
            foreach (var beat in voice.Beats)
            {
                foreach (var note in beat.Notes)
                {
                    if (!note.IsDead && !range.Contains(ComparedPitch(note)))
                    {
                        yield return note;
                    }
                }
            }
        }
    }

    /// <summary>The keys of the notes outside the range now, from the keys before the edit and the notes outside in the bars it changed (every other bar is as it was).</summary>
    public static HashSet<(Track Track, int Bar, int Voice, int Beat, int Pitch)> KeysAfter(HashSet<(Track Track, int Bar, int Voice, int Beat, int Pitch)> before, IReadOnlyList<int> changedBars, IEnumerable<Note> outsideInChangedBars)
    {
        var changed = changedBars.ToHashSet();
        var after = before.Where(key => !changed.Contains(key.Bar)).ToHashSet();
        after.UnionWith(outsideInChangedBars.Select(KeyOf));
        return after;
    }

    /// <summary>True when the note is outside the range of its track.</summary>
    public static bool IsOutside(Note note) => !note.IsDead && Of(note.Beat.Voice.Bar.Staff.Track) is { } range && !range.Contains(ComparedPitch(note));

    /// <summary>The pitch the range is compared with: the sounding pitch, without the lift of a harmonic (<see cref="HarmonicLift"/>).</summary>
    public static int ComparedPitch(Note note) => (int)note.RealValue - HarmonicLift(note);

    /// <summary>
    /// How far a harmonic sounds above the fretted note. A family's range says what the instrument can play, so it asks about the fretted note; a range the
    /// person typed keeps the sounding pitch (0).
    /// </summary>
    public static int HarmonicLift(Note note) =>
        note.HarmonicType != HarmonicType.None && note.IsStringed && Custom(note.Beat.Voice.Bar.Staff.Track) is null
            ? (int)(note.RealValue - note.RealValueWithoutHarmonic)
            : 0;

    /// <summary>
    /// The warning for an edit that has just been made: the notes that are outside their range now and were not before (<paramref name="before"/>
    /// is <see cref="OutsideKeys"/> taken before the edit), by track with their bars and beats; "" when there are none.
    /// </summary>
    public static string Warning(Score score, HashSet<(Track Track, int Bar, int Voice, int Beat, int Pitch)> before) => Warning(OutsideNotes(score), before, OutsideKeys(score));

    /// <summary>
    /// The same warning from the notes that are outside the range now (all of them, or those of the bars an edit changed) and the keys of all of them
    /// after the edit. An inserted bar or beat gives notes new places, so the notes of a track and pitch are counted: only as many are new as there
    /// are more of them than before, and they are taken from the places that were not there.
    /// </summary>
    public static string Warning(IEnumerable<Note> outsideNow, HashSet<(Track Track, int Bar, int Voice, int Beat, int Pitch)> before, HashSet<(Track Track, int Bar, int Voice, int Beat, int Pitch)> after)
    {
        var more = MoreThanBefore(before, after);
        var added = new List<Note>();
        foreach (var note in outsideNow.Where(note => !before.Contains(KeyOf(note))))
        {
            var kind = (note.Beat.Voice.Bar.Staff.Track, (int)note.RealValue);
            if (more.GetValueOrDefault(kind) > 0)
            {
                more[kind]--;
                added.Add(note);
            }
        }

        if (added.Count == 0)
        {
            return "";
        }

        var sentences = added.GroupBy(note => note.Beat.Voice.Bar.Staff.Track).Select(group =>
        {
            string places = EditorToolbar.PlaceList(group.Select(note => note.Beat), MostPlacesListed);
            string noun = group.Count() == 1 ? "1 note is" : $"{group.Count()} notes are";
            return $"{noun} outside the range of {group.Key.Name} ({Of(group.Key)!.Words}): {places}.";
        });
        return $"Warning: {string.Join(" ", sentences)}";
    }

    /// <summary>For each track and pitch: how many more places hold such a note outside the range after the edit than before.</summary>
    private static Dictionary<(Track Track, int Pitch), int> MoreThanBefore(HashSet<(Track Track, int Bar, int Voice, int Beat, int Pitch)> before, HashSet<(Track Track, int Bar, int Voice, int Beat, int Pitch)> after)
    {
        var more = new Dictionary<(Track Track, int Pitch), int>();
        foreach (var key in after)
        {
            more[(key.Track, key.Pitch)] = more.GetValueOrDefault((key.Track, key.Pitch)) + 1;
        }

        foreach (var key in before)
        {
            more[(key.Track, key.Pitch)] = more.GetValueOrDefault((key.Track, key.Pitch)) - 1;
        }

        return more;
    }

    public static (Track Track, int Bar, int Voice, int Beat, int Pitch) KeyOf(Note note) =>
        (note.Beat.Voice.Bar.Staff.Track, (int)note.Beat.Voice.Bar.Index, (int)note.Beat.Voice.Index, (int)note.Beat.Index, (int)note.RealValue);

    /// <summary>The custom ranges as text for a test or a log ("0:36-88;1:-"); every track in order, "-" for the default.</summary>
    public static string Describe(Score score) =>
        string.Join(";", score.Tracks.Select(track => $"{track.Index}:{(Custom(track) is { } range ? $"{range.Low}-{range.High}" : "-")}"));

    internal static IEnumerable<Track> WithCustomRange(Score score) => score.Tracks.Where(track => Custom(track) is not null);
}
