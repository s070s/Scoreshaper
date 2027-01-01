using AlphaTab.Model;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Building;

public sealed class BuildResult
{
    public required Score Score { get; init; }
    public List<string> Warnings { get; } = [];

    /// <summary>Notes added by writing out "repeat the previous bar" marks (see SimileWriter).</summary>
    public int NotesWrittenOut { get; init; }
}

/// <summary>Builds a new score from a source bar list and a track list.</summary>
public static class ScoreBuilder
{
    /// <summary>
    /// bars = source bar indexes (0-based) in output order (gaps and repeats allowed); trackIndexes = source tracks.
    /// Applies the per-part fix-ups and drops optional content per KeepSettings.
    /// removeRepeatSigns = true when repeats were written out (all repeat signs become plain bars).
    /// isSpeedUp = the same bars come once per practice speed (every jump is then left out).
    /// songBars = the song's own number (1-based) of each bar of the part, for warnings; null = the pool is the song.
    /// </summary>
    public static BuildResult Build(
        BarPool pool, IReadOnlyList<int> bars, IReadOnlyList<int> trackIndexes, KeepSettings keep, bool removeRepeatSigns = false,
        bool isSpeedUp = false, IReadOnlyList<int>? songBars = null)
    {
        var part = new Score();
        CopySongInfo(pool.Template, part);
        foreach (int trackIndex in trackIndexes)
        {
            var track = TrackCopier.CreateEmptyCopy(pool.Template.Tracks[trackIndex]);
            // "#N" in After-split track rules still means the song's track N.
            Music.SongTrackNumbers.Remember(track, trackIndex + 1);
            part.AddTrack(track);
        }

        foreach (int sourceBar in bars)
        {
            MoveBar(pool.TakeCopyFor(sourceBar), sourceBar, trackIndexes, part);
        }

        var result = new BuildResult { Score = part, NotesWrittenOut = SimileWriter.WriteOut(part, bars, trackIndexes, pool) };
        PartFixer.Apply(part, bars, trackIndexes, pool, removeRepeatSigns, result.Warnings, isSpeedUp, songBars);
        OptionalContentFilter.Apply(part, keep);
        ScoreFacts.FinishChanges(part);
        return result;
    }

    private static void MoveBar(Score copy, int sourceBar, IReadOnlyList<int> trackIndexes, Score part)
    {
        // While the copy still holds every track: the part waits at a fermata as long as the whole band.
        Export.FermataHold.KeepLengths(copy, sourceBar);
        ScoreFacts.MoveInto(part, copy.MasterBars[sourceBar]);
        for (int partTrack = 0; partTrack < trackIndexes.Count; partTrack++)
        {
            var sourceStaves = copy.Tracks[trackIndexes[partTrack]].Staves;
            for (int staffIndex = 0; staffIndex < sourceStaves.Count; staffIndex++)
            {
                var partStaff = part.Tracks[partTrack].Staves[staffIndex];
                var bar = sourceStaves[staffIndex].Bars[sourceBar];
                ScoreFacts.CarryChords(bar, sourceStaves[staffIndex], partStaff);
                ScoreFacts.MoveInto(partStaff, bar);
            }
        }
    }

    private static void CopySongInfo(Score from, Score to)
    {
        to.Title = from.Title;
        to.SubTitle = from.SubTitle;
        to.Artist = from.Artist;
        to.Album = from.Album;
        to.Words = from.Words;
        to.Music = from.Music;
        to.Copyright = from.Copyright;
        to.Tab = from.Tab;
        to.Instructions = from.Instructions;
        to.Notices = from.Notices;
        to.Stylesheet = from.Stylesheet;
        to.Style = from.Style;
        // Not the list of bars per single line (SystemsLayout): it is wrong for a part.
        to.DefaultSystemsLayout = TrackCopier.CarriedLayout(from.DefaultSystemsLayout);
    }
}

/// <summary>Creates a track with the same settings and staves but no bars.</summary>
public static class TrackCopier
{
    /// <summary>
    /// The bars per line of a new file: a 3 or 4 may be nobody's choice (see <see cref="Editing.BarsPerLineChoice"/>) and is left as a new song has it,
    /// so the file of a song without its own number stays as it was.
    /// </summary>
    internal static double CarriedLayout(double bars) =>
        Editing.BarsPerLineChoice.IsUnclear((int)bars) ? Editing.BarsPerLineChoice.ReaderDefault : bars;

    public static Track CreateEmptyCopy(Track source)
    {
        var track = new Track
        {
            Name = source.Name,
            ShortName = source.ShortName,
            Color = source.Color,
            PlaybackInfo = source.PlaybackInfo,
            IsVisibleOnMultiTrack = source.IsVisibleOnMultiTrack,
            Style = source.Style,
            DefaultSystemsLayout = CarriedLayout(source.DefaultSystemsLayout),
        };
        foreach (var articulation in source.PercussionArticulations)
        {
            track.PercussionArticulations.Add(articulation);
        }

        foreach (var sourceStaff in source.Staves)
        {
            track.AddStaff(CreateEmptyStaff(sourceStaff));
        }

        return track;
    }

    private static Staff CreateEmptyStaff(Staff source)
    {
        var staff = new Staff
        {
            StringTuning = source.StringTuning,
            Capo = source.Capo,
            TranspositionPitch = source.TranspositionPitch,
            DisplayTranspositionPitch = source.DisplayTranspositionPitch,
            ShowTablature = source.ShowTablature,
            ShowStandardNotation = source.ShowStandardNotation,
            ShowSlash = source.ShowSlash,
            ShowNumbered = source.ShowNumbered,
            IsPercussion = source.IsPercussion,
            StandardNotationLineCount = source.StandardNotationLineCount,
        };
        // No chord list yet: each bar that is moved in brings the chords it names (ScoreFacts.CarryChords).
        return staff;
    }
}
