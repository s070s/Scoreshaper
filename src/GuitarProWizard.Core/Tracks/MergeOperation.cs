using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Tracks;

/// <summary>
/// Merge: matching tracks become one track at the first track's place. Every voice with notes (from every staff
/// of every matching track) becomes its own voice in the first track's first staff, at most 4 per bar.
/// A source voice keeps its voice slot from bar to bar, because alphaTab finds a tie's start in the same slot.
/// A voice that plays what an earlier one plays is left out (see <see cref="EqualVoices"/>).
/// Notes from a different tuning or instrument type are re-fretted for the first track. The merged track plays the first
/// track's sound, volume and pan. A voice without notes stays when it has a text, a chord name or lyrics and the bar has room.
/// </summary>
internal sealed class MergeOperation : ITrackOperation
{

    public string Validate(TrackOperationSettings settings) => TrackListEditor.RuleProblem(settings.Rule);

    public void Apply(Score score, TrackOperationSettings settings, List<string> warnings)
    {
        var selected = TrackListEditor.SelectTracks(score, settings, warnings);
        if (selected.Count == 0)
        {
            return;
        }

        if (selected.Count == 1)
        {
            warnings.Add($"{TrackOperationNames.Of(TrackOperationKind.Merge)}: only one track matches \"{settings.Rule}\", {UnchangedNote.NothingMerged}");
            return;
        }

        var selectedInOrder = selected.Order().ToList();
        CheckDrumsNotMixed(score, selectedInOrder);

        // Work on a copy so a failure part-way never leaves the song half merged.
        var copiedScore = ScoreCopier.DeepCopy(score);
        var sourceTracks = selectedInOrder.Select(index => copiedScore.Tracks[index]).ToList();
        var sourceStaves = sourceTracks.SelectMany(track => track.Staves).ToList();
        SimileWriter.WriteOutForMerge(sourceStaves);
        // Before the refretter reads the notes: a voice that is left out needs no string.
        var equalVoiceSentences = EqualVoices.LeaveOut(sourceStaves, score.MasterBars.Count);
        var refretter = new NoteRefretter(sourceStaves, sourceTracks[0].Staves[0]);
        var barsWithoutRoom = new List<int>();
        var targetStaff = sourceTracks[0].Staves[0];
        var joinedVoices = sourceStaves.Where(staff => staff.Track != sourceTracks[0]).SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).ToHashSet();
        var mergedTrack = BuildMergedTrack(sourceTracks, score.MasterBars.Count, refretter, barsWithoutRoom);
        var pedals = MovedPedals.Copy(targetStaff, [.. sourceStaves.Where(staff => staff != targetStaff)]);
        CheckSound(copiedScore, mergedTrack, sourceTracks, refretter, settings.Kind);
        if (barsWithoutRoom.Count > 0)
        {
            warnings.Add($"{TrackOperationNames.Of(TrackOperationKind.Merge)}: a text, chord name or lyrics on a rest found no free voice and was left out in {BarRanges.Describe(barsWithoutRoom)}.");
        }

        var sentences = equalVoiceSentences.Concat(refretter.Sentences()).Concat(pedals.Sentences).Concat(SharedStrings.MergeSentences(targetStaff, joinedVoices));
        warnings.AddRange(sentences.Select(sentence => $"{TrackOperationNames.Of(TrackOperationKind.Merge)}: {sentence}"));
        KeptTracks.CarrySearchMark(selectedInOrder.Select(index => score.Tracks[index]), mergedTrack);
        if (selectedInOrder.Any(index => KeptTracks.IsKept(score.Tracks[index])))
        {
            KeptTracks.MarkTrack(mergedTrack);
        }

        // Several tracks are in one now, so it is judged by itself.
        SongFamilies.Forget(mergedTrack);
        if (!string.IsNullOrWhiteSpace(settings.NewName))
        {
            TrackLayout.SetName(mergedTrack, settings.NewName.Trim());
        }

        var tracks = new List<Track>();
        for (int index = 0; index < score.Tracks.Count; index++)
        {
            if (index == selectedInOrder[0])
            {
                tracks.Add(mergedTrack);
                continue;
            }

            if (!selected.Contains(index))
            {
                tracks.Add(score.Tracks[index]);
            }
        }

        TrackListEditor.SetTracks(score, tracks, settings.Kind);
    }

    /// <summary>Ties are found only when a song is finished, so the copy is finished with the merged track and compared before the song changes.</summary>
    private static void CheckSound(Score copiedScore, Track mergedTrack, List<Track> sourceTracks, NoteRefretter refretter, TrackOperationKind kind)
    {
        var merged = sourceTracks.Skip(1).ToHashSet();
        TrackListEditor.SetTracks(copiedScore, copiedScore.Tracks.Where(track => !merged.Contains(track)).ToList(), kind);
        refretter.CheckSound(mergedTrack.Staves[0]);
    }

    private static void CheckDrumsNotMixed(Score score, List<int> selectedInOrder)
    {
        int drumTrackCount = selectedInOrder.Count(index => score.Tracks[index].IsPercussion);
        if (drumTrackCount > 0 && drumTrackCount < selectedInOrder.Count)
        {
            throw new TrackOperationException($"{TrackOperationNames.Of(TrackOperationKind.Merge)}: drum tracks cannot be merged with pitched tracks.");
        }
    }

    private static Track BuildMergedTrack(List<Track> sourceTracks, int barCount, NoteRefretter refretter, List<int> barsWithoutRoom)
    {
        var mergedTrack = sourceTracks[0];
        var targetStaff = mergedTrack.Staves[0];
        var sourceStaves = sourceTracks.SelectMany(track => track.Staves).ToList();
        var previousSlots = new Dictionary<VoiceSource, int>();
        for (int barIndex = 0; barIndex < barCount; barIndex++)
        {
            previousSlots = MergeBar(sourceStaves, targetStaff, barIndex, previousSlots, refretter, barsWithoutRoom);
        }

        PadVoices(targetStaff);

        // Every note now lives in the first staff, so the other staves are dropped.
        while (mergedTrack.Staves.Count > 1)
        {
            mergedTrack.Staves.RemoveAt(mergedTrack.Staves.Count - 1);
        }

        return mergedTrack;
    }

    /// <summary>Merges one bar and returns the slot each source voice got, so the next bar can keep it.</summary>
    private static Dictionary<VoiceSource, int> MergeBar(
        List<Staff> sourceStaves, Staff targetStaff, int barIndex, Dictionary<VoiceSource, int> previousSlots, NoteRefretter refretter,
        List<int> barsWithoutRoom)
    {
        var targetBar = targetStaff.Bars[barIndex];
        var noteVoices = CollectVoices(sourceStaves, barIndex, HasNotes);
        if (noteVoices.Count > MusicLimits.MostVoicesPerBar)
        {
            throw new TrackOperationException(
                $"{TrackOperationNames.Of(TrackOperationKind.Merge)}: bar {barIndex + 1} would need {noteVoices.Count} voices, but a bar can hold at most {MusicLimits.MostVoicesPerBar}.",
                barNumber: barIndex + 1);
        }

        AddMarkedRests(noteVoices, sourceStaves, barIndex, barsWithoutRoom);
        if (noteVoices.Count == 0)
        {
            // Only rests: keep the first track's first voice so the bar stays valid.
            noteVoices.Add(new NoteVoice(targetBar.Voices[0], targetStaff, new VoiceSource(0, 0)));
        }

        foreach (var noteVoice in noteVoices)
        {
            refretter.FitVoice(noteVoice.Voice, noteVoice.Staff, barIndex + 1);
        }

        var lostChanges = RemoveJoinedSounds(noteVoices, targetStaff.Track, barIndex);
        var slots = ChooseSlots(noteVoices, previousSlots);
        var voiceInSlot = noteVoices.ToDictionary(noteVoice => slots[noteVoice.Source], noteVoice => noteVoice.Voice);
        int slotCount = slots.Values.Max() + 1;
        var chordNames = new MovedChordNames();
        chordNames.Take(noteVoices.Where(noteVoice => noteVoice.Staff != targetStaff).SelectMany(noteVoice => noteVoice.Voice.Beats));
        targetBar.Voices.Clear();
        for (int slot = 0; slot < slotCount; slot++)
        {
            targetBar.AddVoice(voiceInSlot.GetValueOrDefault(slot) ?? CreateEmptyVoice());
        }

        chordNames.Give(targetStaff);
        PutOnFirstBeat(voiceInSlot.MinBy(entry => entry.Key).Value, lostChanges);
        return slots;
    }

    /// <summary>
    /// Takes the sound, volume and pan changes off the voices of the joined tracks. Returns the first track's changes when
    /// none of its voices of this bar stays, so they can move into the merged bar.
    /// </summary>
    private static List<Automation> RemoveJoinedSounds(List<NoteVoice> keptVoices, Track firstTrack, int barIndex)
    {
        TrackSoundChanges.Remove(keptVoices.Where(kept => kept.Staff.Track != firstTrack).SelectMany(kept => kept.Voice.Beats));
        if (keptVoices.Any(kept => kept.Staff.Track == firstTrack))
        {
            return [];
        }

        var droppedBeats = firstTrack.Staves.SelectMany(staff => staff.Bars[barIndex].Voices).SelectMany(voice => voice.Beats);
        return TrackSoundChanges.LastOfEachKind(droppedBeats);
    }

    private static void PutOnFirstBeat(Voice voice, List<Automation> changes)
    {
        foreach (var change in changes)
        {
            change.RatioPosition = 0;
            voice.Beats[0].Automations.Add(change);
        }
    }

    /// <summary>Adds the voices of rests that say something, as far as the bar has room; the first track's come first.</summary>
    private static void AddMarkedRests(List<NoteVoice> voices, List<Staff> sourceStaves, int barIndex, List<int> barsWithoutRoom)
    {
        var markedRests = CollectVoices(sourceStaves, barIndex, IsMarkedRest);
        int room = MusicLimits.MostVoicesPerBar - voices.Count;
        if (markedRests.Count > room)
        {
            barsWithoutRoom.Add(barIndex);
        }

        voices.AddRange(markedRests.Take(room));
    }

    /// <summary>Voices from the previous bar keep their slot; new voices take the lowest free slots.</summary>
    private static Dictionary<VoiceSource, int> ChooseSlots(List<NoteVoice> noteVoices, Dictionary<VoiceSource, int> previousSlots)
    {
        var slots = new Dictionary<VoiceSource, int>();
        foreach (var noteVoice in noteVoices)
        {
            if (previousSlots.TryGetValue(noteVoice.Source, out int previousSlot))
            {
                slots[noteVoice.Source] = previousSlot;
            }
        }

        int freeSlot = 0;
        foreach (var noteVoice in noteVoices.Where(noteVoice => !slots.ContainsKey(noteVoice.Source)))
        {
            while (slots.ContainsValue(freeSlot))
            {
                freeSlot++;
            }

            slots[noteVoice.Source] = freeSlot;
        }

        return slots;
    }

    private static List<NoteVoice> CollectVoices(List<Staff> sourceStaves, int barIndex, Func<Voice, bool> isWanted)
    {
        var noteVoices = new List<NoteVoice>();
        for (int staffNumber = 0; staffNumber < sourceStaves.Count; staffNumber++)
        {
            var staff = sourceStaves[staffNumber];
            var voices = staff.Bars[barIndex].Voices;
            for (int voiceIndex = 0; voiceIndex < voices.Count; voiceIndex++)
            {
                if (isWanted(voices[voiceIndex]))
                {
                    noteVoices.Add(new NoteVoice(voices[voiceIndex], staff, new VoiceSource(staffNumber, voiceIndex)));
                }
            }
        }

        return noteVoices;
    }

    private static bool HasNotes(Voice voice) => voice.Beats.Any(beat => beat.Notes.Count > 0);

    private static bool IsMarkedRest(Voice voice) => !HasNotes(voice) && voice.Beats.Any(beat =>
        !string.IsNullOrEmpty(beat.Text) || !string.IsNullOrEmpty(beat.ChordId) || beat.Lyrics?.Any(line => line.Length > 0) == true);

    /// <summary>Gives every bar of the staff the same voice count, filling with empty voices.</summary>
    private static void PadVoices(Staff staff)
    {
        int voiceCount = staff.Bars.Max(bar => bar.Voices.Count);
        foreach (var bar in staff.Bars)
        {
            while (bar.Voices.Count < voiceCount)
            {
                bar.AddVoice(CreateEmptyVoice());
            }
        }
    }

    private static Voice CreateEmptyVoice()
    {
        var voice = new Voice();
        Building.ScoreFacts.AddEmptyBeat(voice);
        return voice;
    }

    /// <summary>Where a voice came from: its staff among the merged staves, and its voice slot there.</summary>
    private readonly record struct VoiceSource(int StaffNumber, int VoiceIndex);

    private sealed record NoteVoice(Voice Voice, Staff Staff, VoiceSource Source);
}
