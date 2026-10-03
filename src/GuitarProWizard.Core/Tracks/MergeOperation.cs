using AlphaTab.Model;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Tracks;

/// <summary>
/// Merge: matching tracks become one track at the first track's place. Every voice with notes (from every staff
/// of every matching track) becomes its own voice in the first track's first staff, at most 4 per bar.
/// Notes from a different tuning or instrument type are re-fretted for the first track.
/// </summary>
internal sealed class MergeOperation : ITrackOperation
{
    private const int MaximumVoicesPerBar = 4;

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
            warnings.Add($"Merge: only one track matches \"{settings.Rule}\", so nothing was merged.");
            return;
        }

        var selectedInOrder = selected.Order().ToList();
        CheckDrumsNotMixed(score, selectedInOrder);

        // Work on a copy so a failure part-way never leaves the song half merged.
        var copiedScore = ScoreCopier.DeepCopy(score);
        var sourceTracks = selectedInOrder.Select(index => copiedScore.Tracks[index]).ToList();
        var mergedTrack = BuildMergedTrack(sourceTracks, score.MasterBars.Count);
        if (!string.IsNullOrWhiteSpace(settings.NewName))
        {
            mergedTrack.Name = settings.NewName.Trim();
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

    private static void CheckDrumsNotMixed(Score score, List<int> selectedInOrder)
    {
        int drumTrackCount = selectedInOrder.Count(index => score.Tracks[index].IsPercussion);
        if (drumTrackCount > 0 && drumTrackCount < selectedInOrder.Count)
        {
            throw new TrackOperationException("Merge: drum tracks cannot be merged with pitched tracks.");
        }
    }

    private static Track BuildMergedTrack(List<Track> sourceTracks, int barCount)
    {
        var mergedTrack = sourceTracks[0];
        var targetStaff = mergedTrack.Staves[0];
        var sourceStaves = sourceTracks.SelectMany(track => track.Staves).ToList();
        for (int barIndex = 0; barIndex < barCount; barIndex++)
        {
            MergeBar(sourceStaves, targetStaff, barIndex);
        }

        PadVoices(targetStaff);

        // Every note now lives in the first staff, so the other staves are dropped.
        while (mergedTrack.Staves.Count > 1)
        {
            mergedTrack.Staves.RemoveAt(mergedTrack.Staves.Count - 1);
        }

        return mergedTrack;
    }

    private static void MergeBar(List<Staff> sourceStaves, Staff targetStaff, int barIndex)
    {
        var targetBar = targetStaff.Bars[barIndex];
        var noteVoices = CollectNoteVoices(sourceStaves, barIndex);
        if (noteVoices.Count > MaximumVoicesPerBar)
        {
            throw new TrackOperationException(
                $"Merge: bar {barIndex + 1} would need {noteVoices.Count} voices, but a bar can hold at most {MaximumVoicesPerBar}.");
        }

        if (noteVoices.Count == 0)
        {
            // Only rests: keep the first track's first voice so the bar stays valid.
            noteVoices.Add((targetBar.Voices[0], targetStaff));
        }

        foreach (var (voice, staff) in noteVoices)
        {
            NoteRefretter.FitVoice(voice, staff, targetStaff, barIndex + 1);
        }

        targetBar.Voices.Clear();
        foreach (var (voice, _) in noteVoices)
        {
            targetBar.AddVoice(voice);
        }
    }

    private static List<(Voice Voice, Staff Staff)> CollectNoteVoices(List<Staff> sourceStaves, int barIndex)
    {
        var noteVoices = new List<(Voice Voice, Staff Staff)>();
        foreach (var staff in sourceStaves)
        {
            var voicesWithNotes = staff.Bars[barIndex].Voices.Where(HasNotes);
            noteVoices.AddRange(voicesWithNotes.Select(voice => (voice, staff)));
        }

        return noteVoices;
    }

    private static bool HasNotes(Voice voice) => voice.Beats.Any(beat => beat.Notes.Count > 0);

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
        voice.AddBeat(new Beat { IsEmpty = true, Duration = Duration.Whole });
        return voice;
    }
}
