using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Tracks;

/// <summary>
/// Split by pitch: each matching track becomes one track per pitch range. Each note goes to the range holding
/// its sounding pitch (drums: drum sound number); strings and frets are kept; beats left without notes become rests.
/// A range without notes gets no track (a warning says so); tracks that share a name are numbered ("Guitar 1 (Low)").
/// </summary>
internal sealed class SplitByPitchOperation : ITrackOperation
{
    public string Validate(TrackOperationSettings settings)
    {
        if (!TryGetRanges(settings, out _, out string error))
        {
            return error;
        }

        return TrackListEditor.RuleProblem(settings.Rule);
    }

    public void Apply(Score score, TrackOperationSettings settings, List<string> warnings)
    {
        var selected = TrackListEditor.SelectTracks(score, settings, warnings);
        if (selected.Count == 0)
        {
            return;
        }

        TryGetRanges(settings, out var ranges, out _);
        var baseNames = TrackListEditor.BaseNames(score, selected, settings.Kind, warnings);

        // One full-score copy per range gives each range its own independent track copies.
        var copiedScores = ranges.Select(_ => ScoreCopier.DeepCopy(score)).ToList();
        var tracks = new List<Track>();
        for (int trackIndex = 0; trackIndex < score.Tracks.Count; trackIndex++)
        {
            if (!selected.Contains(trackIndex))
            {
                tracks.Add(score.Tracks[trackIndex]);
                continue;
            }

            if (!HasNotes(score.Tracks[trackIndex]))
            {
                // A track without any notes has nothing to split: keep it as it was.
                warnings.Add($"{TrackOperationNames.Of(settings.Kind)}: \"{score.Tracks[trackIndex].Name}\" has no notes, so it was not split.");
                tracks.Add(score.Tracks[trackIndex]);
                continue;
            }

            var rangeTracks = new List<Track>();
            for (int rangeIndex = 0; rangeIndex < ranges.Count; rangeIndex++)
            {
                var rangeTrack = BuildRangeTrack(copiedScores[rangeIndex].Tracks[trackIndex], ranges, rangeIndex, baseNames[trackIndex]);
                if (HasNotes(rangeTrack))
                {
                    rangeTracks.Add(rangeTrack);
                    continue;
                }

                warnings.Add($"{TrackOperationNames.Of(settings.Kind)}: no notes in the {ranges[rangeIndex].Label} range of \"{baseNames[trackIndex]}\", so there is no \"{rangeTrack.Name}\" track.");
            }

            tracks.AddRange(rangeTracks);
        }

        TrackListEditor.SetTracks(score, tracks, settings.Kind);
    }

    /// <summary>Ranges win over the split note when both are set.</summary>
    private static bool TryGetRanges(TrackOperationSettings settings, out List<PitchRange> ranges, out string error)
    {
        if (!string.IsNullOrWhiteSpace(settings.PitchRanges))
        {
            return PitchRanges.TryParse(settings.PitchRanges, out ranges, out error);
        }

        if (!NoteNames.TryParse(settings.SplitNote, out int splitPitch))
        {
            ranges = [];
            error = $"\"{settings.SplitNote}\" is not a note name. Use names like C4, F#2 or Bb3.";
            return false;
        }

        ranges = PitchRanges.FromSplitNote(splitPitch);
        error = "";
        return true;
    }

    private static bool HasNotes(Track track) => Building.ScoreFacts.AllBeats(track).Any(beat => beat.Notes.Count > 0);

    private static Track BuildRangeTrack(Track track, List<PitchRange> ranges, int rangeIndex, string baseName)
    {
        string name = track.Name ?? "";
        foreach (var beat in Building.ScoreFacts.AllBeats(track))
        {
            KeepNotesInRange(beat, ranges, rangeIndex, name);
        }

        track.Name = $"{baseName} ({ranges[rangeIndex].Label})";
        return track;
    }

    private static void KeepNotesInRange(Beat beat, List<PitchRange> ranges, int rangeIndex, string trackName)
    {
        bool hadNotes = beat.Notes.Count > 0;
        // Copy the list first because removing notes changes beat.Notes.
        foreach (var note in beat.Notes.ToList())
        {
            int pitch = DrumSounds.SoundingPitch(note);
            int noteRange = PitchRanges.FindRange(ranges, pitch);
            if (noteRange < 0)
            {
                int barNumber = (int)beat.Voice.Bar.Index + 1;
                throw new TrackOperationException(
                    $"{TrackOperationNames.Of(TrackOperationKind.SplitByPitch)}: note {NoteNames.ToName(pitch)} in bar {barNumber} of \"{trackName}\" is outside every note range.");
            }

            if (noteRange != rangeIndex)
            {
                beat.RemoveNote(note);
            }
        }

        if (hadNotes && beat.Notes.Count == 0)
        {
            BeatEffects.ClearNoteMarks(beat);
        }
    }
}
