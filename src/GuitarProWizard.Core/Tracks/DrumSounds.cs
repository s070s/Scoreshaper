using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Tracks;

/// <summary>
/// Drum notes store an index into their track's articulation list, not the drum sound number,
/// so moving or splitting drum notes goes through this class.
/// </summary>
public static class DrumSounds
{
    /// <summary>Sounding pitch for any note; drum notes give their drum sound number (General MIDI).</summary>
    public static int SoundingPitch(Note note) => MusicReader.SoundingPitch(note);

    /// <summary>
    /// Points the voice's drum notes at the same drum sound in the target track's articulation list,
    /// adding the articulation there when it is missing. Call while the voice still belongs to the source track.
    /// </summary>
    public static void MoveVoice(Voice voice, Track sourceTrack, Track targetTrack)
    {
        if (sourceTrack == targetTrack || sourceTrack.PercussionArticulations.Count == 0)
        {
            return;
        }

        var notes = voice.Beats.SelectMany(beat => beat.Notes);
        foreach (var note in notes)
        {
            int sourceIndex = (int)note.PercussionArticulation;
            if (sourceIndex < 0 || sourceIndex >= sourceTrack.PercussionArticulations.Count)
            {
                continue;
            }

            note.PercussionArticulation = TargetIndex(sourceTrack.PercussionArticulations[sourceIndex], targetTrack);
        }
    }

    private static int TargetIndex(InstrumentArticulation articulation, Track targetTrack)
    {
        var targetList = targetTrack.PercussionArticulations;
        var candidates = targetList.Where(candidate => candidate.OutputMidiNumber == articulation.OutputMidiNumber).ToList();

        // The articulation itself first (its Guitar Pro drum id, then its name): a rim shot and a half-open hi-hat share the number and line of the plain drum.
        var same = candidates.FirstOrDefault(candidate => candidate.Id == articulation.Id)
            ?? candidates.FirstOrDefault(candidate => candidate.ElementType == articulation.ElementType && !string.IsNullOrWhiteSpace(candidate.ElementType))
            ?? candidates.FirstOrDefault(candidate => candidate.StaffLine == articulation.StaffLine);
        if (same is not null)
        {
            return targetList.IndexOf(same);
        }

        targetList.Add(articulation);
        return targetList.Count - 1;
    }
}
