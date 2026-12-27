using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class SongCompareTests
{
    // Two tracks, four bars. The second song below changes known bars only.
    private const string Original =
        "\\title \"Compare\" . \\track \"Guitar\" :4 0.6 0.6 0.6 0.6 | 2.6 2.6 2.6 2.6 | :2 3.6 :4 3.6 3.6 | 5.6 5.6 5.6 5.6 | " +
        "\\track \"Bass\" :4 0.5 0.5 0.5 0.5 | 0.5 0.5 0.5 0.5 | 0.5 0.5 0.5 0.5 | 0.5 0.5 0.5 0.5 |";

    // Guitar bar 2: other pitch. Guitar bar 3: same notes, other lengths. Bass bar 4: other pitch and fewer notes.
    private const string Changed =
        "\\title \"Compare\" . \\track \"Guitar\" :4 0.6 0.6 0.6 0.6 | 4.6 4.6 4.6 4.6 | :4 3.6 :2 3.6 :4 3.6 | 5.6 5.6 5.6 5.6 | " +
        "\\track \"Bass\" :4 0.5 0.5 0.5 0.5 | 0.5 0.5 0.5 0.5 | 0.5 0.5 0.5 0.5 | :2 2.5 2.5 |";

    private static Score Song(string alphaTex) => TestSongs.FromAlphaTex(alphaTex);

    [Fact]
    public void Find_ListsExactlyTheBarsThatWereChanged()
    {
        var comparison = SongCompare.Find(Song(Original), Song(Changed));

        Assert.Equal(
            [("Guitar", 2, "pitch differs"), ("Guitar", 3, "length or place differs"), ("Bass", 4, "pitch and length differ")],
            comparison.Differences.Select(difference => (difference.TrackName, difference.BarNumber, difference.What)).OrderBy(difference => difference.Item2).ToList());
        Assert.Equal(2, comparison.TracksCompared);
        Assert.Empty(comparison.TracksOnlyInFirst);
        Assert.Empty(comparison.TracksOnlyInSecond);
    }

    [Fact]
    public void Find_OfTwoEqualSongs_ListsNothing()
    {
        Assert.Empty(SongCompare.Find(Song(Original), Song(Original)).Differences);
    }

    private const string NotCompared =
        " Only the notes are compared: pitch, place and length. Strings, playing marks, the loudness of the notes, fingerings, texts, chord names, lyrics, "
        + "sections, tempo, key and time signatures, repeats, endings, jumps, tuning, sounds and volume are not compared.";

    [Theory]
    [InlineData("\\tempo 90 . \\track \"Guitar\" :4 0.6 0.6 0.6 0.6 | 2.6 2.6 2.6 2.6 |")]
    [InlineData("\\track \"Guitar\" \\ro :4 0.6 0.6 0.6 0.6 | \\rc 2 2.6 2.6 2.6 2.6 |")]
    public void CountSentence_OfSongsThatDifferOnlyInTempoOrRepeats_SaysWhatIsNotCompared(string other)
    {
        var comparison = SongCompare.Find(Song("\\track \"Guitar\" :4 0.6 0.6 0.6 0.6 | 2.6 2.6 2.6 2.6 |"), Song(other));

        Assert.Equal("No bar differs by pitch or length in the 1 track that both songs have by name." + NotCompared, comparison.CountSentence);
    }

    [Fact]
    public void CountSentence_WithNoTrackOfTheSameName_LeavesOutWhatIsCompared()
    {
        var comparison = SongCompare.Find(Song("\\track \"Guitar\" :4 0.6 0.6 0.6 0.6 |"), Song("\\track \"Piano\" :4 0.6 0.6 0.6 0.6 |"));

        Assert.DoesNotContain("compared", comparison.CountSentence);
    }

    [Fact]
    public void CountSentence_AgreesWithTheCounts_OneBarDiffers_TwoBarsDiffer()
    {
        // The Compare songs window read "1 bars differ ... in the 1 tracks".
        var oneBar = SongCompare.Find(Song("\\track \"Guitar\" :4 0.6 0.6 0.6 0.6 | 2.6 2.6 2.6 2.6 |"), Song("\\track \"Guitar\" :4 0.6 0.6 0.6 0.6 | 4.6 4.6 4.6 4.6 |"));
        var threeBars = SongCompare.Find(Song(Original), Song(Changed));
        var none = SongCompare.Find(Song(Original), Song(Original));

        Assert.Equal("1 bar differs, by pitch or length, in the 1 track that both songs have by name." + NotCompared, oneBar.CountSentence);
        Assert.Equal("3 bars differ, by pitch or length, in the 2 tracks that both songs have by name." + NotCompared, threeBars.CountSentence);
        Assert.Equal("No bar differs by pitch or length in the 2 tracks that both songs have by name." + NotCompared, none.CountSentence);
    }

    [Fact]
    public void Find_CountsATransposedCopyAsDifferentInEveryBarWithNotes()
    {
        const string Higher =
            "\\title \"Compare\" . \\track \"Guitar\" :4 1.6 1.6 1.6 1.6 | 3.6 3.6 3.6 3.6 | :2 4.6 :4 4.6 4.6 | 6.6 6.6 6.6 6.6 | " +
            "\\track \"Bass\" :4 1.5 1.5 1.5 1.5 | 1.5 1.5 1.5 1.5 | 1.5 1.5 1.5 1.5 | 1.5 1.5 1.5 1.5 |";

        var comparison = SongCompare.Find(Song(Original), Song(Higher));

        Assert.Equal(8, comparison.Differences.Count);
        Assert.All(comparison.Differences, difference => Assert.Equal("pitch differs", difference.What));
    }

    [Fact]
    public void Find_ComparesTracksByNameIgnoringCapitals_AndNamesTheTracksOnlyOneSongHas()
    {
        const string Other =
            "\\title \"Compare\" . \\track \"GUITAR\" :4 0.6 0.6 0.6 0.6 | 2.6 2.6 2.6 2.6 | :2 3.6 :4 3.6 3.6 | 5.6 5.6 5.6 5.6 | " +
            "\\track \"Piano\" :4 0.5 0.5 0.5 0.5 | 0.5 0.5 0.5 0.5 | 0.5 0.5 0.5 0.5 | 0.5 0.5 0.5 0.5 |";

        var comparison = SongCompare.Find(Song(Original), Song(Other));

        Assert.Equal(1, comparison.TracksCompared);
        Assert.Empty(comparison.Differences);
        Assert.Equal(["Bass"], comparison.TracksOnlyInFirst);
        Assert.Equal(["Piano"], comparison.TracksOnlyInSecond);
    }

    [Fact]
    public void Find_ComparesBarsByTheirOwnNotes_NotByWhereTheyStandInTheSong()
    {
        // The first bar is shorter in the second song; the notes of bar 2 are the same and must not count as changed.
        const string Long = "\\title \"T\" . \\track \"Guitar\" :4 r r r r | 0.6 2.6 3.6 5.6 |";
        const string Short = "\\title \"T\" . \\track \"Guitar\" \\ts 3 4 :4 r r r | \\ts 4 4 0.6 2.6 3.6 5.6 |";

        Assert.Empty(SongCompare.Find(Song(Long), Song(Short)).Differences);
    }

    [Theory]
    [InlineData(":1 3.6 | -.6 |", ":1 3.6 | 3.6 |", 2)]
    [InlineData(":2 3.6 -.6 |", ":2 3.6 3.6 |", 1)]
    public void Find_ATiedNoteAgainstAStruckOne_IsOneDifferenceOfLengthOrPlace(string tied, string struck, int bar)
    {
        const string Header = "\\title \"T\" . \\track \"Guitar\" ";

        var comparison = SongCompare.Find(Song(Header + tied), Song(Header + struck));

        Assert.Equal([(bar, "length or place differs")], comparison.Differences.Select(difference => (difference.BarNumber, difference.What)).ToList());
        Assert.Empty(SongCompare.Find(Song(Header + tied), Song(Header + tied)).Differences);
    }

    [Fact]
    public void Find_ListsABarThatOnlyOneSongHas_AndABarThatIsEmptyInOne()
    {
        const string Short = "\\title \"T\" . \\track \"Guitar\" :4 0.6 0.6 0.6 0.6 | r r r r |";
        const string Longer = "\\title \"T\" . \\track \"Guitar\" :4 0.6 0.6 0.6 0.6 | 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 |";

        var comparison = SongCompare.Find(Song(Short), Song(Longer));

        Assert.Equal(
            [(2, "notes only in the second song"), (3, "Bar 3 is only in the second song.")],
            comparison.Differences.Select(difference => (difference.BarNumber, difference.What)).ToList());
    }

    [Fact]
    public void Find_NeverChangesEitherSong()
    {
        var first = Song(Original);
        var second = Song(Changed);
        byte[] firstBefore = TestSongs.ToGuitarProBytes(first);
        byte[] secondBefore = TestSongs.ToGuitarProBytes(second);

        SongCompare.Find(first, second);

        Assert.Equal(firstBefore, TestSongs.ToGuitarProBytes(first));
        Assert.Equal(secondBefore, TestSongs.ToGuitarProBytes(second));
    }

    [Fact]
    public void Run_ReadsTwoFiles_LeavesThemAsTheyWere_AndRefusesTheSameFileOrAFileThatCannotBeRead()
    {
        using var temp = new TempFolder("compare");
        string firstPath = Path.Combine(temp.Path, "first.gp");
        string secondPath = Path.Combine(temp.Path, "second.gp");
        string brokenPath = Path.Combine(temp.Path, "broken.gp");
        File.WriteAllBytes(firstPath, TestSongs.ToGuitarProBytes(Song(Original)));
        File.WriteAllBytes(secondPath, TestSongs.ToGuitarProBytes(Song(Changed)));
        File.WriteAllText(brokenPath, "not a song");
        byte[] firstBefore = File.ReadAllBytes(firstPath);
        byte[] secondBefore = File.ReadAllBytes(secondPath);

        var comparison = SongCompare.Run(firstPath, secondPath);

        Assert.Equal("", comparison.Message);
        Assert.Equal([2, 3, 4], comparison.Differences.Select(difference => difference.BarNumber).ToList());
        Assert.Equal(firstBefore, File.ReadAllBytes(firstPath));
        Assert.Equal(secondBefore, File.ReadAllBytes(secondPath));
        Assert.Equal(SongCompare.SameFile, SongCompare.Run(firstPath, firstPath.ToUpperInvariant()).Message);
        Assert.NotEqual("", SongCompare.Run(firstPath, brokenPath).Message);
        Assert.Empty(SongCompare.Run(brokenPath, firstPath).Differences);
    }

    // ----- Bars that moved -----

    private const string BarA = "0.6 0.6 0.6 0.6";
    private const string BarB = "2.6 2.6 2.6 2.6";
    private const string BarC = "3.6 3.6 3.6 3.6";
    private const string BassBar = "0.5 0.5 0.5 0.5";
    private const string OtherBassBar = "2.5 2.5 2.5 2.5";
    private const string RestBar = "r r r r";

    private static Score TwoTrackSong(string[] guitar, string[] bass) =>
        Song($"\\track \"Guitar\" :4 {string.Join(" | ", guitar)} | \\track \"Bass\" :4 {string.Join(" | ", bass)} |");

    private static Score ThreeBars() => TwoTrackSong([BarA, BarB, BarC], [BassBar, BassBar, BassBar]);

    [Fact]
    public void ABarInsertedAtTheStart_IsOneLine_WithOneLink()
    {
        var comparison = SongCompare.Find(ThreeBars(), TwoTrackSong([RestBar, BarA, BarB, BarC], [RestBar, BassBar, BassBar, BassBar]));

        Assert.Equal("Bar 1 is only in the second song.", Assert.Single(comparison.Differences).Words);
        Assert.Equal([("Bar 1 is only in the second song.", true, 0, 0)], comparison.Links.Select(link => (link.Words, link.IsSecond, link.Track, link.Bar)));
    }

    [Fact]
    public void ABarDeletedInTheMiddle_IsOneLine()
    {
        var comparison = SongCompare.Find(ThreeBars(), TwoTrackSong([BarA, BarC], [BassBar, BassBar]));

        Assert.Equal("Bar 2 is only in the first song.", Assert.Single(comparison.Differences).Words);
    }

    [Fact]
    public void AnInsertedBar_IsStillFound_WhenOneTrackDiffersEverywhere_AndEachLinkOpensItsOwnBar()
    {
        var comparison = SongCompare.Find(ThreeBars(), TwoTrackSong([RestBar, BarA, BarB, BarC], [RestBar, OtherBassBar, OtherBassBar, OtherBassBar]));

        Assert.Equal(
            [
                "Bar 1 is only in the second song.",
                "Bass, bar 1 (bar 2 in the second song): pitch differs",
                "Bass, bar 2 (bar 3 in the second song): pitch differs",
                "Bass, bar 3 (bar 4 in the second song): pitch differs",
            ],
            comparison.Differences.Select(difference => difference.Words));
        Assert.Equal([(false, 0), (true, 1)], comparison.Links.Skip(1).Take(2).Select(link => (link.IsSecond, link.Bar)));
        Assert.Contains("comparison.Links", AppSource.File("ViewModels", "EditorViewModel.Compare.cs"));
    }

    [Fact]
    public void ABarThatDiffersInTwoTracks_IsOneBarAndTwoPlaces()
    {
        var comparison = SongCompare.Find(TwoTrackSong([BarA], [BassBar]), TwoTrackSong([BarB], [OtherBassBar]));

        Assert.Equal(["Guitar", "Bass"], comparison.Differences.Select(difference => difference.TrackName));
        Assert.Equal("1 bar differs, by pitch or length (2 places in the 2 tracks that both songs have by name)." + NotCompared, comparison.CountSentence);
    }

    [Fact]
    public void TheListedLinesOfManyBars_AreNamedAsPlaces()
    {
        static string[] Bars(string bar) => [.. Enumerable.Repeat(bar, 31)];
        var comparison = SongCompare.Find(TwoTrackSong(Bars(BarA), Bars(BassBar)), TwoTrackSong(Bars(BarB), Bars(OtherBassBar)));

        var lines = SongCompare.Sentences(comparison, "a.gp", "b.gp");

        Assert.Contains(lines, line => line.Text.Contains(" The first 60 places are listed.", StringComparison.Ordinal));
    }
}
