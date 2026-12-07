using GuitarProWizard.AudioAccuracy;

namespace GuitarProWizard.Tests.Audio;

/// <summary>The accuracy evaluator on small hand-made note lists (AC-001): what counts as a right note, a right drum hit and a right tempo.</summary>
public sealed class EvaluatorTests
{
    private const double TruthBpm = 100;
    private const int KickPitch = 36;
    private const int SnarePitch = 38;
    private const int ClosedHatPitch = 42;
    private const int OpenHatPitch = 46;

    private static ScoredNote Note(int pitch, double startSeconds) => new(pitch, startSeconds, IsDrum: false);

    private static ScoredNote Hit(int pitch, double startSeconds) => new(pitch, startSeconds, IsDrum: true);

    private static Evaluation EvaluateNotes(ScoredNote[] right, ScoredNote[] found, double bpm = 0) =>
        Evaluator.Evaluate(right, TruthBpm, new Prediction(found, bpm, ExpectPitched: true, ExpectDrums: false));

    [Fact]
    public void SameNotes_ScoreHundredAndHundred()
    {
        ScoredNote[] notes = [Note(45, 0.0), Note(47, 0.5), Note(48, 1.0)];

        NoteScore score = EvaluateNotes(notes, notes).Pitched!;

        Assert.Equal(3, score.Matched);
        Assert.Equal(100, score.Precision);
        Assert.Equal(100, score.Recall);
    }

    [Fact]
    public void WrongPitch_IsNotRight()
    {
        NoteScore score = EvaluateNotes([Note(45, 0.0), Note(47, 0.5)], [Note(45, 0.0), Note(48, 0.5)]).Pitched!;

        Assert.Equal(1, score.Matched);
        Assert.Equal(50, score.Precision);
        Assert.Equal(50, score.Recall);
    }

    [Theory]
    [InlineData(0.049, 1)]
    [InlineData(-0.049, 1)]
    [InlineData(0.051, 0)]
    [InlineData(-0.051, 0)]
    public void Start_IsRightWithin50Milliseconds(double offsetSeconds, int expectedMatches)
    {
        NoteScore score = EvaluateNotes([Note(45, 1.0)], [Note(45, 1.0 + offsetSeconds)]).Pitched!;

        Assert.Equal(expectedMatches, score.Matched);
    }

    [Fact]
    public void DoubleHit_CountsOnce_AndTheExtraNoteLowersPrecision()
    {
        NoteScore score = EvaluateNotes([Note(45, 1.0)], [Note(45, 1.0), Note(45, 1.01)]).Pitched!;

        Assert.Equal(1, score.Matched);
        Assert.Equal(50, score.Precision);
        Assert.Equal(100, score.Recall);
    }

    [Fact]
    public void TwoFoundNotes_TakeTwoRightNotes_WhenBothAreInRangeOfBoth()
    {
        // The closest pairs go first, so each found note takes its own right note.
        NoteScore score = EvaluateNotes([Note(45, 1.0), Note(45, 1.03)], [Note(45, 1.012), Note(45, 1.044)]).Pitched!;

        Assert.Equal(2, score.Matched);
    }

    [Fact]
    public void NothingFound_ScoresZero_WhenPitchedNotesAreExpected()
    {
        NoteScore score = EvaluateNotes([Note(45, 1.0)], []).Pitched!;

        Assert.Equal(0, score.Precision);
        Assert.Equal(0, score.Recall);
    }

    [Fact]
    public void Drums_MatchByPiece_NotByExactDrumNumber()
    {
        ScoredNote[] right = [Hit(KickPitch, 0.0), Hit(SnarePitch, 0.5), Hit(ClosedHatPitch, 1.0)];
        ScoredNote[] found = [Hit(KickPitch, 0.0), Hit(KickPitch, 0.5), Hit(OpenHatPitch, 1.0)];

        Evaluation evaluation = Evaluator.Evaluate(right, TruthBpm, new Prediction(found, 0, ExpectPitched: false, ExpectDrums: true));

        Assert.Equal(2, evaluation.Drums!.Matched);
        Assert.Null(evaluation.Pitched);
    }

    [Theory]
    [InlineData(35, "kick")]
    [InlineData(40, "snare")]
    [InlineData(44, "hihat")]
    [InlineData(50, "tom")]
    [InlineData(57, "cymbal")]
    [InlineData(60, "other")]
    public void DrumPiece_FollowsTheGeneralMidiDrumMap(int pitch, string expectedPiece)
    {
        Assert.Equal(expectedPiece, Evaluator.DrumPiece(pitch));
    }

    [Theory]
    [InlineData(96, true)]
    [InlineData(104, true)]
    [InlineData(95.9, false)]
    [InlineData(104.1, false)]
    public void Tempo_IsRightWithinFourPercent(double foundBpm, bool expectedRight)
    {
        TempoScore tempo = EvaluateNotes([Note(45, 0.0)], [Note(45, 0.0)], foundBpm).Tempo!;

        Assert.Equal(expectedRight, tempo.IsRight);
    }

    [Theory]
    [InlineData(50, true)]
    [InlineData(200, true)]
    [InlineData(150, false)]
    public void Tempo_HalfOrDoubleIsReported(double foundBpm, bool expectedHalfOrDouble)
    {
        TempoScore tempo = EvaluateNotes([Note(45, 0.0)], [Note(45, 0.0)], foundBpm).Tempo!;

        Assert.False(tempo.IsRight);
        Assert.Equal(expectedHalfOrDouble, tempo.IsHalfOrDouble);
    }

    [Fact]
    public void NoTempoGiven_GivesNoTempoScore()
    {
        Assert.Null(EvaluateNotes([Note(45, 0.0)], [Note(45, 0.0)]).Tempo);
    }
}
