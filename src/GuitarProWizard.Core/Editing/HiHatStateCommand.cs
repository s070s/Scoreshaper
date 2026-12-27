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

    /// <summary>
    /// The state a drum of the drum list stands for; null for every drum that is not a closed, half-open or open hi-hat. The id alone says it, as the
    /// Kit map can give a drum another number.
    /// </summary>
    public static HiHatState? Of(InstrumentArticulation drum) => (int)drum.Id switch
    {
        ClosedId => HiHatState.Closed,
        HalfOpenId when !DrumVariantCommand.IsAddedPiece(drum) => HiHatState.HalfOpen,
        OpenId => HiHatState.Open,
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
/// in the track's drum list (see <see cref="DrumVariantCommand"/>, also for a held hit). Hits that are not hi-hat hits are left; a beat with no hi-hat hit is
/// skipped and named, and a hit stays when the beat has its next state already (two hi-hat hits of one beat). One undo step.
/// </summary>
public sealed class HiHatStateCommand(IReadOnlyList<SelectedItem> items) : DrumVariantCommand(items)
{
    public override string Description => "Change hi-hat state";

    protected override string NothingChangesSentence => "The selected hi-hat hits cannot go to the next state: the beat has that hi-hat already.";

    protected override SkipReason SkipReasonFor(Beat beat, IReadOnlyList<Note> notes) =>
        beat.Voice.Bar.Staff.IsPercussion ? SkipReason.NotHiHat : SkipReason.NotDrum;

    protected override bool Takes(Note hit) => HiHatStates.Of(hit) is not null;

    protected override int? NewPlace(Note hit, bool isWriting)
    {
        var next = HiHatStates.Next(HiHatStates.Of(hit)!.Value);
        var track = hit.Beat.Voice.Bar.Staff.Track;
        return PlaceOf(track, drum => HiHatStates.Of(drum) == next, HiHatStates.StandardDrum(next), isWriting, NumberFor(track, next));
    }

    /// <summary>A half-open hi-hat that is added plays the number of the track's open one, and the other way round; else the standard number stays.</summary>
    private static double? NumberFor(Track track, HiHatState added)
    {
        if (added == HiHatState.Closed)
        {
            return null;
        }

        var partner = added == HiHatState.HalfOpen ? HiHatState.Open : HiHatState.HalfOpen;
        int place = HiHatStates.IndexOf(track, partner);
        return place < 0 ? null : track.PercussionArticulations[place].OutputMidiNumber;
    }
}
