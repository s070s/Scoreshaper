using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Validation;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A longer length takes the rests after the note, then pushes the music after it; a note that no longer fits its bar goes on tied.</summary>
public class LengthPushTests
{
    /// <summary>Bar, start in the bar, fret, length and tie of every note of one voice, first to last.</summary>
    private static List<(int Bar, int Start, int Fret, int Length, bool Tied)> Notes(Score score, int track = 0, int voice = 0) =>
        score.Tracks[track].Staves[0].Bars.Where(bar => bar.Voices.Count > voice).SelectMany(bar => bar.Voices[voice].Beats).Where(beat => beat.Notes.Count > 0)
            .Select(beat => ((int)beat.Voice.Bar.Index, (int)(beat.AbsolutePlaybackStart - beat.Voice.Bar.MasterBar.Start), (int)beat.Notes[0].Fret,
                (int)beat.Duration, beat.Notes[0].IsTieDestination)).ToList();

    /// <summary>Applies the command in one undo step, checks the bars are exact and the song saves, then undoes and checks the song is as before.</summary>
    private static Score AssertPushed(Score score, IEditCommand command, Action<Score> check)
    {
        var history = new EditHistory(score);
        var before = EditTestHelper.SavedContent(score);

        var result = history.Do(command);

        Assert.True(result.Success, result.Message);
        check(score);
        Assert.Empty(BarRules.FindLengthProblems(score));
        var content = new ExpectedContent(score.MasterBars.Count, score.Tracks.Count, ScoreFacts.CountNotes(score));
        Assert.Equal("", OutputValidator.CheckGuitarPro(GuitarProWriter.ToBytes(score), content, out _));
        Assert.Equal(1, history.UndoSteps);

        history.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        return score;
    }

    [Fact]
    public void Longer_TakesTheRestsAfterFirst_WithoutPushing()
    {
        AssertPushed(TestSongs.FromAlphaTex(Song("0.6 r r 5.6 | 7.6 7.6 7.6 7.6 |")), new SetLengthCommand([Beat(0, 0)], Duration.Half), score =>
            Assert.Equal([(0, 0, 0, 2, false), (0, 2880, 5, 4, false), (1, 0, 7, 4, false), (1, 960, 7, 4, false), (1, 1920, 7, 4, false), (1, 2880, 7, 4, false)], Notes(score)));
    }

    [Fact]
    public void Longer_WithoutRoom_PushesTheMusicOn_AndCutsANoteAtTheBarLineIntoTiedPieces()
    {
        AssertPushed(TestSongs.FromAlphaTex(Song("0.6.4 5.6.2{d} | -.6.2{d} 0.6.4 |")), new SetLengthCommand([Beat(0, 0)], Duration.Half), score =>
        {
            Assert.Equal([(0, 0, 0, 2, false), (0, 1920, 5, 2, false), (1, 0, 5, 4, true), (1, 960, 5, 2, true), (2, 0, 0, 4, false)], Notes(score));
            Assert.Equal(3, score.MasterBars.Count);
        });
    }

    [Fact]
    public void SelectedNotesMadeLonger_PushEachOther_AndAddABarAtTheEnd()
    {
        var all = new List<BeatPosition> { Beat(0, 0), Beat(0, 1), Beat(0, 2), Beat(0, 3) };
        AssertPushed(TestSongs.FromAlphaTex(Song("0.6 2.6 3.6 5.6 | 7.6 7.6 7.6 7.6 |")), new SetLengthCommand(all, Duration.Half), score =>
        {
            Assert.Equal([(0, 0, 0, 2, false), (0, 1920, 2, 2, false), (1, 0, 3, 2, false), (1, 1920, 5, 2, false),
                (2, 0, 7, 4, false), (2, 960, 7, 4, false), (2, 1920, 7, 4, false), (2, 2880, 7, 4, false)], Notes(score));
        });
    }

    [Fact]
    public void ANoteLongerThanABar_IsCutOverSeveralBarLines()
    {
        AssertPushed(TestSongs.FromAlphaTex("\\title \"T\" . \\ts 2 4 :4 0.6 5.6 | 7.6 7.6 |"), new SetLengthCommand([Beat(0, 1)], Duration.Whole), score =>
        {
            var fives = Notes(score).Where(note => note.Fret == 5).ToList();
            Assert.Equal([0, 1, 2], fives.Select(note => note.Bar).Distinct());
            Assert.False(fives[0].Tied);
            Assert.All(fives.Skip(1), note => Assert.True(note.Tied));
            const int WholeNoteTicks = 3840;
            Assert.Equal(WholeNoteTicks, score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).Where(beat => beat.Notes.Any(note => note.Fret == 5)).Sum(beat => (int)beat.DisplayDuration));
            Assert.Equal([(2, 960, 7, 4, false), (3, 0, 7, 4, false)], Notes(score).Where(note => note.Fret == 7));
        });
    }

    [Fact]
    public void APush_StopsAtTheNextSilentBar_AndMovesNoOtherTrackOrVoice()
    {
        const string twoTracks = "\\track \"Guitar\" :4 0.6 2.6 3.6 5.6 | r.1 | :4 9.6 9.6 9.6 9.6 | \\voice 7.5.1 | 7.5.1 | 7.5.1 | \\track \"Bass\" :4 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 |";
        var score = TestSongs.FromAlphaTex("\\title \"T\" . " + twoTracks);
        var voiceTwo = Notes(score, voice: 1);
        var bass = Notes(score, track: 1);

        AssertPushed(score, new DotCommand([Beat(0, 3)], 1), pushed =>
        {
            Assert.Equal([(0, 0, 0, 4, false), (0, 960, 2, 4, false), (0, 1920, 3, 4, false), (0, 2880, 5, 4, false), (1, 0, 5, 8, true),
                (2, 0, 9, 4, false), (2, 960, 9, 4, false), (2, 1920, 9, 4, false), (2, 2880, 9, 4, false)], Notes(pushed));
            Assert.Equal(3, pushed.MasterBars.Count);
            Assert.Equal(voiceTwo, Notes(pushed, voice: 1));
            Assert.Equal(bass, Notes(pushed, track: 1));
        });
    }

    // The three triplet beats that stand apart are one quarter together: cut between them, 20 ticks of bar 1 were left and the eighth lost its start.
    [Fact]
    public void ANoteThatMeetsTooLittleFreeTime_IsStillStruckInTheNextBar_WithItsFretAndText()
    {
        var score = TestSongs.FromAlphaTex(Song(
            "1.6.4 2.6.8 3.6.32 4.6.4 4.6.16 4.6.32 5.6.16{tu 3} 6.6.8{txt \"x\"} 7.6.8{tu 3} |"));

        AssertPushed(score, new DotCommand([Beat(0, 0), Beat(0, 1), Beat(0, 2)], 1), pushed =>
        {
            var six = Assert.Single(pushed.Tracks[0].Staves[0].Bars[1].Voices[0].Beats, beat => beat.Text == "x");
            var note = Assert.Single(six.Notes);
            Assert.Equal(6, (int)note.Fret);
            Assert.False(note.IsTieDestination);
        });
    }

    [Fact]
    public void ADrumThatMeetsTooLittleFreeTime_IsStillStruckInTheNextBar()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"Drums\" \\instrument percussion " +
            ":4 36 :8 38 :32 42 :4 36 :16 36 :32 36 :16 38{tu 3} :8 42{txt \"x\"} 36{tu 3} |");

        AssertPushed(score, new DotCommand([Beat(0, 0), Beat(0, 1), Beat(0, 2)], 1), pushed =>
        {
            var hit = Assert.Single(pushed.Tracks[0].Staves[0].Bars[1].Voices[0].Beats, beat => beat.Text == "x");
            Assert.False(Assert.Single(hit.Notes).IsTieDestination);
        });
    }

    [Fact]
    public void TripletBeatsThatStandApart_MoveOverTheBarLineTogether_AndLeaveFullBars()
    {
        var score = TestSongs.FromAlphaTex(Song("1.6.4 2.6.4 3.6.4 r.16{tu 3} 6.6.8 7.6.8{tu 3} | r.1 |"));

        AssertPushed(score, new DotCommand([Beat(0, 0)], 1), pushed =>
        {
            var moved = Notes(pushed).Where(note => note.Fret is 6 or 7).ToList();
            Assert.Equal([(1, 6, false), (1, 7, false)], moved.Select(note => (note.Bar, note.Fret, note.Tied)));
        });
    }

    [Fact]
    public void ABarThatDoesNotAddUp_IsRefusedWithItsPlace_AndNothingChanges()
    {
        AssertRefused(Song("0.6 2.6 3.6 | 5.6 5.6 5.6 5.6 |"), new SetLengthCommand([Beat(0, 0)], Duration.Whole),
            "Bar 1 of track 1 does not fill its bar exactly: use Fill with rests or fix that bar first.");
    }
}
