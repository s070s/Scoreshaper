using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Tracks;

/// <summary>
/// Drum notes store an index into their track's articulation list, not the drum sound number,
/// so moving or splitting drum notes goes through this class.
/// </summary>
public static class DrumSounds
{
    private const int AcousticKick = 35;
    private const int Kick = 36;
    private const int Snare = 38;
    private const int ElectricSnare = 40;
    // Guitar Pro's kits give their side stick (Sticks) the sound number of the electric snare.
    private const int SticksId = 31;

    /// <summary>Sounding pitch for any note; drum notes give their drum sound number (General MIDI).</summary>
    public static int SoundingPitch(Note note) => MusicReader.SoundingPitch(note);

    /// <summary>
    /// The number each note of the track counts as when whole songs are compared. Which of the two kick numbers or snare numbers a file has depends on its
    /// writer, so a track that uses only one of a pair counts it as 36 or 38. A track that uses both keeps them apart, and a side stick keeps its own.
    /// </summary>
    public static Func<Note, int> WholeSongPitchOf(Track track)
    {
        var used = track.Staves.SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats)
            .SelectMany(beat => beat.Notes).Where(IsDrumHit).Select(SoundingPitch).ToHashSet();
        var countsAs = new Dictionary<int, int>();
        if (!used.Contains(Kick))
        {
            countsAs[AcousticKick] = Kick;
        }

        if (!used.Contains(Snare))
        {
            countsAs[ElectricSnare] = Snare;
        }

        return note => IsDrumHit(note) ? countsAs.GetValueOrDefault(SoundingPitch(note), SoundingPitch(note)) : SoundingPitch(note);
    }

    /// <summary>A drum note that may be a kick or a snare: every drum note but the side stick.</summary>
    private static bool IsDrumHit(Note note)
    {
        if (!note.IsPercussion)
        {
            return false;
        }

        var articulations = note.Beat.Voice.Bar.Staff.Track.PercussionArticulations;
        int index = (int)note.PercussionArticulation;
        return index < 0 || index >= articulations.Count || (int)articulations[index].Id != SticksId;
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
