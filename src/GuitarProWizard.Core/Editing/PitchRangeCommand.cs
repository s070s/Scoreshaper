using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Gives a pitched track its playable range (<see cref="TrackRanges"/>), or takes the custom range away (null: the instrument's default again).
/// The notes are not changed; notes outside the new range are drawn red and named in the warning of the result.
/// </summary>
public sealed class SetPitchRangeCommand(int trackIndex, PitchRange? range) : IEditCommand
{
    private PitchRange? oldRange;

    public string Description => range is null ? "Use the default pitch range" : $"Set the pitch range to {range.Words}";

    public EditResult Apply(Score score)
    {
        if (trackIndex < 0 || trackIndex >= score.Tracks.Count)
        {
            return EditResult.Refused("There is no such track.");
        }

        var track = score.Tracks[trackIndex];
        string problem = DrumProblem(track);
        problem = problem.Length > 0 ? problem : range?.Problem() ?? "";
        if (problem.Length == 0 && Equals(TrackRanges.Custom(track), range))
        {
            problem = range is null ? "The track already has its default range." : $"The range is already {range.Words}.";
        }

        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        oldRange = TrackRanges.Custom(track);
        TrackRanges.Set(track, range);
        return EditResult.Done([]);
    }

    public void Undo(Score score) => TrackRanges.Set(score.Tracks[trackIndex], oldRange);

    /// <summary>"" for a track that can have a pitch range; a drum track has none.</summary>
    internal static string DrumProblem(Track track) => track.IsPercussion ? "A drum track has no pitch range." : "";
}
