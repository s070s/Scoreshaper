using System.Text.Json;
using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.AudioAccuracy;

/// <summary>One rendered case of the generated test set: its folder, what is played, and the right answers (truth.json).</summary>
public sealed record AccuracyCase(string Name, string Folder, AudioKind Kind, IReadOnlyList<ScoredNote> TruthNotes, double TruthBpm)
{
    /// <summary>The seven stage-1 cases, in the order the research lists them.</summary>
    public static readonly IReadOnlyList<string> Stage1Names = ["mono-clean", "mono-distorted", "fast-run", "bends-slides", "bass-line", "sung-lead", "drums"];

    /// <summary>The four chord cases of Audio 2: two-note chords, full clean chords, distorted power chords and piano.</summary>
    public static readonly IReadOnlyList<string> ChordNames = ["two-note", "chords-clean", "chords-distorted", "piano"];

    /// <summary>Every case the gate runs.</summary>
    public static readonly IReadOnlyList<string> Names = [.. Stage1Names, .. ChordNames];

    public const string AudioFileName = "mix.wav";
    public const string FlacFileName = "mix.flac";
    private const string TruthFileName = "truth.json";

    public string AudioPath => Path.Combine(Folder, AudioFileName);

    public static AccuracyCase Load(string casesFolder, string name)
    {
        string folder = Path.Combine(casesFolder, name);
        using JsonDocument truth = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, TruthFileName)));
        var notes = new List<ScoredNote>();
        foreach (JsonElement note in truth.RootElement.GetProperty("notes").EnumerateArray())
        {
            notes.Add(new ScoredNote(note.GetProperty("pitch").GetInt32(), note.GetProperty("start").GetDouble(), note.GetProperty("isDrum").GetBoolean()));
        }

        return new AccuracyCase(name, folder, KindOf(name), notes, truth.RootElement.GetProperty("bpm").GetDouble());
    }

    /// <summary>What the add-on is told is played in a case: Chords for the chord cases, Piano for the piano, one instrument otherwise.</summary>
    public static AudioKind KindOf(string name) => name switch
    {
        "drums" => AudioKind.Drums,
        "bass-line" => AudioKind.Bass,
        "sung-lead" => AudioKind.Voice,
        "piano" => AudioKind.Piano,
        "two-note" or "chords-clean" or "chords-distorted" => AudioKind.Chords,
        _ => AudioKind.Guitar,
    };
}

/// <summary>A way of finding notes in the rendered audio of a case, so one runner can score any add-on method.</summary>
public interface IAccuracyMethod
{
    string Name { get; }

    Prediction Run(AccuracyCase accuracyCase);
}

/// <summary>The right answers handed back as the answer: scored against itself it must give 100 / 100 (checks the runner and the set).</summary>
public sealed class TruthMethod : IAccuracyMethod
{
    public string Name => "truth";

    public Prediction Run(AccuracyCase accuracyCase) =>
        new(accuracyCase.TruthNotes, accuracyCase.TruthBpm, ExpectPitched: accuracyCase.Kind != AudioKind.Drums, ExpectDrums: accuracyCase.Kind == AudioKind.Drums);
}
