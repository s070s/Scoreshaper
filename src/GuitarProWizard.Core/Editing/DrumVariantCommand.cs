using AlphaTab.Model;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// What the commands share that change a drum hit into another drum of the same instrument (a hi-hat state, a rim shot): Guitar Pro keeps each as a drum of
/// the track's drum list, so a hit is pointed at that drum. A track whose list lacks the drum gets it from Guitar Pro's standard list; undo takes it out of the
/// list again, besides putting the beats back. A held hit is one sound written as several tied notes of the same drum: its new drum is worked out from the
/// first of them and written on all, once, also when several are selected, and it stays whole when one of their beats has the new drum already.
/// </summary>
public abstract class DrumVariantCommand(IReadOnlyList<SelectedItem> items) : NoteEffectCommand(items)
{
    private readonly List<(Track Track, InstrumentArticulation Drum)> addedDrums = [];
    private readonly HashSet<Note> doneHits = [];

    /// <summary>What a drum of a beat became, so a drum written twice goes to the same new drum both times.</summary>
    private readonly Dictionary<(Beat Beat, int OldPlace), int> newPlaces = [];

    public override EditResult Apply(Score score)
    {
        addedDrums.Clear();
        doneHits.Clear();
        newPlaces.Clear();
        var result = base.Apply(score);
        if (!result.Success)
        {
            RemoveAddedDrums();
        }

        return result;
    }

    public override void Undo(Score score)
    {
        base.Undo(score);
        RemoveAddedDrums();
    }

    /// <summary>True when the note is a hit this command can change.</summary>
    protected abstract bool Takes(Note hit);

    /// <summary>The drum list place of the drum the hit becomes (see <see cref="PlaceOf"/>); null when it has that drum already or there is none for it.</summary>
    protected abstract int? NewPlace(Note hit, bool isWriting);

    protected override EffectPlan Plan(Beat beat, IReadOnlyList<Note> notes)
    {
        if (!beat.Voice.Bar.Staff.IsPercussion)
        {
            return EffectPlan.Skip;
        }

        var hits = notes.Where(Takes).ToList();
        if (hits.Count == 0)
        {
            return EffectPlan.Skip;
        }

        return hits.Any(hit => FreePlace(PartsOf(hit)) is not null) ? EffectPlan.Write : EffectPlan.Already;
    }

    protected override void Write(Beat beat, IReadOnlyList<Note> notes)
    {
        foreach (var hit in notes.Where(Takes))
        {
            var parts = PartsOf(hit);
            if (doneHits.Contains(parts[0]))
            {
                continue;
            }

            doneHits.Add(parts[0]);
            int oldPlace = (int)parts[0].PercussionArticulation;
            if (!newPlaces.TryGetValue((parts[0].Beat, oldPlace), out int place))
            {
                if (FreePlace(parts) is null)
                {
                    continue;
                }

                place = NewPlace(parts[0], isWriting: true)!.Value;
                parts.ForEach(part => newPlaces[(part.Beat, oldPlace)] = place);
            }

            parts.ForEach(part => part.PercussionArticulation = place);
        }
    }

    protected override IEnumerable<Beat> AlsoTouched(Beat beat, IReadOnlyList<Note> notes) => notes.Where(Takes).SelectMany(PartsOf).Select(part => part.Beat);

    /// <summary>
    /// The place in the track's drum list of the first drum that <paramref name="matches"/>; a drum the list lacks is taken from <paramref name="standard"/>
    /// and added when writing (when only planning, the place it would get), with <paramref name="number"/> as its MIDI number when there is one. Null when
    /// the list lacks it and there is no standard drum.
    /// </summary>
    protected int? PlaceOf(Track track, Func<InstrumentArticulation, bool> matches, InstrumentArticulation? standard, bool isWriting, double? number)
    {
        int index = track.PercussionArticulations.ToList().FindIndex(drum => matches(drum));
        if (index >= 0)
        {
            return index;
        }

        if (standard is null)
        {
            return null;
        }

        if (!isWriting)
        {
            return track.PercussionArticulations.Count;
        }

        // A copy: the standard drum is shared by every song without a kit of its own.
        var drum = CopyOf(standard, number ?? standard.OutputMidiNumber);
        track.PercussionArticulations.Add(drum);
        addedDrums.Add((track, drum));
        return track.PercussionArticulations.Count - 1;
    }

    /// <summary>
    /// A piece the person added in the Kit map with the number 91 or 92 gets that as its id too, and is no half-open hi-hat or rim shot: it has another
    /// word for its kind than the standard drum with that id.
    /// </summary>
    internal static bool IsAddedPiece(InstrumentArticulation drum) =>
        (int)drum.OutputMidiNumber == (int)drum.Id && drum.ElementType != DrumKitFixer.StandardDrumWithId((int)drum.Id)?.ElementType;

    private static InstrumentArticulation CopyOf(InstrumentArticulation drum, double number) => new()
    {
        Id = drum.Id,
        ElementType = drum.ElementType,
        StaffLine = drum.StaffLine,
        OutputMidiNumber = number,
        NoteHeadDefault = drum.NoteHeadDefault,
        NoteHeadHalf = drum.NoteHeadHalf,
        NoteHeadWhole = drum.NoteHeadWhole,
        TechniqueSymbol = drum.TechniqueSymbol,
        TechniqueSymbolPlacement = drum.TechniqueSymbolPlacement,
    };

    /// <summary>The notes of the tie that play the hit's drum, the first of them first (only the hit itself when it is not held).</summary>
    internal static List<Note> PartsOf(Note hit) =>
        [.. SkipRules.TieOf(hit).Append(hit).Distinct().Where(part => part.PercussionArticulation == hit.PercussionArticulation)];

    /// <summary>The new place of the held hit; null when it does not change or one of its beats has that drum already (a beat holds one hit for each drum).</summary>
    private int? FreePlace(List<Note> parts)
    {
        int? place = NewPlace(parts[0], isWriting: false);
        bool isTaken = place is not null && parts.Any(part => part.Beat.Notes.Any(other => other != part && (int)other.PercussionArticulation == place));
        return isTaken ? null : place;
    }

    private void RemoveAddedDrums()
    {
        foreach (var (track, drum) in addedDrums)
        {
            track.PercussionArticulations.Remove(drum);
        }

        addedDrums.Clear();
    }
}
