using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Puts the keys played together on a MIDI keyboard on one beat as one chord (a single key is a chord of one). On a track with strings every key lands on a free
/// string at exactly its pitch, the strings chosen together by TabPlanner so the hand stays near where it was (the same choice as a typed letter and a recorded
/// take); a key that no free string can play refuses the whole chord with a plain sentence and the song stays as it was. On a track without strings the keys are written
/// pitches, and on a drum track a key is the General MIDI drum sound of a drum of the track (a key the kit does not have refuses the chord); a drum that is on
/// the beat already takes the loudness of its key. Each note keeps the velocity of its key as its exact MIDI velocity, and the beat gets the dynamic nearest to
/// the keys' loudness, as the piano roll does; a drum beat that has hits keeps its dynamic.
/// </summary>
public sealed class EnterPlayedKeysCommand(BeatPosition position, IReadOnlyList<PlayedKey> keys) : NoteCommand(position)
{
    private const string NoKey = "No key was played.";

    private List<PlayedKey> chord = [];
    private int?[] chosenStrings = [];

    public override string Description => keys.Count == 1 ? "Enter note from the MIDI keyboard" : "Enter chord from the MIDI keyboard";

    protected override bool NeedsStrings => false;

    protected override string Check(Beat beat)
    {
        chord = [.. keys.DistinctBy(key => key.Pitch).OrderBy(key => key.Pitch)];
        if (chord.Count == 0)
        {
            return NoKey;
        }

        var staff = beat.Voice.Bar.Staff;
        if (staff.IsPercussion)
        {
            return CheckDrums(beat, staff);
        }

        var already = chord.Where(key => beat.Notes.Any(note => (int)note.RealValue == key.Pitch)).ToList();
        if (already.Count > 0)
        {
            return $"This beat has the note {NoteNames.ToName(already[0].Pitch)} already.";
        }

        return staff.IsStringed ? CheckStrings(beat, staff) : "";
    }

    protected override void Change(Beat beat)
    {
        var staff = beat.Voice.Bar.Staff;
        var ids = IdSource.For(beat);
        bool keepsDynamics = staff.IsPercussion && beat.Notes.Count > 0;
        var entered = new List<(Note Note, PlayedKey Key)>();
        for (int index = 0; index < chord.Count; index++)
        {
            var hit = staff.IsPercussion ? DrumHits.Find(beat, chord[index].Pitch) : null;
            entered.Add((hit ?? AddKey(beat, staff, ids, index), chord[index]));
        }

        NumberNotes(beat);
        foreach (var (note, key) in entered)
        {
            int velocity = Math.Clamp(key.Velocity, NotePerformance.MinVelocity, NotePerformance.MaxVelocity);
            NotePerformances.Set(note, (NotePerformances.Get(note) ?? new NotePerformance()) with { Velocity = velocity });
        }

        var dynamics = keepsDynamics ? beat.Dynamics : NotePerformanceRounding.NearestDynamics(chord.Max(key => key.Velocity));
        SetDynamics(beat, dynamics);
    }

    private string CheckDrums(Beat beat, Staff staff)
    {
        var notDrums = chord.Where(key => DrumKit.IndexOf(staff, key.Pitch) < 0).Select(key => key.Pitch).ToList();
        if (notDrums.Count > 0)
        {
            return NotDrumsSentence(notDrums);
        }

        int newHits = chord.Count(key => DrumHits.Find(beat, key.Pitch) is null);
        return beat.Notes.Count + newHits > DrumHits.MostHitsPerBeat ? DrumHits.TooManyHits : "";
    }

    /// <summary>The refusal of keys the drum kit does not have; the piano roll says the same.</summary>
    internal static string NotDrumsSentence(List<int> notDrums) => notDrums.Count == 1
        ? $"MIDI key {notDrums[0]} is not a drum of this track, so nothing was entered."
        : $"MIDI keys {string.Join(", ", notDrums)} are not drums of this track, so nothing was entered.";

    private string CheckStrings(Beat beat, Staff staff)
    {
        var taken = beat.Notes.Select(note => (int)note.String).ToHashSet();
        chosenStrings = StaffPitch.ChooseStrings(staff, [.. chord.Select(key => key.Pitch)], taken, StaffPitch.HandPositionBefore(beat));
        var unplayable = chord.Where((key, index) => chosenStrings[index] is null).Select(key => NoteNames.ToName(key.Pitch)).ToList();
        if (unplayable.Count == 0)
        {
            return "";
        }

        if (!InstrumentFamilies.PlaysOnStrings(staff.Track))
        {
            return StoredOnStringsSentence(staff.Track, unplayable);
        }

        string names = string.Join(", ", unplayable);
        return unplayable.Count == 1
            ? $"The note {names} cannot be played on a free string of this track, so nothing was entered."
            : $"The notes {names} cannot be played on a free string of this track, so nothing was entered.";
    }

    /// <summary>
    /// Why a piano or strings part that a Guitar Pro file keeps on guitar strings refuses notes, and what to do; the piano roll says the same.
    /// </summary>
    internal static string StoredOnStringsSentence(Track track, List<string> noteWords)
    {
        string notes = noteWords.Count == 1 ? $"The note {noteWords[0]} does not fit" : $"The notes {string.Join(", ", noteWords)} do not fit";
        string sentence = $"{notes}: this Guitar Pro track is stored on guitar strings. Add a track with the same sound and paste its bars there; that track takes every note.";
        return SetStavesCommand.IsKeyboard(track) ? $"{sentence} For a keyboard, Double staff is the shorter way." : sentence;
    }

    private Note AddKey(Beat beat, Staff staff, IdSource ids, int index)
    {
        int pitch = chord[index].Pitch;
        if (staff.IsPercussion)
        {
            var hit = new Note { PercussionArticulation = DrumKit.IndexOf(staff, pitch), Id = ids.TakeNoteId() };
            beat.IsEmpty = false;
            beat.AddNote(hit);
            return hit;
        }

        if (!staff.IsStringed)
        {
            var written = new Note { Id = ids.TakeNoteId() };
            StaffPitch.SetWrittenPitch(written, staff, pitch);
            beat.IsEmpty = false;
            beat.AddNote(written);
            return written;
        }

        int stringNumber = chosenStrings[index]!.Value;
        return AddNote(beat, stringNumber, StaffPitch.FretFor(staff, stringNumber, pitch), ids);
    }

    private static void SetDynamics(Beat beat, DynamicValue dynamics)
    {
        beat.Dynamics = dynamics;
        foreach (var note in beat.Notes)
        {
            note.Dynamics = dynamics;
        }
    }
}
