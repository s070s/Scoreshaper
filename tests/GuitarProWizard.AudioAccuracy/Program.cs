using System.Text.Json;
using System.Text.Json.Serialization;
using GuitarProWizard.AudioAccuracy;
using GuitarProWizard.AudioAddon;

// Runs a method on the rendered cases of the generated test set and writes its scores as JSON next to the research baseline.
// Usage: GuitarProWizard.AudioAccuracy <cases folder> <output folder> [method] [case]   (default method: truth, default: all cases)
const string BaselineFileName = "baseline.json";
const double FlacLengthToleranceSeconds = 0.15;
var writeOptions = new JsonSerializerOptions
{
    WriteIndented = true,
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
};

if (args.Length < 2)
{
    Console.Error.WriteLine("Usage: GuitarProWizard.AudioAccuracy <cases folder> <output folder> [method] [case]");
    return 1;
}

string casesFolder = args[0];
string outputFolder = args[1];
string methodName = args.Length > 2 ? args[2] : "truth";
string? onlyCase = args.Length > 3 ? args[3] : null;
IAccuracyMethod? method = new IAccuracyMethod[] { new TruthMethod(), new PyinMethod(), new SpectrumMethod(), new DrumsMethod(), new BeatsMethod(), new CrossMethod("cross", applyAfterBendRule: true), new CrossMethod("cross-nobend", applyAfterBendRule: false), new JobMethod(), new SongMethod() }.FirstOrDefault(known => known.Name == methodName);
if (method == null)
{
    Console.Error.WriteLine($"Unknown method '{methodName}'. Known methods: truth, pyin, spectrum, drums, beats, cross, cross-nobend, job, song.");
    return 1;
}

var cases = new List<AccuracyCase>();
foreach (string name in AccuracyCase.Stage1Names.Where(name => onlyCase == null || name == onlyCase))
{
    string audioPath = Path.Combine(casesFolder, name, AccuracyCase.AudioFileName);
    if (!File.Exists(audioPath))
    {
        Console.Error.WriteLine($"Missing {audioPath}. Render the test set first (tests/audio-set/README.md).");
        return 1;
    }

    cases.Add(AccuracyCase.Load(casesFolder, name));
}

var scores = new SortedDictionary<string, Evaluation>();
foreach (AccuracyCase accuracyCase in cases)
{
    Evaluation evaluation = Evaluator.Evaluate(accuracyCase.TruthNotes, accuracyCase.TruthBpm, method.Run(accuracyCase));
    scores[accuracyCase.Name] = evaluation;
    Console.WriteLine($"{accuracyCase.Name,-16} pitched {Describe(evaluation.Pitched)}  drums {Describe(evaluation.Drums)}  tempo {(evaluation.Tempo?.IsRight == true ? "right" : "-")}{DescribeCross(evaluation.Cross)}");
}

// A FLAC case from the render set must read back through the add-on at the length of its WAV twin.
foreach (AccuracyCase accuracyCase in cases)
{
    string flacPath = Path.Combine(accuracyCase.Folder, AccuracyCase.FlacFileName);
    if (!File.Exists(flacPath))
    {
        continue;
    }

    double flacSeconds = AudioFile.Read(flacPath).Seconds;
    double wavSeconds = AudioFile.Read(accuracyCase.AudioPath).Seconds;
    Console.WriteLine($"{accuracyCase.Name} FLAC reads back: {flacSeconds:F2} s (WAV {wavSeconds:F2} s)");
    if (Math.Abs(flacSeconds - wavSeconds) > FlacLengthToleranceSeconds)
    {
        Console.Error.WriteLine("The FLAC file does not read back at the length of its WAV file.");
        return 1;
    }
}

Directory.CreateDirectory(outputFolder);
File.WriteAllText(Path.Combine(outputFolder, $"scores-{method.Name}.json"), JsonSerializer.Serialize(new { method = method.Name, cases = scores }, writeOptions));
File.Copy(Path.Combine(AppContext.BaseDirectory, BaselineFileName), Path.Combine(outputFolder, BaselineFileName), overwrite: true);
return 0;

static string Describe(NoteScore? score) => score == null ? "-" : $"{score.Precision:F0} / {score.Recall:F0}";

static string DescribeCross(CrossScore? cross) =>
    cross == null ? "" : $"  cross sure right / unsure / covered {cross.SurePrecision:F0} / {cross.UnsureShare:F0} / {cross.RightCoveredBySure:F0}";
