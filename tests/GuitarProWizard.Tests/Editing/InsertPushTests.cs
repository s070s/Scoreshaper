using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Validation;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Insert mode pushes tuplets, ties and a second voice: every note keeps its pitch and length, only its place moves.</summary>
public class InsertPushTests
{
    private const string Triplet = "2.6.8 {tu 3} 3.6.8 {tu 3} 5.6.8 {tu 3}";

    private static List<Beat> FirstVoiceBeats(Score score) =>
        score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).ToList();

    /// <summary>Every note of the first voice with what makes its sound and length: string, fret, pitch, length, tuplet and both tie flags.</summary>
    private static List<string> NoteIdentity(Score score) =>
        FirstVoiceBeats(score).SelectMany(beat => beat.Notes.Select(note =>
            $"{note.String}/{note.Fret}/{note.RealValue}/{(int)beat.Duration}/{(int)beat.Dots}/{beat.TupletNumerator}:{beat.TupletDenominator}/{note.IsTieDestination}/{note.TieDestination is not null}")).ToList();

    /// <summary>The bar and the tick inside the bar of every beat that holds a note.</summary>
    private static List<(int Bar, int Start)> NotePlaces(Score score) =>
        FirstVoiceBeats(score).Where(beat => beat.Notes.Count > 0)
            .Select(beat => ((int)beat.Voice.Bar.Index, (int)(beat.AbsolutePlaybackStart - beat.Voice.Bar.MasterBar.Start))).ToList();

    /// <summary>A tied note sits right after the note it is tied to (alphaTab drops a tie whose note is not right before it).</summary>
    private static void AssertTiesAreAdjacent(Score score)
    {
        var beats = FirstVoiceBeats(score);
        for (int index = 0; index < beats.Count; index++)
        {
            foreach (var note in beats[index].Notes.Where(note => note.IsTieDestination))
            {
                Assert.True(index > 0 && note.TieOrigin is not null && note.TieOrigin.Beat == beats[index - 1], $"beat {index}: the tie is not next to its note");
            }
        }
    }

    /// <summary>
    /// Inserts a rest of the length at the beat in insert mode; every note keeps its identity, sits where expected, the bars are
    /// not too long, the song saves and reopens with the same places, and one undo gives back the saved content exactly.
    /// </summary>
    private static Score AssertPushed(string song, int bar, int beat, Duration length, List<(int Bar, int Start)> expectedPlaces, int expectedBars)
    {
        var score = TestSongs.FromAlphaTex(song);
        var history = new EditHistory(score);
        var identityBefore = NoteIdentity(score);
        var savedBefore = EditTestHelper.SavedContent(score);
        int barsBefore = score.Tracks[0].Staves[0].Bars.Count;

        var result = history.Do(new InsertBeatCommand(Beat(bar, beat), length));

        Assert.True(result.Success, result.Message);
        Assert.Equal(identityBefore, NoteIdentity(score));
        Assert.Equal(expectedPlaces, NotePlaces(score));
        Assert.Equal(expectedBars, score.Tracks[0].Staves[0].Bars.Count);
        Assert.Empty(BarRules.FindLengthProblems(score));
        AssertTiesAreAdjacent(score);

        var content = new ExpectedContent(score.MasterBars.Count, score.Tracks.Count, ScoreFacts.CountNotes(score));
        Assert.Equal("", OutputValidator.CheckGuitarPro(GuitarProWriter.ToBytes(score), content, out var reopened));
        Assert.Equal(identityBefore, NoteIdentity(reopened!));
        Assert.Equal(expectedPlaces, NotePlaces(reopened!));

        Assert.Equal(1, history.UndoSteps);
        history.Undo();
        var savedAfter = EditTestHelper.SavedContent(score);
        Assert.Equal(savedBefore, savedAfter);
        Assert.Equal(barsBefore, score.Tracks[0].Staves[0].Bars.Count);
        Assert.Equal(identityBefore, NoteIdentity(score));
        return score;
    }

    [Fact]
    public void Insert_ATripletLaterInTheSameBarMovesAsAWholeGroup()
    {
        AssertPushed(Song($"0.6 {Triplet} 0.6.4 0.6.4 |"), 0, 0, Duration.Quarter,
            [(0, 960), (0, 1920), (0, 2240), (0, 2560), (0, 2880), (1, 0)], 2);
    }

    [Fact]
    public void Insert_ATripletInTheNextBarMovesWithItsBar()
    {
        AssertPushed(Song($"0.6 2.6 3.6 5.6 | 0.6 {Triplet} 0.6.4 0.6.4 |"), 0, 3, Duration.Eighth,
            [(0, 0), (0, 960), (0, 1920), (1, 0), (1, 960), (1, 1920), (1, 2240), (1, 2560), (1, 2880), (2, 0)], 3);
    }

    [Fact]
    public void Insert_ATripletThatWouldCrossTheBarLineGoesWholeToTheNextBar()
    {
        AssertPushed(Song($"0.6.4 2.6.4 3.6.4 5.6.8 5.6.8 | 5.6.4 2.6.4 3.6.4 {Triplet} |"), 0, 0, Duration.Eighth,
            [(0, 480), (0, 1440), (0, 2400), (0, 3360), (1, 0), (1, 480), (1, 1440), (1, 2400), (2, 0), (2, 320), (2, 640)], 3);
    }

    [Fact]
    public void Insert_ATieInsideABarStaysNextToItsNote()
    {
        AssertPushed(Song("0.6.2 5.6.4 -.6.4 |"), 0, 0, Duration.Eighth, [(0, 480), (1, 0), (1, 960)], 2);
    }

    [Fact]
    public void Insert_ATieAcrossTheBarLineStaysTiedWhenItsNotesMoveOn()
    {
        const string tiedAcrossBarLine = "0.6 2.6 3.6 5.6 | -.6 2.6 3.6 0.6 |";
        AssertPushed(Song(tiedAcrossBarLine), 0, 0, Duration.Quarter,
            [(0, 960), (0, 1920), (0, 2880), (1, 0), (1, 960), (1, 1920), (1, 2880), (2, 0)], 3);
        AssertPushed(Song(tiedAcrossBarLine), 1, 1, Duration.Quarter,
            [(0, 0), (0, 960), (0, 1920), (0, 2880), (1, 0), (1, 1920), (1, 2880), (2, 0)], 3);
    }

    [Fact]
    public void Insert_ATieThatGetsLongerThanTheBarIsRefusedAndChangesNothing()
    {
        var score = TestSongs.FromAlphaTex(Song("0.6.4 5.6.2{d} | -.6.2{d} 0.6.4 |"));
        var history = new EditHistory(score);
        var before = EditTestHelper.SavedContent(score);

        var result = history.Do(new InsertBeatCommand(Beat(0, 0), Duration.Quarter));

        Assert.False(result.Success);
        Assert.Equal("Bar 2 of Track 1: a tied note cannot be pushed here without a tie over the bar line: switch insert mode off.", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.Equal(0, history.UndoSteps);
    }

    [Fact]
    public void Insert_OnTheMiddleOfATupletOrOnATiedNoteIsRefusedAndChangesNothing()
    {
        AssertRefused(Song($"0.6 {Triplet} 0.6.4 0.6.4 |"), new InsertBeatCommand(Beat(0, 2), Duration.Eighth),
            "Insert mode cannot split a tuplet: put the cursor on its first note.");
        AssertRefused(Song("0.6 2.6 3.6 5.6 | -.6 2.6 3.6 0.6 |"), new InsertBeatCommand(Beat(1, 0), Duration.Quarter),
            "Insert mode cannot split a tie: put the cursor on the first note of the tie.");
    }

    [Fact]
    public void Insert_InTheSecondVoice_PushesThatVoiceOnly_IntoItsEmptyBarAndAnAddedBar()
    {
        var score = TestSongs.FromAlphaTex(Song("0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 | \\voice 7.5.2 9.5.2 | 7.5.1 |"));
        var history = new EditHistory(score);
        var savedBefore = EditTestHelper.SavedContent(score);
        var firstVoicePlaces = NotePlaces(score);
        List<(int Bar, int Start, int Fret)> SecondVoice() => score.Tracks[0].Staves[0].Bars.Where(bar => bar.Voices.Count > 1)
            .SelectMany(bar => bar.Voices[1].Beats).Where(beat => beat.Notes.Count > 0)
            .Select(beat => ((int)beat.Voice.Bar.Index, (int)(beat.AbsolutePlaybackStart - beat.Voice.Bar.MasterBar.Start), (int)beat.Notes[0].Fret)).ToList();

        var result = history.Do(new InsertBeatCommand(new BeatPosition(0, 0, 0, 1, 0), Duration.Eighth));

        Assert.True(result.Success, result.Message);
        Assert.Equal([(0, 480, 7), (1, 0, 9), (2, 0, 7)], SecondVoice());
        Assert.Equal(firstVoicePlaces, NotePlaces(score));
        Assert.Equal(3, score.Tracks[0].Staves[0].Bars.Count);
        Assert.Empty(BarRules.FindLengthProblems(score));

        history.Undo();
        Assert.Equal(savedBefore, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Insert_ASecondVoiceStaysWhereItIsAndTheFirstVoicePushes()
    {
        var score = TestSongs.FromAlphaTex(Song("0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 | \\voice 7.5.1 | 9.5.1 |"));
        var voiceTwo = () => score.Tracks[0].Staves[0].Bars.Where(bar => bar.Voices.Count > 1).Select(bar =>
            string.Join(",", bar.Voices[1].Beats.SelectMany(beat => beat.Notes).Select(note => $"{note.String}/{note.Fret}/{(int)note.Beat.Duration}"))).ToList();
        var history = new EditHistory(score);
        var identityBefore = NoteIdentity(score);
        var voiceTwoBefore = voiceTwo();
        var savedBefore = EditTestHelper.SavedContent(score);
        Assert.Equal(2, score.Tracks[0].Staves[0].Bars[0].Voices.Count);

        var result = history.Do(new InsertBeatCommand(Beat(0, 1), Duration.Eighth));

        Assert.True(result.Success, result.Message);
        Assert.Equal(identityBefore, NoteIdentity(score));
        Assert.Equal(voiceTwoBefore, voiceTwo().Take(voiceTwoBefore.Count).ToList());
        Assert.Equal(3, score.Tracks[0].Staves[0].Bars.Count);
        Assert.Empty(BarRules.FindLengthProblems(score));

        history.Undo();
        Assert.Equal(savedBefore, EditTestHelper.SavedContent(score));
        Assert.Equal(voiceTwoBefore, voiceTwo());
    }

    /// <summary>The note beats of the first voice bar by bar, as frets; a grace note has a "g" in front.</summary>
    private static string Frets(Score score) =>
        string.Join(" | ", score.Tracks[0].Staves[0].Bars.Select(bar => string.Join(' ', bar.Voices[0].Beats.Where(beat => beat.Notes.Count > 0)
            .Select(beat => (beat.GraceType == GraceType.None ? "" : "g") + (int)beat.Notes[0].Fret))));

    [Theory]
    [InlineData("0.6 2.6 3.6 7.6.8{gr} 5.6.4 |", "0 2 3 | g7 5")]
    [InlineData("0.6 2.6 3.6 7.6.8{gr} 8.6.8{gr} 5.6.4 |", "0 2 3 | g7 g8 5")]
    [InlineData("0.6 2.6 3.6 7.6.8{gr} 2.6.8{tu 3} 3.6.8{tu 3} 5.6.8{tu 3} |", "0 2 3 | g7 2 3 5")]
    public void Insert_AGraceNoteGoesToTheNextBarWithItsNote(string bars, string expected)
    {
        var score = TestSongs.FromAlphaTex(Song(bars));
        var saved = EditTestHelper.SavedContent(score);
        var history = new EditHistory(score);

        var result = history.Do(new InsertBeatCommand(Beat(0, 0), Duration.Eighth));

        Assert.True(result.Success, result.Message);
        Assert.Equal(expected, Frets(score));
        Assert.Empty(BarRules.FindLengthProblems(score));
        history.Undo();
        Assert.Equal(saved, EditTestHelper.SavedContent(score));
    }

    [Theory]
    // The cursor on the main note (beat 3) or on its grace note (beat 2): a typed fret or a rest stands before both.
    [InlineData(3, true, "0 2 9 g7 3")]
    [InlineData(2, true, "0 2 9 g7 3")]
    [InlineData(3, false, "0 2 g7 3")]
    public void InsertMode_PutsTheEntryBeforeTheGraceNotesOfTheCursorNote(int cursorBeat, bool typesFret, string expected)
    {
        var score = TestSongs.FromAlphaTex(Song("0.6 2.6 7.6.8{gr} 3.6.4 r |"));
        var saved = EditTestHelper.SavedContent(score);
        var history = new EditHistory(score);
        var cursor = new EditorCursor(score, 0, StaffKind.Tab, 0, cursorBeat, LowestString, 40);
        var entry = new NoteEntry(score, history, cursor) { IsInsertMode = true };

        var result = typesFret ? entry.TypeFret(9) : entry.EnterRest();

        Assert.True(result.Success, result.Message);
        Assert.Equal(expected, Frets(score));
        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal(typesFret, beats[2].Notes.Count > 0 && beats[2].GraceType == GraceType.None);
        Assert.NotEqual(GraceType.None, beats[3].GraceType);
        // The cursor passes the grace note and stands on its main note; the next entry goes before both again.
        Assert.Equal(4, cursor.Beat);
        history.Undo();
        Assert.Equal(saved, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void ALongerNoteWithAGraceNote_IsStillTiedOverTheBarLine()
    {
        var score = TestSongs.FromAlphaTex(Song("0.6 2.6 3.6 7.6.8{gr} 5.6.4 |"));

        var result = new EditHistory(score).Do(new SetLengthCommand([Beat(0, 4)], Duration.Half));

        Assert.True(result.Success, result.Message);
        Assert.Equal("0 2 3 g7 5 | 5", Frets(score));
        Assert.True(score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Notes[0].IsTieDestination);
    }

    [Theory]
    [InlineData("\\ts 4 4 :1 3.6 | \\ts 3 4 :4 1.6 2.6 3.6 |", "Bar 2 of G: a note is longer than this bar, so it cannot be pushed here: switch insert mode off.")]
    [InlineData("\\ts 4 4 :2 3.6{tu 3} 5.6{tu 3} 7.6{tu 3} | \\ts 3 4 :4 1.6 2.6 3.6 |", "Bar 2 of G: a tuplet is longer than its bar, so it cannot be pushed here.")]
    public void Insert_SaysWhetherANoteOrATupletIsTooLongForTheNextBar(string bars, string sentence)
    {
        AssertRefused("\\title \"T\" . \\track \"G\" " + bars, new InsertBeatCommand(Beat(0, 0), Duration.Quarter), sentence);
    }
}
