using System.Globalization;
using System.Text.Json;

namespace GuitarProWizard.AudioAccuracy;

/// <summary>One line of the gate table: what a case measured now, what the baseline says, and whether it is still good enough.</summary>
public sealed record GateRow(string CaseName, string Measure, string Baseline, string Actual, bool Passed);

/// <summary>
/// The accuracy gate of the add-on build: compares the scores of the whole add-on job with the research baseline and
/// fails when a precision, recall or cross-check number is more than <see cref="AllowedDropPoints"/> points worse or a tempo verdict changes.
/// Only what the add-on ships is compared: pYIN notes (research "mono-pyin"), the cross-check of stage 1 ("crossCheckStage1": pYIN
/// against the spectrum method) and of stage 2 ("crossCheckStage2": with Basic Pitch as a third way), Basic Pitch on the whole audio with and
/// without the overtone filter ("basicpitch-whole", "basicpitch-raw"), the drum hits found in the whole mix ("drums-bands-whole") and the
/// tempo ("tempo-beatthis": beat_this is the add-on's main tempo finder, so the gate expects the verdicts the research found for it, the wrong ones too). For the chord cases (Chords and Piano jobs) the notes of the job are compared with "basicpitch-chords": Basic Pitch
/// without the overtone filter, the research's raw numbers, because that is how the chord job finds its notes. PESTO and stem separation are research methods the add-on does not run, so they are not compared.
/// </summary>
public static class AccuracyGate
{
    /// <summary>A number may be this many percentage points worse than the baseline and still pass.</summary>
    public const double AllowedDropPoints = 2.0;

    private const string PitchedMethod = "mono-pyin";
    private const string ChordsMethod = "basicpitch-chords";
    private const string DrumsMethod = "drums-bands-whole";
    private const string TempoMethod = "tempo-beatthis";
    private const string BasicPitchWholeMethod = "basicpitch-whole";
    private const string BasicPitchRawMethod = "basicpitch-raw";
    private const string CrossCheck = "crossCheckStage1";
    private const string CrossCheckStage2 = "crossCheckStage2";

    // Differences are rounded first, so 52.6 against 50.6 counts as exactly 2.0 and not 2.0000000000000036.
    private const int DifferenceDecimals = 6;

    /// <summary>Reads the baseline numbers of every case that has them, as the same score records a run gives.</summary>
    public static IReadOnlyDictionary<string, Evaluation> LoadBaseline(string baselineJson)
    {
        var baseline = new Dictionary<string, Evaluation>();
        using JsonDocument document = JsonDocument.Parse(baselineJson);
        foreach (JsonProperty baselineCase in document.RootElement.GetProperty("cases").EnumerateObject())
        {
            JsonElement methods = baselineCase.Value.GetProperty("methods");
            JsonElement crossChecks = baselineCase.Value.GetProperty("crossChecks");
            baseline[baselineCase.Name] = new Evaluation(
                ReadNoteScore(methods, PitchedMethod, "pitched") ?? ReadNoteScore(methods, ChordsMethod, "pitched"),
                ReadNoteScore(methods, DrumsMethod, "drums"),
                ReadTempo(methods),
                ReadCross(crossChecks, CrossCheck),
                ReadNoteScore(methods, BasicPitchWholeMethod, "pitched"),
                ReadNoteScore(methods, BasicPitchRawMethod, "pitched"),
                ReadCross(crossChecks, CrossCheckStage2));
        }

        return baseline;
    }

    /// <summary>Compares one case with its baseline; a baseline part the run did not produce fails.</summary>
    public static IReadOnlyList<GateRow> Compare(string caseName, Evaluation baseline, Evaluation actual)
    {
        var rows = new List<GateRow>();
        if (baseline.Pitched != null)
        {
            AddNoteRows(rows, caseName, "notes", baseline.Pitched, actual.Pitched);
        }

        if (baseline.Drums != null)
        {
            AddNoteRows(rows, caseName, "drums", baseline.Drums, actual.Drums);
        }

        if (baseline.BasicPitchWhole != null)
        {
            AddNoteRows(rows, caseName, "basic pitch", baseline.BasicPitchWhole, actual.BasicPitchWhole);
        }

        if (baseline.BasicPitchRaw != null)
        {
            AddNoteRows(rows, caseName, "basic pitch raw", baseline.BasicPitchRaw, actual.BasicPitchRaw);
        }

        if (baseline.Cross != null)
        {
            AddCrossRows(rows, caseName, "cross", baseline.Cross, actual.Cross);
        }

        if (baseline.CrossStage2 != null)
        {
            AddCrossRows(rows, caseName, "cross 3-way", baseline.CrossStage2, actual.Cross);
        }

        if (baseline.Tempo != null)
        {
            rows.Add(CompareTempo(caseName, baseline.Tempo, actual.Tempo));
        }

        return rows;
    }

    private static void AddNoteRows(List<GateRow> rows, string caseName, string label, NoteScore baseline, NoteScore? actual)
    {
        rows.Add(CompareNumber(caseName, $"{label} precision", baseline.Precision, actual?.Precision, higherIsBetter: true));
        rows.Add(CompareNumber(caseName, $"{label} recall", baseline.Recall, actual?.Recall, higherIsBetter: true));
    }

    private static void AddCrossRows(List<GateRow> rows, string caseName, string label, CrossScore baseline, CrossScore? actual)
    {
        rows.Add(CompareNumber(caseName, $"{label} sure precision", baseline.SurePrecision, actual?.SurePrecision, higherIsBetter: true));
        // Fewer unsure notes is better, so here a rise is the bad direction.
        rows.Add(CompareNumber(caseName, $"{label} unsure share", baseline.UnsureShare, actual?.UnsureShare, higherIsBetter: false));
        rows.Add(CompareNumber(caseName, $"{label} right covered by sure", baseline.RightCoveredBySure, actual?.RightCoveredBySure, higherIsBetter: true));
    }

    private static GateRow CompareNumber(string caseName, string measure, double baseline, double? actual, bool higherIsBetter)
    {
        if (actual == null)
        {
            return new GateRow(caseName, measure, Format(baseline), "-", Passed: false);
        }

        double worseBy = higherIsBetter ? baseline - actual.Value : actual.Value - baseline;
        bool passed = Math.Round(worseBy, DifferenceDecimals) <= AllowedDropPoints;
        return new GateRow(caseName, measure, Format(baseline), Format(actual.Value), passed);
    }

    private static GateRow CompareTempo(string caseName, TempoScore baseline, TempoScore? actual)
    {
        bool passed = actual != null && actual.IsRight == baseline.IsRight && actual.IsHalfOrDouble == baseline.IsHalfOrDouble;
        return new GateRow(caseName, "tempo verdict", DescribeTempo(baseline), actual == null ? "-" : DescribeTempo(actual), passed);
    }

    private static string DescribeTempo(TempoScore tempo)
    {
        string verdict = tempo.IsRight ? "right" : tempo.IsHalfOrDouble ? "half or double" : "wrong";
        return $"{verdict} ({tempo.Found:F1})";
    }

    private static string Format(double value) => value.ToString("F1", CultureInfo.InvariantCulture);

    private static NoteScore? ReadNoteScore(JsonElement methods, string method, string part)
    {
        if (!methods.TryGetProperty(method, out JsonElement methodScores) || !methodScores.TryGetProperty(part, out JsonElement score))
        {
            return null;
        }

        return new NoteScore(
            score.GetProperty("right").GetInt32(),
            score.GetProperty("found").GetInt32(),
            score.GetProperty("matched").GetInt32(),
            score.GetProperty("precision").GetDouble(),
            score.GetProperty("recall").GetDouble());
    }

    private static TempoScore? ReadTempo(JsonElement methods)
    {
        if (!methods.TryGetProperty(TempoMethod, out JsonElement methodScores))
        {
            return null;
        }

        JsonElement tempo = methodScores.GetProperty("tempo");
        return new TempoScore(tempo.GetProperty("found").GetDouble(), tempo.GetProperty("right").GetBoolean(), tempo.GetProperty("halfOrDouble").GetBoolean());
    }

    private static CrossScore? ReadCross(JsonElement crossChecks, string key)
    {
        if (!crossChecks.TryGetProperty(key, out JsonElement cross))
        {
            return null;
        }

        return new CrossScore(
            cross.GetProperty("found").GetInt32(),
            cross.GetProperty("sure").GetInt32(),
            cross.GetProperty("surePrecision").GetDouble(),
            cross.GetProperty("unsureShare").GetDouble(),
            cross.GetProperty("rightNotesCoveredBySure").GetDouble());
    }
}
