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
    internal const int RimShotId = 91;

    /// <summary>True for a plain snare drum of the list: id 38 or 40, whatever number the Kit map gave it (Sticks, id 31, is none).</summary>
    public static bool IsSnare(InstrumentArticulation drum) => MainDrums.IsSnareId((int)drum.Id);

    /// <summary>True for the rim shot drum of the list.</summary>
    public static bool IsRimShot(InstrumentArticulation drum) => (int)drum.Id == RimShotId && !DrumVariantCommand.IsAddedPiece(drum);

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
}

/// <summary>
/// Rim shot: the selected snare hits become rim shots, or plain snare hits again (<paramref name="isOn"/> false), by pointing the hit at that drum of the
/// track's drum list (see <see cref="DrumVariantCommand"/>). Hits that are not snare hits are left; a beat with no snare hit is skipped and named. One undo step.
/// </summary>
public sealed class RimShotCommand(IReadOnlyList<SelectedItem> items, bool isOn) : DrumVariantCommand(items)
{
    public override string Description => isOn ? "Add rim shot" : "Remove rim shot";

    protected override string NothingChangesSentence => isOn ? "The selected snare hits are rim shots already." : "The selected snare hits are no rim shots.";

    protected override SkipReason SkipReasonFor(Beat beat, IReadOnlyList<Note> notes) =>
        beat.Voice.Bar.Staff.IsPercussion ? SkipReason.NotSnare : SkipReason.NotDrum;

    protected override bool Takes(Note hit) => RimShots.IsSnareHit(hit);

    protected override int? NewPlace(Note hit, bool isWriting)
    {
        var track = hit.Beat.Voice.Bar.Staff.Track;
        // Asked before any hit changes: a turned hit goes back to the snare the track uses, and the hit itself remembers nothing.
        int snare = MainDrums.Of(track).Snare;
        if (RimShots.IsRimShotHit(hit) == isOn)
        {
            return null;
        }

        Func<InstrumentArticulation, bool> isTarget = isOn ? RimShots.IsRimShot : drum => (int)drum.Id == snare;
        // A drum that is added plays the number of the one it is made from.
        return PlaceOf(track, isTarget, DrumKitFixer.StandardDrumWithId(isOn ? RimShots.RimShotId : snare), isWriting, RimShots.DrumOf(hit)!.OutputMidiNumber);
    }
}
