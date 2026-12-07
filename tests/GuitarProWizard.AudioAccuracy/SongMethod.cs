using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.AudioAccuracy;

/// <summary>
/// The job followed by <see cref="AudioSongBuilder"/>, as the app will do it: prints what the song came to (bars, tracks, tuning, key suggestion,
/// notes left out, unsure count). The scores are the job's, so they equal the job method's.
/// </summary>
public sealed class SongMethod : IAccuracyMethod
{
    public string Name => "song";

    public Prediction Run(AccuracyCase accuracyCase)
    {
        var job = new JobMethod();
        Prediction prediction = job.Run(accuracyCase);
        AudioSong song = AudioSongBuilder.Build(job.LastResult!, accuracyCase.Kind);

        var staff = song.Score.Tracks[0].Staves[0];
        string tuning = staff.IsPercussion ? "drum kit" : string.Join(" ", staff.Tuning);
        string leftOut = song.LeftOutNotice.Length > 0 ? song.LeftOutNotice : "no notes left out";
        Console.WriteLine($"  {accuracyCase.Name}: song of {song.Score.MasterBars.Count} bars, {song.Score.Tracks.Count} track ({song.Score.Tracks[0].Name}), tuning {tuning}, "
            + $"key {song.KeySuggestion.Text}, {song.Marks.Count} notes, {song.UnsureMarks.Count()} unsure, {leftOut}");
        return prediction;
    }
}
