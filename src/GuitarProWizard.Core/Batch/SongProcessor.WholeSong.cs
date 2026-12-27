using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Tracks;
using GuitarProWizard.Core.Validation;

namespace GuitarProWizard.Core.Batch;

public sealed partial class SongProcessor
{
    /// <summary>
    /// Songs with the same answer can get the same file names, so a run works on them one after another, in song order: which
    /// one gets the number then does not depend on which is finished first.
    /// </summary>
    public string NameGroupOf(string sourcePath, string relativePath)
    {
        bool hasSongsOwnName = settings.Output.FolderPerSong || FileNamer.HasVariable(settings.Output.FileNameTemplate, "song");
        string songName = hasSongsOwnName ? FileNamer.SafeName(SongNameOf(sourcePath, relativePath)) : "";
        return Path.Combine(Path.GetDirectoryName(relativePath) ?? "", songName);
    }

    /// <summary>The song's name as the run names its files (shortened, and with its file type when a song of the same name sits next to it).</summary>
    public string WholeSongName(string sourcePath) => FileNamer.SafeName(SongNameOf(sourcePath));

    /// <summary>
    /// The whole song as one MIDI file with the run's changes (key, tuning, every pitch change, track rules): the song is read and
    /// changed by the same code a run uses, then written like a part that holds every bar. Nothing is written to disk.
    /// Problem is a plain sentence when the song cannot be made.
    /// </summary>
    public bool TryMakeWholeSongMidi(string sourcePath, string relativePath, out byte[] midi, out string problem)
    {
        midi = [];
        problem = "";
        var report = new FileReport { SourcePath = sourcePath, RelativePath = relativePath, Status = FileStatus.Processing };
        try
        {
            return MakeWholeSongMidi(report, out midi, out problem);
        }
        catch (Exception error) when (error is TrackOperationException or PlanException or Pitch.PitchException or InvalidDataException)
        {
            problem = error.Message;
            return false;
        }
    }

    private bool MakeWholeSongMidi(FileReport report, out byte[] midi, out string problem)
    {
        midi = [];
        problem = "";
        var song = LoadSong(report);
        if (song == null)
        {
            problem = report.Reason.Length > 0 ? report.Reason : "The song could not be read.";
            return false;
        }

        var keptTracks = KeptTracks.Select(song.Score, TrackRule.Parse(settings.Tracks.KeepTracks));
        if (keptTracks.Count == 0)
        {
            problem = "No track matches the \"Keep tracks\" rule, so there is nothing to save.";
            return false;
        }

        var allBars = AllBars(song.Score);
        // Before the build, which drops the lyrics a singer is partly known by.
        var families = keptTracks.Select(index => InstrumentFamilies.Of(song.Score.Tracks[index])).ToList();
        var built = ScoreBuilder.Build(song.Pool, allBars, keptTracks, settings.Keep, settings.Split.WriteOutRepeats);
        var score = built.Score;
        var expected = new ExpectedContent(allBars.Count, keptTracks.Count, song.Pool.CountNotes(allBars, keptTracks) + built.NotesWrittenOut);
        if (settings.Tracks.Operations.Any(operation => operation.When == OperationTiming.AfterSplit))
        {
            SongFamilies.Remember(score, families);
            TrackOperationRunner.Apply(score, settings.Tracks.Operations, OperationTiming.AfterSplit);
            expected = new ExpectedContent(allBars.Count, score.Tracks.Count, ScoreFacts.CountNotes(score));
        }

        if (settings.Run.ValidateOutputs)
        {
            problem = OutputValidator.CheckBuiltScore(score, expected);
            if (problem.Length > 0)
            {
                return false;
            }
        }

        midi = MidiWriter.ToBytes(score);
        problem = OutputValidator.CheckMidi(midi);
        return problem.Length == 0;
    }
}
