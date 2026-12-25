using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>The strict text tab reader, from sample texts made for the tests (no real artist's tab): strings and frets, marks, rhythm from the spacing, tuning, several tabs, ignored lines and refusals.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class TextTabReaderTests : IDisposable
{
    private const int Eighth = 480;
    private const int BarWidth = 25;

    private readonly TempFolder temp = new("texttabread");

    public void Dispose() => temp.Dispose();

    private static TextTabResult Read(string text) => TextTabReader.Read(Encoding.UTF8.GetBytes(text), "Sample");

    private static Score Open(string text)
    {
        var result = Read(text);
        Assert.Equal("", result.Message);
        return result.Score!;
    }

    /// <summary>One bar of 25 characters (a leading dash and eight eighths of three columns): the text, filled up with dashes.</summary>
    private static string Bar(string content = "") => content.PadRight(BarWidth, '-');

    /// <summary>A six-line tab with letters whose top line holds the given bars and whose other lines are empty.</summary>
    private static string Tab(params string[] topLineBars)
    {
        const string Letters = "eBGDAE";
        var lines = Letters.Select((letter, index) => $"{letter}|{string.Join("|", topLineBars.Select(bar => index == 0 ? bar : new string('-', bar.Length)))}|");
        return string.Join("\n", lines) + "\n";
    }

    private static List<Beat> NoteBeats(Score score, int bar, int track = 0) =>
        [.. score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats.Where(beat => !beat.IsRest)];

    private static List<string> StringsAndFrets(Score score, int bar, int track = 0) =>
        [.. NoteBeats(score, bar, track).Select(beat => string.Join("+", beat.Notes.OrderBy(note => note.String).Select(note => $"{(int)note.String}.{(int)note.Fret}")))];

    private static List<int> Tuning(Score score, int track = 0) => [.. score.Tracks[track].Staves[0].Tuning.Select(pitch => (int)pitch)];

    [Fact]
    public void Read_SixLines_GivesTheStringsAndFretsOfEachNote_TheTopLineIsString6()
    {
        string text = "e|-0--2--3--5-|-5--3--2--0-|\nB|------------|------------|\nG|------------|------------|\nD|------------|------------|\nA|------------|------------|\nE|------------|-7----------|\n";

        var score = Open(text);

        Assert.Equal(2, score.MasterBars.Count);
        Assert.Equal(["6.0", "6.2", "6.3", "6.5"], StringsAndFrets(score, 0));
        Assert.Equal(["1.7+6.5", "6.3", "6.2", "6.0"], StringsAndFrets(score, 1));
    }

    [Fact]
    public void Read_NotesInTheSameColumn_AreOneChord()
    {
        string text = "e|-0--2--3--5-|\nB|-1----------|\nG|-2--------2-|\nD|------------|\nA|------------|\nE|-3----------|\n";

        var score = Open(text);

        Assert.Equal(["1.3+4.2+5.1+6.0", "6.2", "6.3", "4.2+6.5"], StringsAndFrets(score, 0));
    }

    [Fact]
    public void Read_EveryMark_SetsItsNoteFlag()
    {
        var score = Open(Tab(Bar("-5h-7--7p-5--7b-7r-5~-x"), Bar("-/3-5/-7\\"), Bar("-(5)---x")));

        var first = NoteBeats(score, 0).Select(beat => beat.Notes[0]).ToList();
        Assert.True(first[0].IsHammerPullOrigin);
        Assert.False(first[1].IsHammerPullOrigin);
        Assert.True(first[2].IsHammerPullOrigin);
        Assert.Equal([5, 7, 7, 5, 7, 7, 5], first.Take(7).Select(note => (int)note.Fret));
        Assert.Equal(4, first[4].BendPoints!.Max(point => point.Value));
        Assert.Equal(4, first[5].BendPoints!.Max(point => point.Value));
        Assert.Equal(0, first[5].BendPoints![^1].Value);
        Assert.True(first[4].BendPoints![^1].Value > 0);
        Assert.NotEqual(VibratoType.None, first[6].Vibrato);
        Assert.True(first[7].IsDead);

        var slides = NoteBeats(score, 1).Select(beat => beat.Notes[0]).ToList();
        Assert.Equal(SlideInType.IntoFromBelow, slides[0].SlideInType);
        Assert.Equal(SlideOutType.Shift, slides[1].SlideOutType);
        Assert.Equal(7, (int)slides[1].SlideTarget!.Fret);
        Assert.Equal(SlideOutType.Shift, slides[2].SlideOutType); // the ghost note of the next bar is on the same line

        var ghost = NoteBeats(score, 2).Select(beat => beat.Notes[0]).ToList();
        Assert.True(ghost[0].IsGhost);
        Assert.Equal(5, (int)ghost[0].Fret);
        Assert.False(ghost[1].IsGhost);
    }

    [Fact]
    public void Read_ASlideAtTheEndOfALine_SlidesOutUpOrDown()
    {
        var up = Open(Tab(Bar("-5/")));
        var down = Open(Tab(Bar("-5\\")));

        Assert.Equal(SlideOutType.OutUp, NoteBeats(up, 0)[0].Notes[0].SlideOutType);
        Assert.Equal(SlideOutType.OutDown, NoteBeats(down, 0)[0].Notes[0].SlideOutType);
    }

    [Fact]
    public void Read_TheSpacingSetsTheLengths_RoundedToTheNearestEighth()
    {
        // Notes at eighths 0, 3 and 5 of a bar of eight: a dotted quarter, a quarter and a dotted quarter.
        var score = Open(Tab(Bar("-5--------7-----5")));

        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;

        Assert.Equal([0.0, 3.0 * Eighth, 5.0 * Eighth], beats.Select(beat => beat.PlaybackStart));
        Assert.Equal([3.0 * Eighth, 2.0 * Eighth, 3.0 * Eighth], beats.Select(beat => beat.PlaybackDuration));
    }

    [Fact]
    public void Read_AGapOfFiveEighths_IsAHalfNoteAndAnEighthRest()
    {
        var score = Open(Tab(Bar("-5"), Bar("-5--------------7")));

        var beats = score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats;

        Assert.Equal([4.0 * Eighth, Eighth, 3.0 * Eighth], beats.Select(beat => beat.PlaybackDuration));
        Assert.Equal([false, true, false], beats.Select(beat => beat.IsRest));
        Assert.Equal(5.0 * Eighth, beats[2].PlaybackStart);
    }

    [Theory]
    [InlineData(4, 2, 4)]
    [InlineData(6, 3, 4)]
    [InlineData(7, 7, 8)]
    [InlineData(8, 4, 4)]
    [InlineData(10, 5, 4)]
    public void Read_TheBarLengthMostBarsHave_IsTheTimeSignature(int eighths, int numerator, int denominator)
    {
        string bar = "-5".PadRight(1 + eighths * 3, '-');
        var score = Open(Tab(bar, bar, bar));

        Assert.Equal(3, score.MasterBars.Count);
        Assert.All(score.MasterBars, masterBar => Assert.Equal((numerator, denominator), ((int)masterBar.TimeSignatureNumerator, (int)masterBar.TimeSignatureDenominator)));
    }

    [Fact]
    public void Read_TwoNotesInColumnsThatRoundToTheSameEighth_AreTwoNotes()
    {
        var score = Open(Tab(Bar("-5-7")));

        Assert.Equal(["6.5", "6.7"], StringsAndFrets(score, 0));
        Assert.Equal([0.0, (double)Eighth], NoteBeats(score, 0).Select(beat => beat.PlaybackStart));
    }

    [Fact]
    public void Read_TheStringLetters_GiveTheTuning()
    {
        var dropD = Open("e|-0-|\nB|---|\nG|---|\nD|---|\nA|---|\nD|---|\n");
        var flat = Open("e|-0-|\nBb|---|\nG#|---|\nD|---|\nA|---|\nE|---|\n");

        Assert.Equal([64, 59, 55, 50, 45, 38], Tuning(dropD));
        Assert.Equal([64, 58, 56, 50, 45, 40], Tuning(flat));
    }

    [Fact]
    public void Read_WithoutLetters_TheTuningIsTheStandardOneOfTheNumberOfLines()
    {
        var six = Open("|-0-|\n|---|\n|---|\n|---|\n|---|\n|---|\n");
        var four = Open("|-0-|\n|---|\n|---|\n|---|\n");
        var seven = Open("|-0-|\n|---|\n|---|\n|---|\n|---|\n|---|\n|---|\n");

        Assert.Equal([64, 59, 55, 50, 45, 40], Tuning(six));
        Assert.Equal([43, 38, 33, 28], Tuning(four));
        Assert.Equal([64, 59, 55, 50, 45, 40, 35], Tuning(seven));
        Assert.Equal(33, (int)four.Tracks[0].PlaybackInfo.Program);
    }

    [Fact]
    public void Read_SeveralTabs_AreTracksInTheOrderOfTheText()
    {
        string text = "  1\n" + Tab(Bar("-5"), Bar("-5")) + "\n  1\n" + Tab(Bar("-7"));

        var score = Open(text);

        Assert.Equal(["Tab 1", "Tab 2"], score.Tracks.Select(track => track.Name));
        Assert.Equal(2, score.MasterBars.Count);
        Assert.Equal(["6.5"], StringsAndFrets(score, 0, track: 0));
        Assert.Equal(["6.7"], StringsAndFrets(score, 0, track: 1));
        Assert.Empty(StringsAndFrets(score, 1, track: 1));
    }

    [Fact]
    public void Read_ARowThatCarriesOnTheBarNumbersAbove_IsMoreOfTheSameTrack()
    {
        string text = "  1" + new string(' ', 25) + "2\n" + Tab(Bar("-5"), Bar("-6")) + "\n  3" + new string(' ', 25) + "4\n" + Tab(Bar("-7"), Bar("-8"));

        var score = Open(text);

        Assert.Single(score.Tracks);
        Assert.Equal(4, score.MasterBars.Count);
        Assert.Equal(["6.5", "6.6", "6.7", "6.8"], Enumerable.Range(0, 4).SelectMany(bar => StringsAndFrets(score, bar)));
        Assert.Equal(0, Read(text).IgnoredLines);
    }

    [Fact]
    public void Read_OtherLines_AreIgnoredAndCounted_BlankLinesAreNot()
    {
        string text = "My song by nobody\n\nVerse 1\n" + Tab(Bar("-5")) + "\n[Chorus]\nAm   C\n" + Tab(Bar("-7"));

        var result = Read(text);

        Assert.Equal(4, result.IgnoredLines);
        Assert.Single(result.Score!.Tracks);
        Assert.Equal(2, result.Score.MasterBars.Count);
    }

    [Fact]
    public void Read_NoTab_SaysSo_AndOpensNothing()
    {
        foreach (string text in new[] { "", "Just some words.\nNothing else here.", "e|-0-|\nB|-0-|\nG|-0-|\n" })
        {
            var result = Read(text);

            Assert.Null(result.Score);
            Assert.Equal("There is no tab in this file.", result.Message);
        }
    }

    [Fact]
    public void Read_ANoteThatCannotBePlayed_FailsTheSong()
    {
        var result = Read(Tab(Bar("-5"), Bar("-25")));

        Assert.Null(result.Score);
        Assert.Equal("Bar 2, line 1: fret 25 cannot be played (the highest fret is 24). Nothing was opened.", result.Message);
    }

    [Theory]
    [InlineData("-h5", "Line 1 of the text cannot be read as a tab: the \"h\" has no fret number. Nothing was opened.")]
    [InlineData("-5hh", "Line 1 of the text cannot be read as a tab: a note has two marks of one kind (the h). Nothing was opened.")]
    [InlineData("-(5-", "Line 1 of the text cannot be read as a tab: a ghost note (5) is not closed with a ). Nothing was opened.")]
    [InlineData("-123", "Line 1 of the text cannot be read as a tab: the fret number \"123\" has more than 2 digits. Nothing was opened.")]
    [InlineData("-5/", "")]
    public void Read_AMarkWithoutANote_OrTwoOfAKind_IsRefusedWithTheLine(string line, string message)
    {
        var result = Read(Tab(Bar(line)));

        Assert.Equal(message, result.Message);
        Assert.Equal(message.Length == 0, result.Score is not null);
    }

    [Fact]
    public void Read_ABomAndCrLfLineEnds_AreFine()
    {
        string text = "\uFEFF" + Tab(Bar("-5")).Replace("\n", "\r\n");

        var score = Open(text);

        Assert.Equal(["6.5"], StringsAndFrets(score, 0));
        Assert.Equal("Sample", score.Title);
    }

    [Fact]
    public void OpenFile_ATextTab_OpensWithTheRhythmNotice_AndTheSongCheckRuns()
    {
        // The second bar has five eighths of notes in a bar of four eighths: the Song check finds that.
        string text = "Notes\n" + "e|-0--2--3--5-|-0--2--3--5--7|\nB|------------|--------------|\nG|------------|--------------|\nD|------------|--------------|\nA|------------|--------------|\nE|------------|--------------|\n";
        string path = Path.Combine(temp.Path, "riff.txt");
        File.WriteAllText(path, text);

        var opened = EditorSongs.Open(path, "", "");

        Assert.Equal("", opened.Message);
        Assert.Equal("riff", opened.Song!.Score.Title);
        Assert.Equal("Opened as a text tab. Check the rhythm: every note's length comes from the spacing, rounded to the nearest eighth. 1 other line of the text was ignored. The Song check found 1 problem: open Check song… in the Check menu.", opened.Song.Notice);
    }

    [Fact]
    public void OpenFile_ATextWithoutATab_OpensNothing()
    {
        string path = Path.Combine(temp.Path, "words.txt");
        File.WriteAllText(path, "Shopping list\nmilk\n");

        var opened = EditorSongs.Open(path, "", "");

        Assert.Null(opened.Song);
        Assert.Equal("There is no tab in this file.", opened.Message);
    }

    [Fact]
    public void TextTabNotice_NamesOnlyWhatHappened()
    {
        Assert.Equal("Opened as a text tab. Check the rhythm: every note's length comes from the spacing, rounded to the nearest eighth.", EditorSongs.TextTabNotice(0, 0));
        Assert.Contains("3 other lines of the text were ignored.", EditorSongs.TextTabNotice(3, 0));
        Assert.Contains("The Song check found 4 problems:", EditorSongs.TextTabNotice(0, 4));
    }

    /// <summary>One bar on every line, with the letters given from the highest string down.</summary>
    private static List<int> TuningOfLetters(string letters) =>
        Tuning(Open(string.Join("\n", letters.Split(' ').Select(letter => $"{letter}|-0-|")) + "\n"));

    [Theory]
    // Drop A, Drop B flat and every string down to B flat.
    [InlineData("e B G D A A", "64 59 55 50 45 33")]
    [InlineData("e B G D A Bb", "64 59 55 50 45 34")]
    [InlineData("Bb F Db Ab Eb Bb", "58 53 49 44 39 34")]
    // A guitar tuned from E down to A, and the same with a low G.
    [InlineData("A E C G D A", "57 52 48 43 38 33")]
    [InlineData("A E C G D G", "57 52 48 43 38 31")]
    [InlineData("G E A D G C", "67 64 57 50 43 36")]
    // Basses of five strings, a low bass, guitars of seven and eight strings with a high A, and seven strings tuned far down.
    [InlineData("C G D A E", "48 43 38 33 28")]
    [InlineData("Db Ab Eb Bb F", "49 44 39 34 29")]
    [InlineData("Eb Bb F C F", "39 34 29 24 17")]
    [InlineData("A E B G D A E", "69 64 59 55 50 45 40")]
    [InlineData("A E B G D A E B", "69 64 59 55 50 45 40 35")]
    [InlineData("Bb F# Db Ab Eb Bb F", "58 54 49 44 39 34 29")]
    [InlineData("Bb F Db Ab Eb Bb F", "58 53 49 44 39 34 29")]
    // Ukulele, banjo and mandolin come out as before: their last string is not their lowest.
    [InlineData("A E C G", "45 40 36 31")]
    [InlineData("D B G D G", "38 35 31 26 19")]
    [InlineData("E A D G", "40 33 38 31")]
    public void Read_TheStringLetters_PutEveryStringInItsOctave(string letters, string pitches)
    {
        Assert.Equal(pitches, string.Join(" ", TuningOfLetters(letters)));
    }

    [Fact]
    public void Read_ADropATabThatScoreShaperWrote_GivesTheSamePitches()
    {
        var score = TestSongs.FromAlphaTex("\\title \"A\" \\tuning E4 B3 G3 D3 A2 A1 . :4 0.6 3.6 0.5 0.1 |");
        string text = GuitarProWizard.Core.Export.TextTabWriter.Write(score.Tracks[0]).Text;

        var read = Open(text);

        Assert.Equal(Tuning(score), Tuning(read));
        Assert.Equal(StringsAndFrets(score, 0), StringsAndFrets(read, 0));
    }
}
