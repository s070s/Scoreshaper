using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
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
        var made = new List<Track>();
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
            int droppedJoins = 0;
            for (int rangeIndex = 0; rangeIndex < ranges.Count; rangeIndex++)
            {
                var rangeTrack = copiedScores[rangeIndex].Tracks[trackIndex];
                droppedJoins += BuildRangeTrack(rangeTrack, ranges, rangeIndex, baseNames[trackIndex]);
                if (HasNotes(rangeTrack))
                {
                    rangeTracks.Add(rangeTrack);
                    continue;
                }

                warnings.Add($"{TrackOperationNames.Of(settings.Kind)}: no notes in the {ranges[rangeIndex].Label} range of \"{baseNames[trackIndex]}\", so there is no \"{rangeTrack.Name}\" track.");
            }

            tracks.AddRange(rangeTracks);
            made.AddRange(rangeTracks);
            if (droppedJoins > 0)
            {
                warnings.Add($"{TrackOperationNames.Of(settings.Kind)}: \"{baseNames[trackIndex]}\": {LooseJoins.Sentence(droppedJoins)}");
            }
        }

        TrackLayout.TellShortNamesApart(made, tracks);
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

    /// <summary>Leaves the notes of one range on the track and gives back how many hammer-ons and slides lost their next note.</summary>
    private static int BuildRangeTrack(Track track, List<PitchRange> ranges, int rangeIndex, string baseName)
    {
        string name = track.Name ?? "";
        // Read before any note goes: a hammer-on or slide may lead to a note of another range.
        var joins = Building.ScoreFacts.AllBeats(track)
            .SelectMany(beat => beat.Notes)
            .Where(note => LooseJoins.TargetOf(note) is not null)
            .Select(note => (From: note, To: LooseJoins.TargetOf(note)!))
            .ToList();
        foreach (var beat in Building.ScoreFacts.AllBeats(track))
        {
            KeepNotesInRange(beat, ranges, rangeIndex, name);
        }

        // Before the song is finished again: alphaTab would join a mark without its link to the next note on the string.
        int droppedJoins = LooseJoins.TakeOff(joins);
        // A grace note whose notes all went to another range is only an empty place.
        foreach (var staff in track.Staves)
        {
            EmptyGraceBeats.Drop(staff);
        }

        TrackLayout.SetName(track, $"{baseName} ({ranges[rangeIndex].Label})");
        return droppedJoins;
    }

    private static void KeepNotesInRange(Beat beat, List<PitchRange> ranges, int rangeIndex, string trackName)
    {
        bool hadNotes = beat.Notes.Count > 0;
        // Copy the list first because removing notes changes beat.Notes.
        foreach (var note in beat.Notes.ToList())
        {
            // A held note goes where the first note of its tie goes, whatever kind of harmonic it has itself.
            int pitch = DrumSounds.SoundingPitch(MusicReader.TieStart(note));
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
