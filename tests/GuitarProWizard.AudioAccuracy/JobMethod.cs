using System.Diagnostics;
using GuitarProWizard.AudioAddon;
using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.AudioAccuracy;

/// <summary>
/// The whole add-on job through <see cref="IAudioAddon"/>, as the app will call it: notes (marked sure or unsure) or drum hits, and the tempo.
/// Its scores must equal the cross, drums and beats methods', and its time and memory are the product's (the 38-second cases).
/// </summary>
public sealed class JobMethod : IAccuracyMethod
{
    private const double BytesPerMegabyte = 1e6;

    public string Name => "job";

    /// <summary>What the last run found, for a method that goes on from it (the song method).</summary>
    public AudioJobResult? LastResult { get; private set; }

    public Prediction Run(AccuracyCase accuracyCase)
    {
        var steps = new List<AudioStep>();
        Stopwatch stopwatch = Stopwatch.StartNew();
        AudioJobResult result = new AudioAddonJob().Transcribe(accuracyCase.AudioPath, accuracyCase.Kind, new SyncProgress(steps), CancellationToken.None);
        stopwatch.Stop();
        LastResult = result;

        double peakMegabytes = Process.GetCurrentProcess().PeakWorkingSet64 / BytesPerMegabyte;
        string perStep = string.Join(", ", steps.Where(step => step.Done).Select(step => $"{step.Name} {step.Elapsed.TotalSeconds:F2} s ({step.Result})"));
        Console.WriteLine($"  {accuracyCase.Name}: {stopwatch.Elapsed.TotalSeconds:F2} s in all, peak {peakMegabytes:F0} MB so far; {perStep}");

        bool isDrums = accuracyCase.Kind == AudioKind.Drums;
        var notes = result.Notes.Select(note => new ScoredNote(note.Pitch, note.StartSeconds, IsDrum: isDrums, IsSure: note.Sure)).ToList();
        return new Prediction(notes, result.TempoBeatsPerMinute, ExpectPitched: !isDrums, ExpectDrums: isDrums, ExpectCrossCheck: !isDrums);
    }

    // Progress<T> posts to another thread, so the steps could arrive late; this one records them at once.
    private sealed class SyncProgress(List<AudioStep> steps) : IProgress<AudioStep>
    {
        public void Report(AudioStep value) => steps.Add(value);
    }
}
