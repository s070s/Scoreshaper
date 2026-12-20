using GuitarProWizard.AudioAccuracy;

namespace GuitarProWizard.Tests.Audio;

/// <summary>The accuracy gate of the add-on build: a drop of 2.0 points passes, 2.1 fails, a changed tempo verdict fails.</summary>
public sealed class AccuracyGateTests
{
    private const string CaseName = "mono-clean";
    private const double BaselinePercent = 98.5;

    private static NoteScore Notes(double precision, double recall) => new(Right: 10, Found: 10, Matched: 10, precision, recall);

    private static CrossScore Cross(double surePrecision, double unsureShare, double covered) => new(Found: 10, Sure: 5, surePrecision, unsureShare, covered);

    private static Evaluation WithNotes(double precision, double recall) => new(Notes(precision, recall), null, null);

    private static bool AllPassed(Evaluation baseline, Evaluation actual) => AccuracyGate.Compare(CaseName, baseline, actual).All(row => row.Passed);

    [Fact]
    public void SameNumbers_Pass()
    {
        Assert.True(AllPassed(WithNotes(BaselinePercent, 100), WithNotes(BaselinePercent, 100)));
    }

    [Fact]
    public void PrecisionDropOfTwoPoints_Passes()
    {
        Assert.True(AllPassed(WithNotes(BaselinePercent, 100), WithNotes(BaselinePercent - 2.0, 100)));
    }

    [Fact]
    public void PrecisionDropOfTwoPointsOne_Fails()
    {
        Assert.False(AllPassed(WithNotes(BaselinePercent, 100), WithNotes(BaselinePercent - 2.1, 100)));
    }

    [Fact]
    public void RecallDropOfTwoPointsOne_Fails()
    {
        Assert.False(AllPassed(WithNotes(BaselinePercent, 100), WithNotes(BaselinePercent, 97.9)));
    }

    [Fact]
    public void DropThatRoundsToTwoWithFloatingPointNoise_Passes()
    {
        // 52.6 - 50.6 is 2.0000000000000036 in floating point.
        Assert.True(AllPassed(WithNotes(52.6, 67.4), WithNotes(50.6, 67.4)));
    }

    [Fact]
    public void BetterNumbers_Pass()
    {
        Assert.True(AllPassed(WithNotes(BaselinePercent, 90), WithNotes(100, 100)));
    }

    [Fact]
    public void MissingNotesPart_Fails()
    {
        Assert.False(AllPassed(WithNotes(BaselinePercent, 100), new Evaluation(null, null, null)));
    }

    [Fact]
    public void DrumNumbersAreCheckedLikeNotes()
    {
        var baseline = new Evaluation(null, Notes(52.6, 67.4), null);

        Assert.True(AllPassed(baseline, new Evaluation(null, Notes(50.6, 67.4), null)));
        Assert.False(AllPassed(baseline, new Evaluation(null, Notes(52.6, 65.3), null)));
    }

    [Fact]
    public void CrossCheckSurePrecisionAndCoverage_FailWhenTheyDrop()
    {
        var baseline = new Evaluation(null, null, null, Cross(100, 40, 63));

        Assert.False(AllPassed(baseline, new Evaluation(null, null, null, Cross(97.9, 40, 63))));
        Assert.False(AllPassed(baseline, new Evaluation(null, null, null, Cross(100, 40, 60.9))));
    }

    [Fact]
    public void CrossCheckUnsureShare_FailsWhenItRisesNotWhenItFalls()
    {
        var baseline = new Evaluation(null, null, null, Cross(100, 40, 63));

        Assert.False(AllPassed(baseline, new Evaluation(null, null, null, Cross(100, 42.1, 63))));
        Assert.True(AllPassed(baseline, new Evaluation(null, null, null, Cross(100, 42.0, 63))));
        Assert.True(AllPassed(baseline, new Evaluation(null, null, null, Cross(100, 10, 63))));
    }

    [Fact]
    public void TempoVerdictChange_Fails()
    {
        var right = new Evaluation(null, null, new TempoScore(99.4, IsRight: true, IsHalfOrDouble: false));
        var wrong = new Evaluation(null, null, new TempoScore(112.3, IsRight: false, IsHalfOrDouble: false));
        var halfTempo = new Evaluation(null, null, new TempoScore(49.7, IsRight: false, IsHalfOrDouble: true));

        Assert.False(AllPassed(right, wrong));
        Assert.False(AllPassed(wrong, right));
        Assert.False(AllPassed(wrong, halfTempo));
    }

    [Fact]
    public void SameTempoVerdictWithAnotherNumber_Passes()
    {
        var baseline = new Evaluation(null, null, new TempoScore(99.4, IsRight: true, IsHalfOrDouble: false));
        var actual = new Evaluation(null, null, new TempoScore(100.2, IsRight: true, IsHalfOrDouble: false));

        Assert.True(AllPassed(baseline, actual));
    }

    [Fact]
    public void BasicPitchNumbers_AreCheckedLikeNotes_WithAndWithoutOvertones()
    {
        var baseline = new Evaluation(null, null, null, BasicPitchWhole: Notes(93.4, 100), BasicPitchRaw: Notes(52.7, 100));

        Assert.True(AllPassed(baseline, new Evaluation(null, null, null, BasicPitchWhole: Notes(91.4, 100), BasicPitchRaw: Notes(50.7, 98))));
        Assert.False(AllPassed(baseline, new Evaluation(null, null, null, BasicPitchWhole: Notes(91.3, 100), BasicPitchRaw: Notes(52.7, 100))));
        Assert.False(AllPassed(baseline, new Evaluation(null, null, null, BasicPitchWhole: Notes(93.4, 100), BasicPitchRaw: Notes(52.7, 97.9))));
        Assert.False(AllPassed(baseline, new Evaluation(null, null, null))); // a Basic Pitch score the run did not give fails
    }

    [Fact]
    public void ThreeWayCrossCheck_IsComparedWithTheStageTwoNumbers_AsWellAsStageOne()
    {
        var baseline = new Evaluation(null, null, null, Cross(100, 40, 63), CrossStage2: Cross(98, 57, 70));

        Assert.True(AllPassed(baseline, new Evaluation(null, null, null, Cross(100, 40, 70))));
        Assert.False(AllPassed(baseline, new Evaluation(null, null, null, Cross(95, 40, 70))));
        Assert.Contains(AccuracyGate.Compare(CaseName, baseline, new Evaluation(null, null, null, Cross(95, 40, 70))),
            row => row.Measure == "cross 3-way sure precision" && !row.Passed);
    }

    [Fact]
    public void Baseline_HasTheNewMethodKeys_WithTheResearchNumbers()
    {
        IReadOnlyDictionary<string, Evaluation> baseline = AccuracyGate.LoadBaseline(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "baseline.json")));

        Assert.Equal(93.4, baseline["mono-clean"].BasicPitchWhole!.Precision);
        Assert.Equal(52.7, baseline["mono-clean"].BasicPitchRaw!.Precision);
        Assert.Equal(66.4, baseline["bass-line"].BasicPitchWhole!.Recall);
        Assert.Equal(100, baseline["mono-clean"].CrossStage2!.SurePrecision);
        Assert.Equal(97.8, baseline["mono-distorted"].CrossStage2!.SurePrecision);
        Assert.Null(baseline["drums"].BasicPitchWhole);
        Assert.Null(baseline["drums"].CrossStage2);

        using System.Text.Json.JsonDocument raw = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "baseline.json")));
        System.Text.Json.JsonElement methods = raw.RootElement.GetProperty("cases").GetProperty("mono-clean").GetProperty("methods");
        Assert.True(methods.TryGetProperty("tempo-beatthis", out _));
    }

    [Fact]
    public void Baseline_LoadsTheShippedMethodsOfEveryCase()
    {
        IReadOnlyDictionary<string, Evaluation> baseline = AccuracyGate.LoadBaseline(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "baseline.json")));

        Assert.Equal(AccuracyCase.Stage1Names.Count, baseline.Count);
        Assert.Equal(98.5, baseline["mono-clean"].Pitched!.Precision);
        Assert.Equal(81, baseline["mono-clean"].Cross!.Sure);
        Assert.Equal(52.6, baseline["drums"].Drums!.Precision);
        Assert.False(baseline["fast-run"].Tempo!.IsRight);
        Assert.Null(baseline["drums"].Pitched);
        Assert.Null(baseline["drums"].Cross);
    }
}
