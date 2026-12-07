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
