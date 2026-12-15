using AlphaTab.Model;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The rim shot as Guitar Pro stores it: a drum of the track's drum list with its own id (91) that plays the snare's number (38), as the half-open hi-hat
/// plays the open hi-hat's number. A General MIDI number cannot tell the two apart, so the rim shot is a mark on the snare hit (a tool of the Technique
/// menu), not a pad piece of its own. The side stick (37, the rim click) is a kit piece of its own already.
/// </summary>
public static class RimShots
{
    private const int SnareId = 38;
    private const int RimShotId = 91;
    private const int SnareSound = 38;

    /// <summary>True for the plain snare drum of the list.</summary>
    public static bool IsSnare(InstrumentArticulation drum) => (int)drum.Id == SnareId && (int)drum.OutputMidiNumber == SnareSound;

    /// <summary>True for the rim shot drum of the list.</summary>
    public static bool IsRimShot(InstrumentArticulation drum) => (int)drum.Id == RimShotId && (int)drum.OutputMidiNumber == SnareSound;

    /// <summary>The drum of the list a note plays; null when the note is not a drum hit of the list.</summary>
    public static InstrumentArticulation? DrumOf(Note note)
    {
        var drums = note.Beat.Voice.Bar.Staff.Track.PercussionArticulations;
        int index = (int)note.PercussionArticulation;
        return note.IsPercussion && index >= 0 && index < drums.Count ? drums[index] : null;
    }

    /// <summary>True when the note is a snare hit or a rim shot.</summary>
    public static bool IsSnareHit(Note note) => DrumOf(note) is { } drum && (IsSnare(drum) || IsRimShot(drum));

    /// <summary>True when the note is a rim shot.</summary>
    public static bool IsRimShotHit(Note note) => DrumOf(note) is { } drum && IsRimShot(drum);

    /// <summary>The standard list's drum for a rim shot, or for the plain snare; null when alphaTab's list has none.</summary>
    internal static InstrumentArticulation? StandardDrum(bool isRimShot) => DrumKitFixer.StandardDrumWithId(isRimShot ? RimShotId : SnareId);
}

/// <summary>
/// Rim shot: the selected snare hits become rim shots, or plain snare hits again (<paramref name="isOn"/> false), by pointing the hit at that drum of the
/// track's drum list (see <see cref="DrumVariantCommand"/>). Hits that are not snare hits are left; a beat with no snare hit is skipped and named. One undo step.
/// </summary>
public sealed class RimShotCommand(IReadOnlyList<SelectedItem> items, bool isOn) : DrumVariantCommand(items)
{
    public override string Description => isOn ? "Add rim shot" : "Remove rim shot";

    protected override string NothingChangesSentence => isOn ? "The selected snare hits are rim shots already." : "The selected snare hits are no rim shots.";

    protected override EffectPlan Plan(Beat beat, IReadOnlyList<Note> notes)
    {
        if (!beat.Voice.Bar.Staff.IsPercussion)
        {
            return EffectPlan.Skip;
        }

        var hits = notes.Where(RimShots.IsSnareHit).ToList();
        if (hits.Count == 0)
        {
            return EffectPlan.Skip;
        }

        return hits.Any(hit => RimShots.IsRimShotHit(hit) != isOn && TargetPlace(hit, isWriting: false) is not null) ? EffectPlan.Write : EffectPlan.Already;
    }

    protected override SkipReason SkipReasonFor(Beat beat, IReadOnlyList<Note> notes) =>
        beat.Voice.Bar.Staff.IsPercussion ? SkipReason.NotSnare : SkipReason.NotDrum;

    protected override void Write(Beat beat, IReadOnlyList<Note> notes)
    {
        foreach (var hit in notes.Where(note => RimShots.IsSnareHit(note) && RimShots.IsRimShotHit(note) != isOn))
        {
            if (TargetPlace(hit, isWriting: true) is { } place)
            {
                hit.PercussionArticulation = place;
            }
        }
    }

    /// <summary>The drum list place of the drum the hit becomes; null when another hit of the beat plays it already.</summary>
    private int? TargetPlace(Note hit, bool isWriting)
    {
        Func<InstrumentArticulation, bool> isTarget = isOn ? RimShots.IsRimShot : RimShots.IsSnare;
        int? place = PlaceOf(hit.Beat.Voice.Bar.Staff.Track, isTarget, RimShots.StandardDrum(isOn), isWriting);
        return place is null || IsTaken(hit, place.Value) ? null : place;
    }
}
