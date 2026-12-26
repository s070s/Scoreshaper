using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>An opened song with a short bar, a long bar and a fret above the limit: a tool may leave them as they are, never make them worse.</summary>
[Collection(AlphaTabCollection.Name)]
public class OddBarsTests
{
    private const int LowString = 1;

    // Bar 1 is fine, bar 2 is a beat short, bar 3 a beat long, bar 4 holds fret 27 and a beat off the eighth grid.
    private const string Song = "\\title \"T\" . "
        + ":4 3.6 3.6 3.6 3.6 | 3.6 3.6 3.6 | 3.6 3.6 3.6 3.6 3.6 | 27.1 :8 5.6 :16 5.6 :8 5.6 :16 5.6 :4 5.6 :8 5.6 | :4 3.6 3.6 3.6 3.6 | 5.6 5.6 5.6 5.6 |";

    private static readonly int[] BeatCounts = [4, 3, 5, 7, 4, 4];

    private static Score Open()
    {
        var score = TestSongs.FromAlphaTex(Song);
        var bars = score.Tracks[0].Staves[0].Bars;
        Assert.Equal(BeatCounts, bars.Select(bar => bar.Voices[0].Beats.Count));
        Assert.Equal([(1, false), (2, true)], BarRules.FindLengthProblems(score).Select(problem => (problem.BarIndex, problem.IsTooLong)));
        Assert.Equal(27, bars[3].Voices[0].Beats[0].Notes[0].Fret);
        return score;
    }

    private static List<SelectedItem> WholeBars(int first, int last) =>
        [.. Enumerable.Range(first, last - first + 1)
            .SelectMany(bar => Enumerable.Range(0, BeatCounts[bar]).Select(beat => new SelectedItem(new BeatPosition(0, 0, bar, 0, beat), null)))];

    private static PasteCommand PasteBars(int first, int last, int atBar)
    {
        var copied = ClipboardContent.Copy(Open(), WholeBars(first, last), out string problem);
        Assert.Equal("", problem);
        return new PasteCommand(copied!, new BeatPosition(0, 0, atBar, 0, 0));
    }

    private static IEditCommand Command(string tool) => tool switch
    {
        "copy voice" => new CopyVoiceCommand(0, 0, 0, 5, 1, 2, false),
        "swap voices" => new CopyVoiceCommand(0, 0, 0, 5, 1, 2, true),
        "move to voice" => new MoveToVoiceCommand(WholeBars(0, 5), 2),
        "paste the high bar" => PasteBars(3, 3, 4),
        "paste the long and the high bar in place" => PasteBars(2, 3, 2),
        "join beside the high bar" => new JoinBarsCommand(4, 5),
        "join beside the long bar" => new JoinBarsCommand(0, 1),
        "join with the long bar last" => new JoinBarsCommand(1, 2),
        "split the long bar" => new SplitBarCommand(new BeatPosition(0, 0, 2, 0, 2)),
        "new track" => new NewTrackCommand(WholeBars(0, 5)),
        "quantize" => new QuantizeCommand(
            [new SelectedItem(new BeatPosition(0, 0, 3, 0, 3), null)], new QuantizeSettings(480, 100, MoveWritten: true)),
        "retrograde" => new RetrogradeCommand(WholeBars(0, 5)),
        "type beside the high fret" => new SetFretCommand(new BeatPosition(0, 0, 3, 0, 1), LowString, 7),
        _ => throw new ArgumentOutOfRangeException(nameof(tool)),
    };

    [Theory]
    [InlineData("copy voice")]
    [InlineData("swap voices")]
    [InlineData("move to voice")]
    [InlineData("paste the high bar")]
    [InlineData("paste the long and the high bar in place")]
    [InlineData("join beside the high bar")]
    [InlineData("join beside the long bar")]
    [InlineData("join with the long bar last")]
    [InlineData("split the long bar")]
    [InlineData("new track")]
    [InlineData("quantize")]
    [InlineData("retrograde")]
    [InlineData("type beside the high fret")]
    public void ATool_WorksBesideOldFaults_AndOneUndoBringsTheSongBack(string tool)
    {
        var result = Command(tool).Apply(Open());

        Assert.True(result.Success, result.Message);
        EditTestHelper.AssertUndoRestoresBytes(Open(), Command(tool));
    }

    [Theory]
    [InlineData(":4 27.1 r r r |")]
    [InlineData(":4 3.5 3.5 3.5 3.5 3.5 |")]
    public void APianoRollEdit_WorksBesideAnOldFaultOfTheOtherVoice(string secondVoice)
    {
        string song = "\\title \"T\" . \\track \"G\" :4 3.6 3.6 3.6 3.6 | r.1 | \\voice " + secondVoice + " r.1 |";
        var score = TestSongs.FromAlphaTex(song);
        var voices = score.Tracks[0].Staves[0].Bars[0].Voices;
        Assert.Equal(2, voices.Count);
        Assert.True(voices[1].Beats[0].Notes[0].Fret == 27 || voices[1].Beats.Count == 5);

        var result = RaiseSecondBeat(score).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(45, (int)score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Notes[0].RealValue);
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), RaiseSecondBeat(TestSongs.FromAlphaTex(song)));
    }

    private static RollChangeCommand RaiseSecondBeat(Score score)
    {
        var note = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Notes[0];
        var item = new SelectedItem(new BeatPosition(0, 0, 0, 0, 1), Selection.NoteKey(note));
        return new RollChangeCommand(0, 0, 0, [item], [new RollNoteChange(960, 960, 960, (int)note.RealValue + 2, item)], "Move");
    }

    [Fact]
    public void CopyVoice_GivesTheCopyTheLengthOfItsSource()
    {
        var score = Open();

        Assert.True(Command("copy voice").Apply(score).Success);

        var lengths = score.Tracks[0].Staves[0].Bars.Select(bar => bar.Voices[1].Beats.Count);
        Assert.Equal(BeatCounts, lengths);
        Assert.Equal(27, score.Tracks[0].Staves[0].Bars[3].Voices[1].Beats[0].Notes[0].Fret);
    }

    [Theory]
    [InlineData(0, "Bar 1 is full: shorten a note first.")]
    [InlineData(2, "Bar 3 is full: shorten a note first.")]
    public void ALongerNote_IsStillRefused(int bar, string sentence)
    {
        var score = Open();
        var before = EditTestHelper.SavedContent(score);

        var result = new TestEditCommand(0, bar, 0, beat => beat.Duration = Duration.Half, "Longer").Apply(score);

        Assert.Equal(sentence, result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Theory]
    [InlineData(0, 0, "Bar 1: fret 27 cannot be played; frets go from 0 to 24.")]
    [InlineData(3, 1, "Bar 4: fret 27 cannot be played; frets go from 0 to 24.")]
    public void ATypedFretAboveTheLimit_IsStillRefused(int bar, int beat, string sentence)
    {
        var score = Open();

        var result = new SetFretCommand(new BeatPosition(0, 0, bar, 0, beat), LowString, 27).Apply(score);

        Assert.Equal(sentence, result.Message);
    }

    [Fact]
    public void Join_WithAFirstBarThatIsTooLong_IsStillRefused()
    {
        var result = new JoinBarsCommand(2, 3).Apply(Open());

        Assert.False(result.Success);
        Assert.Contains("longer than its time signature", result.Message);
    }
}
