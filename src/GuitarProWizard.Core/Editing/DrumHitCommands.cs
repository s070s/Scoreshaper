using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>Puts a hit of a drum sound on a beat of a drum track; the beat keeps its length and its other hits, and a rest becomes a hit of the same length.</summary>
public sealed class AddDrumHitCommand(BeatPosition position, int sound) : NoteCommand(position)
{
    // The kit's own word for the drum, known once the beat was checked.
    private string name = DrumKit.NameOf(sound);

    public override string Description => $"Add {name} hit";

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

        name = DrumKit.NameOf(staff, sound);
        if (DrumHits.Find(beat, sound) is not null)
        {
            return $"This beat has {Counts.DrumWithArticle(name, DrumKit.NameOf(sound))} hit already.";
        }

        return beat.Notes.Count >= DrumHits.MostHitsPerBeat ? DrumHits.TooManyHits : "";
    }

    protected override void Change(Beat beat)
    {
        var note = new Note { PercussionArticulation = DrumKit.IndexOf(beat.Voice.Bar.Staff, sound), Id = NextNoteId(beat) };
        beat.IsEmpty = false;
        beat.AddNote(note);
        NumberNotes(beat);
        TakeSurroundingSound(note);
    }
}

/// <summary>Takes the hit of a drum sound off a beat; a beat left without notes is a rest of the same length.</summary>
public sealed class RemoveDrumHitCommand(BeatPosition position, int sound) : NoteCommand(position)
{
    private string name = DrumKit.NameOf(sound);

    public override string Description => $"Remove {name} hit";

    protected override bool NeedsStrings => false;

    protected override bool WritesNewNotes => false;

    protected override string Check(Beat beat)
    {
        if (!beat.Voice.Bar.Staff.IsPercussion)
        {
            return DrumHits.NotADrumTrack;
        }

        name = DrumKit.NameOf(beat.Voice.Bar.Staff, sound);
        return DrumHits.Find(beat, sound) is null ? $"This beat has no {name} hit." : "";
    }

    protected override void Change(Beat beat)
    {
        beat.RemoveNote(DrumHits.Find(beat, sound)!);
        NumberNotes(beat);
        if (beat.Notes.Count == 0)
        {
            BeatEffects.ClearNoteMarks(beat);
        }
    }
}

/// <summary>
/// Gives drum hits another drum of the kit: the notes stay, with their marks, loudness and start. A held hit changes in all its parts.
/// Refused when a beat would then have the drum twice, or when no chosen hit plays another drum.
/// </summary>
public sealed class SetDrumCommand(IReadOnlyList<SelectedItem> items, int sound) : IEditCommand
{
    private readonly List<(Note Note, double OldPlace)> changed = [];

    private string name = DrumKit.NameOf(sound);

    public string Description => $"Change drum to {name}";

    public EditResult Apply(Score score)
    {
        var notesByBeat = new Dictionary<Beat, List<Note>>();
        string problem = MovePlanner.CollectNotes(score, items, notesByBeat);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        name = notesByBeat.Keys.Where(beat => beat.Voice.Bar.Staff.IsPercussion)
            .Select(beat => DrumKit.NameOf(beat.Voice.Bar.Staff, sound)).FirstOrDefault() ?? DrumKit.NameOf(sound);
        var parts = notesByBeat.Values.SelectMany(notes => notes).Where(note => note.Beat.Voice.Bar.Staff.IsPercussion)
            .SelectMany(DrumVariantCommand.PartsOf).Distinct().Where(part => MusicReader.SoundingPitch(part) != sound).ToList();
        problem = Check(parts);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        changed.Clear();
        foreach (var part in parts)
        {
            changed.Add((part, part.PercussionArticulation));
            part.PercussionArticulation = DrumKit.IndexOf(part.Beat.Voice.Bar.Staff, sound);
        }

        return EditResult.Done(changed.Select(entry => (int)entry.Note.Beat.Voice.Bar.Index).Distinct().Order().ToList());
    }

    public void Undo(Score score)
    {
        foreach (var (note, oldPlace) in changed)
        {
            note.PercussionArticulation = oldPlace;
        }
    }

    private string Check(List<Note> parts)
    {
        string taken = $"This beat has {Counts.DrumWithArticle(name, DrumKit.NameOf(sound))} hit already.";
        if (parts.Count == 0)
        {
            return taken;
        }

        if (parts.Any(part => DrumKit.IndexOf(part.Beat.Voice.Bar.Staff, sound) < 0))
        {
            return "This drum track has no such drum.";
        }

        bool isTwice = parts.Any(part => DrumHits.Find(part.Beat, sound) is not null) || parts.Select(part => part.Beat).Distinct().Count() < parts.Count;
        return isTwice ? taken : "";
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
