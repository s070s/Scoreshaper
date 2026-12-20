using System.Text.Json;
using System.Text.Json.Serialization;
using GuitarProWizard.AudioAccuracy;
using GuitarProWizard.AudioAddon;
using GuitarProWizard.Core.Audio;

// Runs a method on the rendered cases of the generated test set and writes its scores as JSON next to the research baseline.
// Usage: GuitarProWizard.AudioAccuracy <cases folder> <output folder> [method] [case]   (default method: truth, default: all cases)
// Method "gate" prints the comparison with baseline.json and returns 1 when a number drops more than 2 points or a tempo verdict changes.
const string BaselineFileName = "baseline.json";
const string GateCommand = "gate";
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
// "gate" is the job method on every case, then compared with the baseline (the check of release/make-addon.ps1).
bool isGate = methodName == GateCommand;
if (isGate)
{
    methodName = "job";
}

IAccuracyMethod? method = new IAccuracyMethod[] { new TruthMethod(), new PyinMethod(), new SpectrumMethod(), new DrumsMethod(), new BeatsMethod(), new BeatThisMethod(), new CrossMethod("cross", applyAfterBendRule: true), new CrossMethod("cross-nobend", applyAfterBendRule: false), new BasicPitchMethod("basicpitch-whole", leaveOutOvertones: true), new BasicPitchMethod("basicpitch-raw", leaveOutOvertones: false), new JobMethod(), new SongMethod() }.FirstOrDefault(known => known.Name == methodName);
if (method == null)
{
    Console.Error.WriteLine($"Unknown method '{methodName}'. Known methods: truth, pyin, spectrum, drums, beats, tempo-beatthis, cross, cross-nobend, basicpitch-whole, basicpitch-raw, job, song.");
    return 1;
}

var cases = new List<AccuracyCase>();
foreach (string name in AccuracyCase.Names.Where(name => onlyCase == null || name == onlyCase))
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
    if (isGate && accuracyCase.Kind != AudioKind.Drums)
    {
        // The gate also scores Basic Pitch on the whole audio, with and without the overtone filter.
        evaluation = evaluation with
        {
            BasicPitchWhole = ScorePitched(accuracyCase, new BasicPitchMethod("basicpitch-whole", leaveOutOvertones: true)),
            BasicPitchRaw = ScorePitched(accuracyCase, new BasicPitchMethod("basicpitch-raw", leaveOutOvertones: false)),
        };
    }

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
string baselinePath = Path.Combine(AppContext.BaseDirectory, BaselineFileName);
File.Copy(baselinePath, Path.Combine(outputFolder, BaselineFileName), overwrite: true);
return isGate ? RunGate(baselinePath, scores) : 0;

static NoteScore? ScorePitched(AccuracyCase accuracyCase, IAccuracyMethod method) =>
    Evaluator.Evaluate(accuracyCase.TruthNotes, accuracyCase.TruthBpm, method.Run(accuracyCase)).Pitched;

static int RunGate(string baselinePath, IReadOnlyDictionary<string, Evaluation> scores)
{
    IReadOnlyDictionary<string, Evaluation> baseline = AccuracyGate.LoadBaseline(File.ReadAllText(baselinePath));
    var rows = new List<GateRow>();
    foreach ((string caseName, Evaluation actual) in scores)
    {
        rows.AddRange(AccuracyGate.Compare(caseName, baseline[caseName], actual));
    }

    Console.WriteLine();
    Console.WriteLine($"{"case",-16} {"measure",-28} {"baseline",-18} {"now",-18} result");
    foreach (GateRow row in rows)
    {
        Console.WriteLine($"{row.CaseName,-16} {row.Measure,-28} {row.Baseline,-18} {row.Actual,-18} {(row.Passed ? "ok" : "FAILED")}");
    }

    int failedCount = rows.Count(row => !row.Passed);
    Console.WriteLine(failedCount == 0
        ? $"Accuracy gate passed: {rows.Count} numbers within {AccuracyGate.AllowedDropPoints:F0} points of the baseline (generated music only)."
        : $"Accuracy gate FAILED: {failedCount} of {rows.Count} numbers are worse than the baseline by more than {AccuracyGate.AllowedDropPoints:F0} points, or a tempo verdict changed.");
    return failedCount == 0 ? 0 : 1;
}

static string Describe(NoteScore? score) => score == null ? "-" : $"{score.Precision:F0} / {score.Recall:F0}";

static string DescribeCross(CrossScore? cross) =>
    cross == null ? "" : $"  cross sure right / unsure / covered {cross.SurePrecision:F0} / {cross.UnsureShare:F0} / {cross.RightCoveredBySure:F0}";
