using System.Diagnostics;
using GuitarProWizard.AudioAddon;
using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.AudioAccuracy;

/// <summary>
/// The add-on's pYIN pitch track cut into notes, on the single-line cases, like the research's mono-pyin. The research
/// searched E1 to C7 for every case, so this does too (the add-on's own ranges per instrument are narrower).
/// </summary>
public sealed class PyinMethod : IAccuracyMethod
{
    private const int ResearchLowestMidi = 28; // E1
    private const int ResearchHighestMidi = 96; // C7
    private const double BytesPerMegabyte = 1e6;

    private static readonly PitchRange ResearchRange = new(ResearchLowestMidi, ResearchHighestMidi);

    public string Name => "pyin";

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
        IReadOnlyList<FoundNote> found = NoteCutter.Transcribe(audio.Samples, audio.SampleRate, ResearchRange);
        stopwatch.Stop();

        double peakMegabytes = Process.GetCurrentProcess().PeakWorkingSet64 / BytesPerMegabyte;
        Console.WriteLine($"  {accuracyCase.Name}: {found.Count} notes of {accuracyCase.TruthNotes.Count}, {stopwatch.Elapsed.TotalSeconds:F2} s (read {readSeconds:F2} s), peak {peakMegabytes:F0} MB so far");

        var notes = found.Select(note => new ScoredNote(note.Pitch, note.StartSeconds, IsDrum: false)).ToList();
        return new Prediction(notes, 0, ExpectPitched: true, ExpectDrums: false);
    }
}
