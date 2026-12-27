using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Tests.Editing;

public class BeamGroupsTests
{
    private const string Pairs = "Eighth:2+2+2+2";
    private const string Eight = ":8 1.6 2.6 3.6 4.6 5.6 6.6 7.6 8.6";
    private const string Six = ":8 1.6 2.6 3.6 4.6 5.6 6.6";
    private const string Seven = ":8 1.6 2.6 3.6 4.6 5.6 6.6 7.6";
    private const string ThreeBars = "\\title \"B\" . " + Eight + " | " + Six + " :4 r | \\ts 3 4 " + Six + " |";
    private const string FourFour = "\\title \"B\" . " + Eight + " | " + Eight + " | " + Eight + " |";
    private const string SevenEight = "\\title \"B\" . \\ts 7 8 " + Seven + " | " + Seven + " |";

    // As a Guitar Pro 8 file: the groups stand at the first bar and the bars behind it use them.
    private static Score WithGroups(string tex, params double[] eighths)
    {
        var score = TestSongs.FromAlphaTex(tex);
        SetEighths(score.MasterBars[0], eighths);
        return Reopen(score);
    }

    private static void SetEighths(MasterBar masterBar, params double[] eighths)
    {
        var rules = new BeamingRules();
        rules.Groups.Set(Duration.Eighth, [.. eighths]);
        masterBar.BeamingRules = rules;
        masterBar.Finish(new AlphaTab.Collections.Map<string, object?>());
    }

    private static Score Reopen(Score score) => ScoreReader.Load(GuitarProWriter.ToBytes(score));

    private static string Groups(MasterBar masterBar)
    {
        if (BeamGroups.InForce(masterBar) is not { } rules)
        {
            return "none";
        }

        var durations = Enum.GetValues<Duration>().Where(rules.Groups.Has);
        return string.Join(" ", durations.Select(duration => $"{duration}:{string.Join("+", rules.Groups.Get(duration)!)}"));
    }

    private static List<string> AllGroups(Score score) => score.MasterBars.Select(Groups).ToList();

    private static void Apply(Score score, IEditCommand command)
    {
        var result = command.Apply(score);
        Assert.True(result.Success, result.Message);
    }

    private static void AssertGroups(Score score, params string[] expected)
    {
        Assert.Equal(expected, AllGroups(score));
        Assert.Equal(expected, AllGroups(Reopen(score)));
    }

    private static void AssertUndoGivesBack(Score score, IEditCommand command)
    {
        var groups = AllGroups(score);
        EditTestHelper.AssertUndoRestoresBytes(score, command);
        Assert.Equal(groups, AllGroups(score));
    }

    [Fact]
    public void ANewTimeSignature_GetsItsGroups_AndTheBarsBehindKeepTheOldOnes()
    {
        var score = WithGroups(ThreeBars, 2, 2, 2, 2);

        Apply(score, new TimeSignatureCommand(1, 6, 8));

        AssertGroups(score, Pairs, "Eighth:3+3", Pairs);

        Apply(score, new TimeSignatureCommand(2, 7, 8));

        AssertGroups(score, Pairs, "Eighth:3+3", "Eighth:4+3");
        AssertUndoGivesBack(WithGroups(ThreeBars, 2, 2, 2, 2), new TimeSignatureCommand(1, 6, 8));
    }

    [Fact]
    public void TheSameTimeSignatureAgain_ChangesNothing()
    {
        var score = WithGroups(FourFour, 2, 2, 2, 2);
        var own = score.MasterBars.Select(masterBar => masterBar.BeamingRules).ToList();

        Assert.False(new TimeSignatureCommand(1, 4, 4).Apply(score).Success);

        Assert.Equal(own, score.MasterBars.Select(masterBar => masterBar.BeamingRules));
    }

    [Fact]
    public void ASongWithoutGroups_GetsNone()
    {
        var score = TestSongs.FromAlphaTex(ThreeBars);

        Apply(score, new TimeSignatureCommand(1, 6, 8));
        Apply(score, new InsertBarsCommand(1, 1));

        Assert.All(score.MasterBars, masterBar => Assert.Null(masterBar.BeamingRules));
        Assert.All(AllGroups(Reopen(score)), groups => Assert.Equal("none", groups));
    }

    [Fact]
    public void JoinedBars_GetPairsOverTheWholeBar()
    {
        var score = WithGroups(FourFour, 2, 2, 2, 2);

        Apply(score, new JoinBarsCommand(0, 1));

        AssertGroups(score, "Eighth:2+2+2+2+2+2+2+2", Pairs);
        AssertUndoGivesBack(WithGroups(FourFour, 2, 2, 2, 2), new JoinBarsCommand(0, 1));
    }

    [Fact]
    public void DeletedBars_LeaveTheirGroupsToTheBarsBehind()
    {
        // Bar 1 in 4/4 and bar 2 in 6/8 have their own groups; bars 3 and 4 use those of bar 2.
        Score Song()
        {
            var song = TestSongs.FromAlphaTex("\\title \"B\" . " + Eight + " | \\ts 6 8 " + Six + " | " + Six + " | " + Six + " |");
            SetEighths(song.MasterBars[0], 2, 2, 2, 2);
            SetEighths(song.MasterBars[1], 3, 3);
            return Reopen(song);
        }

        var score = Song();

        Apply(score, new DeleteBarsCommand(1, 1));

        AssertGroups(score, Pairs, "Eighth:3+3", "Eighth:3+3");
        AssertUndoGivesBack(Song(), new DeleteBarsCommand(1, 1));
    }

    [Fact]
    public void SplitBar_BothHalvesGetTheirGroups()
    {
        var score = WithGroups(FourFour, 2, 2, 2, 2);
        var position = new BeatPosition(0, 0, 0, 0, 4);

        Apply(score, new SplitBarCommand(position));

        AssertGroups(score, "Eighth:2+2", "Eighth:2+2", Pairs, Pairs);
        AssertUndoGivesBack(WithGroups(FourFour, 2, 2, 2, 2), new SplitBarCommand(position));
    }

    [Fact]
    public void AnInsertedBar_KeepsTheSpecialGroups()
    {
        var score = WithGroups(SevenEight, 2, 2, 3);

        Apply(score, new InsertBarsCommand(1, 1));

        AssertGroups(score, "Eighth:2+2+3", "Eighth:2+2+3", "Eighth:2+2+3");
        AssertUndoGivesBack(WithGroups(SevenEight, 2, 2, 3), new InsertBarsCommand(1, 1));
    }

    [Fact]
    public void ADuplicatedSection_KeepsTheSpecialGroups()
    {
        Score Song()
        {
            var song = WithGroups(SevenEight, 2, 2, 3);
            Apply(song, new SetSectionCommand(0, new SectionMarker("A", "Verse")));
            return song;
        }

        var score = Song();

        Apply(score, new DuplicateSectionCommand(0));

        AssertGroups(score, "Eighth:2+2+3", "Eighth:2+2+3", "Eighth:2+2+3", "Eighth:2+2+3");
        AssertUndoGivesBack(Song(), new DuplicateSectionCommand(0));
    }

    [Fact]
    public void APastedBarOfAnotherTimeSignature_GetsItsGroups()
    {
        var source = TestSongs.FromAlphaTex("\\title \"S\" . \\ts 6 8 " + Six + " | " + Six + " |");
        var items = source.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).Select(beat => new SelectedItem(BeatPosition.Of(beat), null)).ToList();
        var copied = ClipboardContent.Copy(source, items, out string problem);
        Assert.Equal("", problem);
        var command = new PasteCommand(copied!, new BeatPosition(0, 0, 2, 0, 0));
        var score = WithGroups(FourFour, 2, 2, 2, 2);

        Apply(score, command);

        AssertGroups(score, Pairs, Pairs, Pairs, "Eighth:3+3");
        AssertUndoGivesBack(WithGroups(FourFour, 2, 2, 2, 2), new PasteCommand(copied!, new BeatPosition(0, 0, 2, 0, 0)));
    }
}
