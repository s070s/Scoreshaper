using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// Sets or takes off a playing technique of the selected notes (FR-Q15 to Q25): a natural, artificial, pinch or tapped harmonic, tapping, an accent, staccato,
/// a pick stroke, slap or pop; and takes off a trill or tremolo picking (setting those is <see cref="TrillCommand"/> and <see cref="TremoloCommand"/>). The marks
/// are the song's own note and beat settings, so a Guitar Pro save keeps them. Tapping, pick strokes, slap, pop and tremolo picking belong to the beat, so a
/// selected note sets them for its whole chord. A harmonic moves the note to the fret of its string that rings the pitch it sounds now; when no fret does, it
/// is set on the fret where the note is, as in Guitar Pro, and sounds higher. A held note is one note: its whole tie gets the harmonic. A fret where nothing rings is skipped and named. A drum hit,
/// and a track without strings where the mark needs them, is skipped too. One undo step.
/// </summary>
public sealed class RollMarkCommand : NoteEffectCommand
{
    private const double NoTrill = -1;

    // Worked out before anything is written, for the first note of each tie: a note that has its harmonic may give another place.
    private readonly Dictionary<Note, (int Fret, HarmonicType Type, double Value)> places = [];

    // The trills this run took off, for the message.
    private int trillsTaken;

    private readonly RollMark mark;
    private readonly bool isOn;

    /// <param name="items">The notes to change.</param>
    /// <param name="mark">The mark; turning off may name a whole family (<see cref="RollMark.AnyAccent"/>), turning on names one mark.</param>
    /// <param name="isOn">True to set the mark, false to take it (or the whole family) off.</param>
    public RollMarkCommand(IReadOnlyList<SelectedItem> items, RollMark mark, bool isOn)
        : base(items)
    {
        bool setsTrillOrTremolo = isOn && (mark & (RollMark.Trill | RollMark.Tremolo)) != RollMark.None;
        if (setsTrillOrTremolo)
        {
            throw new ArgumentException("A trill or tremolo picking is set with its own command.", nameof(mark));
        }

        this.mark = mark;
        this.isOn = isOn;
    }

    public override string Description => $"{(isOn ? "Set" : "Remove")} {Words}";

    protected override string NothingChangesSentence => isOn ? $"The selected notes have the {Words} already." : $"The selected notes have no {Words}.";

    private string Words => mark switch
    {
        RollMark.NaturalHarmonic => "natural harmonic",
        RollMark.ArtificialHarmonic => "artificial harmonic",
        RollMark.PinchHarmonic => "pinch harmonic",
        RollMark.TappedHarmonic => "tapped harmonic",
        RollMark.AnyHarmonic => "harmonic",
        RollMark.Tapping => "tapping",
        RollMark.Tremolo => "tremolo picking",
        RollMark.Trill => "trill",
        RollMark.Accent => "accent",
        RollMark.HeavyAccent => "heavy accent",
        RollMark.AnyAccent => "accent",
        RollMark.Staccato => "staccato",
        RollMark.PickDown => "down pick stroke",
        RollMark.PickUp => "up pick stroke",
        RollMark.AnyPickStroke => "pick stroke",
        RollMark.Slap => "slap",
        RollMark.Pop => "pop",
        RollMark.AnySlapPop => "slap or pop",
        _ => "technique",
    };

    /// <summary>Tapping, pick strokes, slap, pop and every harmonic need strings; the other marks go on any pitched staff.</summary>
    private bool NeedsStrings => (mark & (RollMark.AnyHarmonic | RollMark.Tapping | RollMark.AnyPickStroke | RollMark.AnySlapPop)) != RollMark.None;

    private bool IsHarmonic => (mark & RollMark.AnyHarmonic) != RollMark.None;

    public override EditResult Apply(Score score)
    {
        trillsTaken = 0;
        var result = base.Apply(score);
        if (!result.Success || trillsTaken == 0)
        {
            return result;
        }

        string taken = trillsTaken == 1 ? "1 trill was" : $"{trillsTaken.ToString(CultureInfo.InvariantCulture)} trills were";
        string sentence = $"{taken} taken off: the harmonic sounds another note than the trill was made for.";
        return result with { Message = string.Join(" ", new[] { result.Message, sentence }.Where(part => part.Length > 0)) };
    }

    protected override EffectPlan Plan(Beat beat, IReadOnlyList<Note> notes)
    {
        if (WhyNot(beat, notes) is not null)
        {
            return EffectPlan.Skip;
        }

        if (IsHarmonic)
        {
            foreach (var first in notes.Select(SkipRules.FirstOfTie))
            {
                places[first] = HarmonicPlaceOf(first)!.Value;
            }
        }

        bool isDone = MarkedParts(notes).All(HasMarkAsAsked);
        return isDone ? EffectPlan.Already : EffectPlan.Write;
    }

    /// <summary>
    /// The notes that carry the mark: a harmonic and a trill are on every part of a tie. An accent or a staccato is put on the struck note only, but taken
    /// off every part, as a held part can carry it too. Every other mark is on the selected notes.
    /// </summary>
    private IEnumerable<Note> MarkedParts(IReadOnlyList<Note> notes)
    {
        bool takesOffHeld = !isOn && (mark & (RollMark.AnyAccent | RollMark.Staccato)) != RollMark.None;
        return takesOffHeld || IsHarmonic || (mark & RollMark.Trill) != RollMark.None ? notes.SelectMany(SkipRules.TieOf) : notes;
    }

    private bool HasMarkAsAsked(Note note) => isOn ? (RollMarks.Of(note) & mark) == mark : (RollMarks.Of(note) & mark) == RollMark.None;

    protected override SkipReason SkipReasonFor(Beat beat, IReadOnlyList<Note> notes) => WhyNot(beat, notes) ?? SkipReason.NoHarmonicPlace;

    protected override void Write(Beat beat, IReadOnlyList<Note> notes)
    {
        if (IsHarmonic)
        {
            notes.ToList().ForEach(WriteHarmonic);
        }
        else if ((mark & (RollMark.Tapping | RollMark.AnySlapPop)) != RollMark.None)
        {
            WriteBeatStyle(beat);
        }
        else if ((mark & RollMark.AnyPickStroke) != RollMark.None)
        {
            beat.PickStroke = !isOn ? PickStroke.None : mark == RollMark.PickUp ? PickStroke.Up : PickStroke.Down;
        }
        else if ((mark & RollMark.Tremolo) != RollMark.None)
        {
            beat.TremoloPicking = null;
        }
        else
        {
            MarkedParts(notes).ToList().ForEach(WriteNoteMark);
        }
    }

    protected override IEnumerable<Beat> AlsoTouched(Beat beat, IReadOnlyList<Note> notes) =>
        MarkedParts(notes).Select(part => part.Beat).Concat(notes.Select(note => SkipRules.FirstOfTie(note).Beat));

    /// <summary>Why the beat cannot take the mark: a drum hit, no strings, or a harmonic with no place; null when it can.</summary>
    private SkipReason? WhyNot(Beat beat, IReadOnlyList<Note> notes)
    {
        var staff = beat.Voice.Bar.Staff;
        if (staff.IsPercussion)
        {
            return SkipReason.Drum;
        }

        if (NeedsStrings && !staff.IsStringed)
        {
            return SkipReason.NoStrings;
        }

        if (!IsHarmonic)
        {
            return null;
        }

        return notes.All(note => HarmonicPlaceOf(SkipRules.FirstOfTie(note)) is not null) ? null : SkipReason.NoHarmonicPlace;
    }

    /// <summary>Tapping, slap and pop are one choice on a beat: setting one takes the others off.</summary>
    private void WriteBeatStyle(Beat beat)
    {
        if (!isOn)
        {
            beat.Tap = (mark & RollMark.Tapping) == RollMark.None && beat.Tap;
            beat.Slap = (mark & RollMark.Slap) == RollMark.None && beat.Slap;
            beat.Pop = (mark & RollMark.Pop) == RollMark.None && beat.Pop;
            return;
        }

        beat.Tap = mark == RollMark.Tapping;
        beat.Slap = mark == RollMark.Slap;
        beat.Pop = mark == RollMark.Pop;
    }

    private void WriteNoteMark(Note note)
    {
        if ((mark & RollMark.AnyAccent) != RollMark.None)
        {
            note.Accentuated = !isOn ? AccentuationType.None : mark == RollMark.HeavyAccent ? AccentuationType.Heavy : AccentuationType.Normal;
        }
        else if ((mark & RollMark.Staccato) != RollMark.None)
        {
            note.IsStaccato = isOn;
            if (isOn)
            {
                NoteLength.LetMarkDecide(note);
            }
        }
        else
        {
            note.TrillValue = NoTrill;
        }
    }

    private void WriteHarmonic(Note note)
    {
        var tie = SkipRules.TieOf(note);
        // Taking one kind off leaves a note that has another kind alone.
        bool isOtherKind = !isOn && tie.All(HasMarkAsAsked);
        if (isOtherKind)
        {
            return;
        }

        var place = places[tie[0]];
        foreach (var part in tie)
        {
            double soundedBefore = part.RealValue;
            part.Fret = place.Fret;
            part.HarmonicType = place.Type;
            part.HarmonicValue = place.Value;
            TakeOffRetunedTrill(part, soundedBefore);
        }
    }

    // A trill plays its second note as written, so it is wrong once the harmonic has given the note another pitch.
    private void TakeOffRetunedTrill(Note note, double soundedBefore)
    {
        if (!isOn || !note.IsTrill || note.RealValue == soundedBefore)
        {
            return;
        }

        note.TrillValue = NoTrill;
        trillsTaken++;
    }

    /// <summary>The fret and harmonic that sound the pitch the note sounds now with the harmonic asked for; turning off leaves the fret. Null when there is no such place.</summary>
    private (int Fret, HarmonicType Type, double Value)? HarmonicPlaceOf(Note note)
    {
        if (!isOn)
        {
            return HarmonicCommand.TakenOff(note);
        }

        var staff = note.Beat.Voice.Bar.Staff;
        // How far above the open string the note sounds now, whatever its fret and harmonic.
        int reach = (int)note.Fret + (int)(note.RealValue - note.RealValueWithoutHarmonic);
        (int Fret, HarmonicType Type, double Value)? place = mark switch
        {
            RollMark.NaturalHarmonic => HarmonicPitches.TryNaturalNode(reach, out int node) ? (node, HarmonicType.Natural, node) : null,
            RollMark.ArtificialHarmonic => (reach - RollMarks.OctaveHarmonicValue, HarmonicType.Artificial, RollMarks.OctaveHarmonicValue),
            RollMark.PinchHarmonic => (reach - RollMarks.OctaveHarmonicValue, HarmonicType.Pinch, RollMarks.OctaveHarmonicValue),
            _ => (reach - RollMarks.OctaveHarmonicValue, HarmonicType.Tap, RollMarks.OctaveHarmonicValue),
        };
        return place is { } found && StaffPitch.FretFits(staff, found.Fret) ? place : KeepFret(note);
    }

    /// <summary>
    /// Where no fret rings the current pitch as the harmonic, the note keeps its fret and the harmonic is set on it, as Guitar Pro does (a natural harmonic on fret 5,
    /// an artificial, pinch or tapped harmonic touched an octave above fret 5); null when that harmonic would ring nothing.
    /// </summary>
    private (int Fret, HarmonicType Type, double Value)? KeepFret(Note note)
    {
        var (type, value) = mark switch
        {
            RollMark.NaturalHarmonic => (HarmonicType.Natural, note.Fret),
            RollMark.ArtificialHarmonic => (HarmonicType.Artificial, (double)RollMarks.OctaveHarmonicValue),
            RollMark.PinchHarmonic => (HarmonicType.Pinch, (double)RollMarks.OctaveHarmonicValue),
            _ => (HarmonicType.Tap, (double)RollMarks.OctaveHarmonicValue),
        };
        return HarmonicPitches.Rings(value) ? ((int)note.Fret, type, value) : null;
    }
}
