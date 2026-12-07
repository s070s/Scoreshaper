using System.Diagnostics;
using GuitarProWizard.AudioAddon;
using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.AudioAccuracy;

/// <summary>The add-on's plain spectrum method (constant-Q peaks at note starts), like the research's second-cqt.</summary>
public sealed class SpectrumMethod : IAccuracyMethod
{
    private const double BytesPerMegabyte = 1e6;

    public string Name => "spectrum";

    public Prediction Run(AccuracyCase accuracyCase)
    {
        if (accuracyCase.Kind == AudioKind.Drums)
        {
            return new Prediction([], 0, ExpectPitched: false, ExpectDrums: true);
        }

        Stopwatch stopwatch = Stopwatch.StartNew();
        AudioSamples audio = AudioFile.Read(accuracyCase.AudioPath);
        double readSeconds = stopwatch.Elapsed.TotalSeconds;
        stopwatch.Restart();
        IReadOnlyList<FoundNote> found = SpectrumNotes.Transcribe(audio.Samples, audio.SampleRate);
        stopwatch.Stop();

        double peakMegabytes = Process.GetCurrentProcess().PeakWorkingSet64 / BytesPerMegabyte;
        Console.WriteLine($"  {accuracyCase.Name}: {found.Count} notes of {accuracyCase.TruthNotes.Count}, {stopwatch.Elapsed.TotalSeconds:F2} s (read {readSeconds:F2} s), peak {peakMegabytes:F0} MB so far");

        var notes = found.Select(note => new ScoredNote(note.Pitch, note.StartSeconds, IsDrum: false)).ToList();
        return new Prediction(notes, 0, ExpectPitched: true, ExpectDrums: false);
    }
}
