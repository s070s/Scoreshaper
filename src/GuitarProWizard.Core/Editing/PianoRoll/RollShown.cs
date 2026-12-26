using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>Two questions the piano roll's tools ask. They are about the roll and the song as they are now, not about what was drawn last.</summary>
public static class RollShown
{
    /// <summary>"" when there is a roll and it is on screen, else the sentence that asks to show it. A hidden roll keeps its model, so both are asked.</summary>
    public static string Refusal(RollModel? model, bool isShown) => model is null || !isShown ? RollViewTools.ShowRollFirst : "";

    /// <summary>
    /// Whether the roll shows this staff as drum rows; false without a track, and when the track or the staff is not in the song any more (a hidden roll keeps
    /// its old numbers). The drawn rows are only read again while the roll is on screen.
    /// </summary>
    public static bool IsDrumTrack(Score score, int track, int staff)
    {
        if (track < 0 || track >= score.Tracks.Count)
        {
            return false;
        }

        var staves = score.Tracks[track].Staves;
        return staff >= 0 && staff < staves.Count && RollDrumRows.IsDrumView(staves[staff]);
    }
}
