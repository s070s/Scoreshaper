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
/// (FR-I15, FR-I16), the chord built on selected notes (FR-B22).
/// On a track with strings every chord is placed by the Chord builder's own rules, so each note has a string and the hand can play it.
/// </summary>
public static class RollChordStamp
{
    private const int FirstOctaveNumber = -1;

    public const string AlreadyThere = "The chord is there already.";

    /// <summary>The power chord (root and fifth): not in the Chord builder's list, so the stamp offers it beside that list.</summary>
    public static ChordQuality Power => ChordQualities.Power;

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

    /// <summary>
    /// The edit that places the chord with its root on the row at the tick (FR-B16): every note one beat or the given length long, one undo step. Only the
    /// notes the beat does not hold yet are added; null when there is nothing to add or the chord cannot be placed.
    /// </summary>
    public static RollEdit? StampEdit(
        Staff? staff, RollModel model, long start, int ticks, int root, ChordQuality chordType, int inversion, ChordVoicing voicing, int gridStepTicks, GridTuplet tripletGrid,
        RollStampBass bass = RollStampBass.Chord)
    {
        var notes = Notes(staff, root, chordType, inversion, voicing, bass);
        if (notes is null)
        {
            return null;
        }

        if (IsThere(model, start, notes))
        {
            return null;
        }

        var there = new ChordBeat(staff, NotesAtBeat(model, start));
        // With no free string for a note the whole chord is handed on, and the command says why it cannot be written.
        var plan = there.Add(notes) ?? new ChordPlan([], notes);
        var removals = plan.Moved.Select(moved => moved.Note.Item).ToList();
        var additions = plan.Added.Select(note => new RollNoteChange(start, ticks, ticks, note.Pitch, null, note.StringNumber))
            .Concat(plan.Moved.Select(moved => OnString(moved.Note, moved.StringNumber)))
            .ToList();
        var command = new RollChangeCommand(model.TrackIndex, model.StaffIndex, model.EditedVoice, removals, additions, "Stamp chord", gridStepTicks, tripletGrid, addsBarsAtEnd: true);
        return new RollEdit(command);
    }

    /// <summary>True when the beat of the edited voice that starts at the tick already holds every pitch of the chord.</summary>
    internal static bool IsThere(RollModel model, long start, IReadOnlyList<RollStampNote> chord)
    {
        var pitches = NotesAtBeat(model, start).Where(note => !note.IsMuted).Select(note => note.Pitch).ToHashSet();
        return chord.Count > 0 && chord.All(note => pitches.Contains(note.Pitch));
    }

    private static List<RollNote> NotesAtBeat(RollModel model, long start) =>
        [.. RollOperationSupport.EditedNotes(model).Where(note => note.WrittenStart == start && !note.IsGrace)];

    private static RollNoteChange OnString(RollNote note, int? stringNumber) =>
        new(note.Start, note.WrittenTicks, note.SoundTicks, note.Pitch, note.Item, stringNumber, WrittenStart: note.WrittenStart);

    /// <summary>
    /// Build a chord on selected notes (FR-B22): each selected note becomes the root of the chord, with the note's start and length, as one undo step.
    /// Only the notes its beat does not hold yet are added. A note that is tied, a harmonic, on a drum track or has no playable chord on the strings
    /// is left as it is and named.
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
        var notesByBeat = RollOperationSupport.EditedNotes(model).Where(note => !note.IsGrace).ToLookup(note => note.Position);
        int addedNotes = 0;
        int leftOut = 0;
        foreach (var roots in chosen.Notes.GroupBy(note => note.Position))
        {
            var beat = new ChordBeat(staff, notesByBeat[roots.Key]);
            var moved = new Dictionary<RollNote, int?>();
            var heldByAChord = roots.SelectMany(root => ChordOn(root.Pitch)!).Select(chordNote => chordNote.Pitch).ToHashSet();
            foreach (var root in roots)
            {
                var chord = ChordOn(root.Pitch)!;
                // An inversion can leave the root's own pitch out of the chord: the root then goes, as the chord takes its place. A root that another
                // chord of the beat holds stays.
                bool isReplaced = !heldByAChord.Contains(root.Pitch);
                if (beat.Add(chord, isReplaced ? root : null) is not { } plan)
                {
                    chosen.Skips.Add(Selection.Find(score, root.Position)!, SkipReason.NoPlayablePlace);
                    leftOut++;
                    continue;
                }

                if (isReplaced)
                {
                    removals.Add(root.Item);
                }
                else
                {
                    // The root is written again where it is, so the whole chord stays selected.
                    moved.TryAdd(root, root.StringNumber);
                }

                foreach (var (note, stringNumber) in plan.Moved)
                {
                    moved[note] = stringNumber;
                }

                var sound = SoundOf(score, root.Item);
                additions.AddRange(plan.Added.Select(added => new RollNoteChange(
                    root.Start, root.WrittenTicks, root.SoundTicks, added.Pitch, null, added.StringNumber, Template: sound, WrittenStart: root.WrittenStart)));
                addedNotes += plan.Added.Count;
            }

            removals.AddRange(moved.Keys.Select(note => note.Item));
            additions.AddRange(moved.Select(entry => OnString(entry.Key, entry.Value)));
        }

        if (addedNotes == 0)
        {
            return RollOperationResult.Refused(leftOut == 0 ? AlreadyThere : $"Nothing was changed. {chosen.Skips.Sentence()}");
        }

        return RollOperationSupport.Make(model, chosen, removals, additions, "Build chord", stepTicks, tripletGrid);
    }

    /// <summary>What a chord brings to a beat: the notes it moves to other strings and the notes it adds.</summary>
    private sealed record ChordPlan(List<(RollNote Note, int? StringNumber)> Moved, IReadOnlyList<RollStampNote> Added);

    /// <summary>The notes of one beat while chords are built on it: what stands there, on which string, and what was added.</summary>
    private sealed class ChordBeat(Staff? staff, IEnumerable<RollNote> standing)
    {
        private readonly List<RollNote> notes = [.. standing];
        private readonly Dictionary<RollNote, int?> movedTo = [];
        private readonly HashSet<RollNote> placed = [];
        private readonly List<RollStampNote> added = [];

        /// <summary>
        /// Adds the chord notes whose pitch the beat does not hold. On a staff with strings the notes that stand move to the strings of the chord
        /// shape, and a note whose string is taken gets another one; null, with nothing changed, when there is none. <paramref name="replaced"/>
        /// is a note that goes, so its string is free.
        /// </summary>
        public ChordPlan? Add(IReadOnlyList<RollStampNote> chord, RollNote? replaced = null)
        {
            var members = chord.Select(chordNote => (ChordNote: chordNote, Standing: notes.FirstOrDefault(note => !note.IsMuted && note.Pitch == chordNote.Pitch))).ToList();
            var movers = members.Where(member => member.Standing is { } note && CanMove(note) && !placed.Contains(note)).ToList();
            var taken = notes.Where(note => note != replaced && movers.All(mover => mover.Standing != note)).Select(StringOf).OfType<int>()
                .Concat(added.Select(note => note.StringNumber).OfType<int>())
                .ToHashSet();
            var moves = new List<(RollNote Note, int? StringNumber)>();
            foreach (var (chordNote, standingNote) in movers)
            {
                int? stringNumber = chordNote.StringNumber is null ? null : FreeString(chordNote, taken) ?? FreeString(chordNote with { StringNumber = standingNote!.StringNumber }, taken);
                if (stringNumber is null && chordNote.StringNumber is not null)
                {
                    return null;
                }

                moves.Add((standingNote!, stringNumber));
                Take(taken, stringNumber);
            }

            var missing = new List<RollStampNote>();
            foreach (var (chordNote, _) in members.Where(member => member.Standing is null && added.All(note => note.Pitch != member.ChordNote.Pitch)))
            {
                int? stringNumber = chordNote.StringNumber is null ? null : FreeString(chordNote, taken);
                if (stringNumber is null && chordNote.StringNumber is not null)
                {
                    return null;
                }

                missing.Add(chordNote with { StringNumber = stringNumber });
                Take(taken, stringNumber);
            }

            foreach (var (note, stringNumber) in moves)
            {
                movedTo[note] = stringNumber;
            }

            if (replaced is not null)
            {
                notes.Remove(replaced);
            }

            placed.UnionWith(members.Select(member => member.Standing).OfType<RollNote>());
            added.AddRange(missing);
            return new ChordPlan([.. moves.Where(move => move.StringNumber != move.Note.StringNumber)], missing);
        }

        private int? StringOf(RollNote note) => movedTo.GetValueOrDefault(note, note.StringNumber);

        /// <summary>The string of the chord note when it is free, else a free one that fits the hand.</summary>
        private int? FreeString(RollStampNote chordNote, HashSet<int> taken) =>
            chordNote.StringNumber is { } wanted && !taken.Contains(wanted) ? wanted : StaffPitch.ChooseStrings(staff!, [chordNote.Pitch], taken, 0)[0];

        private static void Take(HashSet<int> taken, int? stringNumber)
        {
            if (stringNumber is { } number)
            {
                taken.Add(number);
            }
        }

        /// <summary>A note whose marks belong to its string keeps it.</summary>
        private static bool CanMove(RollNote note) => !note.IsTiedChain && !note.IsHarmonic && !note.HasBend && !note.IsHammerPullOrigin
            && note.SlideIn == SlideInType.None && note.SlideOut == SlideOutType.None;
    }

    /// <summary>
    /// What an added chord note takes from the selected note: its loudness and techniques, without the pitch-wheel curve and the keyswitch, which belong
    /// to that one note.
    /// </summary>
    private static Note SoundOf(Score score, SelectedItem item)
    {
        var from = Selection.NoteByKey(Selection.Find(score, item.Position)!, item.NoteKey!.Value)!;
        var sound = new Note();
        NoteCommand.CopySound(from, sound);
        if (NotePerformances.Get(sound) is { } values)
        {
            NotePerformances.Set(sound, values with { PitchWheel = null, Keyswitch = null });
        }

        return sound;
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
