namespace GuitarProWizard.Core.Help;

/// <summary>The sentence above the track boxes when the last tick is taken away: an empty rule would mean every track, so the tick comes back.</summary>
public static class TrackTickNotice
{
    public const string LastTrackText = "At least one track must stay. Tick another track first.";

    /// <summary>The sentence when no box is ticked, else "".</summary>
    public static string For(IReadOnlyList<bool> ticked) => ticked.Contains(true) ? "" : LastTrackText;
}
