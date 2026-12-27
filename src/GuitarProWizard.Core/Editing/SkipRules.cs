using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>Why a tool left a beat as it was.</summary>
public enum SkipReason
{
    /// <summary>A tied note: the tool would split the tie or change only half of it.</summary>
    Tied,

    /// <summary>A beat of a tuplet: cutting or moving it would break the group.</summary>
    Tuplet,

    /// <summary>A grace note: it takes no time of its own.</summary>
    Grace,

    /// <summary>A drum track: its notes are drum sounds, not pitches on strings.</summary>
    Drum,

    /// <summary>A track without strings (piano, flute): the tool moves notes on strings only.</summary>
    NoStrings,

    /// <summary>A harmonic: its sounding pitch is not the fret's.</summary>
    Harmonic,

    /// <summary>The new pitch has no free string or is outside the instrument.</summary>
    NoPlayablePlace,

    /// <summary>The beat's length cannot be cut into the pieces asked for.</summary>
    NoEvenSplit,

    /// <summary>The beat is too short or too long for the speed asked for (tremolo picking).</summary>
    LengthDoesNotFit,

    /// <summary>A slide to the next note, with no next note on that string.</summary>
    NoNoteAfter,

    /// <summary>A hammer-on or pull-off, with no next note on that string to go to.</summary>
    NoNoteToHammerTo,

    /// <summary>The new length has no written note value (shorter than a 64th, or not a plain or dotted value).</summary>
    NoWrittenLength,

    /// <summary>A harmonic that cannot sound the note's pitch on its string (no harmonic place there, or the fret falls off the neck).</summary>
    NoHarmonicPlace,

    /// <summary>A beat that is not on a drum track: the drum tools (rolls, flams) work on drum hits only.</summary>
    NotDrum,

    /// <summary>A beat on a drum track, for a mark that has no meaning on drums (palm mute, let ring).</summary>
    MarkNotOnDrums,

    /// <summary>A whammy bar that continues the one before it, with no whammy bar before the beat that ends away from the pitch.</summary>
    NoWhammyBefore,

    /// <summary>A bend on a held note whose tie an earlier selected note bends already: one bend for a selected tie.</summary>
    BendOnTiedNote,

    /// <summary>A bend on a held note whose curve does not start at the height the note has there.</summary>
    HeldBendStart,

    /// <summary>A release or hold with no bent note tied before it to continue.</summary>
    NoBendToContinue,

    /// <summary>A beat of a drum track with no hi-hat hit (closed, half open or open) among the selected hits.</summary>
    NotHiHat,

    /// <summary>A beat of a drum track with no snare hit among the selected hits (the rim shot is a snare hit).</summary>
    NotSnare,

    /// <summary>A shift or legato slide whose next note on the string is too far on for a Guitar Pro file to keep the slide.</summary>
    SlideTooFar,
    HammerTooFar,

    /// <summary>A hammer-on or pull-off whose next note on the string has the same fret.</summary>
    SameFret,

    /// <summary>Two notes of a beat on a track without strings would get the same pitch.</summary>
    EqualNotes,

    /// <summary>A 1/1 note that would be made longer, or a 1/64 note that would be made shorter.</summary>
    AtLengthLimit,

    /// <summary>A tuplet beat in a change of lengths: selecting the whole tuplet does not help there.</summary>
    TupletLength,

    /// <summary>A bent note whose harmony note would need a bend of another height, which one track cannot play.</summary>
    HarmonyNeedsOtherBend,

    /// <summary>A beat whose grid place another note has already.</summary>
    PlaceTaken,

    /// <summary>A note that is too short for a bend.</summary>
    TooShortToBend,
}

/// <summary>Which beats a tool skipped and why: one sentence per reason, naming the places and saying how to fix it.</summary>
public sealed class SkipReport
{
    private const int MostPlacesNamed = 5;

    private readonly List<(Beat Beat, SkipReason Reason)> skipped = [];

    public int Count => skipped.Count;

    public bool IsEmpty => skipped.Count == 0;

    public void Add(Beat beat, SkipReason reason) => skipped.Add((beat, reason));

    // True when the selection has only part of a tie that was skipped: then selecting all of it is a way round too.
    private bool hasTieSelectedInPart;

    /// <summary>The beats a pitch tool could not change, each with the reason <see cref="SkipRules.PitchReasonFor"/> finds in it.</summary>
    public static SkipReport ForPitchChanges(IEnumerable<Beat> beats)
    {
        var report = new SkipReport();
        foreach (var beat in beats)
        {
            report.Add(beat, SkipRules.PitchReasonFor(beat));
        }

        return report;
    }

    /// <summary>
    /// The same for a tool that writes pitches on tracks without strings too; <paramref name="withEqualNotes"/> are the beats of those where two notes
    /// would get one pitch, <paramref name="withoutPlace"/> the beats of whole selected ties that no string can play.
    /// </summary>
    public static SkipReport ForWrittenPitches(
        IEnumerable<Beat> beats, IReadOnlySet<Beat> withEqualNotes, IReadOnlySet<Beat> withoutPlace, bool hasTieSelectedInPart,
        IReadOnlyDictionary<Beat, List<Note>> chosenByBeat)
    {
        var report = new SkipReport { hasTieSelectedInPart = hasTieSelectedInPart };
        foreach (var beat in beats)
        {
            var reason = withoutPlace.Contains(beat) ? SkipReason.NoPlayablePlace : SkipRules.PitchReasonFor(beat, needsStrings: false, chosenByBeat.GetValueOrDefault(beat));
            report.Add(beat, withEqualNotes.Contains(beat) ? SkipReason.EqualNotes : reason);
        }

        return report;
    }

    /// <summary>
    /// "Skipped 1 beat with a tied note: bar 2 beat 3. Untie them first (L)." One such pair per reason,
    /// in the order of <see cref="SkipReason"/>; "" when nothing was skipped.
    /// </summary>
    public string Sentence() => string.Join(" ", skipped.GroupBy(entry => entry.Reason).OrderBy(group => group.Key)
        .Select(group => GroupSentence(group.Key, [.. group.Select(entry => entry.Beat)])));

    private string TieAdvice(SkipReason reason) => reason == SkipReason.Tied && hasTieSelectedInPart ? " Or select every note of the tie." : "";

    private string GroupSentence(SkipReason reason, List<Beat> beats)
    {
        string places = EditorToolbar.PlaceList(beats, MostPlacesNamed);
        string what = beats.Count == 1 ? "1 beat" : $"{beats.Count} beats";
        return $"Skipped {what} {SkipRules.WhatOf(reason)}: {places}. {SkipRules.FixFor(reason)}{TieAdvice(reason)}";
    }
}

/// <summary>The reasons a tool skips a beat, and what the musician can do about each.</summary>
public static class SkipRules
{
    /// <summary>
    /// Why a pitch tool could not change the beat: the first of drums, no strings (only for a tool that <paramref name="needsStrings"/>), a tie, a harmonic;
    /// else no playable place. Only the <paramref name="chosen"/> notes are looked at for a tie or a harmonic (null: every note of the beat).
    /// </summary>
    public static SkipReason PitchReasonFor(Beat beat, bool needsStrings = true, IReadOnlyList<Note>? chosen = null)
    {
        var staff = beat.Voice.Bar.Staff;
        if (staff.IsPercussion)
        {
            return SkipReason.Drum;
        }

        if (needsStrings && !staff.IsStringed)
        {
            return SkipReason.NoStrings;
        }

        IEnumerable<Note> notes = chosen is null ? beat.Notes : chosen;
        if (!notes.All(ChordWriting.IsRemovable))
        {
            return SkipReason.Tied;
        }

        return notes.All(StaffPitch.IsPlain) ? SkipReason.NoPlayablePlace : SkipReason.Harmonic;
    }

    /// <summary>Why a beat cannot be cut into shorter notes: drums, a tuplet, a grace note or a tie; null when it can be.</summary>
    public static SkipReason? CutReasonFor(Beat beat)
    {
        if (beat.Voice.Bar.Staff.IsPercussion)
        {
            return SkipReason.Drum;
        }

        return TupletOrGraceReasonFor(beat) ?? (beat.Notes.All(ChordWriting.IsRemovable) ? null : SkipReason.Tied);
    }

    /// <summary>A tuplet or a grace note, for a tool that also changes drum hits and tied notes; null for any other beat.</summary>
    public static SkipReason? TupletOrGraceReasonFor(Beat beat)
    {
        if (beat.TupletNumerator > 1 || beat.TupletDenominator > 1)
        {
            return SkipReason.Tuplet;
        }

        return beat.GraceType != GraceType.None ? SkipReason.Grace : null;
    }

    /// <summary>The note that starts the tie the note belongs to (the note itself when it is not tied).</summary>
    public static Note FirstOfTie(Note note)
    {
        var first = note;
        while (first.TieOrigin is { } origin && origin != note)
        {
            first = origin;
        }

        return first;
    }

    /// <summary>Every note of the tie the note belongs to, first to last (only the note itself when it is not tied).</summary>
    public static List<Note> TieOf(Note note)
    {
        var chain = new List<Note> { FirstOfTie(note) };
        while (chain[^1].TieDestination is { } next && !chain.Contains(next))
        {
            chain.Add(next);
        }

        return chain;
    }

    /// <summary>The items with every later piece of the ties their notes start: the roll names a held note by its first piece only.</summary>
    public static List<SelectedItem> WithTiedPieces(Score score, IReadOnlyList<SelectedItem> items) =>
        [.. items.SelectMany(item => LaterPiecesOf(score, item).Prepend(item)).Distinct()];

    private static IEnumerable<SelectedItem> LaterPiecesOf(Score score, SelectedItem item)
    {
        var beat = item.NoteKey is null ? null : Selection.Find(score, item.Position);
        var note = beat is null ? null : Selection.NoteByKey(beat, item.NoteKey!.Value);
        if (note is null || note.IsTieDestination)
        {
            return [];
        }

        return TieOf(note).Skip(1).Select(piece => new SelectedItem(BeatPosition.Of(piece.Beat), Selection.NoteKey(piece)));
    }

    /// <summary>The words after "Skipped 2 beats".</summary>
    public static string WhatOf(SkipReason reason) => reason switch
    {
        SkipReason.Tied => "with a tied note",
        SkipReason.Tuplet or SkipReason.TupletLength => "of a tuplet",
        SkipReason.Grace => "with a grace note",
        SkipReason.Drum => "on a drum track",
        SkipReason.NoStrings => "on a track without strings",
        SkipReason.Harmonic => "with a harmonic",
        SkipReason.NoEvenSplit => "whose length does not divide that way",
        SkipReason.LengthDoesNotFit => "whose length does not fit this speed",
        SkipReason.NoNoteAfter => "with no next note on the same string to slide to",
        SkipReason.NoNoteToHammerTo => "with no next note on the same string to hammer on or pull off to",
        SkipReason.NoWrittenLength => "whose new length cannot be written as one note",
        SkipReason.NoHarmonicPlace => "where no harmonic of this kind sounds that pitch on its string",
        SkipReason.NotDrum => "that are not on a drum track",
        SkipReason.MarkNotOnDrums => "on a drum track",
        SkipReason.NoWhammyBefore => "with no whammy bar before them that ends away from the pitch to continue",
        SkipReason.BendOnTiedNote or SkipReason.HeldBendStart => "with a note tied to the note before it",
        SkipReason.NoBendToContinue => "with no bent note tied before them to release or hold",
        SkipReason.NotHiHat => "with no hi-hat hit selected",
        SkipReason.NotSnare => "with no snare hit selected",
        SkipReason.SlideTooFar => "whose next note on the same string is too far on for a Guitar Pro file to keep the slide",
        SkipReason.HammerTooFar => "whose next note on the same string is too far on for a hammer-on or pull-off in a Guitar Pro file",
        SkipReason.SameFret => "whose next note on the same string is on the same fret",
        SkipReason.EqualNotes => "where two notes would get the same pitch",
        SkipReason.AtLengthLimit => "already at the shortest or longest length",
        SkipReason.HarmonyNeedsOtherBend => "with a bent note",
        SkipReason.PlaceTaken => "whose place on the grid is already taken by another note",
        SkipReason.TooShortToBend => "shorter than 1/16",
        _ => "with a note that cannot be played there",
    };

    /// <summary>The sentence that says how to make the tool work there.</summary>
    public static string FixFor(SkipReason reason) => reason switch
    {
        SkipReason.HarmonyNeedsOtherBend => "The harmony needs another bend, so it needs a track of its own: copy the notes to a new track and use Transpose diatonically there.",
        SkipReason.AtLengthLimit => "A length goes from a 1/1 note to a 1/64 note.",
        SkipReason.TupletLength => "Take the tuplet off first to change these lengths (the tuplet button again).",
        SkipReason.Tied => $"Untie them first ({EditorKeys.ShortcutOf(EditorAction.Tie)}).",
        SkipReason.Tuplet => "Make its notes plain first (the tuplet button again).",
        SkipReason.Grace => "Grace notes take no time; select the main note after it instead.",
        SkipReason.Drum => "Drum notes are drum sounds, so this tool leaves them: choose the notes of a pitched track (to change which drums play, select only drum notes and use Remap pitches).",
        SkipReason.NoStrings => "Change these notes with Pitch and Octave in Details, or choose a guitar or bass track.",
        SkipReason.Harmonic => "Take the harmonic off the note first, then use the tool again.",
        SkipReason.NoEvenSplit => "Choose another grid or number of pieces, or a note whose length divides by it.",
        SkipReason.LengthDoesNotFit => "Choose a faster speed: the note must last longer than one stroke.",
        SkipReason.NoNoteAfter => "Write the note to slide to after it, or choose a slide in or out.",
        SkipReason.NoNoteToHammerTo => "Write the note it goes to after it on the same string.",
        SkipReason.NoWrittenLength => "Notes are written from 1/64 to 1/1, plain or dotted: change the selection or the setting so the new lengths fit.",
        SkipReason.NoHarmonicPlace => "A natural harmonic rings only on a fret where the string has a harmonic (such as the 3rd, 4th, 5th, 7th, 9th, 12th, 16th, 19th or 24th), not on an open string; an artificial, pinch or tapped harmonic needs a touch fret that rings (such as 12) and a fret that exists on the string.",
        SkipReason.NotDrum => "Rolls and flams are for drum hits: select hits of a drum track.",
        SkipReason.MarkNotOnDrums => "This mark does not apply to drum hits; select notes of a pitched track.",
        SkipReason.NoWhammyBefore => "Give the beat before it a dive, rise or slack first, then continue it.",
        SkipReason.BendOnTiedNote => "Select the first note of the tie: only that note carries the bend, and a release or hold goes on the note tied after it.",
        SkipReason.HeldBendStart => "A held note is not struck again, so its bend starts where the note before it ends: choose Bend or Release, or draw a curve that starts there.",
        SkipReason.NoBendToContinue => "A release or hold goes on a note tied after a bent note: bend the first note, tie the next note to it, then select that note.",
        SkipReason.NotHiHat => "Select closed, half-open or open hi-hat hits (the pedal hi-hat has no state).",
        SkipReason.NotSnare => "Select snare hits; a rim shot is a snare hit.",
        SkipReason.SameFret => "A hammer-on or pull-off goes to a higher or a lower fret.",
        SkipReason.EqualNotes => "A track without strings has each pitch once in a chord: choose another setting, or select only one of the two notes.",
        SkipReason.SlideTooFar => "A Guitar Pro file keeps a slide only to a note in the same bar or on the first beat of the next bar: put the note to slide to there, or choose a slide in or out.",
        SkipReason.HammerTooFar => "A Guitar Pro file keeps a hammer-on or pull-off only to a note in the same bar or on the first beat of the next bar: put the note it goes to there.",
        SkipReason.PlaceTaken => "Choose a finer grid, or delete one of the two notes first.",
        SkipReason.TooShortToBend => "Make the note 1/16 or longer.",
        _ => "Choose a smaller step or another octave, or a track whose strings reach that pitch.",
    };
}
