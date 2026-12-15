using AlphaTab.Model;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Core.Editing;

/// <summary>How a hi-hat hit sounds and is drawn: struck closed, half open (a circle with a half circle over the x) or open (a circle over the x).</summary>
public enum HiHatState
{
    Closed,
    HalfOpen,
    Open,
}

/// <summary>
/// The three hi-hat states as Guitar Pro stores them: each is a drum of the track's drum list with its own id, and half open has no General MIDI number of its
/// own (it plays number 46 like open). The pedal hi-hat (44) is a drum of its own and has no state.
/// </summary>
public static class HiHatStates
{
    private const int ClosedId = 42;
    private const int HalfOpenId = 92;
    private const int OpenId = 46;
    private const int ClosedSound = 42;
    private const int OpenSound = 46;

    /// <summary>The state a drum of the drum list stands for; null for every drum that is not a closed, half-open or open hi-hat.</summary>
    public static HiHatState? Of(InstrumentArticulation drum) => ((int)drum.Id, (int)drum.OutputMidiNumber) switch
    {
        (ClosedId, ClosedSound) => HiHatState.Closed,
        (HalfOpenId, OpenSound) => HiHatState.HalfOpen,
        (OpenId, OpenSound) => HiHatState.Open,
        _ => null,
    };

    /// <summary>The state after this one: closed, half open, open, closed again.</summary>
    public static HiHatState Next(HiHatState state) => (HiHatState)(((int)state + 1) % Enum.GetValues<HiHatState>().Length);

    /// <summary>The state of the drum a note plays; null when the note is not a hi-hat hit.</summary>
    public static HiHatState? Of(Note note)
    {
        var drums = note.Beat.Voice.Bar.Staff.Track.PercussionArticulations;
        int index = (int)note.PercussionArticulation;
        return note.IsPercussion && index >= 0 && index < drums.Count ? Of(drums[index]) : null;
    }

    /// <summary>The place in the track's drum list of the drum for a state; -1 when the list has none.</summary>
    public static int IndexOf(Track track, HiHatState state) => track.PercussionArticulations.ToList().FindIndex(drum => Of(drum) == state);

    /// <summary>A drum for the state from Guitar Pro's standard drum list, to add to a track whose own list lacks it; null when alphaTab's list has none.</summary>
    internal static InstrumentArticulation? StandardDrum(HiHatState state) => DrumKitFixer.StandardDrumWithId(state switch
    {
        HiHatState.Closed => ClosedId,
        HiHatState.HalfOpen => HalfOpenId,
        _ => OpenId,
    });
}

/// <summary>
/// Hi-hat state: each selected hi-hat hit goes one step on, closed to half open to open and back to closed, by pointing the hit at the drum of the next state
/// in the track's drum list (Guitar Pro keeps the state that way); a track whose list lacks that drum gets it from Guitar Pro's standard list. Hits that are
/// not hi-hat hits are left; a beat with no hi-hat hit is skipped and named, and a hit stays when the beat has its next state already (two hi-hat hits of
/// one beat). One undo step; undo also takes an added drum out of the list.
/// </summary>
public sealed class HiHatStateCommand(IReadOnlyList<SelectedItem> items) : NoteEffectCommand(items)
{
    private readonly List<(Track Track, InstrumentArticulation Drum)> addedDrums = [];

    public override string Description => "Change hi-hat state";

    protected override string NothingChangesSentence => "The selected hi-hat hits cannot go to the next state: the beat has that hi-hat already.";

    public override EditResult Apply(Score score)
    {
        addedDrums.Clear();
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

    protected override EffectPlan Plan(Beat beat, IReadOnlyList<Note> notes)
    {
        if (!beat.Voice.Bar.Staff.IsPercussion)
        {
            return EffectPlan.Skip;
        }

        var hits = notes.Where(note => HiHatStates.Of(note) is not null).ToList();
        if (hits.Count == 0)
        {
            return EffectPlan.Skip;
        }

        return hits.Any(hit => NextIndex(hit, isWriting: false) is not null) ? EffectPlan.Write : EffectPlan.Already;
    }

    protected override SkipReason SkipReasonFor(Beat beat, IReadOnlyList<Note> notes) =>
        beat.Voice.Bar.Staff.IsPercussion ? SkipReason.NotHiHat : SkipReason.NotDrum;

    protected override void Write(Beat beat, IReadOnlyList<Note> notes)
    {
        foreach (var hit in notes.Where(note => HiHatStates.Of(note) is not null))
        {
            if (NextIndex(hit, isWriting: true) is { } next)
            {
                hit.PercussionArticulation = next;
            }
        }
    }

    /// <summary>
    /// The drum list place of the hit's next state; null when another hit of the beat plays it already. A drum the list lacks is added when writing (and counted
    /// as the next free place when only planning).
    /// </summary>
    private int? NextIndex(Note hit, bool isWriting)
    {
        var track = hit.Beat.Voice.Bar.Staff.Track;
        var next = HiHatStates.Next(HiHatStates.Of(hit)!.Value);
        int index = HiHatStates.IndexOf(track, next);
        if (index >= 0)
        {
            bool isTaken = hit.Beat.Notes.Any(other => other != hit && (int)other.PercussionArticulation == index);
            return isTaken ? null : index;
        }

        var standard = HiHatStates.StandardDrum(next);
        if (standard is null)
        {
            return null;
        }

        if (isWriting)
        {
            track.PercussionArticulations.Add(standard);
            addedDrums.Add((track, standard));
        }

        return track.PercussionArticulations.Count - (isWriting ? 1 : 0);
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
