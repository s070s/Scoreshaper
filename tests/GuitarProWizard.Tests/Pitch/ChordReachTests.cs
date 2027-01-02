using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Pitch;

/// <summary>Chords no hand reaches after a change are named (SS-QB7-C03-C04), and crowded chords still find strings (SS-QB7-C03-C05).</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class ChordReachTests
{
    private const string SevenDStandard = "\\title \"T\" . \\tuning D4 A3 F3 C3 G2 D2 A1 . ";
    private const string DStandard = "\\title \"T\" . \\tuning D4 A3 F3 C3 G2 D2 . ";
    private const string EbStandard = "\\title \"T\" . \\tuning D#4 A#3 F#3 C#3 G#2 D#2 . ";

    // In bar 2: four fretted notes within two frets around an open string.
    private const string Diluvium = SevenDStandard + ":1 r | :4 (0.2 5.3 6.4 6.5 4.6) r r r |";

    private static readonly int[] SevenDropD = [33, 40, 45, 50, 55, 59, 64];
    private static readonly int[] DropD = [38, 45, 50, 55, 59, 64];
    private static readonly int[] Standard = [40, 45, 50, 55, 59, 64];

    private static PitchPlan To(int[] lowToHigh) =>
        new() { NewTunings = new Dictionary<(int, int), NewTuning> { [(0, 0)] = new NewTuning(lowToHigh, "New") } };

    private static string InTheNewTuning(Score score) =>
        $"Track \"{ShownTrackNames.Of(score.Tracks[0])}\": 1 chord cannot be reached by one hand in the new tuning, first in bar 2. Check it in the Editor or choose another tuning.";

    private static string AfterTheMove(Score score) =>
        $"Track \"{ShownTrackNames.Of(score.Tracks[0])}\": 1 chord cannot be reached by one hand after the move, first in bar 2. Check it in the Editor or move the song by another amount.";

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static List<Note> Notes(Score score) => TrackSongs.Notes(score.Tracks[0]).ToList();

    [Fact]
    public void ARetuneThatLeavesAChordOutOfReach_NamesTrackAndBar()
    {
        var score = TestSongs.FromAlphaTex(Diluvium);

        var warnings = Repitcher.Apply(score, To(SevenDropD));

        Assert.Equal([InTheNewTuning(score)], warnings);
    }

    [Fact]
    public void AMoveWithoutANewTuning_HasItsOwnSentence()
    {
        var score = TestSongs.FromAlphaTex(Diluvium);

        var warnings = Repitcher.Apply(score, new PitchPlan { Semitones = -2 });

        Assert.Equal([AfterTheMove(score)], warnings);
    }

    [Fact]
    public void TheTuningCommand_SaysIt()
    {
        var screen = Open(Diluvium);

        var result = screen.Apply(new SetTuningCommand(0, SevenDropD, 0, TuningKeep.Sound));

        Assert.True(result.Success, result.Message);
        Assert.Contains(InTheNewTuning(screen.Score), result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TransposeInTheEditor_SaysIt()
    {
        var screen = Open(Diluvium);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);
        var tool = EditorTools.Registry.ForAction(EditorAction.Transpose)!;

        var result = tool.Run(screen, ToolValues.Defaults(tool.Fields).With("semitones", "-2"));

        Assert.True(result.Success, result.Message);
        Assert.Contains(AfterTheMove(screen.Score), result.Message, StringComparison.Ordinal);
    }

    [Theory]
    // An open A chord that stays in the hand, and a chord that was wide before the move.
    [InlineData(EbStandard + "(0.1 2.2 2.3 2.4 0.5)")]
    [InlineData(DStandard + "(4.1 11.2)")]
    public void AChordThatStaysInReach_OrWasNeverInReach_IsNotNamed(string song)
    {
        var score = TestSongs.FromAlphaTex(song);

        var warnings = Repitcher.Apply(score, To(Standard));

        Assert.Empty(warnings);
    }

    [Fact]
    public void ABarWhoseHeldNotesMustMoveTogether_IsPlacedWithOneNotePerString()
    {
        var score = TestSongs.FromAlphaTex(DStandard + ":4 0.2 4.4 (0.3 3.5) (-.3 -.5 1.4) |");
        var pitches = Notes(score).Select(note => (int)note.RealValue).ToList();

        Repitcher.Apply(score, To(DropD));

        Assert.Equal(pitches, Notes(score).Select(note => (int)note.RealValue));
        Assert.All(Notes(score).GroupBy(note => note.Beat), beat => Assert.Equal(beat.Count(), beat.Select(note => note.String).Distinct().Count()));
    }

    [Fact]
    public void SixNotesWithNoChoiceOfStrings_StillFailWithBarAndNote()
    {
        var score = TestSongs.FromAlphaTex(DStandard + "(0.1 0.2 0.3 0.4 0.5 0.6)");

        var error = Assert.Throws<PitchException>(() => Repitcher.Apply(score, To(DropD)));

        Assert.StartsWith("Bar 1, track ", error.Message, StringComparison.Ordinal);
        Assert.Contains("the note G2 has no free string", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ASongWithoutAConflict_KeepsEveryString()
    {
        var score = TestSongs.FromAlphaTex(DStandard + "(2.1 3.2 2.3 4.4) (5.3 5.4)");
        var strings = Notes(score).Select(note => (int)note.String).ToList();

        Repitcher.Apply(score, To(DropD));

        Assert.Equal(strings, Notes(score).Select(note => (int)note.String));
    }
}
