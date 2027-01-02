using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Export;

/// <summary>The text tab writer: the exact text of a small song and of every mark, bar numbers, chord names, rows of 80 characters, empty space, and the Export as text tab files.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class TextTabWriterTests : IDisposable
{
    // 25 characters: a leading dash and 24 columns, three for each eighth of a 4/4 bar.
    private const string Dashes = "-------------------------";

    private readonly TempFolder temp = new("texttab");

    public void Dispose() => temp.Dispose();

    private static Score Song(string bars) => TestSongs.FromAlphaTex("\\title \"T\" . " + bars);

    private static string Lines(params string[] lines) => string.Join("\r\n", lines) + "\r\n";

    private static string TabOf(Score score) => TextTabWriter.Write(score.Tracks[0]).Text;

    [Fact]
    public void Write_ASmallSong_IsExactlyTheseRows()
    {
        var score = Song(":4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |");

        string expected = Lines(
            "  1" + new string(' ', 25) + "2",
            $"e|{Dashes}|{Dashes}|",
            $"B|{Dashes}|{Dashes}|",
            $"G|{Dashes}|{Dashes}|",
            $"D|{Dashes}|{Dashes}|",
            $"A|{Dashes}|{Dashes}|",
            "E|-0-----2-----3-----0-----|-5-----5-----5-----5-----|",
            "");

        Assert.Equal(expected, TabOf(score));
    }

    [Fact]
    public void Write_AChord_StandsInOneColumnOnItsStrings_AndTwoDigitFretsKeepTheirDigits()
    {
        var score = Song(":4 (3.1 2.2 0.3 0.4) 12.1 r r |");

        string text = TabOf(score);

        Assert.Contains("e|-3-----12", text);
        Assert.Contains("B|-2----------", text);
        Assert.Contains("G|-0----------", text);
        Assert.Contains("D|-0----------", text);
    }

    [Fact]
    public void Write_EveryMark_IsWrittenAfterItsFret()
    {
        // h and p (the destination decides), b and r, ~, x; one note per eighth, so two characters of mark never touch the next note.
        var score = Song(":8 5.6{h} 7.6 7.6{h} 5.6 7.6{b (0 4)} 7.6{b (0 4 0)} 5.6{v} x.6 |");

        string text = TabOf(score);

        Assert.Contains("E|-5h-7--7p-5--7b-7r-5~-x--|", text);
    }

    [Fact]
    public void Write_SlidesAndGhostNotes_AreWrittenWithTheirSigns()
    {
        // A slide into a note starts with / or \, a slide to the next note or out of the song ends with it; (5) is a ghost note.
        var score = Song(":8 3.6{sib} 5.6{ss} 7.6{sod} r 5.6{g} r 7.6{sou} r |");

        string text = TabOf(score);

        Assert.Contains("E|-/3-5/-7\\----(5)---7/----|", text);
    }

    [Fact]
    public void Write_AShiftSlideDown_EndsWithABackslash()
    {
        var score = Song(":8 7.6{ss} 5.6 r r r r r r |");

        Assert.Contains("E|-7\\-5-", TabOf(score));
    }

    [Fact]
    public void Write_NotesLongerThanAnEighth_StandWhereTheyStart_AndATiedNoteHasNoTextOfItsOwn()
    {
        var score = Song(":2 5.6 :4 7.6 -.6 | :1 -.6 |");

        string text = TabOf(score);

        Assert.Contains($"E|-5-----------7-----------|{Dashes}|", text);
    }

    [Fact]
    public void Write_EmptySpace_IsBlank_NotDashes()
    {
        var score = Song(":4 5.6 r 7.6 r |");
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].IsEmpty = true;

        string text = TabOf(score);

        Assert.Contains($"E|-5-----      7-----------|", text);
        Assert.Contains($"e|-------      ------------|", text);
    }

    /// <summary>True when a string line of the tab has a blank.</summary>
    private static bool HasHole(string tab) => tab.Split("\r\n").Any(line => line.Contains('|') && line[2..].Contains(' '));

    /// <summary>A voice nobody plays in, as alphaTab reads it from a Guitar Pro 7 file: one empty quarter at the bar's start.</summary>
    private static void AddUnusedVoice(Bar bar)
    {
        var voice = new Voice();
        bar.AddVoice(voice);
        voice.AddBeat(new Beat { IsEmpty = true, Duration = Duration.Quarter });
    }

    [Fact]
    public void Write_ASongThroughAGuitarProFile_HasNoHoleForItsUnusedVoices()
    {
        var score = Song(":4 0.6 2.6 3.6 0.6 | r r r r |");
        string oneVoice = TabOf(score);
        // Every bar of a staff has the same number of voices.
        foreach (var bar in score.Tracks[0].Staves[0].Bars)
        {
            AddUnusedVoice(bar);
            AddUnusedVoice(bar);
            AddUnusedVoice(bar);
        }

        score.Finish(new AlphaTab.Settings());

        var reopened = ScoreReader.Load(GuitarProWriter.ToBytes(score));

        Assert.Equal(4, reopened.Tracks[0].Staves[0].Bars[0].Voices.Count);
        Assert.Equal(oneVoice, TabOf(score));
        Assert.Equal(oneVoice, TabOf(reopened));
    }

    [Fact]
    public void Write_ABarWhoseVoicesAreAllUnused_HasOnlyDashes()
    {
        var score = Song(":4 5.6 r r r | r |");
        var second = score.Tracks[0].Staves[0].Bars[1];
        second.Voices.RemoveAt(0);
        AddUnusedVoice(second);
        score.Finish(new AlphaTab.Settings());

        Assert.False(HasHole(TabOf(score)));
    }

    [Fact]
    public void Write_EmptySpaceUnderTheNotesOfAnotherVoice_KeepsItsDashes()
    {
        var score = Song("\\voice :4 5.6 r 7.6 r | \\voice :4 r 3.5 r r |");
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].IsEmpty = true;

        string tab = TabOf(score);

        Assert.False(HasHole(tab));
        Assert.Contains("A|-------3---", tab);
    }

    [Fact]
    public void Write_ChordNamesStandAboveTheirBeats_AndTheBarNumbersBelowThem()
    {
        var score = Song("\\chord \"Am\" 0 1 2 2 0 0 \\chord \"G7\" 3 2 0 0 0 1 :4 0.6{ch \"Am\"} 2.6 3.6{ch \"G7\"} 0.6 |");

        string text = TabOf(score);

        string[] lines = text.Split("\r\n");
        Assert.Equal("   Am          G7", lines[0].TrimEnd());
        Assert.Equal("  1", lines[1]);
    }

    // The column a text starts at in the first line that holds it.
    private static int ColumnOf(string tab, string text) =>
        tab.Split("\r\n").First(line => line.Contains(text, StringComparison.Ordinal)).IndexOf(text, StringComparison.Ordinal);

    [Fact]
    public void Write_ChordNamesInACrowdedBar_StandOverTheirNotes()
    {
        var score = Song("\\chord \"Am\" 0 1 2 2 0 0 \\chord \"G7\" 3 2 0 0 0 1 "
            + ":16 0.6{ch \"Am\"} 0.6 0.6 0.6 0.6 0.6 0.6 0.6 5.6{ch \"G7\"} 0.6 0.6 0.6 0.6 0.6 0.6 0.6 |");

        string text = TabOf(score);

        Assert.Equal(ColumnOf(text, "5"), ColumnOf(text, "G7"));
        Assert.Equal(3, ColumnOf(text, "Am"));
    }

    [Fact]
    public void Write_AChordNameOnARestBehindCrowdedNotes_StandsBehindTheLastOfThem()
    {
        var score = Song("\\chord \"G7\" 3 2 0 0 0 1 :16 0.6 0.6 0.6 0.6 0.6 0.6 0.6 5.6 :2 r{ch \"G7\"} |");

        string text = TabOf(score);

        Assert.Equal(ColumnOf(text, "5") + 2, ColumnOf(text, "G7"));
    }

    [Fact]
    public void Write_AChordNameOnARestOnBeatOne_DoesNotGoOnToTheNextNote()
    {
        var score = Song("\\chord \"Am\" 0 1 2 2 0 0 :4 r{ch \"Am\"} r 5.6 r |");

        Assert.Equal(3, ColumnOf(TabOf(score), "Am"));
    }

    [Fact]
    public void Write_AChordNameOnANoteTiedFromTheBarBefore_StaysAtItsBeat()
    {
        var score = Song("\\chord \"Am\" 0 1 2 2 0 0 :4 5.6 r r 3.6 | -.6{ch \"Am\"} r 7.6 r |");

        // The second bar starts after the string letter, the first bar (25 characters) and two bar lines.
        Assert.Equal(29, ColumnOf(TabOf(score), "Am"));
    }

    [Fact]
    public void Write_ABarWithOnlyARestAndAChordName_HasTheNameAtItsStart()
    {
        var score = Song("\\chord \"Am\" 0 1 2 2 0 0 :1 r{ch \"Am\"} |");

        Assert.Equal(3, ColumnOf(TabOf(score), "Am"));
    }

    [Fact]
    public void Write_ChordNamesCloseTogether_NeverRunIntoEachOther()
    {
        var score = Song("\\chord \"Am\" 0 1 2 2 0 0 \\chord \"G7\" 3 2 0 0 0 1 :16 0.6{ch \"Am\"} 0.6{ch \"G7\"} r r :4 r r r |");

        Assert.StartsWith("   Am G7", TabOf(score), StringComparison.Ordinal);
    }

    [Fact]
    public void Write_AChordNameThatReachesIntoTheNextBar_IsNotCut()
    {
        var score = Song("\\chord \"Bsus4\" 0 1 2 2 0 0 \\chord \"B5\" 3 2 0 0 0 1 :8 0.6 0.6 0.6 0.6 0.6 0.6 0.6 0.6{ch \"Bsus4\"} | 0.6{ch \"B5\"} r r r r r r r |");

        Assert.Contains("Bsus4 B5", TabOf(score), StringComparison.Ordinal);
    }

    [Theory]
    // The name starts at column 73 of the row: seven letters end at 80, nine would end at 82.
    [InlineData("Cmaj7su", 80)]
    [InlineData("Cmaj7sus4", 54)]
    public void Write_ARowWhoseLastNameWouldPass80_HasOneBarLess(string name, int rowLength)
    {
        var score = Song($"\\chord \"{name}\" 0 1 2 2 0 0 :4 5.6 5.6 5.6 5.6 | 5.6 5.6 5.6 5.6 | 5.6 5.6 5.6 5.6{{ch \"{name}\"}} |");

        string[] lines = TabOf(score).Split("\r\n");

        Assert.Equal(rowLength, lines.First(line => line.StartsWith('e')).Length);
        Assert.All(lines, line => Assert.True(line.Length <= TextTabWriter.RowWidth, line));
    }

    [Theory]
    [InlineData(1, "1 note lies below the open string and cannot be shown in a text tab (first in bar 1).")]
    [InlineData(2, "2 notes lie below the open string and cannot be shown in a text tab (first in bar 1).")]
    public void Write_AFretBelowTheOpenString_IsLeftOutAndCounted(int count, string notice)
    {
        var score = Song(":4 (3.6 5.5 5.4) r r r |");
        var notes = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes;
        foreach (var note in notes.Where(note => note.Fret == 5).Take(count))
        {
            note.Fret = -15;
        }

        var result = TextTabWriter.Write(score.Tracks[0]);

        Assert.DoesNotContain("15", result.Text, StringComparison.Ordinal);
        Assert.Contains("-3-", result.Text, StringComparison.Ordinal);
        Assert.Equal([notice], result.Notices);
    }

    [Fact]
    public void Write_ADeadNoteBelowTheOpenString_IsStillAnX()
    {
        var score = Song(":4 3.6 r r r |");
        var note = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        note.IsDead = true;
        note.Fret = -1;

        var result = TextTabWriter.Write(score.Tracks[0]);

        Assert.Contains("-x-", result.Text, StringComparison.Ordinal);
        Assert.Empty(result.Notices);
    }

    [Fact]
    public void Write_RowsAreAtMost80Characters_BarsAreNotSplit_AndTheBarNumbersCarryOn()
    {
        var score = Song(string.Concat(Enumerable.Repeat(":4 5.6 5.6 5.6 5.6 | ", 5)));

        string[] lines = TabOf(score).Split("\r\n");

        // Three bars of 26 characters and the two characters at the start of a row are 80; the next two bars start the next row.
        Assert.StartsWith("  1", lines[0]);
        Assert.Equal(80, lines[1].Length);
        Assert.Equal(80, lines[6].Length);
        Assert.StartsWith("  4", lines[8]);
        Assert.Equal(2 + 26 * 2, lines[9].Length);
        Assert.All(lines, line => Assert.True(line.Length <= TextTabWriter.RowWidth));
    }

    [Fact]
    public void Write_AFrettedTrackOfFourStrings_HasFourLines_AndTheStringLettersOfItsTuning()
    {
        var score = TestSongs.FromAlphaTex("\\title \"B\" . \\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4 3.4 2.3 0.3 |");

        string[] lines = TabOf(score).Split("\r\n");

        Assert.Equal(["G|", "D|", "A|", "E|"], lines.Skip(1).Take(4).Select(line => line[..2]));
        Assert.Equal("A|-------------2-----0-----|", lines[3]);
        Assert.Equal("E|-0-----3-----------------|", lines[4]);
    }

    [Fact]
    public void Write_ADrumTrack_OrATrackWithoutStrings_Throws()
    {
        var score = TestSongs.FromAlphaTex("\\title \"D\" . \\track \"Drums\" \\instrument percussion :4 36 38 42 38 |");

        Assert.Null(TextTabWriter.StringedStaff(score.Tracks[0]));
        Assert.Throws<ArgumentException>(() => TextTabWriter.Write(score.Tracks[0]));
    }

    [Fact]
    public void ToBytes_IsUtf8WithoutAByteOrderMark_AndTheTextHasCrLfLineEnds()
    {
        string text = TabOf(Song(":4 5.6 5.6 5.6 5.6 |"));

        byte[] bytes = TextTabWriter.ToBytes(text);

        Assert.Equal((byte)' ', bytes[0]);
        Assert.Equal(text.Count(letter => letter == '\n'), text.Count(letter => letter == '\r'));
        Assert.DoesNotContain("\n", text.Replace("\r\n", ""));
    }

    [Fact]
    public void SaveTo_WritesTheFile_AndTheDemoRefusesBeforeAnyFileIsMade()
    {
        var score = Song(":4 5.6 5.6 5.6 5.6 |");
        string path = Path.Combine(temp.Path, "T - Track.txt");

        var refused = EditorTextTab.SaveTo(score, 0, path, isDemo: true);
        var saved = EditorTextTab.SaveTo(score, 0, path, isDemo: false);

        Assert.Equal(EditorTextTab.DemoLine, refused.Problem);
        Assert.Equal("", saved.Problem);
        Assert.Equal([path], saved.Files);
        Assert.Equal(TabOf(score), File.ReadAllText(path));
        Assert.Equal("Exported T - Track.txt.", EditorExport.DoneLine(saved.Files));
    }

    [Fact]
    public void SaveTo_WarnsOfWhatTheTextDoesNotHold()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\ro :8 5.6{tu 3} 5.6{tu 3} 5.6{tu 3} 7.6{gr} :4 8.6{lyrics \"la\"} r r | \\rc 2 :1 5.6 |");

        var result = EditorTextTab.SaveTo(score, 0, Path.Combine(temp.Path, "W.txt"), isDemo: false);

        Assert.Equal(
            "The text tab does not hold: tuplets (1), repeats and jumps (2), lyrics (1). Grace notes stand in the text like ordinary notes.",
            result.Warning);
    }

    [Fact]
    public void SaveTo_ADrumTrack_SaysItHasNoStrings_AndWritesNothing()
    {
        var score = TestSongs.FromAlphaTex("\\title \"D\" . \\track \"Drums\" \\instrument percussion :4 36 38 42 38 |");
        string path = Path.Combine(temp.Path, "D.txt");

        var result = EditorTextTab.SaveTo(score, 0, path, isDemo: false);

        Assert.Equal(EditorTextTab.NoStringsLine, result.Problem);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void SaveTo_AFolderThatIsNotThere_GivesASentence_AndLeavesNoFile()
    {
        var score = Song(":4 5.6 5.6 5.6 5.6 |");
        string path = Path.Combine(temp.Path, "nowhere", "T.txt");

        var result = EditorTextTab.SaveTo(score, 0, path, isDemo: false);

        Assert.NotEqual("", result.Problem);
        Assert.Empty(result.Files);
    }

    [Fact]
    public void Make_TheNameTheDialogStartsWith_IsSongAndTrack()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"Lead\" :4 5.6 5.6 5.6 5.6 |");

        Assert.Equal("My song - Lead.txt", EditorTextTab.SuggestedName("My song", score.Tracks[0]));
        Assert.Equal(("", TabOf(score), ""), EditorTextTab.Make(score, 0, isDemo: false));
        Assert.Equal(EditorTextTab.NoStringsLine, EditorTextTab.Make(score, 3, isDemo: false).Problem);
    }

    [Fact]
    public void TracksOfOneName_SuggestTwoFileNames()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"Lead\" :1 5.6 | \\track \"Bass\" :1 5.6 | \\track \"Lead\" :1 5.6 | \\track \"X\" :1 5.6 |");
        score.Tracks[3].Name = "";

        Assert.Equal(
            ["My song - Lead (track 1).txt", "My song - Bass.txt", "My song - Lead (track 3).txt", "My song - Track 4.txt"],
            score.Tracks.Select(track => EditorTextTab.SuggestedName("My song", track)));
    }

    [Theory]
    [InlineData(":4 11.6 -.6{ss} 9.6 r |", "-11\\---------9-")]
    [InlineData(":4 11.6{ss} -.6 9.6 r |", "-11\\---------9-")]
    [InlineData(":4 5.6 -.6{h} 7.6 r |", "-5h----------7-")]
    [InlineData(":4 5.6{h} -.6 3.6 r |", "-5p----------3-")]
    [InlineData(":4 5.6 -.6{sod} r r |", "-5\\-")]
    [InlineData(":4 7.6{b (0 4)} -.6{b (4 0)} r r |", "-7r-")]
    [InlineData(":4 7.6 -.6{b (0 4)} r r |", "-7b-")]
    [InlineData(":4 5.6 -.6{v} r r |", "-5~-")]
    [InlineData(":4 r r r 11.6 | -.6{ss} 9.6 r r |", "-11\\-")]
    [InlineData(":4 5.6 -.6 7.6 r |", "-5-----------7-")]
    public void Write_TheMarksOfAHeldNote_StandWhereItStarts(string bars, string expected)
    {
        Assert.Contains(expected, TabOf(Song(bars)));
    }

    private static string WarningOf(Score score) => EditorTextTab.Make(score, 0, isDemo: false).Warning;

    private const string FourBars = ":4 0.6 r r r | 1.6 r r r | 2.6 r r r | 3.6 r r r |";

    private static int BarsReadFrom(string text) =>
        TextTabReader.Read(TextTabWriter.ToBytes(text), "R").Score!.MasterBars.Count;

    [Fact]
    public void WriteAll_APartOfASong_CountsWithTheSongsBarNumbers()
    {
        var score = Song(":4 0.6 r r r | 1.6 r r r |");

        string text = TextTabWriter.WriteAll(score, [17, 18]).Text;

        Assert.Contains("\n  17" + new string(' ', 24) + "18\r\n", text);
        Assert.DoesNotContain("Bars of the song", text);
        Assert.Equal(2, BarsReadFrom(text));
    }

    [Fact]
    public void WriteAll_ASongFromBarOne_GivesTheSameText()
    {
        var score = Song(FourBars);

        Assert.Equal(TextTabWriter.WriteAll(score).Text, TextTabWriter.WriteAll(score, [1, 2, 3, 4]).Text);
    }

    [Fact]
    public void WriteAll_AWrittenOutRepeat_CountsOnAndNamesTheBarsAtTheTop()
    {
        var score = Song(FourBars + " 4.6 r r r |");

        string text = TextTabWriter.WriteAll(score, [1, 2, 1, 2, 3]).Text;

        Assert.StartsWith("Bars of the song: 1-2, 1-3\r\n\r\n", text);
        Assert.Contains("\n  1" + new string(' ', 25) + "2", text);
        Assert.Equal(5, BarsReadFrom(text));
    }

    [Fact]
    public void WriteAll_APartWrittenAtTwoSpeeds_NamesItsBarsTwice()
    {
        var score = Song(FourBars);

        string text = TextTabWriter.WriteAll(score, [17, 18]).Text;

        Assert.StartsWith("Bars of the song: 17-18, 17-18\r\n", text);
        Assert.Equal(4, BarsReadFrom(text));
    }

    [Fact]
    public void WriteAll_ALongListOfBars_IsBrokenAtACommaToRowsOfEightyCharacters()
    {
        var score = Song(":4 " + string.Join(" | ", Enumerable.Repeat("0.6 r r r", 30)) + " |");

        string text = TextTabWriter.WriteAll(score, [.. Enumerable.Range(0, 30).Select(index => 1 + (index * 2))]).Text;

        var lines = text.Split("\r\n");
        Assert.All(lines, line => Assert.True(line.Length <= TextTabWriter.RowWidth, line));
        Assert.EndsWith(",", lines[0]);
        Assert.Equal(30, BarsReadFrom(text));
    }

    [Fact]
    public void WriteAll_ANoteThatIsLeftOut_IsNamedByTheBarOfTheSong()
    {
        var score = Song("\\voice :4 7.6 r r r | \\voice :4 5.6 r r r |");

        var notices = TextTabWriter.WriteAll(score, [17]).Notices;

        Assert.Contains(
            "1 note of a second voice is not in the text tab, because another note stands on the same string at the same time (first in bar 17).",
            notices);
    }

    [Fact]
    public void Make_ASecondVoiceOnATakenString_IsCountedWithItsFirstBar()
    {
        var score = Song("\\voice :4 r r r r | 7.6 8.6 r r | \\voice :4 r r r r | 5.6 5.6 r r |");

        Assert.Equal(
            "2 notes of a second voice are not in the text tab, because another note stands on the same string at the same time (first in bar 2).",
            WarningOf(score));
    }

    [Fact]
    public void Make_OneNoteOfASecondVoiceOnATakenString_IsSaidInTheSingular()
    {
        var score = Song("\\voice :4 7.6 r r r | \\voice :4 5.6 r r r |");

        Assert.Equal(
            "1 note of a second voice is not in the text tab, because another note stands on the same string at the same time (first in bar 1).",
            WarningOf(score));
    }

    [Theory]
    [InlineData("\\voice :4 7.6 r r r | \\voice :4 7.6 r r r |")]
    [InlineData("\\voice :4 7.6 r r r | \\voice :4 5.5 r r r |")]
    public void Make_ASecondVoiceThatLosesNothing_GivesNoNotice(string bars)
    {
        Assert.Equal("", WarningOf(Song(bars)));
    }

    private const string UpperStaff = "\\title \"T\" . \\track \"Synthesizer\" \\staff{tabs} \\tuning E4 B3 G3 D3 A2 E2 :4 5.6 r r r | ";

    private static Score TwoStaves(string lowerBars) => TestSongs.FromAlphaTex(UpperStaff + "\\staff{tabs} \\tuning G2 D2 A1 E1 " + lowerBars);

    [Fact]
    public void Write_TwoStavesWithStrings_AreTwoTabsUnderTheirNames_AndReadBackAsTwoTracks()
    {
        var score = TwoStaves(":4 3.4 r r r |");

        string text = TabOf(score);

        Assert.StartsWith("Synthesizer, staff 1\r\n", text);
        Assert.Contains("\r\nSynthesizer, staff 2\r\n", text);
        Assert.Equal(text, TextTabWriter.WriteAll(score).Text);
        var read = GuitarProWizard.Core.Loading.TextTabReader.Read(TextTabWriter.ToBytes(text), "T").Score!;
        Assert.Equal(2, read.Tracks.Count);
        Assert.All(read.Tracks, track => Assert.Single(track.Staves[0].Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes)));
    }

    [Fact]
    public void Write_ASecondStaffWithoutANote_IsNotWritten()
    {
        Assert.Equal(TabOf(Song(":4 5.6 r r r |")), TabOf(TwoStaves(":4 r r r r |")));
    }

    [Fact]
    public void Write_AStaffWithoutStringsBesideOneWithStrings_GivesOneTab()
    {
        var score = TestSongs.FromAlphaTex(UpperStaff + "\\staff{score} \\tuning piano :4 c4 r r r |");

        Assert.Equal(TabOf(Song(":4 5.6 r r r |")), TabOf(score));
    }

    [Fact]
    public void Make_AGraceNoteOnTheSecondStaff_IsNamedInTheNotice()
    {
        var score = TwoStaves(":8 3.4{gr} :4 5.4 r r r |");

        Assert.Equal("Grace notes stand in the text like ordinary notes.", WarningOf(score));
    }

    [Theory]
    [MemberData(nameof(PercentBarSongs.Cases), MemberType = typeof(PercentBarSongs))]
    public void Write_PercentBars_AsTheSongWrittenOutInFull(string marked, int[] marks, string full)
    {
        var score = PercentBarSongs.Marked(Song(marked), marks);

        Assert.Equal(TabOf(Song(full)), TabOf(score));
    }
}
