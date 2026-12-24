using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A new time signature takes a second voice with silent bars along, and lays triplets and grace notes out as one piece.</summary>
public class TimeSignatureLayoutTests
{
    private const string Header = "\\title \"T\" . \\track \"Lead\" ";
    private const string Quarters = "1.6 2.6 3.6 4.6";
    private const string FourBars = Header + ":4 1.6 2.6 3.6 4.6 | 5.6 6.6 7.6 8.6 | 9.6 10.6 11.6 12.6 | 13.6 14.6 15.6 16.6 |";
    private const string Triplet = "1.6.8 {tu 3} 2.6.8 {tu 3} 3.6.8 {tu 3} 4.6.4 5.6.4 6.6.4";
    private const int VoiceTwoString = 5;
    private const int QuarterTicks = 960;

    private static IEnumerable<Beat> Beats(Score score, int track = 0) =>
        score.Tracks[track].Staves.SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats);

    private static void AssertFullBars(Score score) => Assert.Empty(BarRules.FindLengthProblems(score));

    /// <summary>Adds a second voice to every bar of the staff; only the given bar holds music (one quarter note on the first beat).</summary>
    private static void AddSecondVoice(Score score, int staffIndex, int barWithNote)
    {
        var staff = score.Tracks[0].Staves[staffIndex];
        foreach (var bar in staff.Bars)
        {
            var voice = new Voice();
            bar.AddVoice(voice);
            if (bar.Index != barWithNote)
            {
                voice.AddBeat(new Beat { IsEmpty = true, Duration = Duration.Quarter });
                continue;
            }

            var first = new Beat { Duration = Duration.Quarter };
            voice.AddBeat(first);
            var note = staff.IsStringed ? new Note { String = VoiceTwoString, Fret = 5 } : new Note { Octave = 2, Tone = 0 };
            first.AddNote(note);
            for (int rest = 0; rest < 3; rest++)
            {
                voice.AddBeat(new Beat { Duration = Duration.Quarter });
            }
        }

        // As a loaded song is: the whole song is finished, which also notes the bars that have two voices.
        score.Finish(ScoreReader.CreateAlphaTabSettings());
    }

    /// <summary>Where the second voice's one note starts, and where the first voice's note that started with it starts now.</summary>
    private static (double Second, double First) Starts(Score score, int staffIndex, Note first)
    {
        var second = score.Tracks[0].Staves[staffIndex].Bars.SelectMany(bar => bar.Voices.Skip(1)).SelectMany(voice => voice.Beats)
            .First(beat => beat.Notes.Count > 0);
        return (second.AbsoluteDisplayStart, first.Beat.AbsoluteDisplayStart);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(5)]
    public void ASecondVoiceInOneBarOfFour_MovesWithTheFirst_AlsoAfterUndoAndRedo(int beats)
    {
        static Score Song()
        {
            var score = TestSongs.FromAlphaTex(FourBars);
            AddSecondVoice(score, 0, 2);
            return score;
        }

        var score = Song();
        var together = score.Tracks[0].Staves[0].Bars[2].Voices[0].Beats[0].Notes[0];

        var result = new TimeSignatureCommand(0, beats, 4).Apply(score);

        Assert.True(result.Success, result.Message);
        var (second, first) = Starts(score, 0, together);
        Assert.Equal(first, second);
        Assert.Equal(8 * QuarterTicks, second);
        // Bars in which the second voice has only the rests that filled it are unused again.
        Assert.Single(score.Tracks[0].Staves[0].Bars, bar => bar.Voices.Count > 1 && !bar.Voices[1].IsEmpty);
        AssertFullBars(score);
        EditTestHelper.AssertUndoRestoresBytes(Song(), new TimeSignatureCommand(0, beats, 4));
        EditTestHelper.AssertRedoRepeatsApply(Song(), new TimeSignatureCommand(0, beats, 4));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(5)]
    public void ASecondVoiceOnBothStavesOfAPiano_MovesWithTheFirst(int beats)
    {
        static Score Song()
        {
            var score = TestSongs.FromAlphaTex("\\title \"P\" . \\track \"Piano\" \\instrument 0 :4 (c5 c3) e4 g2 b4 | (d5 d3) e4 g2 b4 | (e5 e3) e4 g2 b4 | (f5 f3) e4 g2 b4 |");
            Assert.True(new SetStavesCommand(0, true).Apply(score).Success);
            AddSecondVoice(score, 0, 2);
            AddSecondVoice(score, 1, 2);
            return score;
        }

        var score = Song();
        var together = Enumerable.Range(0, 2).Select(staff => score.Tracks[0].Staves[staff].Bars[2].Voices[0].Beats[0].Notes[0]).ToList();

        var result = new TimeSignatureCommand(0, beats, 4).Apply(score);

        Assert.True(result.Success, result.Message);
        for (int staff = 0; staff < 2; staff++)
        {
            var (second, first) = Starts(score, staff, together[staff]);
            Assert.Equal(first, second);
            Assert.Equal(8 * QuarterTicks, second);
        }

        Assert.Equal("", result.Message);
        EditTestHelper.AssertUndoRestoresBytes(Song(), new TimeSignatureCommand(0, beats, 4));
    }

    /// <summary>Eight bars of quarters; <paramref name="third"/> is the third one.</summary>
    private static string EightBars(string third) =>
        string.Join(" | ", Enumerable.Range(0, 8).Select(bar => bar == 2 ? third : $"{Quarters.Replace(".6", ".6.4")}")) + " |";

    [Theory]
    [InlineData("triplet")]
    [InlineData("grace note")]
    [InlineData("triplet in another track")]
    public void SevenFour_WithAGroupInBarThree_GivesFullBars_AndKeepsTheGroup(string kind)
    {
        string plain = Quarters.Replace(".6", ".6.4");
        string grace = "1.6.4 3.6.8 {gr} 2.6.4 3.6.4 4.6.4";
        string song = kind switch
        {
            "triplet" => Header + EightBars(Triplet),
            "grace note" => Header + EightBars(grace),
            _ => Header + EightBars(plain) + " \\track \"Bass\" " + EightBars(Triplet),
        };
        int group = kind == "triplet in another track" ? 1 : 0;
        var score = TestSongs.FromAlphaTex(song);
        var notes = score.Tracks[group].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes).Select(note => (int)note.Fret).ToList();

        var result = new TimeSignatureCommand(0, 7, 4).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message);
        AssertFullBars(score);
        Assert.Equal(notes, Beats(score, group).SelectMany(beat => beat.Notes).Select(note => (int)note.Fret));
        Assert.Equal(kind == "grace note" ? 1 : 0, Beats(score, group).Count(beat => beat.GraceType != GraceType.None));
        Assert.Equal(kind == "grace note" ? 0 : 3, Beats(score, group).Count(beat => beat.HasTuplet));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), new TimeSignatureCommand(0, 7, 4));
    }

    private static void AssertRefusedUnchanged(string song, int beats, string message)
    {
        var score = TestSongs.FromAlphaTex(song);
        var before = EditTestHelper.SavedContent(score);

        var result = new TimeSignatureCommand(0, beats, 4).Apply(score);

        Assert.False(result.Success);
        Assert.Equal(message, result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.All(score.MasterBars, masterBar => Assert.Equal(4, masterBar.TimeSignatureNumerator));
    }

    private const string TripletOverTheLine = "1.6.4 2.6.4 3.6.4 {tu 3} 4.6.4 {tu 3} 5.6.4 {tu 3}";

    [Fact]
    public void ATripletThatANewBarLineWouldCut_RefusesAndNamesTheTrackAndTheBar()
    {
        AssertRefusedUnchanged(Header + TripletOverTheLine + " |", 3,
            "A tuplet in bar 1 of Lead would be cut by a new bar line, so nothing was changed: move or delete it first.");
    }

    [Fact]
    public void ARefusedChange_KeepsEveryTie_AlsoWithASecondVoiceThatWasFilled()
    {
        string song = Header + ":4 1.6 2.6 3.6 4.6 | -.6 6.6 7.6 8.6 | -.6 2.6 3.6 4.6 | " + TripletOverTheLine + " |";
        var score = TestSongs.FromAlphaTex(song);
        AddSecondVoice(score, 0, 1);
        var before = EditTestHelper.SavedContent(score);
        var ties = Beats(score).SelectMany(beat => beat.Notes).Count(note => note.IsTieDestination);

        var result = new TimeSignatureCommand(0, 3, 4).Apply(score);

        Assert.False(result.Success);
        Assert.Contains("bar 4 of Lead", result.Message);
        Assert.Equal(2, ties);
        Assert.Equal(ties, Beats(score).SelectMany(beat => beat.Notes).Count(note => note.IsTieDestination));
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void AChangeOfASongWithTiesAndATriplet_UndoesToTheSameBytes()
    {
        string song = Header + Triplet + " | -.6 6.6.4 7.6.4 8.6.4 | -.6 2.6 3.6 4.6 |";
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), new TimeSignatureCommand(0, 7, 4));
        EditTestHelper.AssertRedoRepeatsApply(TestSongs.FromAlphaTex(song), new TimeSignatureCommand(0, 7, 4));
    }

    [Fact]
    public void AnIncompleteTriplet_Refuses()
    {
        AssertRefusedUnchanged(Header + "1.6.8 {tu 3} 2.6.4 3.6.4 4.6.4 |", 7,
            "A tuplet in bar 1 of Lead is incomplete, so nothing was changed: complete it or make its notes plain first.");
    }

    [Fact]
    public void AGraceNoteWhoseMainNoteANewBarLineWouldCut_Refuses()
    {
        AssertRefusedUnchanged(Header + "1.6.2 3.6.8 {gr} 2.6.2 |", 3,
            "A grace note in bar 1 of Lead would be cut by a new bar line, so nothing was changed: move or delete it first.");
    }

    [Fact]
    public void ASeptupletOfSixteenths_ToSevenFourAndBack_LeavesTheNotesAfterItOnTheirBeats()
    {
        string group = string.Join(" ", Enumerable.Repeat("1.6.16 {tu 7}", 7));
        var score = TestSongs.FromAlphaTex(Header + group + " 2.6.4 3.6.4 4.6.4 | 5.6 5.6 5.6 5.6 |");

        foreach (int beats in new[] { 7, 4 })
        {
            var result = new TimeSignatureCommand(0, beats, 4).Apply(score);

            Assert.True(result.Success, result.Message);
            var after = Beats(score).Where(beat => !beat.HasTuplet && beat.Notes.Count > 0).ToList();
            Assert.Equal(7, after.Count);
            // alphaTab cuts each note of the group to whole ticks, so a beat may stand one tick early.
            Assert.All(after, beat => Assert.InRange(Math.Abs(Math.IEEERemainder(beat.DisplayStart, QuarterTicks)), 0, 1));
        }
    }
}
