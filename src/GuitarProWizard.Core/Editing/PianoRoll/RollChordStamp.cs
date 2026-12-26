using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>One note of a stamped chord: its pitch and, on a stringed track, the string it is played on (null = chosen by the fret choice).</summary>
public sealed record RollStampNote(int Pitch, int? StringNumber);

/// <summary>What the stamp places of its chord (FR-B18): the whole chord, only its bass note (the lowest), or the chord with a second bass note an octave below.</summary>
public enum RollStampBass
{
    Chord,
    BassOnly,
    ChordWithBassBelow,
}

/// <summary>A group of chord types in the chord list (FR-I14).</summary>
public sealed record RollChordFamily(string Name, IReadOnlyList<ChordQuality> Types);

/// <summary>
/// The chord stamp (FR-B16): chord types from the Chord builder's list, the notes of a chord on a row with an inversion and a voicing
/// (FR-I15, FR-I16), the chord built on selected notes (FR-B22) and a progression with one chord per bar (FR-I18).
/// On a track with strings every chord is placed by the Chord builder's own rules, so each note has a string and the hand can play it.
/// </summary>
public static class RollChordStamp
{
    private const int FirstOctaveNumber = -1;

    /// <summary>The power chord (root and fifth): not in the Chord builder's list, so only the stamp offers it.</summary>
    public static ChordQuality Power { get; } = new("Power", "5", "5", false, [0, 7]);

    /// <summary>The chord types the stamp offers: the Chord builder's list, in its order.</summary>
    public static IReadOnlyList<ChordQuality> Types { get; } = ChordQualities.All;

    /// <summary>The first chord type of the list (FR-B16): Major.</summary>
    public static ChordQuality DefaultType => Types[0];

    /// <summary>The chord types grouped in families (FR-I14): the Chord builder's types, and the power chord.</summary>
    public static IReadOnlyList<RollChordFamily> Families { get; } =
    [
        new("Triads", Named("Major", "Minor", "Diminished", "Augmented")),
        new("Suspended", Named("Suspended 2", "Suspended 4", "7 Suspended 4")),
        new("Power", [Power]),
        new("Sixths", Named("6", "Minor 6")),
        new("Sevenths", Named("Dominant 7", "Major 7", "Minor 7", "Minor Major 7", "Half-diminished 7", "Diminished 7")),
        new("Extended", Named("Dominant 9", "Major 9", "Minor 9", "Dominant 11", "Minor 11", "Dominant 13", "Major 13", "Minor 13")),
    ];

    /// <summary>The types the stamp can name: the Chord builder's and the power chord.</summary>
    internal static IEnumerable<ChordQuality> NameableTypes => [.. Types, Power];

    private static List<ChordQuality> Named(params string[] names) => [.. names.Select(name => ChordQualities.Find(name)!)];

    /// <summary>
    /// The pitches of the chord on the root pitch, lowest first, in a pitch layout (no track needed): the guitar voicing counts as close.
    /// The inversion is the tone that is lowest (0 = the root). A voicing the chord has too few tones for is laid out close. Empty when a
    /// pitch would leave 0-127.
    /// </summary>
    public static IReadOnlyList<int> Pitches(int root, ChordQuality chordType, int inversion, ChordVoicing voicing)
    {
        var notes = NotesOf(null, SpecOn(root, chordType, inversion, voicing));
        return notes is null ? [] : [.. notes.Select(note => note.Pitch)];
    }

    /// <summary>
    /// The notes of the chord on the root pitch as the track can play them (FR-I16). A staff with strings gets the nearest shape the strings and the hand
    /// can play, each note with its string; any other staff gets <see cref="Pitches"/>. Null when nothing can be played or placed.
    /// </summary>
    public static IReadOnlyList<RollStampNote>? Notes(
        Staff? staff, int root, ChordQuality chordType, int inversion, ChordVoicing voicing, RollStampBass bass = RollStampBass.Chord)
    {
        var spec = SpecOn(root, chordType, inversion, voicing);
        bool wantsShape = staff is { IsStringed: true } && voicing == ChordVoicing.GuitarShape;
        var chord = wantsShape ? ShapeNotes(staff!, spec, bass == RollStampBass.ChordWithBassBelow) : NotesOf(staff, spec);
        return chord is null ? null : WithBassMode(staff, chord, bass);
    }

    /// <summary>
    /// The chord as the bass mode wants it (FR-B18): the bass note is the lowest note of the chord; "bass only" keeps just that one, "bass below" adds a copy an octave
    /// lower (on a staff with strings on a free string). Null when that lower note cannot be placed, so nothing half-done is stamped.
    /// </summary>
    private static List<RollStampNote>? WithBassMode(Staff? staff, List<RollStampNote> chord, RollStampBass bass)
    {
        if (bass == RollStampBass.Chord || chord.Count == 0)
        {
            return chord;
        }

        var lowest = chord.MinBy(note => note.Pitch)!;
        if (bass == RollStampBass.BassOnly)
        {
            return [lowest];
        }

        int lowerPitch = lowest.Pitch - MusicLimits.SemitonesPerOctave;
        if (lowerPitch < MusicLimits.LowestMidiNumber)
        {
            return null;
        }

        int? lowerString = null;
        if (staff is { IsStringed: true })
        {
            var taken = chord.Select(note => note.StringNumber).OfType<int>().ToHashSet();
            lowerString = StaffPitch.ChooseStrings(staff, [lowerPitch], taken, 0)[0];
            if (lowerString is null)
            {
                return null;
            }
        }

        return [new RollStampNote(lowerPitch, lowerString), .. chord];
    }

    /// <summary>The name above the chord a stamp would place, such as "C" or "Am7" (spelled with flats in a key with flats).</summary>
    public static string NameOn(int root, ChordQuality chordType, int inversion, int keySignature)
    {
        var spec = SpecOn(root, chordType, inversion, ChordVoicing.Close);
        return ChordLabel.Name(spec, keySignature < 0);
    }

    /// <summary>The edit that places the chord with its root on the row at the tick (FR-B16): every note one beat or the given length long, one undo step.</summary>
    public static RollEdit? StampEdit(
        Staff? staff, RollModel model, long start, int ticks, int root, ChordQuality chordType, int inversion, ChordVoicing voicing, int gridStepTicks, GridTuplet tripletGrid,
        RollStampBass bass = RollStampBass.Chord)
    {
        var notes = Notes(staff, root, chordType, inversion, voicing, bass);
        if (notes is null)
        {
            return null;
        }

        var additions = notes.Select(note => new RollNoteChange(start, ticks, ticks, note.Pitch, null, note.StringNumber)).ToList();
        var command = new RollChangeCommand(model.TrackIndex, model.StaffIndex, model.EditedVoice, [], additions, "Stamp chord", gridStepTicks, tripletGrid);
        return new RollEdit(command);
    }

    /// <summary>
    /// Build a chord on selected notes (FR-B22): each selected note becomes the root of the chord, with the note's start and length, as one undo step.
    /// A note that is tied, a harmonic, on a drum track or has no playable chord on the strings is left as it is and named.
    /// </summary>
    public static RollOperationResult BuildChordOn(
        Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection, ChordQuality chordType, int inversion = 0, ChordVoicing voicing = ChordVoicing.GuitarShape,
        int stepTicks = 0, GridTuplet tripletGrid = default)
    {
        var staff = score.Tracks[model.TrackIndex].Staves[model.StaffIndex];

        // The chord on a pitch is worked out once (many selected notes share a pitch, and the placing of a chord on the strings is slow).
        var chordsByPitch = new Dictionary<int, IReadOnlyList<RollStampNote>?>();
        IReadOnlyList<RollStampNote>? ChordOn(int pitch)
        {
            if (!chordsByPitch.TryGetValue(pitch, out var chord))
            {
                chord = Notes(staff, pitch, chordType, inversion, voicing);
                chordsByPitch[pitch] = chord;
            }

            return chord;
        }

        var chosen = RollOperationSupport.Choose(score, selection, model, (beat, note) => ReasonNotToBuild(staff, note, ChordOn));
        if (chosen.Refusal.Length > 0)
        {
            return RollOperationResult.Refused(chosen.Refusal);
        }

        var removals = new List<SelectedItem>();
        var additions = new List<RollNoteChange>();
        foreach (var note in chosen.Notes)
        {
            removals.Add(note.Item);
            foreach (var chordNote in ChordOn(note.Pitch)!)
            {
                var from = chordNote.Pitch == note.Pitch ? note.Item : null;
                additions.Add(new RollNoteChange(note.Start, note.WrittenTicks, note.SoundTicks, chordNote.Pitch, from, chordNote.StringNumber, WrittenStart: note.WrittenStart));
            }
        }

        return RollOperationSupport.Make(model, chosen, removals, additions, "Build chord", stepTicks, tripletGrid);
    }

    /// <summary>
    /// A chord progression with one chord per bar from the bar (FR-I18): "I-V-vi-IV" in the key, or chord names, each held for its bar. Null with the
    /// sentence in <paramref name="problem"/> when the text is no progression, the song has too few bars or a chord cannot be played on the track.
    /// </summary>
    public static IReadOnlyList<RollNoteChange>? Progression(
        Score score, RollModel model, int firstBar, string chords, ScaleChoice key, ChordVoicing voicing, int rootOctave, out string problem)
    {
        var specs = ChordProgression.Parse(chords, key, out problem);
        if (specs is null)
        {
            return null;
        }

        var time = model.Time;
        if (firstBar < 0 || firstBar + specs.Count > time.BarCount)
        {
            problem = $"The song needs {specs.Count} bars from bar {firstBar + 1} for this progression: add bars at the end first.";
            return null;
        }

        var staff = score.Tracks[model.TrackIndex].Staves[model.StaffIndex];
        if (staff.IsPercussion)
        {
            problem = "A chord progression cannot be placed on a drum track.";
            return null;
        }

        var changes = new List<RollNoteChange>();
        for (int index = 0; index < specs.Count; index++)
        {
            var spec = specs[index] with { Voicing = voicing, RootOctave = rootOctave };
            var notes = NotesOf(staff, spec);
            if (notes is null)
            {
                problem = $"The chord {ChordLabel.Name(spec, false)} in bar {firstBar + index + 1} cannot be played on this track.";
                return null;
            }

            long start = time.BarStart(firstBar + index);
            int ticks = (int)(time.BarEnd(firstBar + index) - start);
            changes.AddRange(notes.Select(note => new RollNoteChange(start, ticks, ticks, note.Pitch, null, note.StringNumber)));
        }

        problem = "";
        return changes;
    }

    /// <summary>The progression as one undo step.</summary>
    public static RollOperationResult PlaceProgression(
        Score score, RollModel model, int firstBar, string chords, ScaleChoice key, ChordVoicing voicing, int rootOctave)
    {
        var changes = Progression(score, model, firstBar, chords, key, voicing, rootOctave, out string problem);
        if (changes is null)
        {
            return RollOperationResult.Refused(problem);
        }

        var command = new RollChangeCommand(model.TrackIndex, model.StaffIndex, model.EditedVoice, [], changes, "Chord progression");
        return new RollOperationResult(command, "");
    }

    private static SkipReason? ReasonNotToBuild(Staff staff, RollNote note, Func<int, IReadOnlyList<RollStampNote>?> chordOn)
    {
        if (staff.IsPercussion)
        {
            return SkipReason.Drum;
        }

        if (note.IsTiedChain)
        {
            return SkipReason.Tied;
        }

        if (note.IsHarmonic)
        {
            return SkipReason.Harmonic;
        }

        return chordOn(note.Pitch) is null ? SkipReason.NoPlayablePlace : null;
    }

    /// <summary>The spec of a chord on a root pitch: the pitch class is the root, the octave of the pitch is the root's octave.</summary>
    private static ChordSpec SpecOn(int rootPitch, ChordQuality chordType, int inversion, ChordVoicing voicing)
    {
        int octave = (int)Math.Floor(rootPitch / (double)MusicLimits.SemitonesPerOctave) + FirstOctaveNumber;
        int toneCount = chordType.Offsets.Count;
        return new ChordSpec(KeyNames.Modulo(rootPitch, MusicLimits.SemitonesPerOctave), chordType)
        {
            Inversion = Math.Clamp(inversion, 0, toneCount - 1),
            Voicing = voicing,
            RootOctave = octave,
        };
    }

    /// <summary>
    /// The guitar shape whose lowest note is the clicked root, or the tone of the inversion above it (an octave higher when the bass below needs the
    /// room). Where there is no such shape: the other layouts in the clicked octave, then the close chord in the nearest octave.
    /// </summary>
    private static List<RollStampNote>? ShapeNotes(Staff staff, ChordSpec spec, bool needsBassBelow)
    {
        var close = spec with { Voicing = ChordVoicing.Close };
        IReadOnlyList<ChordPlace>? places = null;
        if (ChordVoicings.Pitches(close) is { } pitches)
        {
            places = ChordPlacement.ShapeOn(staff, spec, pitches[0], needsBassBelow)
                ?? (needsBassBelow ? ChordPlacement.ShapeOn(staff, spec, pitches[0] + MusicLimits.SemitonesPerOctave, needsBassBelow) : null)
                ?? ChordPlacement.PlaceInOctave(staff, close, pitches[0]);
        }

        places ??= ChordPlacement.Place(staff, close, 0);
        return NotesAt(places);
    }

    private static List<RollStampNote>? NotesAt(IReadOnlyList<ChordPlace>? places) =>
        places?.Select(place => new RollStampNote(place.Pitch, place.String)).OrderBy(note => note.Pitch).ToList();

    private static List<RollStampNote>? NotesOf(Staff? staff, ChordSpec spec)
    {
        if (staff is { IsStringed: true })
        {
            return NotesAt(ChordPlacement.Place(staff, spec, 0));
        }

        var pitches = ChordVoicings.Pitches(spec) ?? ChordVoicings.Pitches(spec with { Voicing = ChordVoicing.Close });
        return pitches?.Select(pitch => new RollStampNote(pitch, null)).ToList();
    }
}
