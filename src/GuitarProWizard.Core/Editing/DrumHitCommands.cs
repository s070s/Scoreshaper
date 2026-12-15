using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>Puts a hit of a drum sound on a beat of a drum track; the beat keeps its length and its other hits, and a rest becomes a hit of the same length.</summary>
public sealed class AddDrumHitCommand(BeatPosition position, int sound) : NoteCommand(position)
{
    public override string Description => $"Add {DrumKit.NameOf(sound)} hit";

    protected override bool NeedsStrings => false;

    protected override string Check(Beat beat)
    {
        var staff = beat.Voice.Bar.Staff;
        if (!staff.IsPercussion)
        {
            return DrumHits.NotADrumTrack;
        }

        if (DrumKit.IndexOf(staff, sound) < 0)
        {
            return "This drum track has no such drum.";
        }

        if (DrumHits.Find(beat, sound) is not null)
        {
            return $"This beat has a {DrumKit.NameOf(sound)} hit already.";
        }

        return beat.Notes.Count >= DrumHits.MostHitsPerBeat ? DrumHits.TooManyHits : "";
    }

    protected override void Change(Beat beat)
    {
        var note = new Note { PercussionArticulation = DrumKit.IndexOf(beat.Voice.Bar.Staff, sound), Id = NextNoteId(beat) };
        beat.IsEmpty = false;
        beat.AddNote(note);
        NumberNotes(beat);
    }
}

/// <summary>Takes the hit of a drum sound off a beat; a beat left without notes is a rest of the same length.</summary>
public sealed class RemoveDrumHitCommand(BeatPosition position, int sound) : NoteCommand(position)
{
    public override string Description => $"Remove {DrumKit.NameOf(sound)} hit";

    protected override bool NeedsStrings => false;

    protected override string Check(Beat beat)
    {
        if (!beat.Voice.Bar.Staff.IsPercussion)
        {
            return DrumHits.NotADrumTrack;
        }

        return DrumHits.Find(beat, sound) is null ? $"This beat has no {DrumKit.NameOf(sound)} hit." : "";
    }

    protected override void Change(Beat beat)
    {
        beat.RemoveNote(DrumHits.Find(beat, sound)!);
        NumberNotes(beat);
    }
}

/// <summary>The shared words and lookup of the drum hit commands.</summary>
internal static class DrumHits
{
    public const string NotADrumTrack = "The cursor is not in a drum track.";

    /// <summary>A beat of a drum track holds up to 6 hits, one for each drum.</summary>
    public const int MostHitsPerBeat = 6;

    public static readonly string TooManyHits = $"A drum beat holds up to {MostHitsPerBeat} hits, one for each drum. Take one off first.";

    /// <summary>The note of the beat that plays this drum sound, or null.</summary>
    public static Note? Find(Beat beat, int sound) => beat.Notes.FirstOrDefault(note => MusicReader.SoundingPitch(note) == sound);
}
