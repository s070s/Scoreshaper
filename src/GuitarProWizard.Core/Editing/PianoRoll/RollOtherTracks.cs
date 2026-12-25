using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// The notes of the other visible tracks and of the other staff of the edited track, drawn faintly behind the edited notes and never edited (FR-A29, BR-GA7,
/// BR-GA30). Hidden tracks are left out.
/// A drum roll shows only the other drum tracks and a pitched roll only the pitched ones, because a drum sound is not a pitch. Every note is faint
/// (<see cref="RollNote.IsFaint"/>) and its <see cref="RollNote.Position"/> names its track and staff, so a click on it can switch there (FR-S06).
/// </summary>
public sealed class RollOtherTracks
{
    /// <summary>The voice number that no note has, so every note of a model read with it is faint.</summary>
    private const int NoEditedVoice = -1;

    private readonly List<RollModel> models = [];
    private List<(int Track, int Staff)> built = [];

    /// <summary>One model per shown staff that is not edited, in track order.</summary>
    public IReadOnlyList<RollModel> Models => models;

    /// <summary>Goes up whenever the notes or the shown tracks changed, so the App knows to paint again.</summary>
    public int Version { get; private set; }

    /// <summary>
    /// Brings the notes in step with the song: all of them are read again when the shown staves changed or the edited track was read whole, else only the bars
    /// the refresh names. <paramref name="activeTrack"/> and <paramref name="activeStaff"/> are the roll's own staff, left out here.
    /// </summary>
    public void Refresh(Score score, IReadOnlyList<int> shownTracks, int activeTrack, int activeStaff, RollRefresh refresh)
    {
        var wanted = StavesToShow(score, shownTracks, activeTrack, activeStaff);
        bool isSameStaves = wanted.SequenceEqual(built);
        if (isSameStaves && refresh.Kind == RollRefreshKind.Unchanged)
        {
            return;
        }

        Version++;
        if (isSameStaves && refresh.Kind == RollRefreshKind.Bars)
        {
            models.ForEach(model => model.RebuildBars(score, refresh.Bars));
            return;
        }

        models.Clear();
        models.AddRange(wanted.Select(place => RollModel.Build(score, place.Track, place.Staff, NoEditedVoice)));
        built = wanted;
    }

    /// <summary>Every note of the other tracks that sounds at some moment of [fromTick, toTick) and has a pitch from lowPitch to highPitch, in track order.</summary>
    public IEnumerable<RollNote> NotesIn(long fromTick, long toTick, int lowPitch, int highPitch) =>
        models.SelectMany(model => model.NotesIn(fromTick, toTick, lowPitch, highPitch));

    private static List<(int Track, int Staff)> StavesToShow(Score score, IReadOnlyList<int> shownTracks, int activeTrack, int activeStaff)
    {
        var activeStaffOfScore = score.Tracks.ElementAtOrDefault(activeTrack)?.Staves.ElementAtOrDefault(activeStaff);
        if (activeStaffOfScore is null)
        {
            return [];
        }

        bool isDrumRoll = RollDrumRows.IsDrumView(activeStaffOfScore);
        var staves = new List<(int Track, int Staff)>();
        var tracks = shownTracks.Append(activeTrack).Distinct().Where(track => track >= 0 && track < score.Tracks.Count);
        foreach (int trackIndex in tracks.Order())
        {
            var track = score.Tracks[trackIndex];
            for (int staffIndex = 0; staffIndex < track.Staves.Count; staffIndex++)
            {
                bool isEdited = trackIndex == activeTrack && staffIndex == activeStaff;
                if (!isEdited && RollDrumRows.IsDrumView(track.Staves[staffIndex]) == isDrumRoll)
                {
                    staves.Add((trackIndex, staffIndex));
                }
            }
        }

        return staves;
    }
}
