using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Repeat selected, Half/Double time and Close gaps take a second voice that rests in the selection along with the first.</summary>
[Collection(AlphaTabCollection.Name)]
public class RestingVoiceTests
{
    private const int Quarter = 960;

    // Voice 1 plays bars 1 to 4 (bar 1 has a rest), voice 2 only bar 3.
    private const string Song = "\\title \"T\" . \\track \"Piano\" :4 1.6 r 3.6 4.6 | 1.6 2.6 3.6 4.6 | 1.6 2.6 3.6 4.6 | 1.6 2.6 3.6 4.6 | r.1 | r.1 "
        + "| \\voice r.1 | r.1 | :4 5.5 6.5 7.5 8.5 | r.1 | r.1 | r.1 |";

    /// <summary>The song with voice 2 unused (not even rests) wherever it has no notes.</summary>
    private static Score TwoVoices()
    {
        var score = TestSongs.FromAlphaTex(Song);
        foreach (var bar in score.Tracks[0].Staves[0].Bars.Where(bar => bar.Voices[1].Beats.All(beat => beat.Notes.Count == 0)))
        {
            bar.Voices[1].Beats.Clear();
            bar.Voices[1].AddBeat(new Beat { IsEmpty = true });
            BarRules.Finish([bar]);
        }

        // As an opened file: no bar still counts the voice it does not use any more.
        NoteCommand.RefreshBars(score.Tracks[0].Staves[0].Bars);
        return score;
    }

    private static List<SelectedItem> FirstBar() =>
        [.. Enumerable.Range(0, 4).Select(beat => new SelectedItem(new BeatPosition(0, 0, 0, 0, beat), null))];

    /// <summary>The tick each struck note of the voice starts at (every bar is 4/4).</summary>
    private static List<int> Starts(Score score, int voice, int staff = 0)
    {
        var starts = new List<int>();
        int barStart = 0;
        foreach (var bar in score.Tracks[0].Staves[staff].Bars)
        {
            double time = barStart;
            foreach (var beat in bar.Voices[voice].Beats.Where(beat => !beat.IsEmpty))
            {
                if (beat.Notes.Any(note => !note.IsTieDestination))
                {
                    starts.Add((int)Math.Round(time));
                }

                time += BarRules.WrittenLength(beat);
            }

            barStart += 4 * Quarter;
        }

        return starts;
    }

    private static IEditCommand Tool(string tool, List<SelectedItem> items) => tool switch
    {
        "repeat" => new RepeatSelectedCommand(items, 2),
        "half" => new HalfDoubleCommand(items, halfTime: true),
        "double" => new HalfDoubleCommand(items, halfTime: false),
        _ => new CloseGapsCommand(items),
    };

    [Theory]
    [InlineData("repeat", 8 * Quarter)]
    [InlineData("half", 4 * Quarter)]
    [InlineData("double", -2 * Quarter)]
    [InlineData("close", -Quarter)]
    public void AVoiceThatRestsInTheSelection_MovesAlong(string tool, int moved)
    {
        var score = TwoVoices();
        var expected = Starts(score, 1).Select(start => start + moved).ToList();

        var result = Tool(tool, FirstBar()).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(expected, Starts(score, 1));
        // A bar where nothing came into voice 2 is unused again.
        Assert.True(score.Tracks[0].Staves[0].Bars[0].Voices[1].IsEmpty);
        EditTestHelper.AssertUndoAndRedo(TwoVoices(), Tool(tool, FirstBar()));
    }

    [Fact]
    public void AVoiceWithNotesInTheSelectedBar_ThatIsNotSelected_Stays_AndIsNamed()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"Piano\" :4 1.6 r 3.6 4.6 | 1.6 2.6 3.6 4.6 | \\voice :4 5.5 r r r | 6.5 r r r |");
        var before = Starts(score, 1);

        var result = new CloseGapsCommand(FirstBar()).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(before, Starts(score, 1));
        Assert.Contains("Voice 2 of Piano was not selected and stayed where it was.", result.Message, StringComparison.Ordinal);
    }

    // Voice 2 has a triplet of quarters from the "and" of beat 2 on: its rest reaches into the selected beats, its notes come after them.
    private const string TripletOverTheEnd = "\\title \"T\" . \\track \"Piano\" :4 1.6 r 3.6 4.6 | r.1 | r.1 "
        + "| \\voice :8 r r r :4 r{tu 3} 5.5{tu 3} 6.5{tu 3} :8 r | r.1 | r.1 |";

    [Theory]
    [InlineData("repeat")]
    [InlineData("half")]
    [InlineData("close")]
    public void AVoiceWithATupletAcrossTheEndOfTheSelection_Stays_AndKeepsEveryNote(string tool)
    {
        var score = TestSongs.FromAlphaTex(TripletOverTheEnd);
        var before = Starts(score, 1);

        var result = Tool(tool, FirstBar()[..2]).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(before, Starts(score, 1));
        Assert.Contains("Voice 2 of Piano was not selected and stayed where it was.", result.Message, StringComparison.Ordinal);
        EditTestHelper.AssertUndoAndRedo(TestSongs.FromAlphaTex(TripletOverTheEnd), Tool(tool, FirstBar()[..2]));
    }

    /// <summary>Voice 1 has nothing at all in bar 2, so Half time takes that bar as room; voice 2 plays in it.</summary>
    private static Score NotesInTheRoomBar()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"Piano\" :4 1.6 2.6 3.6 4.6 | r.1 | r.1 | \\voice r.1 | :4 5.5 6.5 7.5 8.5 | r.1 |");
        var bar = score.Tracks[0].Staves[0].Bars[1];
        bar.Voices[0].Beats.Clear();
        bar.Voices[0].AddBeat(new Beat { IsEmpty = true });
        BarRules.Finish([bar]);
        return score;
    }

    // Voice 1 has rests to spare at the end of the song, voice 2 has none.
    private const string NoRoomForVoiceTwo = "\\title \"T\" . \\track \"Piano\" :4 1.6 2.6 3.6 4.6 | r.1 | \\voice r.1 | :4 5.5 6.5 7.5 8.5 |";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void HalfTime_WhereVoiceTwoCannotGoAlong_LeavesItInPlace_AndDoesTheRest(bool hasRoomBar)
    {
        Func<Score> song = hasRoomBar ? NotesInTheRoomBar : () => TestSongs.FromAlphaTex(NoRoomForVoiceTwo);
        var score = song();
        var before = Starts(score, 1);

        var result = new HalfDoubleCommand(FirstBar(), halfTime: true).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(before, Starts(score, 1));
        Assert.Contains("Voice 2 of Piano was not selected and stayed where it was.", result.Message, StringComparison.Ordinal);
        EditTestHelper.AssertUndoAndRedo(song(), new HalfDoubleCommand(FirstBar(), halfTime: true));
    }

    [Fact]
    public void OnTheLowerStaffOfAPiano_TheRestingVoiceMovesAlongToo()
    {
        var score = LowerStaffSongs.OpenPiano().Score;
        var bars = score.Tracks[0].Staves[LowerStaffSongs.Lower].Bars;
        foreach (var bar in bars)
        {
            var voice = new Voice();
            bar.AddVoice(voice);
            voice.AddBeat(new Beat { IsEmpty = true });
        }

        var second = bars[1].Voices[1];
        second.Beats.Clear();
        var whole = new Beat { Duration = Duration.Whole };
        second.AddBeat(whole);
        whole.AddNote(new Note { Octave = 3, Tone = 0 });
        BarRules.Finish(bars);
        var items = Enumerable.Range(0, 4).Select(index => new SelectedItem(new BeatPosition(0, LowerStaffSongs.Lower, 0, 0, index), null)).ToList();

        var result = new RepeatSelectedCommand(items, 1).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal([8 * Quarter], Starts(score, 1, LowerStaffSongs.Lower));
    }
}
