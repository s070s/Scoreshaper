using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>Marks in a second voice that pauses for a bar: the bar holds only a stand-in, which a Guitar Pro file does not keep.</summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3UnusedVoiceMarksTests
{
    private const string ThreeBars =
        "\\title \"T\" . \\track \"G\" :4 5.6 5.6 5.6 5.6 | 5.6 5.6 5.6 5.6 | 5.6 5.6 5.6 5.6 | \\voice :4 7.5 7.5 7.5 7.5 | r.1 | :4 7.5 7.5 7.5 7.5 |";

    private static Bar BarOf(Score score, int bar) => score.Tracks[0].Staves[0].Bars[bar];

    private static List<Beat> SecondVoice(Score score, int bar) => [.. BarOf(score, bar).Voices[1].Beats];

    /// <summary>Voice 2 plays in bars 1 and 3; bar 2 holds the empty beats of a voice that is not used.</summary>
    private static Score Pausing(int emptyBeats = 1, DynamicValue loudness = DynamicValue.F)
    {
        var score = TestSongs.FromAlphaTex(ThreeBars);
        foreach (var beat in score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats))
        {
            beat.Dynamics = loudness;
        }

        var voice = BarOf(score, 1).Voices[1];
        voice.Beats.Clear();
        for (int number = 0; number < emptyBeats; number++)
        {
            voice.AddBeat(new Beat { IsEmpty = true, Duration = Duration.Quarter });
        }

        BarRules.Finish([.. score.Tracks[0].Staves[0].Bars]);
        return score;
    }

    private static EditorScreen ScreenWithTheSecondVoiceSelected(Score score)
    {
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.Selection.SelectRange(SecondVoice(score, 0)[0], SecondVoice(score, 2)[3]);
        return screen;
    }

    private static string Lost(Score score) => Stage2Marks.Read(score).LostSentence(Stage2Marks.Read(TestSongs.RoundTrip(score)));

    private static EditResult RunLine(EditorScreen screen, string line) => line switch
    {
        "crescendo" => LoudnessTools.RunHairpin(CrescendoType.Crescendo)(screen, null!),
        "diminuendo" => LoudnessTools.RunHairpin(CrescendoType.Decrescendo)(screen, null!),
        "octave line" => OctaveTools.Run(Ottavia._8va)(screen, null!),
        _ => SlurTool.Run(screen, null!),
    };

    private static bool HasMark(Beat beat) => beat.Crescendo != CrescendoType.None || beat.Ottava != Ottavia.Regular || beat.IsLegatoOrigin;

    [Theory]
    [InlineData("crescendo", 1)]
    [InlineData("diminuendo", 1)]
    [InlineData("slur", 1)]
    [InlineData("octave line", 1)]
    [InlineData("crescendo", 4)]
    public void ALineOverAPausingBar_IsKeptByASave_TakenOffByTheSameLine_AndUndone(string line, int emptyBeats)
    {
        var score = Pausing(emptyBeats);
        var before = EditTestHelper.SavedContent(score);
        var screen = ScreenWithTheSecondVoiceSelected(score);

        var result = RunLine(screen, line);

        Assert.True(result.Success, result.Message);
        Assert.Equal("", Lost(score));
        Assert.All(SecondVoice(score, 1), beat => Assert.True(HasMark(beat)));
        screen.History.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(score));

        screen = ScreenWithTheSecondVoiceSelected(score);
        Assert.True(RunLine(screen, line).Success);
        var off = RunLine(screen, line);
        Assert.True(off.Success, off.Message);
        Assert.DoesNotContain(score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[1].Beats), HasMark);
    }

    [Fact]
    public void ASongThatHasAMarkOnAStandInAlready_CanBeSaved()
    {
        var score = Pausing();
        SecondVoice(score, 1)[0].Crescendo = CrescendoType.Crescendo;

        Assert.Equal("", Lost(score));
    }

    private static void SetLoudness(Score score, int bar, DynamicValue? value)
    {
        var item = new SelectedItem(new BeatPosition(0, 0, bar, 1, 0), null);
        var result = new DynamicCommand([item], value).Apply(score);
        Assert.True(result.Success, result.Message);
    }

    private static List<DynamicValue> Loudness(Score score, int bar) => [.. SecondVoice(score, bar).Select(beat => beat.Dynamics).Distinct()];

    [Fact]
    public void ALoudnessMarkBeforeThePause_AndOneAfterIt_AreKeptByASave()
    {
        var score = Pausing();

        SetLoudness(score, 0, DynamicValue.PP);
        SetLoudness(score, 2, DynamicValue.F);

        Assert.Equal("", Lost(score));
        Assert.Equal([DynamicValue.F], Loudness(TestSongs.RoundTrip(score), 2));
    }

    [Fact]
    public void ALoudnessMark_ReachesOverThePause_InASongMarkedMf()
    {
        var score = Pausing(loudness: DynamicValue.MF);

        SetLoudness(score, 0, DynamicValue.PP);

        Assert.Equal([DynamicValue.PP], Loudness(score, 2));
    }

    [Fact]
    public void None_AfterThePause_TakesTheLoudnessFromBeforeIt()
    {
        var score = Pausing();
        SetLoudness(score, 0, DynamicValue.PP);
        SetLoudness(score, 2, DynamicValue.F);

        SetLoudness(score, 2, null);

        Assert.Equal([DynamicValue.PP], Loudness(score, 2));
    }
}
