using AlphaTab.Model;
using System.Diagnostics;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The Song check (SS-ED4-CHECK-BARLEN, SS-ED4-CHECK-MORE): bar lengths with Fix all, and one song for each other kind of fault.</summary>
public sealed class SongCheckTests
{
    private const string Header = "\\title \"C\" . \\track \"Guitar\" \\instrument 25 ";
    private const string Clean = Header + ":4 3.6 5.6 7.6 8.6 | 8.6 7.6 5.6 3.6 |";
    private const int ManyBars = 600;
    private const int BigSongBars = 300;
    private const int BigSongTracks = 6;
    // Wide: only against a check that has become far slower, never against a busy PC.
    private const int TimeLimitMilliseconds = 30_000;

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static List<SongCheckKind> KindsOf(Score score) => SongCheck.Run(score).Select(problem => problem.Kind).ToList();

    private static int NoteCount(Score score) => score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars)
        .SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).Sum(beat => beat.Notes.Count);

    // ----- Bar lengths -----

    [Fact]
    public void CleanSong_GivesNoLines()
    {
        Assert.Empty(SongCheck.Run(TestSongs.FromAlphaTex(Clean)));
    }

    [Fact]
    public void ShortBar_IsListedWithTrackBarVoiceAndAMinus()
    {
        var score = TestSongs.FromAlphaTex(Header + ":4 3.6 5.6 7.6 8.6 | 8.6 7.6 5.6 | 3.6 5.6 7.6 8.6 |");

        var problem = Assert.Single(SongCheck.Run(score));

        Assert.Equal((SongCheckKind.BarLength, 0, 1, 0), (problem.Kind, problem.TrackIndex, problem.BarIndex, problem.VoiceIndex));
        Assert.False(problem.IsTooLong);
        Assert.Contains("too short", problem.Detail);
        Assert.True(problem.IsFixable);
    }

    [Fact]
    public void LongBar_IsListedAsTooLong()
    {
        var score = TestSongs.FromAlphaTex(Header + ":4 3.6 5.6 7.6 8.6 | 8.6 7.6 5.6 3.6 r |");

        var problem = Assert.Single(SongCheck.BarLengths(score));

        Assert.True(problem.IsTooLong);
        Assert.Equal(1, problem.BarIndex);
        Assert.True(problem.IsFixable);
    }

    [Fact]
    public void ShortFirstBar_IsAPickup_AndShortBarBeforeARepeatEndIsAllowed_ButAShortMiddleBarIsNot()
    {
        var pickup = TestSongs.FromAlphaTex(Header + ":4 3.6 5.6 | 8.6 7.6 5.6 3.6 |");
        Assert.Empty(SongCheck.BarLengths(pickup));

        var repeated = TestSongs.FromAlphaTex(Header + ":4 3.6 5.6 7.6 8.6 | 8.6 7.6 5.6 | 3.6 5.6 7.6 8.6 |");
        Assert.Single(SongCheck.BarLengths(repeated));
        Assert.True(RepeatCommand.End(1, 2).Apply(repeated).Success);
        Assert.Empty(SongCheck.BarLengths(repeated));
    }

    [Fact]
    public void EmptySpace_IsValid_AndIsNotReportedAsAWrongBarLength()
    {
        var score = TestSongs.FromAlphaTex(Header + ":4 3.6 5.6 7.6 8.6 | 8.6 r 5.6 3.6 |");
        score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[1].IsEmpty = true;
        Assert.True(BarRules.HasEmptySpace(score.Tracks[0].Staves[0].Bars[1]));

        Assert.Empty(SongCheck.BarLengths(score));
    }

    [Fact]
    public void FixAll_FillsShortBarsAndTakesTrailingRestsOffLongOnes_AsOneUndoStep_WithoutRemovingANote()
    {
        var screen = Open(Header + ":4 3.6 5.6 7.6 8.6 | 8.6 7.6 5.6 | 3.6 5.6 7.6 8.6 r | 3.6 5.6 7.6 8.6 |");
        var before = EditTestHelper.SavedContent(screen.Score);
        int notes = NoteCount(screen.Score);
        var state = new SongCheckWindowState(screen, onlyBarLengths: true);
        Assert.Equal(2, state.Total);

        var result = state.FixAll();

        Assert.True(result.Success, result.Message);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Empty(SongCheck.BarLengths(screen.Score));
        Assert.Empty(BarRules.FindLengthProblems(screen.Score));
        Assert.Equal(notes, NoteCount(screen.Score));
        Assert.Equal("Song check, bar lengths only: no problems found. Check song… looks for other faults.", state.Heading);

        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(2, SongCheck.BarLengths(screen.Score).Count);
    }

    [Fact]
    public void AFretTooHigh_InFullBars_IsListedByTheFullCheckOnly_AndTheBarCheckSaysWhatItLookedAt()
    {
        var screen = Open(Clean);
        screen.Score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[2].Notes[0].Fret = 30;

        var barsOnly = new SongCheckWindowState(screen, onlyBarLengths: true);
        var everything = new SongCheckWindowState(screen);

        Assert.Equal("Song check, bar lengths only: no problems found. Check song… looks for other faults.", barsOnly.Heading);
        Assert.Equal("Song check: 1 problem.", everything.Heading);
        Assert.Equal(SongCheckKind.HighFret, Assert.Single(everything.Rows).Problem.Kind);
    }

    [Fact]
    public void LongBarEndingWithANote_IsLeftAsItIs_AndTheListSaysWhy()
    {
        var screen = Open(Header + ":4 3.6 5.6 7.6 8.6 | 8.6 7.6 5.6 3.6 2.6 |");
        var before = EditTestHelper.SavedContent(screen.Score);
        var state = new SongCheckWindowState(screen);

        var row = Assert.Single(state.Rows);
        Assert.Contains("the bar ends with a note, and notes are never removed", row.Text);
        Assert.False(state.CanFix);

        var result = state.FixAll();

        Assert.False(result.Success);
        Assert.Equal("No bar could be fixed.", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void LongBarWhoseRestIsLongerThanTheExtra_IsLeftAsItIs()
    {
        var screen = Open(Header + ":4 3.6 5.6 7.6 8.6 | 8.6 7.6 5.6 r.2 |");
        var state = new SongCheckWindowState(screen);

        var row = Assert.Single(state.Rows);
        Assert.Equal(SongCheckKind.BarLength, row.Problem.Kind);
        Assert.Contains("not made of whole rests", row.Text);
    }

    [Fact]
    public void Window_ShowsAtMost500Lines_AndSaysSo_AndAClickGoesToTheBar()
    {
        string bars = string.Join(" | ", Enumerable.Repeat("3.6 5.6 7.6", ManyBars));
        var screen = Open(Header + ":4 3.6 5.6 7.6 8.6 | " + bars + " |");

        var state = new SongCheckWindowState(screen);

        Assert.Equal(ManyBars, state.Total);
        Assert.Equal(SongCheck.MostLines, state.Rows.Count);
        Assert.Equal("Song check: 600 problems. Showing the first 500.", state.Heading);
        var row = state.Rows[41];
        Assert.Equal((43, 1, 1), (row.Bar, row.Voice, row.Problem.TrackIndex + 1));
        state.GoTo(row);
        Assert.Equal(42, screen.Cursor.Bar); // counted from 0
    }

    [Fact]
    public void ThreeHundredBarsOfSixTracks_AreCheckedInTime()
    {
        string bar = "3.6 5.6 7.6 8.6";
        string track = string.Join(" | ", Enumerable.Repeat(bar, BigSongBars));
        string song = "\\title \"Big\" . " + string.Join(" ", Enumerable.Range(1, BigSongTracks).Select(number => $"\\track \"T{number}\" :4 {track} |"));
        var score = TestSongs.FromAlphaTex(song);

        var timer = Stopwatch.StartNew();
        var problems = SongCheck.Run(score);
        timer.Stop();

        Assert.Empty(problems);
        Assert.True(timer.ElapsedMilliseconds < TimeLimitMilliseconds, $"The check took {timer.ElapsedMilliseconds} ms.");
    }

    [Fact]
    public void Marks_AreOffUntilSwitchedOn_AndFollowTheEdits()
    {
        var screen = Open(Header + ":4 3.6 5.6 7.6 8.6 | 8.6 7.6 5.6 | 3.6 5.6 7.6 8.6 |");

        Assert.False(screen.ShowsBarLengthMarks);
        Assert.Equal([1], screen.BarLengthMarks.Select(mark => mark.BarIndex));

        Assert.True(screen.Apply(new FixBarLengthsCommand(screen.BarLengthMarks)).Success);

        Assert.Empty(screen.BarLengthMarks);
    }

    // ----- More checks: one fault each -----

    [Fact]
    public void IncompleteTuplet_IsListedOnce_ACompleteOneIsNot()
    {
        var complete = TestSongs.FromAlphaTex(Header + ":4 3.6 :8 5.6 {tu 3} 7.6 {tu 3} 8.6 {tu 3} :4 3.6 3.6 |");
        Assert.Empty(SongCheck.Run(complete));

        var broken = TestSongs.FromAlphaTex(Header + ":4 3.6 :8 5.6 {tu 3} 7.6 {tu 3} :4 8.6 3.6 3.6 |");
        var problem = Assert.Single(SongCheck.Run(broken), item => item.Kind == SongCheckKind.Tuplet);
        Assert.Equal(1, problem.BarIndex + 1);
        Assert.Contains("3:2 tuplet", problem.Detail);
    }

    private static string Triplet(string graceAt, string kind)
    {
        var notes = new List<string> { "5.6 {tu 3}", "7.6 {tu 3}", "8.6 {tu 3}" };
        var after = new List<string> { ":4 3.6", "3.6" };
        string grace = $":8 4.6 {{gr {kind}}}";
        var beats = notes.Select(note => $":8 {note}").Concat(after).ToList();
        beats.Insert(int.Parse(graceAt, System.Globalization.CultureInfo.InvariantCulture), grace);
        return Header + ":4 3.6 " + string.Join(" ", beats) + " |";
    }

    [Theory]
    [InlineData("0", "ob")]
    [InlineData("1", "ob")]
    [InlineData("2", "ob")]
    [InlineData("3", "ob")]
    [InlineData("0", "bb")]
    [InlineData("1", "bb")]
    [InlineData("2", "bb")]
    [InlineData("3", "bb")]
    public void CompleteTuplet_WithAGraceNoteInOrAfterIt_IsNotListed(string graceAt, string kind)
    {
        var score = TestSongs.FromAlphaTex(Triplet(graceAt, kind));

        Assert.DoesNotContain(SongCheck.Run(score), problem => problem.Kind == SongCheckKind.Tuplet);
    }

    [Theory]
    [InlineData(":4 3.6 :8 5.6 {tu 3} 4.6 {gr} 7.6 {tu 3} :4 8.6 3.6 3.6 |", "2 beats of a 3:2 tuplet do not fill it")]
    [InlineData(":4 3.6 :8 5.6 {tu 3} :4 8.6 3.6 3.6 |", "1 beat of a 3:2 tuplet does not fill it")]
    public void IncompleteTuplet_IsListedOnceWithItsCount(string bar, string detail)
    {
        var score = TestSongs.FromAlphaTex(Header + bar);

        var problem = Assert.Single(SongCheck.Run(score), item => item.Kind == SongCheckKind.Tuplet);

        Assert.Equal(detail, problem.Detail);
    }

    [Theory]
    // Two and four dotted sixteenths, nine sixteenths in 6:4, a quarter with an eighth, a dotted and a plain quarter with eighths.
    [InlineData(":16 5.6 {d tu 3} 7.6 {d tu 3} :4 3.6 3.6 3.6 |")]
    [InlineData(":16 5.6 {d tu 3} 7.6 {d tu 3} 5.6 {d tu 3} 7.6 {d tu 3} :4 3.6 3.6 |")]
    [InlineData(":16 5.6 {tu 6} 5.6 {tu 6} 5.6 {tu 6} 5.6 {tu 6} 5.6 {tu 6} 5.6 {tu 6} 5.6 {tu 6} 5.6 {tu 6} 5.6 {tu 6} :4 3.6 3.6 |")]
    [InlineData(":4 5.6 {tu 3} :8 7.6 {tu 3} :4 3.6 3.6 3.6 |")]
    [InlineData(":4 5.6 {d tu 3} 7.6 {tu 3} :8 5.6 {tu 3} :4 3.6 |")]
    public void CompleteTuplet_OfDottedOrMixedOrManyNotes_IsNotListed(string bar)
    {
        var score = TestSongs.FromAlphaTex(Header + bar);

        Assert.DoesNotContain(SongCheck.Run(score), problem => problem.Kind == SongCheckKind.Tuplet);
    }

    [Theory]
    [InlineData(":8 5.6 {tu 3} 7.6 {tu 3} :4 3.6 3.6 3.6 |")]
    // A whole triplet and two notes left over: only those two are counted.
    [InlineData(":8 5.6 {tu 3} 7.6 {tu 3} 8.6 {tu 3} 5.6 {tu 3} 7.6 {tu 3} :4 3.6 3.6 |")]
    public void TripletLeftover_IsListedOnce(string bar)
    {
        var score = TestSongs.FromAlphaTex(Header + bar);

        var problem = Assert.Single(SongCheck.Run(score), item => item.Kind == SongCheckKind.Tuplet);

        Assert.Equal("2 beats of a 3:2 tuplet do not fill it", problem.Detail);
    }

    [Theory]
    [InlineData(":4 5.6 {h} 7.6 3.6 3.6 |", 0)]
    [InlineData(":4 7.6 {h} 5.6 3.6 3.6 |", 0)]
    [InlineData(":4 5.6 {h} 5.6 3.6 3.6 |", 1)]
    [InlineData(":4 5.6 {h} 7.5 3.6 3.6 |", 1)]
    public void HammerOn_IsImpossibleOnTheSameFret_OrAnotherString_ButALowerFretIsAPullOff(string beats, int expectedLines)
    {
        var score = TestSongs.FromAlphaTex(Header + beats);

        Assert.Equal(expectedLines, SongCheck.Run(score).Count(problem => problem.Kind == SongCheckKind.HammerOn));
    }

    [Fact]
    public void FretAboveTheTracksHighestFret_IsListedOnce()
    {
        var score = TestSongs.FromAlphaTex(Clean);
        score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[2].Notes[0].Fret = 30;

        var problem = Assert.Single(SongCheck.Run(score), item => item.Kind == SongCheckKind.HighFret);

        Assert.Equal(1, problem.BarIndex);
        Assert.Contains("fret 30", problem.Detail);
    }

    [Fact]
    public void SamePitchSoundingTwice_IsListedOnce()
    {
        // A half note in voice 1, and voice 2 strikes the same pitch one beat later.
        var score = TestSongs.FromAlphaTex(Header + "\\voice :2 5.6 7.6 | \\voice :4 r 5.6 r r |");

        var problem = Assert.Single(SongCheck.Run(score));

        Assert.Equal(SongCheckKind.OverlappingNotes, problem.Kind);
        Assert.Equal("A2 starts while the same note is still sounding", problem.Detail);
    }

    [Theory]
    // Struck in the second bar while the tied part of the first bar's note still sounds.
    [InlineData("\\voice :4 r r :2 0.5 | :1 -.5 | \\voice :1 r | :4 r 0.5 r r |", 1)]
    // Nothing against the tied note.
    [InlineData(":4 r r :2 0.5 | :1 -.5 |", 0)]
    // Two strings struck together.
    [InlineData(":4 (5.6 0.5) 5.6 7.6 8.6 |", 0)]
    // Two strings struck together, one of them held on: the later end counts for the next note.
    [InlineData("\\voice :4 (5.6 0.5) -.5 r r | \\voice :4 r 0.5 r r |", 1)]
    // After a 9:8 group the next note starts where the other voice's note ends.
    [InlineData("\\voice :16 1.6{tu 9} 1.6{tu 9} 1.6{tu 9} 1.6{tu 9} 1.6{tu 9} 1.6{tu 9} 1.6{tu 9} 1.6{tu 9} 1.6{tu 9} :4 5.6 r | \\voice :2 5.6 r |", 0)]
    // A grace note of the same pitch leads into its note.
    [InlineData(":4 5.6 {gr ob} 5.6 7.6 8.6 3.6 |", 0)]
    public void OverlappingNotes_CountTheWholeSoundOfANote(string bars, int lines)
    {
        var score = TestSongs.FromAlphaTex(Header + bars);

        var overlaps = SongCheck.Run(score).Where(problem => problem.Kind == SongCheckKind.OverlappingNotes).ToList();

        Assert.Equal(lines, overlaps.Count);
    }

    [Fact]
    public void NotesOutsideTheTracksRange_AreListedLikeTheRedNotes()
    {
        var screen = Open(Clean);
        Assert.True(screen.Apply(new SetPitchRangeCommand(0, new PitchRange(40, 47))).Success);

        var lines = SongCheck.Run(screen.Score);

        Assert.All(lines, line => Assert.Equal(SongCheckKind.OutOfRange, line.Kind));
        Assert.Equal(TrackRanges.OutsideNotes(screen.Score).Count(), lines.Count);
    }

    [Fact]
    public void EveryKind_HasItsOwnName()
    {
        var names = Enum.GetValues<SongCheckKind>().Select(SongCheck.NameOf).ToList();

        Assert.Equal(names.Count, names.Distinct().Count());
        Assert.Equal(["Bar length", "Tuplet", "Hammer-on", "Fret too high", "Overlapping notes", "Out of range", "Two frets on one string", "Empty track", "Unusual: loudness", "Unusual: far note"], names);
        Assert.Empty(KindsOf(TestSongs.FromAlphaTex(Clean)));
    }

    // ----- String numbers -----

    [Fact]
    public void StringNumbers_AreCountedAsGuitarProDoes_OneIsTheHighestString()
    {
        // alphaTex counts as Guitar Pro does: 0.6 is the low E string, 0.1 the high E string.
        // A rest follows each hammer-on; the later note on the same string keeps alphaTab from dropping the mark.
        var score = TestSongs.FromAlphaTex(Header + ":4 0.6{h} r 3.6 r | 0.1{h} r 3.1 r | 30.5 r r r |");

        var details = SongCheck.Run(score).Where(problem => problem.Kind is SongCheckKind.HammerOn or SongCheckKind.HighFret)
            .Select(problem => problem.Detail).ToList();

        Assert.Contains("a rest follows fret 0 on string 6", details);
        Assert.Contains("a rest follows fret 0 on string 1", details);
        Assert.Contains(details, detail => detail.StartsWith("fret 30 on string 5; ", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AfterAJumpToTrackThree_ChoosingTrackOne_AndItsMuteLine_MeanTrackOne(bool isFromSongCheck)
    {
        const string bar = ":4 3.6 5.6 7.6 8.6";
        const string song = bar + " | " + bar + " | " + bar;
        var screen = Open("\\title \"C\" . \\track \"One\" " + song + " | \\track \"Two\" " + song + " | \\track \"Three\" " + bar + " | :4 3.6 5.6 7.6 | " + bar + " |");
        var toolbar = new EditorToolbar(screen);
        var menu = new EditorMenu(screen, toolbar, new EditorKeyActions(screen, toolbar));
        MenuEntry Line(string label) => menu.Items(MenuTarget.Track).Single(entry => entry.Label == label);
        if (isFromSongCheck)
        {
            var state = new SongCheckWindowState(screen);
            state.GoTo(state.Rows.First(row => row.Problem.TrackIndex == 2));
        }
        else
        {
            Line("Next track").Run!();
            Line("Next track").Run!();
        }

        Assert.Equal(2, screen.Cursor.Track);
        screen.ActiveTrack = 0;
        Line("Mute track").Run!();

        Assert.Equal(0, screen.Cursor.Track);
        Assert.True(screen.Mixer.IsMuted(0));
        Assert.False(screen.Mixer.IsMuted(2));
    }

    [Theory]
    [InlineData(":4 5.6 {h} 7.5 {lht} 3.6 3.6 |", 0)]
    [InlineData(":4 5.6 {h} 7.5 3.6 3.6 |", 1)]
    [InlineData(":4 5.6 {h} 3.5 7.5 {lht} 3.6 |", 1)]
    public void HammerOn_ToANoteTheLeftHandTapsOnAnotherString_IsNoFault(string beats, int expectedLines)
    {
        var score = TestSongs.FromAlphaTex(Header + beats);

        Assert.Equal(expectedLines, SongCheck.Run(score).Count(problem => problem.Kind == SongCheckKind.HammerOn));
    }

    [Fact]
    public void AUnisonOnTwoStrings_IsNoFault_AndARealFaultBesideItIsStillListed()
    {
        var unison = Open(Header + ":4 (5.6 0.5) 5.6 7.6 8.6 |");
        Assert.Empty(SongCheck.Run(unison.Score));
        Assert.Equal("Song check: no problems found.", new SongCheckWindowState(unison).Heading);

        var broken = Open(Header + ":4 (5.6 0.5) 5.6 {h} 5.6 8.6 |");
        var window = new SongCheckWindowState(broken);
        Assert.Equal([SongCheckKind.HammerOn], window.Rows.Select(row => row.Problem.Kind));
        Assert.Equal("Song check: 1 problem.", window.Heading);
    }

    [Fact]
    public void TheSameKeyTwiceInOnePianoBeat_SaysItIsWrittenTwice()
    {
        var score = TestSongs.FromAlphaTex("\\title \"C\" . \\track \"Piano\" \\instrument 0 :4 c4 r r r |");
        var beat = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        beat.AddNote(new Note { Octave = beat.Notes[0].Octave, Tone = beat.Notes[0].Tone });
        BarRules.Finish(score.Tracks[0].Staves[0].Bars);

        var problem = Assert.Single(SongCheck.Run(score));

        Assert.EndsWith(" is written twice at the same time", problem.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void TheSameFretOfOneStringInTwoVoices_SaysItIsWrittenTwice()
    {
        var score = TestSongs.FromAlphaTex(Header + "\\voice :4 3.6 r r r | \\voice :4 3.6 r r r |");

        var problem = Assert.Single(SongCheck.Run(score));

        Assert.EndsWith(" is written twice at the same time", problem.Detail, StringComparison.Ordinal);
    }

    private static List<SongCheckProblem> TwoFretLines(string voiceOne, string voiceTwo) =>
        [.. SongCheck.Run(TestSongs.FromAlphaTex($"{Header}{voiceOne} | :1 r | \\voice {voiceTwo} | :1 r |")).Where(problem => problem.Kind == SongCheckKind.TwoFretsOnOneString)];

    [Fact]
    public void TwoVoicesOnTwoFretsOfOneStringAtOnce_GiveOneLineForTheLaterNote()
    {
        var problem = Assert.Single(TwoFretLines(":4 0.4 r r r", ":4 2.4 r r r"));

        Assert.Equal("string 4 has fret 0 and fret 2 at the same time", problem.Detail);
        Assert.Equal((0, 1), (problem.BarIndex, problem.VoiceIndex));
        Assert.Equal("Two frets on one string", problem.KindName);
    }

    [Theory]
    [InlineData(":4 0.4 r r r", ":4 0.4 r r r")]
    [InlineData(":4 0.4 r r r", ":4 2.3 r r r")]
    [InlineData(":4 0.4 r r r", ":4 r 2.4 r r")]
    [InlineData(":4 0.4 r r r", ":4 2.4{gr} 2.3 r r r")]
    public void TheSameFretAnotherStringNotesInARowAndGraceNotes_GiveNoLine(string voiceOne, string voiceTwo)
    {
        Assert.Empty(TwoFretLines(voiceOne, voiceTwo));
    }

    [Theory]
    [InlineData(":4 3.6 3.6 3.6 5.6 {h} | -.6 7.6 3.6 3.6 |", 0)]
    [InlineData(":4 3.6 3.6 3.6 5.6 {h} | -.6 5.6 3.6 3.6 |", 1)]
    public void HammerOn_OfAHeldNote_LooksBehindItsLastTiedPiece(string bars, int expectedLines)
    {
        var score = TestSongs.FromAlphaTex(Header + bars);

        Assert.Equal(expectedLines, SongCheck.Run(score).Count(problem => problem.Kind == SongCheckKind.HammerOn));
    }

    [Theory]
    [InlineData("\\track \"Piano\" \\instrument 0 \\tuning E4 B3 G3 D3 A2 E2", 0)]
    [InlineData("\\track \"Guitar\" \\instrument 25", 1)]
    [InlineData("\\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1", 1)]
    [InlineData("\\track \"Guitar 2\" \\instrument 81 \\tuning E4 B3 G3 D3 A2 E2", 1)]
    public void FretTooHigh_IsListedForPluckedInstrumentsOnly(string track, int expectedLines)
    {
        var score = TestSongs.FromAlphaTex("\\title \"C\" . " + track + " :4 30.1 r r r |");

        Assert.Equal(expectedLines, SongCheck.Run(score).Count(problem => problem.Kind == SongCheckKind.HighFret));
    }

    // ----- Empty space counts its time (SS-QB16-C09-C01) -----

    /// <summary>A song whose beat in voice 1 of this bar is empty space.</summary>
    private static EditorScreen OpenWithEmptySpace(string song, int bar, int beat)
    {
        var screen = Open(song);
        var target = screen.Score.Tracks[0].Staves[0].Bars[bar];
        target.Voices[0].Beats[beat].IsEmpty = true;
        BarRules.Finish([target]);
        return screen;
    }

    [Fact]
    public void AShortBarThatEndsInEmptySpace_IsListed_AndFixAllAddsAHalfRest()
    {
        var screen = OpenWithEmptySpace(Header + ":4 3.6 5.6 7.6 8.6 | 8.6 r | :4 3.6 5.6 7.6 8.6 |", 1, 1);
        var before = EditTestHelper.SavedContent(screen.Score);
        var state = new SongCheckWindowState(screen, onlyBarLengths: true);
        Assert.Equal(1, Assert.Single(state.Rows).Problem.BarIndex);

        var result = state.FixAll();

        Assert.True(result.Success, result.Message);
        var beats = screen.Score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats;
        Assert.Equal([Duration.Quarter, Duration.Quarter, Duration.Half], beats.Select(beat => beat.Duration));
        Assert.Equal([false, true, false], beats.Select(beat => beat.IsEmpty));
        Assert.Single(beats[0].Notes);
        Assert.Empty(SongCheck.BarLengths(screen.Score));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ATooLongBarThatEndsInEmptySpace_SaysTheExtraIsNotMadeOfWholeRests()
    {
        var screen = OpenWithEmptySpace(Header + ":4 3.6 5.6 7.6 8.6 | 3.6 5.6 7.6 8.6 r |", 1, 4);

        var row = Assert.Single(new SongCheckWindowState(screen, onlyBarLengths: true).Rows);

        Assert.Contains("not made of whole rests", row.Text);
        Assert.DoesNotContain("ends with a note", row.Text);
    }

    [Fact]
    public void AnUnusedSecondVoice_IsNotListed()
    {
        var score = TestSongs.FromAlphaTex(Header + ":4 3.6 5.6 7.6 8.6 | 8.6 7.6 5.6 3.6 | \\voice :1 3.5 |");

        Assert.Empty(SongCheck.BarLengths(score));
    }

    [Fact]
    public void IncompleteTupletOfEleven_SaysAn()
    {
        var score = TestSongs.FromAlphaTex(Header + ":8 3.6 {tu 11} :4 3.6 3.6 3.6 |");

        var problem = Assert.Single(SongCheck.Run(score), item => item.Kind == SongCheckKind.Tuplet);

        Assert.Equal("1 beat of an 11:8 tuplet does not fill it", problem.Detail);
    }
}
