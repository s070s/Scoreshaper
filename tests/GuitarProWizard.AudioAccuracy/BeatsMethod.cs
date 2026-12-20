using System.Diagnostics;
using GuitarProWizard.AudioAddon;

namespace GuitarProWizard.AudioAccuracy;

/// <summary>The add-on's librosa-style beat tracker, like the research's tempo-librosa (tempo = 60 / the median gap of the beats). Scores the tempo only.</summary>
public sealed class BeatsMethod : IAccuracyMethod
{
    private const double BytesPerMegabyte = 1e6;

    public string Name => "beats";

    public Prediction Run(AccuracyCase accuracyCase)
    {
        Stopwatch stopwatch = Stopwatch.StartNew();
        AudioSamples audio = AudioFile.Read(accuracyCase.AudioPath);
        double readSeconds = stopwatch.Elapsed.TotalSeconds;
        stopwatch.Restart();
        BeatResult result = BeatTracker.Track(audio.Samples, audio.SampleRate);
        stopwatch.Stop();

        double peakMegabytes = Process.GetCurrentProcess().PeakWorkingSet64 / BytesPerMegabyte;
        Console.WriteLine($"  {accuracyCase.Name}: {result.Found.BeatSeconds.Count} beats, {result.Found.BeatsPerMinute:F3} bpm (truth {accuracyCase.TruthBpm:F1}), {stopwatch.Elapsed.TotalSeconds:F2} s (read {readSeconds:F2} s), peak {peakMegabytes:F0} MB so far");

        return new Prediction([], result.Found.BeatsPerMinute, ExpectPitched: false, ExpectDrums: false);
    }
}

/// <summary>
/// beat_this (small, in the add-on's ONNX file) with the stage 1 tracker as its second opinion, as the job's Beats step runs them, like the research's
/// tempo-beatthis (tempo = 60 / the median gap of its beats; a tempo outside 40 to 300 is written as its half or double). Scores the tempo only.
/// </summary>
public sealed class BeatThisMethod : IAccuracyMethod
{
    private const double BytesPerMegabyte = 1e6;

    public string Name => "tempo-beatthis";

    public Prediction Run(AccuracyCase accuracyCase)
    {
        Stopwatch stopwatch = Stopwatch.StartNew();
        AudioSamples audio = AudioFile.Read(accuracyCase.AudioPath);
        double readSeconds = stopwatch.Elapsed.TotalSeconds;
        stopwatch.Restart();
        using OnnxModel model = OnnxModel.Open(Path.Combine(OnnxModel.ModelsFolder, ModelFiles.BeatThisName), ModelFiles.BeatThisSha256);
        BeatThisFrames frames = BeatThisInput.Run(model, audio);
        (double[] beats, double[] downbeats) = BeatThisTempo.PickPeaks(frames);
        TempoFinding found = BeatThisTempo.Find(beats, downbeats, BeatTracker.Track(audio.Samples, audio.SampleRate));
        stopwatch.Stop();

        double peakMegabytes = Process.GetCurrentProcess().PeakWorkingSet64 / BytesPerMegabyte;
        Console.WriteLine($"  {accuracyCase.Name}: {beats.Length} beats, {downbeats.Length} downbeats, {found.Tempos.Found.BeatsPerMinute:F3} bpm (truth {accuracyCase.TruthBpm:F1}), {found.TimeSignatureBeats}/{found.TimeSignatureUnit}{(found.Unsure ? ", unsure" : "")}, {stopwatch.Elapsed.TotalSeconds:F2} s (read {readSeconds:F2} s), peak {peakMegabytes:F0} MB so far");

        return new Prediction([], found.Tempos.Found.BeatsPerMinute, ExpectPitched: false, ExpectDrums: false);
    }
}
