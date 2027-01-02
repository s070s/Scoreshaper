using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Tracks;

namespace GuitarProWizard.Core.Editing;

/// <summary>What the two split-into-tracks commands share: the new track is a Duplicate track (same sound, strings, capo, kit, volume and pan, own MIDI channels), named by the program.</summary>
internal static class TrackSplitting
{
    /// <summary>Duplicates the track; the copy is the track right after it. Null with the sentence when it cannot be made (nothing changed then).</summary>
    public static DuplicateTrackCommand? Copy(Score score, int trackIndex, string suffix, out string problem)
    {
        var duplicate = new DuplicateTrackCommand(trackIndex);
        var result = duplicate.Apply(score);
        problem = result.Success ? "" : result.Message;
        if (!result.Success)
        {
            return null;
        }

        var copy = score.Tracks[trackIndex + 1];
        TrackLayout.SetName(copy, AddTrackChoices.FreeName(score, $"{score.Tracks[trackIndex].Name} {suffix}"));
        return duplicate;
    }

    /// <summary>A held note goes where the first note of its tie goes, whatever kind of harmonic it has itself.</summary>
    public static int SoundingPitchOfTie(Note note) => (int)MusicReader.TieStart(note).RealValue;

    /// <summary>
    /// The staff keeps the notes whose sounding pitch passes the test; a beat left without a note is a rest. A note that stays and led to a note that
    /// goes loses its hammer-on, pull-off or slide; gives back how many did. A note that rang over a beat that is now empty is held there
    /// (<see cref="RingingNotes"/>).
    /// </summary>
    public static int KeepNotes(Staff staff, Func<int, bool> keeps)
    {
        var beats = staff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).ToList();
        // Before anything goes: the ring is read from the beats and marks as they are now.
        var ringing = RingingNotes.Take([staff]);
        // Before the notes go: finishing would join the mark to a later note on the string.
        var parted = PartedJoins.ByRemoving([.. beats.SelectMany(beat => beat.Notes).Where(note => !keeps(SoundingPitchOfTie(note)))]);
        foreach (var beat in beats)
        {
            var leaving = beat.Notes.Where(note => !keeps(SoundingPitchOfTie(note))).ToList();
            leaving.ForEach(beat.RemoveNote);
            if (leaving.Count > 0 && beat.Notes.Count == 0)
            {
                BeatEffects.ClearNoteMarks(beat);
            }
        }

        EmptyGraceBeats.Drop(staff);
        ringing.HoldOn(staff.Track.Score);
        AddVoiceCommand.Finish([.. staff.Bars]);
        return parted.Count;
    }

    public static string Names(Score score, int trackIndex, int count) =>
        string.Join(", ", Enumerable.Range(trackIndex, count).Select(index => score.Tracks[index].Name));
}

/// <summary>
/// Split voices into tracks: each of the track's voices 2, 3 and 4 that holds notes goes to a new track of its own, placed after the track and named "name voice 2"
/// and so on (voice 1 stays); the program counts the new tracks, the result names them, and renaming is the user's. The new tracks sound and are tuned like the
/// track. A voice may be in either staff of a piano track. A bar where a voice has no notes holds whole-bar rests in its new track. Every note stays at its time and pitch. Refused, with nothing changed: no voice
/// 2 to 4 with notes, no free MIDI channel for the new tracks. Undo takes the new tracks out and puts the voices back.
/// </summary>
public sealed class SplitVoicesIntoTracksCommand(int trackIndex) : IEditCommand, IMovesNotesToTracks
{
    private List<IEditCommand> steps = [];
    private int newTracks;

    public string Description => "Split voices into tracks";

    public IReadOnlyList<int> TargetTracks => [.. Enumerable.Range(trackIndex + 1, newTracks)];

    public EditResult Apply(Score score)
    {
        steps = [];
        newTracks = 0;
        string problem = TrackLayout.CheckTrack(score, trackIndex);
        var source = problem.Length == 0 ? score.Tracks[trackIndex] : null;
        var voiceNumbers = source is null ? [] : VoicesWithNotes(source);
        if (problem.Length == 0 && voiceNumbers.Count == 0)
        {
            problem = "The track has no voice 2, 3 or 4 with notes, so there is nothing to split.";
        }

        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        // Last voice first: each copy goes right after the track, so the copies end up in voice order.
        foreach (int voiceNumber in voiceNumbers.OrderDescending())
        {
            var duplicate = TrackSplitting.Copy(score, trackIndex, $"voice {voiceNumber}", out problem);
            if (duplicate is null)
            {
                UndoSteps(score);
                return EditResult.Refused(problem);
            }

            steps.Add(duplicate);
            foreach (var staff in score.Tracks[trackIndex + 1].Staves)
            {
                KeepOnlyVoice(staff, voiceNumber);
            }
        }

        foreach (var remove in Removals(score, voiceNumbers))
        {
            var removed = remove.Apply(score);
            if (!removed.Success)
            {
                UndoSteps(score);
                return removed;
            }

            steps.Add(remove);
        }

        newTracks = voiceNumbers.Count;
        string made = $"Split into {voiceNumbers.Count + 1} tracks: {TrackSplitting.Names(score, trackIndex, voiceNumbers.Count + 1)}.";
        return EditResult.Done([.. Enumerable.Range(0, score.MasterBars.Count)]) with { Message = made };
    }

    public void Undo(Score score) => UndoSteps(score);

    /// <summary>The voice numbers (2 to 4) that hold a note in some bar of some staff.</summary>
    private static List<int> VoicesWithNotes(Track track) =>
        [.. Enumerable.Range(2, AddVoiceCommand.MostVoices - 1).Where(number =>
            track.Staves.SelectMany(staff => staff.Bars).Any(bar => bar.Voices.Count >= number && bar.Voices[number - 1].Beats.Any(beat => beat.Notes.Count > 0)))];

    /// <summary>One "Remove voice" for each staff of the track that has the voice, the last voice first.</summary>
    private List<RemoveVoiceCommand> Removals(Score score, List<int> voiceNumbers)
    {
        var staves = score.Tracks[trackIndex].Staves.ToList();
        return
        [
            .. voiceNumbers.OrderDescending().SelectMany(number => Enumerable.Range(0, staves.Count)
                .Where(staffIndex => staves[staffIndex].Bars.Any(bar => bar.Voices.Count >= number && !bar.Voices[number - 1].IsEmpty))
                .Select(staffIndex => new RemoveVoiceCommand(new BeatPosition(trackIndex, staffIndex, 0, 0, 0), score.MasterBars.Count, number))),
        ];
    }

    /// <summary>Every bar of the staff holds only the voice, as its first voice; a bar where it has no music holds whole-bar rests.</summary>
    private static void KeepOnlyVoice(Staff staff, int voiceNumber)
    {
        var oldStart = VoiceSlots.StartBeat(staff.Bars);
        var changes = HeldChanges.Take(staff.Bars, voiceNumber - 1);
        var ids = new IdSource(staff.Track.Score);
        foreach (var bar in staff.Bars)
        {
            var chosen = bar.Voices.ElementAtOrDefault(voiceNumber - 1);
            bool hasMusic = chosen is not null && !chosen.IsEmpty;
            var keep = hasMusic ? chosen! : bar.Voices[0];
            bar.Voices.Clear();
            bar.AddVoice(keep);
            if (!hasMusic)
            {
                AddVoiceCommand.FillWithRests(keep, ids);
            }
        }

        VoiceSlots.HandOverStart(oldStart, staff.Bars);
        // A sound, volume or pan change is the whole track's, whichever voice it stands on.
        changes.Place(isBehindLongNotes: false);
        AddVoiceCommand.Finish([.. staff.Bars]);
    }

    private void UndoSteps(Score score)
    {
        for (int index = steps.Count - 1; index >= 0; index--)
        {
            steps[index].Undo(score);
        }

        steps = [];
    }
}

/// <summary>
/// Split chord by pitch into two tracks: the notes from <paramref name="splitPitch"/> up go to a new track after the track, named "name high"; the notes below it stay.
/// Every beat of each track holds only its own notes (a beat left without a note is a rest of the same length). The new track sounds and is tuned like the track.
/// Refused, with nothing changed: a drum track, all notes on one side of the pitch, no free MIDI channel. Undo takes the new track out and puts the notes back.
/// </summary>
public sealed class SplitChordByPitchCommand(int trackIndex, int splitPitch) : IEditCommand, IMovesNotesToTracks
{
    private DuplicateTrackCommand? duplicate;
    private BeatSnapshot? snapshot;
    private List<(Voice Voice, List<Beat> Beats)> voiceBeats = [];
    private List<Bar> bars = [];

    public string Description => "Split chord by pitch";

    public IReadOnlyList<int> TargetTracks => [trackIndex + 1];

    public EditResult Apply(Score score)
    {
        duplicate = null;
        snapshot = null;
        string problem = TrackLayout.CheckPitched(score, trackIndex);
        List<Staff> staves = problem.Length == 0 ? [.. score.Tracks[trackIndex].Staves] : [];
        var notes = staves.SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes).ToList();
        if (problem.Length == 0)
        {
            problem = CheckSides(notes);
        }

        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        duplicate = TrackSplitting.Copy(score, trackIndex, "high", out problem);
        if (duplicate is null)
        {
            return EditResult.Refused(problem);
        }

        bars = [.. staves.SelectMany(staff => staff.Bars)];
        voiceBeats = [.. bars.SelectMany(bar => bar.Voices).Select(voice => (voice, VoiceSlots.Beats(voice)))];
        snapshot = BeatSnapshot.Take(voiceBeats.SelectMany(entry => entry.Beats).Where(beat => beat.Notes.Count > 0));
        // Each parted pair is counted once: on the side its first note is on.
        int dropped = staves.Sum(staff => TrackSplitting.KeepNotes(staff, sounds => sounds < splitPitch));
        dropped += score.Tracks[trackIndex + 1].Staves.Sum(staff => TrackSplitting.KeepNotes(staff, sounds => sounds >= splitPitch));
        string made = $"Notes from {NoteNames.ToName(splitPitch)} up went to the new track {score.Tracks[trackIndex + 1].Name}.";
        made = dropped > 0 ? $"{made} {LooseJoins.Sentence(dropped)}" : made;
        return EditResult.Done([.. Enumerable.Range(0, score.MasterBars.Count)]) with { Message = made };
    }

    public void Undo(Score score)
    {
        voiceBeats.ForEach(entry => VoiceSlots.Place(entry.Voice, entry.Beats));
        snapshot?.Restore();
        AddVoiceCommand.Finish(bars);
        duplicate?.Undo(score);
        duplicate = null;
    }

    private string CheckSides(List<Note> notes)
    {
        if (splitPitch < MusicLimits.LowestMidiNumber || splitPitch > MusicLimits.HighestMidiNumber)
        {
            return $"Choose a split pitch between {NoteNames.ToName(MusicLimits.LowestMidiNumber)} and {NoteNames.ToName(MusicLimits.HighestMidiNumber)}.";
        }

        if (notes.Count == 0)
        {
            return "The track has no notes to split.";
        }

        string name = NoteNames.ToName(splitPitch);
        if (notes.All(note => TrackSplitting.SoundingPitchOfTie(note) >= splitPitch))
        {
            return $"Every note is {name} or higher, so there is nothing for a second track.";
        }

        return notes.All(note => TrackSplitting.SoundingPitchOfTie(note) < splitPitch) ? $"Every note is lower than {name}, so there is nothing for a second track." : "";
    }
}
