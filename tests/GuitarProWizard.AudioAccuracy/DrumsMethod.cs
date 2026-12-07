using System.Diagnostics;
using GuitarProWizard.AudioAddon;
using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.AudioAccuracy;

/// <summary>The add-on's band onsets (kick, snare, hi-hat), like the research's drums-bands-whole. Only the drums case is scored.</summary>
public sealed class DrumsMethod : IAccuracyMethod
{
    private const double BytesPerMegabyte = 1e6;

    public string Name => "drums";

    public Prediction Run(AccuracyCase accuracyCase)
    {
        if (accuracyCase.Kind != AudioKind.Drums)
        {
            return new Prediction([], 0, ExpectPitched: false, ExpectDrums: false);
        }

        Stopwatch stopwatch = Stopwatch.StartNew();
        AudioSamples audio = AudioFile.Read(accuracyCase.AudioPath);
        double readSeconds = stopwatch.Elapsed.TotalSeconds;
        stopwatch.Restart();
        IReadOnlyList<FoundNote> found = DrumOnsets.Transcribe(audio.Samples, audio.SampleRate);
        stopwatch.Stop();

        double peakMegabytes = Process.GetCurrentProcess().PeakWorkingSet64 / BytesPerMegabyte;
        Console.WriteLine($"  {accuracyCase.Name}: {found.Count} hits of {accuracyCase.TruthNotes.Count}, {stopwatch.Elapsed.TotalSeconds:F2} s (read {readSeconds:F2} s), peak {peakMegabytes:F0} MB so far");

        var hits = found.Select(note => new ScoredNote(note.Pitch, note.StartSeconds, IsDrum: true)).ToList();
        return new Prediction(hits, 0, ExpectPitched: false, ExpectDrums: true);
    }
}
