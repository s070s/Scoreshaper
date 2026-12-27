using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A bar that does not use a voice counts as a bar of rests for the tools that lay music over several bars (R4-E08-003).</summary>
[Collection(AlphaTabCollection.Name)]
public class SilentVoiceToolTests
{
    private const string Four = "0.6 2.6 3.6 5.6";

    /// <summary>The song of voice 1, with a whole note in voice 2 of each of the bars named; no other bar uses voice 2.</summary>
    private static Score Song(string voiceOne, params int[] barsOfVoiceTwo)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . :4 {voiceOne} |");
        foreach (int bar in barsOfVoiceTwo)
        {
            Assert.True(new AddVoiceCommand(new BeatPosition(0, 0, bar, 0, 0), 1).Apply(score).Success);
            var voice = score.Tracks[0].Staves[0].Bars[bar].Voices[1];
            voice.Beats[0].AddNote(new Note { String = 2, Fret = 0 });
            BarRules.Finish([voice.Bar]);
        }

        return score;
    }

    private static List<SelectedItem> Everything(Score score, int firstBar, int lastBar) =>
        [.. score.Tracks[0].Staves[0].Bars.Skip(firstBar).Take(lastBar - firstBar + 1).SelectMany(bar => bar.Voices).Where(voice => !voice.IsEmpty)
            .SelectMany(voice => voice.Beats).Select(beat => new SelectedItem(BeatPosition.Of(beat), null))];

    /// <summary>Per bar, the start in ticks of each note of the voice; "-" for a bar that does not use it.</summary>
    private static string Starts(Score score, int voice) => string.Join(" | ", score.Tracks[0].Staves[0].Bars.Select(bar =>
        voice >= bar.Voices.Count || bar.Voices[voice].IsEmpty
            ? "-"
            : string.Join(" ", bar.Voices[voice].Beats.Where(beat => beat.Notes.Count > 0).Select(beat => Math.Round(beat.DisplayStart)))));

    private static void AssertDoneAndUndone(Score score, IEditCommand command)
    {
        var before = EditTestHelper.SavedContent(score);
        var result = command.Apply(score);
        Assert.True(result.Success, result.Message);
        Assert.Empty(BarRules.FindLengthProblems(score));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.True(command.Apply(score).Success);
    }

    [Fact]
    public void RepeatSelected_WithVoiceTwoInOneBarOnly_RepeatsBothVoices()
    {
        var score = Song($"{Four} | r.1 | r.1", 0);

        AssertDoneAndUndone(score, new RepeatSelectedCommand(Everything(score, 0, 0), 1));

        Assert.Equal("0 960 1920 2880 | 0 960 1920 2880 |  | ", Starts(score, 0));
        Assert.Equal("0 | 0 | - | -", Starts(score, 1));
    }

    [Fact]
    public void RepeatSelected_AddsABar_WhenVoiceTwoIsOnlyInTheFirstBar()
    {
        var score = Song(Four, 0);

        AssertDoneAndUndone(score, new RepeatSelectedCommand(Everything(score, 0, 0), 1));

        Assert.Equal("0 | 0", Starts(score, 1));
    }

    [Fact]
    public void RepeatSelected_WithVoiceTwoInTheFirstAndLastBar()
    {
        var score = Song($"{Four} | r.1 | r.1 | :4 {Four}", 0, 3);

        AssertDoneAndUndone(score, new RepeatSelectedCommand(Everything(score, 0, 0), 1));

        Assert.StartsWith("0 | 0 | ", Starts(score, 1), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("retrograde")]
    [InlineData("displace")]
    public void RetrogradeAndDisplacement_OverABarWithoutVoiceTwo_Work(string tool)
    {
        var score = Song($"{Four} | {Four} | {Four}", 0, 2);
        var items = Everything(score, 0, 2);
        IEditCommand command = tool == "retrograde" ? new RetrogradeCommand(items) : new DisplaceCommand(items, 3840, DisplaceEdge.Wrap);

        AssertDoneAndUndone(score, command);
    }

    [Fact]
    public void Arrange_WithATooLongFirstBarWithoutVoiceTwo_KeepsTheVoicesTogether()
    {
        var score = Song($"{Four} 7.6 | 0.6 r r r", 1);

        var result = new ArrangeIntoBarsCommand(Everything(score, 0, 1)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.StartsWith("0 960 1920 2880 | 0 960", Starts(score, 0), StringComparison.Ordinal);
        Assert.StartsWith("- | 960", Starts(score, 1), StringComparison.Ordinal);
    }

    [Fact]
    public void Arrange_Undone_GivesTheSameSong()
    {
        var score = Song($"{Four} 7.6 | 0.6 r r r", 1);

        EditTestHelper.AssertUndoRestoresBytes(score, new ArrangeIntoBarsCommand(Everything(score, 0, 1)));
    }
}
