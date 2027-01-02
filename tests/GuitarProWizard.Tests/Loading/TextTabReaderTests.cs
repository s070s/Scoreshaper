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
    public void Read_AVeryLongNumberAboveATab_IsAnOrdinaryLine()
    {
        var score = Open("12345678901\n" + Tab(Bar("-3")));

        Assert.Equal(["6.3"], StringsAndFrets(score, 0));
    }

    [Fact]
    public async Task Read_AVeryLongRunOfSpaces_IsJudgedAtOnce()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(new string(' ', 1_000_000) + "x");

        var reading = Task.Run(() => TextTabReader.Read(bytes, "Sample"));

        Assert.Same(reading, await Task.WhenAny(reading, Task.Delay(TimeSpan.FromSeconds(10))));
        Assert.Equal(TextTabReader.NoTab, (await reading).Message);
    }

    [Fact]
    public void Read_AnIndentedTab_GivesTheSameNotes()
    {
        string indented = string.Join("\n", Tab(Bar("-3--5")).Split('\n').Select(line => line.Length == 0 ? line : "    " + line));

        Assert.Equal(StringsAndFrets(Open(Tab(Bar("-3--5"))), 0), StringsAndFrets(Open(indented), 0));
    }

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
        foreach (string text in new[] { "", "Just some words.\nNothing else here.", "|-0-|\n|-0-|\n|-0-|\n" })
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
    [InlineData("-5//", "Line 1 of the text cannot be read as a tab: a note has two marks of one kind (the /). Nothing was opened.")]
    public void Read_AMarkWithoutANote_OrTwoOfAKind_IsRefusedWithTheLine(string line, string message)
    {
        var result = Read(Tab(Bar(line)));

        Assert.Equal(message, result.Message);
        Assert.Equal(message.Length == 0, result.Score is not null);
    }

    [Fact]
    public void Read_ARowOfWaves_IsOneVibrato_AndTheNextNoteKeepsItsColumn()
    {
        var score = Open(Tab(Bar("-7~~~~-5")));

        var beats = NoteBeats(score, 0);
        Assert.Equal(["7", "5"], beats.Select(beat => beat.Notes[0].Fret.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        Assert.NotEqual(VibratoType.None, beats[0].Notes[0].Vibrato);
        // The 5 stands in column 7, two eighths behind the 7.
        Assert.Equal(2 * Eighth, (int)beats[1].PlaybackStart);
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
        // The second bar has nine notes in a bar of four eighths, more than sixteenths hold too: the Song check finds that.
        string text = "Notes\n" + "e|-0--2--3--5-|-0-2-3-5-7-0-2-3-5-|\nB|------------|-------------------|\nG|------------|-------------------|\nD|------------|-------------------|\nA|------------|-------------------|\nE|------------|-------------------|\n";
        string path = Path.Combine(temp.Path, "riff.txt");
        File.WriteAllText(path, text);

        var opened = EditorSongs.Open(path, "", "");

        Assert.Equal("", opened.Message);
        Assert.Equal("riff", opened.Song!.Score.Title);
        Assert.Equal("Opened as a text tab. Check the rhythm: every note's length comes from the spacing, rounded to the nearest eighth; a bar with more notes than eighths is read in sixteenths. 1 other line of the text was ignored. The Song check found 1 problem: open Check song… in the Check menu.", opened.Song.Notice);
    }

    [Fact]
    public void OpenFile_ATextWithoutATab_OpensNothing()
    {
        string path = Path.Combine(temp.Path, "words.txt");
        File.WriteAllText(path, "Shopping list\nmilk\n");

        var opened = EditorSongs.Open(path, "", "");

        Assert.Null(opened.Song);
        Assert.Equal("words.txt: There is no tab in this file.", opened.Message);
    }

    [Fact]
    public void TextTabNotice_NamesOnlyWhatHappened()
    {
        Assert.Equal("Opened as a text tab. Check the rhythm: every note's length comes from the spacing, rounded to the nearest eighth; a bar with more notes than eighths is read in sixteenths.", EditorSongs.TextTabNotice(0, 0));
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
    // Ukulele, banjo and mandolin are known by their letters and take their own tuning.
    [InlineData("A E C G", "69 64 60 67")]
    [InlineData("D B G D G", "62 59 55 50 67")]
    [InlineData("D B G D g", "62 59 55 50 67")]
    [InlineData("E A D G", "76 69 62 55")]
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

    /// <summary>Each beat with notes of the first track: bar, start and length in ticks.</summary>
    private static List<string> Times(Score score) =>
    [
        .. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats.Where(beat => !beat.IsRest)
            .Select(beat => $"{bar.Index}@{beat.PlaybackStart}+{beat.PlaybackDuration}")),
    ];

    private static List<string> Signatures(Score score) => [.. score.MasterBars.Select(bar => $"{(int)bar.TimeSignatureNumerator}/{(int)bar.TimeSignatureDenominator}")];

    [Theory]
    [InlineData(":16 0.1 1.1 2.1 3.1 0.1 1.1 2.1 3.1 0.1 1.1 2.1 3.1 0.1 1.1 2.1 3.1 | :4 0.1 1.1 2.1 3.1 |")]
    [InlineData(":16 0.1 1.1 2.1 3.1 0.1 1.1 2.1 3.1 0.1 1.1 2.1 3.1 0.1 1.1 2.1 3.1 | 0.1 1.1 2.1 3.1 0.1 1.1 2.1 3.1 0.1 1.1 2.1 3.1 0.1 1.1 2.1 3.1 |")]
    public void Read_BarsOfSixteenths_ComeBackWithTheSameStarts_InFourFour(string bars)
    {
        var score = TestSongs.FromAlphaTex("\\title \"S\" . " + bars);

        var read = Open(GuitarProWizard.Core.Export.TextTabWriter.Write(score.Tracks[0]).Text);

        Assert.Equal(Times(score), Times(read));
        Assert.Equal(["4/4", "4/4"], Signatures(read));
    }

    [Theory]
    [InlineData("-0-0-0-0-0-0-0-0-")]
    [InlineData("0-0-0-0-0-0-0-0--")]
    public void Read_EightNotesTwoColumnsApart_AreEightEighthsInFourFour(string bar)
    {
        var read = Open(Tab(bar));

        Assert.Equal(Enumerable.Range(0, 8).Select(index => $"0@{index * Eighth}+{Eighth}"), Times(read));
        Assert.Equal(["4/4"], Signatures(read));
    }

    [Theory]
    // A bass of six strings, with a low A, and half a tone and a whole tone down.
    [InlineData("C G D A E B", "48 43 38 33 28 23")]
    [InlineData("C G D A E A", "48 43 38 33 28 21")]
    [InlineData("B F# C# G# D# A#", "47 42 37 32 27 22")]
    [InlineData("Bb F C G D A", "46 41 36 31 26 21")]
    public void Read_SixLettersOfABass_AreABassOfSixStrings(string letters, string pitches)
    {
        var score = Open(string.Join("\n", letters.Split(' ').Select(letter => $"{letter}|-0-|")) + "\n");

        Assert.Equal(33, (int)score.Tracks[0].PlaybackInfo.Program);
        Assert.Equal(pitches, string.Join(" ", Tuning(score)));
    }

    [Theory]
    [InlineData("A E C G D G", "57 52 48 43 38 31")]
    [InlineData("A E C G D A", "57 52 48 43 38 33")]
    [InlineData("E B G D A E", "64 59 55 50 45 40")]
    [InlineData("D A F C G D", "62 57 53 48 43 38")]
    [InlineData("E B G D A D", "64 59 55 50 45 38")]
    [InlineData("F C G D A E", "65 60 55 50 45 40")]
    [InlineData("E B F# C# G# D#", "64 59 54 49 44 39")]
    [InlineData("G E A D G C", "67 64 57 50 43 36")]
    public void Read_SixLettersOfAGuitar_StayAGuitar(string letters, string pitches)
    {
        var score = Open(string.Join("\n", letters.Split(' ').Select(letter => $"{letter}|-0-|")) + "\n");

        Assert.Equal(25, (int)score.Tracks[0].PlaybackInfo.Program);
        Assert.Equal(pitches, string.Join(" ", Tuning(score)));
    }

    [Theory]
    [InlineData("B3 G3 D3 A2 E2")]
    [InlineData("A#3 F#3 C#3 G#2 D#2")]
    [InlineData("B3 G3 D3 A2 D2")]
    [InlineData("E3 C3 G2 D2 A1")]
    [InlineData("E4 B3 G3 D3 A2")]
    public void Read_AGuitarOfFiveStringsThatScoreShaperWrote_IsAGuitarAgain(string tuning)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"F\" . \\track \"F\" \\instrument 25 \\tuning {tuning} :4 0.5 0.4 0.3 0.2 | 2.1 3.4 5.2 r |");

        var read = Open(GuitarProWizard.Core.Export.TextTabWriter.Write(score.Tracks[0]).Text);

        Assert.Equal(25, (int)read.Tracks[0].PlaybackInfo.Program);
        Assert.Equal(Tuning(score), Tuning(read));
        Assert.Equal(Pitches(score), Pitches(read));
    }

    [Theory]
    [InlineData("G D A E A", "43 38 33 28 21")]
    [InlineData("C G D A E", "48 43 38 33 28")]
    [InlineData("E C G C", "40 36 31 24")]
    public void Read_TheLettersOfAnotherBass_StayABass(string letters, string pitches)
    {
        var score = Open(string.Join("\n", letters.Split(' ').Select(letter => $"{letter}|-0-|")) + "\n");

        Assert.Equal(33, (int)score.Tracks[0].PlaybackInfo.Program);
        Assert.Equal(pitches, string.Join(" ", Tuning(score)));
    }

    private static List<int> Pitches(Score score) =>
        [.. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue)];

    [Theory]
    [InlineData(24, "A4 E4 C4 G4")]
    [InlineData(105, "D4 B3 G3 D3 G4")]
    [InlineData(25, "E5 A4 D4 G3")]
    public void Read_AUkuleleBanjoOrMandolinThatScoreShaperWrote_IsThatInstrumentAgain(int program, string tuning)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"I\" . \\track \"I\" \\instrument {program} \\tuning {tuning} :4 0.4 0.3 0.2 0.1 | 2.1 3.4 5.2 r |");
        string text = GuitarProWizard.Core.Export.TextTabWriter.Write(score.Tracks[0]).Text;

        var read = Open(text);

        Assert.Equal(program, (int)read.Tracks[0].PlaybackInfo.Program);
        Assert.Equal(Tuning(score), Tuning(read));
        Assert.Equal(Pitches(score), Pitches(read));
    }

    [Theory]
    [InlineData("G D A E", "43 38 33 28")]
    [InlineData("G D A D", "43 38 33 26")]
    [InlineData("A D G C", "45 38 31 24")]
    [InlineData("G D A E B", "43 38 33 28 23")]
    public void Read_TheLettersOfABass_StayABass(string letters, string pitches)
    {
        var score = Open(string.Join("\n", letters.Split(' ').Select(letter => $"{letter}|-0-|")) + "\n");

        Assert.Equal(33, (int)score.Tracks[0].PlaybackInfo.Program);
        Assert.Equal(pitches, string.Join(" ", Tuning(score)));
    }

    [Theory]
    [InlineData("-8\\", "-14", "", SlideOutType.OutDown)]
    [InlineData("-5/", "", "-7", SlideOutType.OutUp)]
    [InlineData("-5/", "----7", "", SlideOutType.OutUp)]
    [InlineData("-7/-5", "", "", SlideOutType.OutUp)]
    [InlineData("-5/-7", "", "", SlideOutType.Shift)]
    [InlineData("-5/-5", "", "", SlideOutType.Shift)]
    [InlineData("-7\\-5", "", "", SlideOutType.Shift)]
    [InlineData("-7/-x", "", "", SlideOutType.Shift)]
    [InlineData("---------------------5/", "-7", "", SlideOutType.Shift)]
    [InlineData("---------------------7\\", "-5", "", SlideOutType.Shift)]
    public void Read_ASlide_GoesOnlyToTheVeryNextNoteInItsDirection(string first, string second, string third, SlideOutType expected)
    {
        var score = Open(Tab(Bar(first), Bar(second), Bar(third)));

        Assert.Equal(expected, NoteBeats(score, 0)[0].Notes[0].SlideOutType);
    }

    [Fact]
    public void Read_ASlideWithANoteOfAnotherStringBeforeTheTarget_SlidesOut()
    {
        string empty = "-----------------";
        var score = Open($"e|-7\\---------5----|\nB|-------3---------|\nG|{empty}|\nD|{empty}|\nA|{empty}|\nE|{empty}|\n");

        Assert.Equal(SlideOutType.OutDown, NoteBeats(score, 0)[0].Notes[0].SlideOutType);
    }

    [Theory]
    [InlineData("-7b8--5", "0 2")]
    [InlineData("-7b9--5", "0 4")]
    [InlineData("-7b(9)-5", "0 4")]
    [InlineData("-7b10-5", "0 6")]
    // alphaTab keeps a bend with release, "b (0 4 0)", as four points.
    [InlineData("-7b9r7--5", "0 4 4 0")]
    [InlineData("-7b9r---5", "0 4 4 0")]
    public void Read_ABendWithTheFretItGoesTo_IsOneNote_AndTheNextKeepsItsColumn(string content, string points)
    {
        var score = Open(Tab(Bar(content)));

        var beats = NoteBeats(score, 0);
        Assert.Equal(["6.7", "6.5"], StringsAndFrets(score, 0));
        Assert.Equal(points, string.Join(" ", beats[0].Notes[0].BendPoints!.Select(point => (int)point.Value)));
        Assert.Equal(2 * Eighth, beats[1].PlaybackStart);
    }

    [Fact]
    public void Read_ABendTargetBeforeMoreNotes_AddsNoNote()
    {
        var score = Open(Tab(Bar("-7b9--7--5")));

        Assert.Equal(["6.7", "6.7", "6.5"], StringsAndFrets(score, 0));
    }

    [Theory]
    [InlineData("-7b5")]
    [InlineData("-7b14")]
    [InlineData("-7b(9-")]
    public void Read_ABendThatCannotBe_IsRefusedWithTheLine(string content)
    {
        var result = Read(Tab(Bar(content)));

        Assert.Null(result.Score);
        Assert.StartsWith("Line 1 of the text cannot be read as a tab:", result.Message);
    }

    [Fact]
    public void Read_ABendWithoutANumber_KeepsTheNoteBehindADash()
    {
        var score = Open(Tab(Bar("-7b-9")));

        Assert.Equal(["6.7", "6.9"], StringsAndFrets(score, 0));
        Assert.Equal(4, NoteBeats(score, 0)[0].Notes[0].BendPoints!.Max(point => point.Value));
    }

    [Fact]
    public void Read_ANineUnderTheZeroOfATen_IsOneChord()
    {
        string empty = "----------------";
        var score = Open($"e|{empty}|\nB|{empty}|\nG|--9-----------9-|\nD|--9-----------9-|\nA|-10----------10-|\nE|{empty}|\n");

        Assert.Equal(["2.10+3.9+4.9", "2.10+3.9+4.9"], StringsAndFrets(score, 0));
    }

    [Theory]
    [InlineData("-10h12---", "--8h10---", "5.8+6.10 5.10+6.12")]
    [InlineData("-(5)-----", "--5------", "5.5+6.5")]
    [InlineData("-5-------", "---7-----", "6.5 5.7")]
    public void Read_NumbersThatStandUnderEachOther_AreAChord(string top, string second, string chords)
    {
        string empty = "---------";
        var score = Open($"e|{top}|\nB|{second}|\nG|{empty}|\nD|{empty}|\nA|{empty}|\nE|{empty}|\n");

        Assert.Equal(chords, string.Join(" ", StringsAndFrets(score, 0)));
    }
    [Theory]
    [InlineData("utf-8", false)]
    [InlineData("utf-8", true)]
    [InlineData("utf-16", true)]
    [InlineData("utf-16BE", true)]
    public void Read_ATabWithAMarkOfItsEncoding_GivesTheSameNotes(string encodingName, bool hasMark)
    {
        var encoding = Encoding.GetEncoding(encodingName);
        byte[] text = encoding.GetBytes(Tab(Bar("-0--2--3--5")));
        byte[] bytes = hasMark ? [.. encoding.GetPreamble(), .. text] : text;

        var result = TextTabReader.Read(bytes, "Sample");

        Assert.Equal("", result.Message);
        Assert.Equal(["6.0", "6.2", "6.3", "6.5"], StringsAndFrets(result.Score!, 0));
    }

    [Fact]
    public void Read_FourLines_GivesTheBassClefInEveryBar()
    {
        var score = Open("G|-0--2--3--5-|-5--3--2--0-|\nD|------------|------------|\nA|------------|------------|\nE|------------|------------|\n");

        Assert.All(score.Tracks[0].Staves[0].Bars, bar => Assert.Equal(Clef.F4, bar.Clef));
    }
}
