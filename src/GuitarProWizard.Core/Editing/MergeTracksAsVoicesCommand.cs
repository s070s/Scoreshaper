using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Tracks;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Merge tracks as voices: the other chosen tracks join the first chosen track as voices of its staff and leave the track list. Each voice that holds notes
/// keeps its voice number from bar to bar (a tie finds its start in the same voice), after the voices the first track has (none when the first track has no note,
/// text, chord name or lyrics: it then only gives a rest where the first joined voice has nothing, and its sound, volume and pan changes). In a bar where a joined
/// voice has no note but a text, a chord name, lyrics or a dead slap, that voice moves as it is. Every note sounds at the same time
/// and pitch: a note of another tuning, capo or instrument kind is put on a string of the first track (as the batch Merge does); on a track without strings
/// harmonics become plain notes and the marks that need a string come off, and the message says how many. The first track keeps its
/// name, sound and tuning; the sound, volume and pan changes of the joined tracks are dropped. A bar marked "repeat the previous bar" is written out in full
/// unless every merged staff has the same sign there. Refused, with nothing changed: fewer than two tracks, a track listed
/// twice, drum tracks with pitched ones, no notes in the other tracks, more than four voices, a note that fits no free string. Undo gives every track,
/// voice and note back as it was.
/// </summary>
public sealed class MergeTracksAsVoicesCommand(IReadOnlyList<int> trackIndexes) : IEditCommand, ICarriesMarks
{
    private sealed record Lane(Staff Staff, int VoiceIndex);

    private List<Track> oldTracks = [];
    private List<InstrumentArticulation> oldDrums = [];
    private IReadOnlyList<(SongPart Part, List<Track> Tracks)> partsBefore = [];
    private List<(Bar Bar, List<Voice> Voices)> oldVoiceLists = [];
    private List<(Voice Voice, Bar Bar, int Index)> movedVoices = [];
    private List<Bar> touchedBars = [];
    private List<(Beat Beat, List<Automation> Automations)> automations = [];
    private BeatSnapshot? snapshot;
    private NoteRefretter? refretter;
    private MovedChordNames chordNames = new();
    private List<SimileWriter.WrittenOutBar> writtenOut = [];
    private List<(Bar Bar, SustainPedalMarker Mark)> addedPedals = [];

    public string Description => "Merge tracks as voices";

    public EditResult Apply(Score score)
    {
        oldTracks = [.. score.Tracks];
        partsBefore = SongParts.Snapshot(score);
        oldVoiceLists = [];
        movedVoices = [];
        touchedBars = [];
        automations = [];
        snapshot = null;
        chordNames = new MovedChordNames();
        writtenOut = [];
        addedPedals = [];
        string problem = Check(score);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var target = score.Tracks[trackIndexes[0]];
        var sources = trackIndexes.Skip(1).Select(index => score.Tracks[index]).ToList();
        var targetStaff = target.Staves[0];
        // A first track without a note or a word of its own has no voice to keep: the first joined voice becomes voice 1.
        bool isFirstEmpty = !targetStaff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).Any(HasMusicOrWords);
        int keptVoices = isFirstEmpty ? 0 : targetStaff.Bars.Max(AddVoiceCommand.VoiceCount);
        var lanes = sources.SelectMany(track => track.Staves).SelectMany(LanesOf).ToList();
        if (lanes.Count == 0)
        {
            return EditResult.Refused("The other tracks have no notes, so nothing was merged.");
        }

        if (keptVoices + lanes.Count > AddVoiceCommand.MostVoices)
        {
            return EditResult.Refused($"The tracks need {keptVoices + lanes.Count} voices on one staff, but a staff has at most {AddVoiceCommand.MostVoices}.");
        }

        // A drum of another kit is added to the first track's list, which Undo takes back.
        oldDrums = [.. target.PercussionArticulations];
        writtenOut = SimileWriter.WriteOutForMerge([targetStaff, .. sources.SelectMany(track => track.Staves)]);
        problem = Refit(lanes, targetStaff);
        if (problem.Length > 0)
        {
            RestoreDrums(target);
            SimileWriter.PutBack(writtenOut);
            return EditResult.Refused(problem);
        }

        // Read before the chord names are taken off their beats: a name alone on a rest makes its voice one to move.
        var writtenIn = lanes.SelectMany(VoicesOf).Where(voice => voice.Beats.Any(HasMusicOrWords)).ToHashSet();
        chordNames.Take(lanes.SelectMany(VoicesOf).SelectMany(voice => voice.Beats));
        MoveVoices(score, targetStaff, lanes, keptVoices, isFirstEmpty, writtenIn);
        chordNames.Give(targetStaff);
        TrackLayout.SetOrder(score, score.Tracks.Where(track => !sources.Contains(track)));
        AddVoiceCommand.Finish(touchedBars);
        try
        {
            refretter!.CheckSound(targetStaff);
        }
        catch (TrackOperationException wrongSound)
        {
            Undo(score);
            return EditResult.Refused(wrongSound.Message);
        }

        // A pedal and a clash hang on the staff, not on a voice: both are looked at once the voices stand on it.
        var pedals = MovedPedals.Copy(targetStaff, [.. sources.SelectMany(track => track.Staves)]);
        addedPedals = pedals.Added;
        var joinedVoices = movedVoices.Select(moved => moved.Voice).ToHashSet();
        var sentences = refretter.Sentences().Concat(pedals.Sentences).Concat(SharedStrings.MergeSentences(targetStaff, joinedVoices));
        return EditResult.Done([.. targetStaff.Bars.Select(bar => (int)bar.Index)]) with { Message = string.Join(" ", sentences) };
    }

    public void Undo(Score score)
    {
        var returned = oldTracks.Except(score.Tracks).ToList();
        TrackLayout.SetOrder(score, oldTracks);
        // The window dropped the joined tracks from their parts (and deleted a part left empty): they come back with the tracks.
        SongParts.Restore(score, partsBefore, returned);
        foreach (var (voice, bar, index) in movedVoices)
        {
            voice.Bar = bar;
            voice.Index = index;
        }

        foreach (var (bar, voices) in oldVoiceLists)
        {
            bar.Voices.Clear();
            voices.ForEach(bar.AddVoice);
        }

        snapshot?.Restore();
        RestoreDrums(score.Tracks[trackIndexes[0]]);
        chordNames.Restore();
        VoiceSlots.RestoreAutomations(automations);
        SimileWriter.PutBack(writtenOut);
        addedPedals.ForEach(added => added.Bar.SustainPedals.Remove(added.Mark));
        AddVoiceCommand.Finish(touchedBars);
    }

    private void RestoreDrums(Track target)
    {
        target.PercussionArticulations.Clear();
        oldDrums.ForEach(target.PercussionArticulations.Add);
    }

    /// <summary>"" when the tracks can be merged, else the sentence that says why not. Changes nothing.</summary>
    private string Check(Score score)
    {
        if (trackIndexes.Count < 2)
        {
            return "Choose at least two tracks: the first one keeps the others as voices.";
        }

        if (trackIndexes.Distinct().Count() != trackIndexes.Count)
        {
            return "A track is chosen twice.";
        }

        string missing = trackIndexes.Select(index => TrackLayout.CheckTrack(score, index)).FirstOrDefault(sentence => sentence.Length > 0) ?? "";
        if (missing.Length > 0)
        {
            return missing;
        }

        int drumTracks = trackIndexes.Count(index => score.Tracks[index].IsPercussion);
        return drumTracks > 0 && drumTracks < trackIndexes.Count ? "Drum tracks cannot be merged with pitched tracks." : "";
    }

    /// <summary>The voice numbers of the staff that hold a note in some bar: each is one voice of the merged staff.</summary>
    private static IEnumerable<Lane> LanesOf(Staff staff) =>
        Enumerable.Range(0, staff.Bars.Max(bar => bar.Voices.Count))
            .Where(index => staff.Bars.Any(bar => bar.Voices.Count > index && bar.Voices[index].Beats.Any(beat => beat.Notes.Count > 0)))
            .Select(index => new Lane(staff, index));

    private static IEnumerable<Voice> VoicesOf(Lane lane) =>
        lane.Staff.Bars.Where(bar => bar.Voices.Count > lane.VoiceIndex).Select(bar => bar.Voices[lane.VoiceIndex]);

    /// <summary>Puts every note on the first track's staff at its pitch; "" or the sentence for a note that fits no string (the song is as it was then).</summary>
    private string Refit(List<Lane> lanes, Staff targetStaff)
    {
        var voices = lanes.SelectMany(lane => VoicesOf(lane).Select(voice => (Lane: lane, Voice: voice))).ToList();
        snapshot = BeatSnapshot.Take(voices.SelectMany(entry => entry.Voice.Beats).Where(beat => beat.Notes.Count > 0));
        var sourceBars = lanes.SelectMany(lane => lane.Staff.Bars).Distinct().ToList();
        automations = VoiceSlots.CaptureAutomations(sourceBars);
        try
        {
            refretter = new NoteRefretter(lanes.Select(lane => lane.Staff).Distinct().ToList(), targetStaff);
            voices.ForEach(entry => refretter.FitVoice(entry.Voice, entry.Lane.Staff, (int)entry.Voice.Bar.Index + 1));
        }
        catch (TrackOperationException problem)
        {
            snapshot.Restore();
            AddVoiceCommand.Finish(sourceBars);
            return problem.Message;
        }

        // The merged track plays the first track's sound.
        TrackSoundChanges.Remove(voices.SelectMany(entry => entry.Voice.Beats));
        return "";
    }

    /// <summary>Every bar of the first track's staff gets the joined voices after its own, and an empty voice where a joined voice has only rests with nothing written on them.</summary>
    private void MoveVoices(Score score, Staff targetStaff, List<Lane> lanes, int keptVoices, bool isFirstEmpty, HashSet<Voice> writtenIn)
    {
        double nextVoiceId = AddVoiceCommand.NextVoiceId(score);
        // Scanned before the bars are emptied: a voice that is moved later is out of the song for a moment.
        var ids = new IdSource(score).ScanNow();
        foreach (var targetBar in targetStaff.Bars)
        {
            var own = targetBar.Voices.Take(keptVoices).ToList();
            var ownFirst = targetBar.Voices[0];
            oldVoiceLists.Add((targetBar, [.. targetBar.Voices]));
            touchedBars.Add(targetBar);
            targetBar.Voices.Clear();
            own.ForEach(targetBar.AddVoice);
            foreach (var lane in lanes)
            {
                var joined = lane.Staff.Bars[(int)targetBar.Index].Voices.ElementAtOrDefault(lane.VoiceIndex);
                bool takesFirstPlace = isFirstEmpty && lane == lanes[0];
                if (joined is null || !writtenIn.Contains(joined))
                {
                    // Voice 1 keeps the empty first track's rest, so it is never an empty space.
                    if (takesFirstPlace)
                    {
                        targetBar.AddVoice(ownFirst);
                    }
                    else
                    {
                        AddEmptyVoice(targetBar, nextVoiceId++, ids);
                    }

                    continue;
                }

                if (takesFirstPlace)
                {
                    CarryOwnSounds(ownFirst, joined);
                }

                movedVoices.Add((joined, joined.Bar, (int)joined.Index));
                targetBar.AddVoice(joined);
            }
        }

        touchedBars.AddRange(lanes.SelectMany(lane => lane.Staff.Bars).Distinct());
    }

    private static bool HasMusicOrWords(Beat beat) =>
        !LengthenIntoGapsCommand.HasNothingToPlay(beat) || !string.IsNullOrEmpty(beat.Text) || !string.IsNullOrEmpty(beat.ChordId) || beat.Lyrics is { Count: > 0 };

    /// <summary>The first track's changes of sound, volume and pan in the bar, the last of each kind, go on to the voice that takes its rest's place.</summary>
    private static void CarryOwnSounds(Voice own, Voice joined)
    {
        foreach (var change in TrackSoundChanges.LastOfEachKind(own.Beats))
        {
            joined.Beats[0].Automations.Add(change);
        }
    }

    /// <summary>An empty voice (never drawn or played) keeps every bar of the staff at the same number of voice slots.</summary>
    private static void AddEmptyVoice(Bar bar, double voiceId, IdSource ids)
    {
        var voice = new Voice { Id = voiceId };
        bar.AddVoice(voice);
        ScoreFacts.AddEmptyBeat(voice);
        voice.Beats[0].Id = -1; // alphaTab numbers a new beat from a shared counter: take the next free id instead
        voice.Beats[0].Id = ids.TakeBeatId();
    }
}
