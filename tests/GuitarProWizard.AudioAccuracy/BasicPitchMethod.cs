using System.Diagnostics;
using GuitarProWizard.AudioAddon;
using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.AudioAccuracy;

/// <summary>
/// Basic Pitch on the whole audio, like the research's whole-basicpitch ("basicpitch-whole": quiet overtones left out) and
/// raw-whole-basicpitch ("basicpitch-raw": every note kept). The notes are scored as they come, none is marked unsure.
/// </summary>
public sealed class BasicPitchMethod : IAccuracyMethod
{
    private const double BytesPerMegabyte = 1e6;

    private readonly bool _leaveOutOvertones;

    public BasicPitchMethod(string name, bool leaveOutOvertones)
    {
        Name = name;
        _leaveOutOvertones = leaveOutOvertones;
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
        using OnnxModel model = OnnxModel.Open(Path.Combine(OnnxModel.ModelsFolder, ModelFiles.BasicPitchName), ModelFiles.BasicPitchSha256);
        IReadOnlyList<BasicPitchNote> found = BasicPitchNotes.Create(BasicPitchInput.Run(model, audio));
        if (_leaveOutOvertones)
        {
            found = OvertoneFilter.Apply(found);
        }

        stopwatch.Stop();

        double peakMegabytes = Process.GetCurrentProcess().PeakWorkingSet64 / BytesPerMegabyte;
        Console.WriteLine($"  {accuracyCase.Name}: {found.Count} notes of {accuracyCase.TruthNotes.Count}, {stopwatch.Elapsed.TotalSeconds:F2} s (read {readSeconds:F2} s), peak {peakMegabytes:F0} MB so far");

        var notes = found.Select(note => new ScoredNote(note.Pitch, note.StartSeconds, IsDrum: false)).ToList();
        return new Prediction(notes, 0, ExpectPitched: true, ExpectDrums: false);
    }
}
