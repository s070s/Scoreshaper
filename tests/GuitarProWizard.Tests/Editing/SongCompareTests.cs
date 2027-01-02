using GuitarProWizard.Core.Music;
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
        Assert.StartsWith(Path.GetFileName(brokenPath) + ": ", SongCompare.Run(firstPath, brokenPath).Message, StringComparison.Ordinal);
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

    // ----- Names that an older format cut off (SS-QB12-C09-C04) -----

    private const string LongName = "Rhythm guitar of the second player with a wah pedal, left side A";
    private const string LongSecondName = "Rhythm guitar of the second player with a wah pedal, left side B";
    private const string ShortSecondName = "Guitar 2";
    private static readonly string CutName = LongName[..40];

    /// <summary>One bar of four quarters on the low string for each track.</summary>
    private static Score Named(params (string Name, int Fret)[] tracks) =>
        Song(string.Join(" ", tracks.Select(track => $"\\track \"{track.Name}\" :4 {track.Fret}.6 {track.Fret}.6 {track.Fret}.6 {track.Fret}.6 |")));

    [Fact]
    public void Find_ALongNameAndTheSameCutToFortyLetters_AreCompared()
    {
        var comparison = SongCompare.Find(Named((LongName, 1)), Named((CutName, 2)));

        Assert.Equal(1, comparison.TracksCompared);
        Assert.Equal("pitch differs", Assert.Single(comparison.Differences).What);
    }

    [Fact]
    public void Find_TwoLongNamesWithTheSameBeginning_ArePairedInOrder()
    {
        var comparison = SongCompare.Find(Named((LongName, 1), (LongSecondName, 2)), Named((CutName, 1), (CutName, 2)));

        Assert.Equal(2, comparison.TracksCompared);
        Assert.Empty(comparison.Differences);
    }

    [Fact]
    public void Find_ShortNamesThatOnlyBeginAlike_AreNotPaired()
    {
        var comparison = SongCompare.Find(Named(("Guitar", 1)), Named((ShortSecondName, 1)));

        Assert.Equal(0, comparison.TracksCompared);
    }

    [Fact]
    public void Find_AnEqualNameIsPairedBeforeACutOne()
    {
        var comparison = SongCompare.Find(Named((LongName, 1), (CutName, 2)), Named((CutName, 2)));

        Assert.Empty(comparison.Differences);
        Assert.Equal([LongName], comparison.TracksOnlyInFirst);
    }

    // ----- Several tracks of one name (SS-QB14-C09-C08) -----

    /// <summary>Four bars of quarters for each track: each bar has its own fret, counted on from the track's first one.</summary>
    private static string Played(string name, int firstFret, string clef = "") =>
        $"\\track \"{name}\" {clef}:4 " + string.Join(" | ", Enumerable.Range(firstFret, 4).Select(fret => $"{fret}.6 {fret}.6 {fret}.6 {fret}.6")) + " |";

    private static Score Yuhkis(params int[] firstFrets) => Song(string.Join(" ", firstFrets.Select(fret => Played("Yuhki", fret))));

    [Fact]
    public void Find_OfThreeTracksOfOneName_TheFirstDeleted_NamesItAndFindsNoDifference()
    {
        var comparison = SongCompare.Find(Yuhkis(0, 6, 12), Yuhkis(6, 12));

        Assert.Empty(comparison.Differences);
        Assert.Equal(["Yuhki (track 1)"], comparison.TracksOnlyInFirst);
        Assert.Empty(comparison.TracksOnlyInSecond);
    }

    [Fact]
    public void Find_TheFirstDeletedAndABarPutIn_KeepsTheRightPairs()
    {
        var shorter = Yuhkis(6, 12);
        Assert.True(new InsertBarsCommand(1, 1).Apply(shorter).Success);

        var comparison = SongCompare.Find(Yuhkis(0, 6, 12), shorter);

        Assert.Equal(["Bar 2 is only in the second song."], comparison.Differences.Select(difference => difference.What));
        Assert.Equal(["Yuhki (track 1)"], comparison.TracksOnlyInFirst);
    }

    [Fact]
    public void Find_TwoTracksOfOneNameThatChangedPlaces_FindsNoDifference() =>
        Assert.Empty(SongCompare.Find(Yuhkis(0, 6, 12), Yuhkis(12, 6, 0)).Differences);

    [Fact]
    public void Find_TwoTracksOfOneName_BothTransposed_ArePairedInOrder()
    {
        var comparison = SongCompare.Find(Yuhkis(0, 6), Yuhkis(12, 18));

        Assert.Equal(8, comparison.Differences.Count);
        Assert.All(comparison.Differences, difference => Assert.Equal(difference.FirstTrack, difference.SecondTrack));
    }

    [Fact]
    public void Find_ADrumTrackAndAGuitarOfOneName_AreNeverPaired()
    {
        const string Drums = "\\track \"Band\" \\instrument percussion \\clef neutral :4 42 42 42 42 |";
        const string Guitar = "\\track \"Band\" :4 0.6 0.6 0.6 0.6 |";

        var comparison = SongCompare.Find(Song($"{Drums} {Guitar}"), Song(Guitar));

        Assert.Equal((1, 0), (comparison.TracksCompared, comparison.Differences.Count));
        Assert.Equal(["Band (track 1)"], comparison.TracksOnlyInFirst);
    }

    // ----- Grace notes and swapped voices (SS-QB10-C03-C01, SS-QB9-C03-C02) -----

    private const string Riff = "0.6 2.6 3.6 5.6";

    [Fact]
    public void Find_AGraceNoteBeforeABar_IsOneLineForThatBarOnly()
    {
        var comparison = SongCompare.Find(Song($":4 {Riff} | {Riff} | {Riff} |"), Song($":4 {Riff} | {Riff} | 7.6.32{{gr}} 0.6.4 2.6 3.6 5.6 |"));

        Assert.Equal(3, Assert.Single(comparison.Differences).BarNumber);
    }

    [Fact]
    public void Find_AShorterLastNoteBeforeAGraceNote_IsStillTold()
    {
        const string NextBar = "7.6.32{gr} 0.6.4 2.6 3.6 5.6 |";

        var comparison = SongCompare.Find(Song($":4 {Riff} | {NextBar}"), Song($":4 0.6 2.6 3.6 5.6.8 r.8 | {NextBar}"));

        Assert.Equal([(1, "length or place differs")], comparison.Differences.Select(difference => (difference.BarNumber, difference.What)).ToList());
    }

    [Fact]
    public void Find_ADoubledNoteOfTwoLengths_WithTheVoicesSwapped_IsNoDifference()
    {
        var comparison = SongCompare.Find(Song(":4 3.6 r r r | r.1 | \\voice :2 3.6 r | r.1 |"), Song(":2 3.6 r | r.1 | \\voice :4 3.6 r r r | r.1 |"));

        Assert.Empty(comparison.Differences);
    }

    // ----- The two kick and the two snare numbers (SS-QB7-C03-C06) -----

    private static Score Drums(string bars) => Song($"\\track \"Kit\" \\instrument percussion :4 {bars}");

    [Fact]
    public void Find_DrumSongsThatDifferOnlyInWhichKickAndSnareNumberTheyUse_AreAlike_AndKeepTheirNumbers()
    {
        var first = Drums("36 38 36 38 |");
        var second = Drums("35 40 35 40 |");

        Assert.Empty(SongCompare.Find(first, second).Differences);
        Assert.Equal([35, 40, 35, 40], DrumNumbers(second));
    }

    [Theory]
    // Both snare numbers in one track were written apart on purpose.
    [InlineData("36 38 36 40 |", "36 40 36 38 |")]
    // A side stick is no snare, and a floor tom no kick.
    [InlineData("36 38 36 38 |", "36 37 36 37 |")]
    [InlineData("36 38 36 38 |", "41 38 41 38 |")]
    public void Find_DrumsThatAreReallyOthers_StillDiffer(string first, string second)
    {
        Assert.NotEmpty(SongCompare.Find(Drums(first), Drums(second)).Differences);
    }

    [Fact]
    public void Find_ASideStickWithTheElectricSnaresSound_IsNoSnare()
    {
        var sticks = Drums("36 38 36 38 |");
        var kit = sticks.Tracks[0].PercussionArticulations;
        kit.Add(new InstrumentArticulation { Id = 31, OutputMidiNumber = 40 });
        foreach (var note in Notes(sticks).Where((_, place) => place % 2 == 1))
        {
            note.PercussionArticulation = kit.Count - 1;
        }

        Assert.Equal([36, 40, 36, 40], DrumNumbers(sticks));
        Assert.NotEmpty(SongCompare.Find(sticks, Drums("36 40 36 40 |")).Differences);
    }

    private static List<Note> Notes(Score score) =>
        [.. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes)];

    private static List<int> DrumNumbers(Score score) => [.. Notes(score).Select(MusicReader.SoundingPitch)];

    // ----- One note more or less is not another rhythm (SS-QB15-C09-C03) -----

    [Theory]
    [InlineData(":2 (0.6 2.5 2.4) r |", ":2 (0.6 2.5) r |", "pitch differs")]
    [InlineData(":8 3.6 3.6 3.6 3.6 r.2 |", ":4 3.6 3.6 r.2 |", "length or place differs")]
    [InlineData(":4 (3.6 5.5) (3.6 5.5) (3.6 5.5) r |", ":4 3.6 3.6 3.6 r |", "pitch differs")]
    public void Find_NamesWhatDiffers_WhateverTheNumberOfNotes(string first, string second, string what)
    {
        var comparison = SongCompare.Find(Song(first), Song(second));

        Assert.Equal(what, Assert.Single(comparison.Differences).What);
    }
}
