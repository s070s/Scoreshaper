using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Sets how far the written pitch of a track is above its sounding pitch, in semitones (a B flat clarinet is read 2 above, an alto saxophone 9 above, a guitar 12 above;
/// a negative number reads lower). It moves every staff of the track as alphaTab's DisplayTranspositionPitch does (the sign is the other way round), so only the way the
/// staff is drawn changes: the notes, playback and the sounding pitches never do, and a Guitar Pro save keeps it. A drum track has no written pitch.
/// </summary>
public sealed class SetWrittenPitchCommand(int trackIndex, int semitonesAbove) : IEditCommand
{
    public const int MostSemitones = 36;

    private List<(Staff Staff, double Shift)> before = [];
    private List<(Note Note, NoteAccidentalMode Sign)> signsBefore = [];

    public string Description => semitonesAbove == 0 ? "Write the track at its sounding pitch" : $"Write the track {Words(semitonesAbove)}";

    /// <summary>The written pitch of a track in semitones above the sounding pitch (the first staff's).</summary>
    public static int Of(Track track) => -(int)track.Staves[0].DisplayTranspositionPitch;

    /// <summary>"2 semitones higher", "an octave lower".</summary>
    public static string Words(int semitonesAbove)
    {
        int distance = Math.Abs(semitonesAbove);
        string size = distance == MusicLimits.SemitonesPerOctave ? "an octave" : $"{distance} {(distance == 1 ? "semitone" : "semitones")}";
        return $"{size} {(semitonesAbove > 0 ? "higher" : "lower")}";
    }

    public EditResult Apply(Score score)
    {
        string problem = score.Tracks.ElementAtOrDefault(trackIndex)?.IsPercussion == true ? "A drum track has no written pitch." : TrackLayout.CheckPitched(score, trackIndex);
        if (problem.Length == 0 && Math.Abs(semitonesAbove) > MostSemitones)
        {
            problem = $"The written pitch goes up or down at most {MostSemitones} semitones.";
        }

        var track = problem.Length == 0 ? score.Tracks[trackIndex] : null;
        if (track is not null && track.Staves.All(staff => -(int)staff.DisplayTranspositionPitch == semitonesAbove))
        {
            problem = semitonesAbove == 0 ? "The track is already written at its sounding pitch." : $"The track is already written {Words(semitonesAbove)}.";
        }

        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        before = track!.Staves.Select(staff => (staff, staff.DisplayTranspositionPitch)).ToList();
        signsBefore = StaffPitch.DropSigns(track, semitonesAbove - Of(track));
        track.Staves.ToList().ForEach(staff => staff.DisplayTranspositionPitch = -semitonesAbove);
        return EditResult.Done(Enumerable.Range(0, track.Staves[0].Bars.Count).ToList());
    }

    public void Undo(Score score)
    {
        before.ForEach(entry => entry.Staff.DisplayTranspositionPitch = entry.Shift);
        StaffPitch.GiveSignsBack(signsBefore);
    }
}
