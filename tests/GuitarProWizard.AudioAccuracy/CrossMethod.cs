using System.Diagnostics;
using GuitarProWizard.AudioAddon;
using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.AudioAccuracy;

/// <summary>
/// pYIN and the spectrum method on the same read samples, then the cross-check: the research's stage-1 cross-check
/// (mono-pyin and second-cqt). The research had no after-bend rule, so "cross-nobend" leaves that rule out for comparison.
/// </summary>
public sealed class CrossMethod : IAccuracyMethod
{
    private const int ResearchLowestMidi = 28; // E1
    private const int ResearchHighestMidi = 96; // C7
    private const double BytesPerMegabyte = 1e6;

    private static readonly PitchRange ResearchRange = new(ResearchLowestMidi, ResearchHighestMidi);

    private readonly bool _applyAfterBendRule;

    public CrossMethod(string name, bool applyAfterBendRule)
    {
        Name = name;
        _applyAfterBendRule = applyAfterBendRule;
    }

    public string Name { get; }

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
        IReadOnlyList<FoundNote> pyinNotes = NoteCutter.Transcribe(audio.Samples, audio.SampleRate, ResearchRange);
        IReadOnlyList<FoundNote> spectrumNotes = SpectrumNotes.Transcribe(audio.Samples, audio.SampleRate);
        if (!_applyAfterBendRule)
        {
            pyinNotes = pyinNotes.Select(note => note with { AfterBend = false }).ToList();
        }

        IReadOnlyList<FoundNote> marked = CrossCheck.Mark(pyinNotes, spectrumNotes);
        stopwatch.Stop();

        double peakMegabytes = Process.GetCurrentProcess().PeakWorkingSet64 / BytesPerMegabyte;
        Console.WriteLine($"  {accuracyCase.Name}: {marked.Count} notes, {marked.Count(note => note.Sure)} sure, {stopwatch.Elapsed.TotalSeconds:F2} s (read {readSeconds:F2} s), peak {peakMegabytes:F0} MB so far");

        var notes = marked.Select(note => new ScoredNote(note.Pitch, note.StartSeconds, IsDrum: false, IsSure: note.Sure)).ToList();
        return new Prediction(notes, 0, ExpectPitched: true, ExpectDrums: false, ExpectCrossCheck: true);
    }
}
