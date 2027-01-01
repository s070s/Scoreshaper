using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>The list of the Print and the Export window, All tracks and the song's parts, and which of them are ticked.</summary>
public sealed class PartTicks
{
    public const string AllTracksHint = "One sheet with every track of the song";

    private const string HiddenTracksSentence = "Hidden tracks are included. To choose only some tracks, make a part in File > Parts….";

    private readonly HashSet<string> ticked;
    private bool isAllTracksTouched;

    /// <summary>
    /// <paramref name="remembered"/> are the ticks of the last time. A part that the screen shows (View, Part) is the only tick, also over them
    /// (<paramref name="onScreen"/> is null when all tracks are shown).
    /// </summary>
    public PartTicks(IEnumerable<string> remembered, SongPart? onScreen) => ticked = onScreen is null ? [.. remembered] : [onScreen.Name];

    /// <summary>The part the screen shows, or null when it shows all tracks or a choice of tracks that is no part.</summary>
    public static SongPart? PartOnScreen(Score score, IReadOnlyList<int> shownTracks) =>
        shownTracks.Count == score.Tracks.Count ? null : SongParts.PartShowing(score, shownTracks);

    /// <summary>The line of the Print and the Export window while tracks are hidden and no part holds just the shown ones; else "".</summary>
    public static string HiddenTracksLine(Score score, IReadOnlyList<int> shownTracks)
    {
        bool hasHidden = shownTracks.Count < score.Tracks.Count;
        return hasHidden && PartOnScreen(score, shownTracks) is null ? HiddenTracksSentence : "";
    }

    public bool IsTicked(string name) => ticked.Contains(name);

    /// <summary>
    /// The musician ticked or unticked a box. All tracks that was the only tick when the window opened is taken off by the first part they tick, or
    /// the whole score would come out with it; a tick they set there themselves stays.
    /// </summary>
    public void Set(string name, bool isTicked)
    {
        if (IsTicked(name) == isTicked)
        {
            return;
        }

        bool isAllTracks = name == SongParts.AllTracksName;
        bool wasOnlyAllTracks = ticked.Count == 1 && IsTicked(SongParts.AllTracksName);
        isAllTracksTouched |= isAllTracks;
        if (isTicked)
        {
            ticked.Add(name);
        }
        else
        {
            ticked.Remove(name);
        }

        if (isTicked && !isAllTracks && wasOnlyAllTracks && !isAllTracksTouched)
        {
            ticked.Remove(SongParts.AllTracksName);
        }
    }
}
