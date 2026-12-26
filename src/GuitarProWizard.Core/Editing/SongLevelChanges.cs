using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>One volume or pan change inside a song, by its place: track, staff, bar and voice, and the tick in the bar where its beat starts.</summary>
public sealed record LevelChange(int Track, int Staff, int Bar, int Voice, double Tick, AutomationType Kind, double Value, bool IsLinear, double Position);

/// <summary>
/// The volume and pan changes inside a song. A Guitar Pro file cannot hold them (the writer keeps only sound changes and pedal marks), so a copy of a song
/// made through such a file gets them from its source here.
/// </summary>
internal static class SongLevelChanges
{
    public static List<LevelChange> Of(Score score)
    {
        var changes = new List<LevelChange>();
        foreach (var beat in AllBeats(score))
        {
            var bar = beat.Voice.Bar;
            changes.AddRange(beat.Automations.Where(IsLevel).Select(change => new LevelChange((int)bar.Staff.Track.Index, (int)bar.Staff.Index, (int)bar.Index,
                (int)beat.Voice.Index, beat.PlaybackStart, change.Type, change.Value, change.IsLinear, change.RatioPosition)));
        }

        return changes;
    }

    /// <summary>Takes the changes of the song away and puts these in their place; a change whose beat is not there is left out.</summary>
    public static void Replace(Score score, IReadOnlyList<LevelChange> changes)
    {
        foreach (var beat in AllBeats(score))
        {
            TakeOff(beat);
        }

        foreach (var change in changes)
        {
            BeatAt(score, change)?.Automations.Add(new Automation { Type = change.Kind, Value = change.Value, IsLinear = change.IsLinear, RatioPosition = change.Position });
        }
    }

    private static bool IsLevel(Automation change) => change.Type is AutomationType.Volume or AutomationType.Balance;

    private static IEnumerable<Beat> AllBeats(Score score) =>
        score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats);

    private static void TakeOff(Beat beat)
    {
        for (int index = beat.Automations.Count - 1; index >= 0; index--)
        {
            if (IsLevel(beat.Automations[index]))
            {
                beat.Automations.RemoveAt(index);
            }
        }
    }

    /// <summary>Found by its start, not its number: a copy can have rests where the source had empty space. A grace note shares its start; the main beat goes first.</summary>
    private static Beat? BeatAt(Score score, LevelChange change) =>
        score.Tracks.ElementAtOrDefault(change.Track)?.Staves.ElementAtOrDefault(change.Staff)?.Bars.ElementAtOrDefault(change.Bar)?.Voices
            .ElementAtOrDefault(change.Voice)?.Beats.Where(beat => beat.PlaybackStart == change.Tick).OrderBy(beat => beat.GraceType != GraceType.None).FirstOrDefault();
}
