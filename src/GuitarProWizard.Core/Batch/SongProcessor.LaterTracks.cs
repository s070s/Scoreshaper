using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Tracks;

namespace GuitarProWizard.Core.Batch;

public sealed partial class SongProcessor
{
    /// <summary>
    /// The track changes after the split are applied when each part is written. A Preview, the family folders and "Also across
    /// songs" need their result before that, so they are tried once on a copy of the song that holds the group's tracks.
    /// The copy's warnings are not kept: writing the parts reports them.
    /// </summary>
    private void ApplyLaterChanges(LoadedSong song, SongJob job)
    {
        bool changesLater = settings.Tracks.Operations.Any(operation => operation.When == OperationTiming.AfterSplit);
        bool neededBeforeWriting = previewOnly || settings.Output.FolderPerInstrument || settings.Duplicates.AcrossSongs;
        if (!changesLater || !neededBeforeWriting)
        {
            return;
        }

        var pool = new BarPool(song.Source);
        var allBars = Enumerable.Range(0, pool.BarCount).ToList();
        var copy = ScoreBuilder.Build(pool, allBars, job.Group.TrackIndexes, settings.Keep, settings.Split.WriteOutRepeats).Score;
        SongFamilies.Remember(copy, job.TrackFamilies);
        try
        {
            var songBars = song.OriginalBars.Select(bar => bar + 1).ToList();
            TrackOperationRunner.Apply(copy, settings.Tracks.Operations, OperationTiming.AfterSplit, songBars);
        }
        catch (TrackOperationException error)
        {
            job.ChangesLeaveNoTracks = error.LeavesNoTracks;
            job.ChangeProblem = error.LeavesNoTracks ? $"{error.Message} Nothing to save for this part." : error.Message;
            return;
        }

        job.ChangedLater = copy;
        if (settings.Duplicates.AcrossSongs)
        {
            SongPlanner.MarkPartMusic(copy, new TrackGroup(job.Group.Name, AllTracks(copy)), job.Parts, settings.Match);
        }
    }
}
