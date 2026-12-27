using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using Note = AlphaTab.Model.Note;

namespace GuitarProWizard.Tests.Editing;

/// <summary>
/// Chord by pitch, Move to voice, Split into voices and Soloize take the mark off a hammer-on, pull-off or slide they part from its second note, say
/// how many, and never join it to a later note (R10-L05-002).
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class PartedJoinsTests
{
    private const string One = "Dropped 1 slide or hammer-on that lost its next note.";
    private const int MiddleC = 60;

    private static Score Song(string bars) => TestSongs.FromAlphaTex($"\\title \"T\" . :4 {bars}");

    private static Beat BeatOf(Score score, int track, int bar, int beat) => score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static SelectedItem WholeBeat(int bar, int beat) => new(new BeatPosition(0, 0, bar, 0, beat), null);

    private static bool IsMarked(Note note) => note.IsHammerPullOrigin || note.SlideOutType != SlideOutType.None;

    private static int Marked(Score score) => ScoreFacts.AllNotes(score).Count(IsMarked);

    /// <summary>A hammer-on, a pull-off and a slide, each followed by another note on the string in the same bar, two bars later and never.</summary>
    public static TheoryData<string, string, string> Joins
    {
        get
        {
            var rows = new TheoryData<string, string, string>();
            (string First, string Second, string Follower)[] joins = [("0.2{h}", "3.2", "0.2"), ("3.2{h}", "0.2", "5.2"), ("0.2{sl}", "3.2", "0.2")];
            foreach (var (first, second, follower) in joins)
            {
                rows.Add(first, second, $"{follower} r |");
                rows.Add(first, second, $"r r | r.1 | {follower}.1 |");
                rows.Add(first, second, "r r |");
            }

            return rows;
        }
    }

    /// <summary>The marks go and are named, the saved file opens without them, and Undo and Redo give the same bytes.</summary>
    private static void AssertDropped(string bars, Func<IEditCommand> command, string sentence = One)
    {
        var score = Song(bars);
        Assert.NotEqual(0, Marked(score));

        var result = command().Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.EndsWith(sentence, result.Message);
        Assert.Equal(0, Marked(score));
        Assert.Equal(0, Marked(TestSongs.RoundTrip(score)));
        EditTestHelper.AssertUndoAndRedo(Song(bars), command());
    }

    [Theory]
    [MemberData(nameof(Joins))]
    public void ChordByPitch_DropsTheMarkThatLostItsNote(string first, string second, string rest) =>
        AssertDropped($"{first} {second} {rest}", () => new SplitChordByPitchCommand(0, MiddleC));

    [Theory]
    [MemberData(nameof(Joins))]
    public void MoveToVoice_DropsTheMarkWhoseSecondNoteLeaves(string first, string second, string rest) =>
        AssertDropped($"{first} {second} {rest}", () => new MoveToVoiceCommand([WholeBeat(0, 1)], 2));

    [Theory]
    [MemberData(nameof(Joins))]
    public void Soloize_DropsTheMarkWhoseSecondNoteIsTakenOut(string first, string second, string rest) =>
        AssertDropped($"{first} ({second} 12.1) {rest}", () => new SoloizeCommand([WholeBeat(0, 1)], SoloizeKeep.Highest));

    [Fact]
    public void MoveToVoice_AlsoDropsTheMarkOfAFirstNoteThatLeavesAlone() =>
        AssertDropped("0.2{h} 3.2 r r |", () => new MoveToVoiceCommand([WholeBeat(0, 0)], 2));

    [Fact]
    public void ChordByPitch_CountsEachPartedPairOnce() =>
        AssertDropped("0.2{h} 3.2 3.2{h} 0.2 |", () => new SplitChordByPitchCommand(0, MiddleC), "Dropped 2 slides or hammer-ons that lost their next note.");

    [Fact]
    public void ChordByPitch_APairThatGoesAlong_StaysJoined()
    {
        var score = Song("1.2{h} 3.2 0.6 r |");

        var result = new SplitChordByPitchCommand(0, MiddleC).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.DoesNotContain("Dropped", result.Message);
        Assert.True(BeatOf(score, 1, 0, 0).Notes[0].IsHammerPullOrigin);
        Assert.True(BeatOf(TestSongs.RoundTrip(score), 1, 0, 0).Notes[0].IsHammerPullOrigin);
    }

    [Fact]
    public void MoveToVoice_APairThatGoesAlong_StaysJoined()
    {
        var score = Song("0.2{h} 3.2 0.2 r |");

        var result = new MoveToVoiceCommand([WholeBeat(0, 0), WholeBeat(0, 1)], 2).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message);
        Assert.Equal(1, Marked(score));
    }

    // A Guitar Pro file keeps a join only up to the first beat of the next bar, so this is as far back as a first note can stand.
    [Fact]
    public void AFirstNoteInTheBarBefore_LosesItsMark_AndUndoGivesItBack()
    {
        AssertDropped("r r r 0.2{h} | 3.2 0.2 r r |", () => new MoveToVoiceCommand([WholeBeat(1, 0)], 2));
        AssertDropped("r r r 0.2{h} | (3.2 12.1) 0.2 r r |", () => new SoloizeCommand([WholeBeat(1, 0)], SoloizeKeep.Highest));
    }

    private static (Score Score, SplitIntoVoicesCommand Command) HeldOverTheHammerTarget()
    {
        var score = Song("0.2{h} 3.2 0.2 r |");
        NotePerformances.Set(BeatOf(score, 0, 0, 0).Notes[0], new NotePerformance(LengthTicks: 1920));
        return (score, new SplitIntoVoicesCommand([WholeBeat(0, 0), WholeBeat(0, 1), WholeBeat(0, 2)]));
    }

    [Fact]
    public void SplitIntoVoices_SaysWhatItDropped()
    {
        var (score, command) = HeldOverTheHammerTarget();

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(One, result.Message);
        Assert.Equal(0, Marked(score));
        var (other, again) = HeldOverTheHammerTarget();
        EditTestHelper.AssertUndoAndRedo(other, again);
    }

    [Fact]
    public void ASongWithoutJoins_IsSplitAsBefore_AndSaysNothingMore()
    {
        var score = Song("0.2 3.2 0.2 r |");

        var result = new SplitChordByPitchCommand(0, MiddleC).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.EndsWith("high.", result.Message);
        EditTestHelper.AssertUndoAndRedo(Song("0.2 3.2 0.2 r |"), new SplitChordByPitchCommand(0, MiddleC));
    }
}
