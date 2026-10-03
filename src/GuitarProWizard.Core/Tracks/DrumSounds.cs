using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Tracks;

/// <summary>
/// Drum notes store an index into their track's articulation list, not the drum sound number,
/// so moving or splitting drum notes goes through this class.
/// </summary>
internal static class DrumSounds
{
    /// <summary>Sounding pitch for any note; drum notes give their drum sound number (General MIDI).</summary>
    public static int SoundingPitch(Note note)
    {
        if (!note.IsPercussion)
        {
            return MusicReader.SoundingPitch(note);
        }

        // Without an articulation list (older Guitar Pro files) the number already is the drum sound.
        var articulations = note.Beat.Voice.Bar.Staff.Track.PercussionArticulations;
        int index = MusicReader.SoundingPitch(note);
        if (index < 0 || index >= articulations.Count)
        {
            return index;
        }

        return (int)articulations[index].OutputMidiNumber;
    }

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
        for (int index = 0; index < targetList.Count; index++)
        {
            bool sameSound = targetList[index].OutputMidiNumber == articulation.OutputMidiNumber;
            if (sameSound && targetList[index].StaffLine == articulation.StaffLine)
            {
                return index;
            }
        }

        targetList.Add(articulation);
        return targetList.Count - 1;
    }
}
