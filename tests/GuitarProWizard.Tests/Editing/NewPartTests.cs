using AlphaTab.Model;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Tests.Editing;

public class NewPartTests
{
    private const string Song = "\\title \"Tune\" . \\track \"Lead\" :4 1.6 2.6 3.6 4.6 | :8 5.6 6.6 7.6 8.6 9.6 10.6 11.6 12.6 | :4 3.6 3.6 3.6 3.6 | \\track \"Bass\" :1 0.1 | 1.1 | 2.1 |";

    private static List<SelectedItem> Beats(int track, int bar, params int[] beats) => [.. beats.Select(beat => new SelectedItem(new BeatPosition(track, 0, bar, 0, beat), null))];

    private static NoteMark MarkOn(Score score, int track, int bar, int beat)
    {
        var note = score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats[beat].Notes[0];
        return new NoteMark(track, bar, (int)note.Beat.PlaybackStart, (int)note.RealValue, (int)note.String, Sure: false, HeardAsPitch: (int)note.RealValue, AfterBend: false);
    }

    // The marks: one on a selected note, one on a note that is not selected, one in the other track.
    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    public void NewPart_CarriesTheUnsureNotesItHoldsWithTheirNewNumbers(int selectedTrack, int expectedCount)
    {
        using var folder = new TempFolder("newpartunsure");
        var score = TestSongs.FromAlphaTex(Song);
        NoteMark[] marks = [MarkOn(score, 0, 1, 1), MarkOn(score, 0, 1, 5), MarkOn(score, 1, 1, 0)];
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], [], new AudioCheck(Checked: false, marks)));
        string saved = "";
        screen.PartTarget = new NewPartTarget(() => folder.Path, new SongSaver(isDemo: false), path => saved = path);
        screen.Selection.SelectBeat(score.Tracks[selectedTrack].Staves[0].Bars[1].Voices[0].Beats[selectedTrack == 0 ? 1 : 0]);

        var result = TrackTools.RunNewPart(screen, ToolValues.Defaults([]));

        Assert.True(result.Success, result.Message);
        Assert.Equal($"{AudioCheckFile.NeedsCheckingStart}{expectedCount} note", AudioCheckFile.SkipReason(saved));
        var mark = Assert.Single(AudioCheckFile.Read(saved)!.UnsureNotes);
        Assert.Equal((0, 0), (mark.Track, mark.Bar));
        Assert.NotNull(AudioReview.FindNote(ScoreReader.LoadFile(saved), mark));
    }

    private static string Voice(Track track, int bar) =>
        string.Join(" ", track.Staves[0].Bars[bar].Voices[0].Beats.Select(beat => (beat.Notes.Count == 0 ? "r" : $"{(int)beat.Notes[0].Fret}") + "/" + (int)beat.Duration));

    [Fact]
    public void TheSelectionIsSavedAsANewSongInTheSongsFolder_OnlyItsTrackAndBars_OtherBeatsRests_AndTheOpenSongIsUnchanged()
    {
        using var folder = new TempFolder("newpart");
        var score = TestSongs.FromAlphaTex(Song);
        var before = EditTestHelper.SavedContent(score);

        string problem = NewPart.Write(score, Beats(0, 1, 1, 2), folder.Path, new SongSaver(isDemo: false), out string path, out string warning);

        Assert.Equal("", problem);
        Assert.Equal("", warning);
        Assert.Equal(Path.Combine(folder.Path, "Tune - bar 2.gp"), path);
        var part = ScoreReader.LoadFile(path);
        Assert.Equal(["Lead"], part.Tracks.Select(track => track.Name));
        Assert.Single(part.MasterBars);
        Assert.Equal("r/8 6/8 7/8 r/8 r/8 r/8 r/8 r/8", Voice(part.Tracks[0], 0));
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.Empty(BarRules.FindLengthProblems(part));
    }

    [Fact]
    public void AllTheSelectedBarsAndTracksAreKept_WithPitchAndRhythmNoteByNote()
    {
        using var folder = new TempFolder("newpartbars");
        var score = TestSongs.FromAlphaTex(Song);
        var wholeBars = new List<SelectedItem>();
        foreach (int track in new[] { 0, 1 })
        {
            wholeBars.AddRange(Enumerable.Range(0, track == 0 ? 4 : 1).Select(beat => new SelectedItem(new BeatPosition(track, 0, 0, 0, beat), null)));
        }

        Assert.Equal("", NewPart.Write(score, wholeBars, folder.Path, new SongSaver(isDemo: false), out string path, out _));

        var part = ScoreReader.LoadFile(path);
        Assert.Single(part.MasterBars);
        Assert.Equal(["Lead", "Bass"], part.Tracks.Select(track => track.Name));
        Assert.Equal("1/4 2/4 3/4 4/4", Voice(part.Tracks[0], 0));
        Assert.Equal("0/1", Voice(part.Tracks[1], 0));
        Assert.Equal(ScoreFacts.AllNotes(score).Where(note => note.Beat.Voice.Bar.Index == 0).Select(note => (int)note.RealValue), ScoreFacts.AllNotes(part).Select(note => (int)note.RealValue));
    }

    /// <summary>All beats of the bar, but for the one given (none: null).</summary>
    private static List<SelectedItem> AllBut(int bar, int? leftOut) => Beats(0, bar, [.. Enumerable.Range(0, 4).Where(beat => beat != leftOut)]);

    private static Score WritePart(Score score, List<SelectedItem> items)
    {
        using var folder = new TempFolder("newpartlinks");
        Assert.Equal("", NewPart.Write(score, items, folder.Path, new SongSaver(isDemo: false), out string path, out _));
        return ScoreReader.LoadFile(path);
    }

    private static Note NoteAt(Score score, int bar, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat].Notes[0];

    [Fact]
    public void ASlideIntoABarThatIsNotCopied_IsTakenOff()
    {
        var score = TestSongs.FromAlphaTex(":4 5.3 7.3 9.3 7.3{sl} | 9.3 9.3 9.3 9.3 |");

        var note = NoteAt(WritePart(score, AllBut(0, null)), 0, 3);

        Assert.Equal(SlideOutType.None, note.SlideOutType);
    }

    [Theory]
    [InlineData("ss", false)]
    [InlineData("ss", true)]
    [InlineData("sl", false)]
    [InlineData("sl", true)]
    [InlineData("h", false)]
    [InlineData("h", true)]
    public void ASlideOrHammerOnToANoteThatIsNotSelected_IsTakenOff(string mark, bool hasALaterNote)
    {
        string lastBar = hasALaterNote ? "9.3 9.3 9.3 9.3" : "r r r r";
        var score = TestSongs.FromAlphaTex($":4 r r r r | 5.3 7.3 9.3{{{mark}}} 7.3 | {lastBar} |");
        List<SelectedItem> items = [.. AllBut(0, null), .. AllBut(1, 3), .. AllBut(2, null)];

        var note = NoteAt(WritePart(score, items), 1, 2);

        Assert.Equal((SlideOutType.None, false), (note.SlideOutType, note.IsHammerPullOrigin));
    }

    [Fact]
    public void ASlideToASelectedNoteStays()
    {
        var score = TestSongs.FromAlphaTex(":4 5.3 7.3 9.3{sl} 7.3 |");

        var note = NoteAt(WritePart(score, AllBut(0, null)), 0, 2);

        Assert.Equal(SlideOutType.Legato, note.SlideOutType);
    }

    [Fact]
    public void BeatsThatAreNotSelected_KeepNoMarks_AndNoEmptyGraceBeat_AndASelectedGraceStays()
    {
        var score = TestSongs.FromAlphaTex(":4 1.6 3.6{gr} 2.6 3.6 4.6 | 1.6 3.6{gr} 2.6 3.6 4.6 |");
        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        beats[0].Crescendo = CrescendoType.Crescendo;
        beats[2].Crescendo = CrescendoType.Crescendo;
        beats[0].PickStroke = PickStroke.Down;
        beats[2].WhammyBarType = WhammyType.Dive;
        beats[2].WhammyBarPoints = [new BendPoint(0, 0), new BendPoint(60, -4)];
        // Bar 1: only beats 3 and 4 (after the grace and beat 2). Bar 2: all, the grace note too.
        List<SelectedItem> items = [.. Beats(0, 0, 3, 4), .. Beats(0, 1, 0, 1, 2, 3, 4)];

        var part = NewPart.Build(score, items, out string problem);

        Assert.Equal("", problem);
        var first = part!.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal(4, first.Count);
        Assert.All(first.Take(2), beat => Assert.Equal((CrescendoType.None, PickStroke.None, WhammyType.None), (beat.Crescendo, beat.PickStroke, beat.WhammyBarType)));
        Assert.Contains(part.Tracks[0].Staves[0].Bars[1].Voices[0].Beats, beat => beat.GraceType != GraceType.None);
        Assert.Empty(BarRules.FindLengthProblems(part));
    }

    /// <summary>Eight one-note bars with these repeat start signs and end signs (0-based bars).</summary>
    private static Score EightBars(int[] starts, int[] ends)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . " + string.Concat(Enumerable.Repeat("1.6.1 | ", 8)));
        foreach (int start in starts)
        {
            score.MasterBars[start].IsRepeatStart = true;
        }

        foreach (int end in ends)
        {
            score.MasterBars[end].RepeatCount = 2;
        }

        score.RebuildRepeatGroups();
        return score;
    }

    [Theory]
    [InlineData(new[] { 0 }, new[] { 7 }, 4, 7, 4, "start ; end ")]
    [InlineData(new[] { 2 }, new[] { 5 }, 1, 6, 6, "start 2; end 5")]
    [InlineData(new[] { 0, 3 }, new[] { 4, 7 }, 2, 7, 6, "start 2; end 3")]
    [InlineData(new[] { 0, 3 }, new[] { 4, 7 }, 0, 5, 6, "start 4; end 5")]
    [InlineData(new int[0], new[] { 1, 5 }, 1, 6, 6, "start 2; end 5")]
    [InlineData(new int[0], new[] { 5 }, 0, 7, 8, "start ; end 6")]
    public void APartHasNoHalfRepeat(int[] starts, int[] ends, int first, int last, int bars, string signs)
    {
        var items = Enumerable.Range(first, last - first + 1).Select(bar => new SelectedItem(new BeatPosition(0, 0, bar, 0, 0), null)).ToList();

        var part = NewPart.Build(EightBars(starts, ends), items, out string problem);

        Assert.Equal("", problem);
        Assert.Equal(bars, part!.MasterBars.Count);
        string Bars(Func<MasterBar, bool> has) => string.Join(",", part.MasterBars.Where(has).Select(masterBar => masterBar.Index + 1));
        Assert.Equal(signs, $"start {Bars(masterBar => masterBar.IsRepeatStart)}; end {Bars(masterBar => masterBar.RepeatCount > 0)}");
    }

    [Fact]
    public void ANameThatIsTakenIsNeverReplaced_TheNextFreeNameIsUsed()
    {
        using var folder = new TempFolder("newpartnames");
        var score = TestSongs.FromAlphaTex(Song);
        var saver = new SongSaver(isDemo: false);

        Assert.Equal("", NewPart.Write(score, Beats(0, 0, 0), folder.Path, saver, out string first, out _));
        var firstBytes = File.ReadAllBytes(first);
        Assert.Equal("", NewPart.Write(score, Beats(0, 2, 0), folder.Path, saver, out string second, out _));
        Assert.Equal("", NewPart.Write(score, Beats(0, 2, 1), folder.Path, saver, out string third, out _));

        Assert.Equal(["Tune - bar 1.gp", "Tune - bar 3.gp", "Tune - bar 3 2.gp"], new[] { first, second, third }.Select(Path.GetFileName));
        Assert.Equal(firstBytes, File.ReadAllBytes(first));
    }

    [Fact]
    public void TheDemoRefusesToSave_NothingIsSelectedOrNoFolderRefuses_AndAGuitarProSaveWarnsOnceAboutRoundedMidiValues()
    {
        using var folder = new TempFolder("newpartrefuse");
        var score = TestSongs.FromAlphaTex(Song);

        string demo = NewPart.Write(score, Beats(0, 0, 0), folder.Path, new SongSaver(isDemo: true), out _, out _);
        Assert.Contains("Demo does not save", demo);
        Assert.Empty(Directory.GetFiles(folder.Path));
        Assert.Equal("Select notes or rests first.", NewPart.Write(score, [], folder.Path, new SongSaver(isDemo: false), out _, out _));
        Assert.Contains("songs folder", NewPart.Write(score, Beats(0, 0, 0), "", new SongSaver(isDemo: false), out _, out _));

        NotePerformances.Set(ScoreFacts.AllNotes(score).First(), new NotePerformance(Velocity: 93));
        Assert.Equal("", NewPart.Write(score, Beats(0, 0, 0), folder.Path, new SongSaver(isDemo: false), out _, out string warning));
        Assert.NotEqual("", warning);
    }

    private const string HeldSong = "\\title \"Tune\" . :4 r r r 0.6 | -.6 r r r |";

    [Theory]
    [InlineData(true, true, 2, new[] { false, true })]
    [InlineData(false, true, 1, new[] { false })]
    [InlineData(true, false, 1, new[] { false })]
    public void ATiedNoteStaysOneSound_AndOnlyACutTieIsTakenOff(bool hasFirstPiece, bool hasSecondPiece, int bars, bool[] tied)
    {
        var score = TestSongs.FromAlphaTex(HeldSong);
        var items = (hasFirstPiece ? Beats(0, 0, 3) : []).Concat(hasSecondPiece ? Beats(0, 1, 0) : []).ToList();

        var part = NewPart.Build(score, items, out string problem);

        Assert.True(part is not null, problem);
        Assert.Equal(bars, part!.MasterBars.Count);
        var notes = ScoreFacts.AllNotes(part).ToList();
        Assert.Equal(tied, notes.Select(note => note.IsTieDestination));
        Assert.Equal(tied.Length == 2, notes[0].TieDestination is not null);
    }

    [Fact]
    public void APartFromLaterBars_PlaysTheSoundThatWasSetBeforeThem()
    {
        var score = TestSongs.FromAlphaTex(Song);
        Assert.True(new SetSoundChangeCommand(0, 1, 30).Apply(score).Success);

        var part = NewPart.Build(score, Beats(0, 2, 0, 1, 2, 3), out string problem);

        Assert.Equal("", problem);
        Assert.Equal(30, part!.Tracks[0].PlaybackInfo.Program);
    }

    // Bar 2 is deleted twice: first it becomes rests, then empty space.
    private static Score SongWithAnEmptiedBar()
    {
        var score = TestSongs.FromAlphaTex(":4 1.6 2.6 3.6 4.6 | 5.6 5.6 5.6 5.6 | 7.6 7.6 7.6 7.6 |");
        Assert.True(new DeleteSelectionCommand(Beats(0, 1, 0, 1, 2, 3)).Apply(score).Success);
        Assert.True(new DeleteSelectionCommand(Beats(0, 1, 0, 1, 2, 3)).Apply(score).Success);
        return score;
    }

    private static List<SelectedItem> ThreeBars() => [.. Beats(0, 0, 0, 1, 2, 3), .. Beats(0, 1, 0, 1, 2, 3), .. Beats(0, 2, 0, 1, 2, 3)];

    private static void AssertFourRests(Score score)
    {
        var beats = score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats;
        Assert.Equal(4, beats.Count);
        Assert.All(beats, beat => Assert.Equal((false, 0), (beat.IsEmpty, beat.Notes.Count)));
    }

    [Fact]
    public void AnEmptiedBar_IsRestsInTheNewPart_InTheMidiExportOfTheSelection_AndOnPaper()
    {
        var score = SongWithAnEmptiedBar();

        var part = NewPart.Build(score, ThreeBars(), out string problem);
        var exported = RollMidiExport.Build(score, ThreeBars(), null, 0, new RollMidiExportOptions(), out string exportProblem);
        var printed = ScoreReader.Load(SongParts.PrintableBytes(score, null));

        Assert.Equal("", problem);
        Assert.Equal("", exportProblem);
        AssertFourRests(part!);
        Assert.NotNull(exported);
        AssertFourRests(printed);
        Assert.All(score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats, beat => Assert.True(beat.IsEmpty));
    }

    [Fact]
    public void ASelectionOfNothingButEmptySpace_IsRefused()
    {
        var part = NewPart.Build(SongWithAnEmptiedBar(), Beats(0, 1, 0, 1, 2, 3), out string problem);

        Assert.Null(part);
        Assert.Equal("Select notes or rests first.", problem);
    }

    [Fact]
    public void ASecondVoiceOfEmptyBeats_DoesNotStopTheNewPart()
    {
        var score = TestSongs.FromAlphaTex(":4 1.6 2.6 3.6 4.6 | 1.6 2.6 3.6 4.6 | \\voice r r r r |");
        var bar = score.Tracks[0].Staves[0].Bars[0];
        bar.Voices[1].Beats.ToList().ForEach(beat => beat.IsEmpty = true);
        bar.Finish(ScoreReader.CreateAlphaTabSettings());
        var secondVoice = Enumerable.Range(0, 4).Select(beat => new SelectedItem(new BeatPosition(0, 0, 0, 1, beat), null));

        var part = NewPart.Build(score, [.. Beats(0, 0, 0, 1, 2, 3), .. secondVoice], out string problem);

        Assert.Equal("", problem);
        Assert.NotNull(part);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\\title \"Tune\" ")]
    public void TheNewSong_IsNamedAfterTheOpenFile(string title)
    {
        using var folder = new TempFolder("newpartname");
        var score = TestSongs.FromAlphaTex(title + ". \\track \"Lead\" :4 1.6 2.6 3.6 4.6 |");
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.SongPath = () => Path.Combine(folder.Path, "Lesson 3.gp5");
        var opened = new List<string>();
        screen.PartTarget = new NewPartTarget(() => folder.Path, new SongSaver(isDemo: false), opened.Add);
        screen.Selection.SelectBeat(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1]);

        Assert.True(TrackTools.RunNewPart(screen, ToolValues.Defaults([])).Success);
        Assert.True(TrackTools.RunNewPart(screen, ToolValues.Defaults([])).Success);

        Assert.Equal(["Lesson 3 - bar 1.gp", "Lesson 3 - bar 1 2.gp"], opened.Select(path => Path.GetFileName(path)));
    }

    [Theory]
    [InlineData("\\title \"Tune\" ", "Tune - bars 1-2.gp")]
    [InlineData("", "Untitled - bars 1-2.gp")]
    public void ASongWithoutAFile_IsNamedAfterItsTitle_WithTheBarsFromTheFirstToTheLast(string title, string expected)
    {
        using var folder = new TempFolder("newparttitle");
        var score = TestSongs.FromAlphaTex(title + ". \\track \"Lead\" :4 1.6 2.6 3.6 4.6 | 5.6 6.6 7.6 8.6 |");

        Assert.Equal("", NewPart.Write(score, [.. Beats(0, 0, 3), .. Beats(0, 1, 0)], folder.Path, new SongSaver(isDemo: false), out string path, out _));

        Assert.Equal(expected, Path.GetFileName(path));
    }

    [Fact]
    public void AVeryLongFileName_IsShortened_AndKeepsItsBars()
    {
        using var folder = new TempFolder("newpartlong");
        var score = TestSongs.FromAlphaTex(Song);
        string openPath = Path.Combine(folder.Path, new string('a', 200) + ".gp");

        string problem = NewPart.Write(score, Beats(0, 1, 0), folder.Path, new SongSaver(isDemo: false), out string path, out _, openPath: openPath);

        Assert.Equal("", problem);
        Assert.StartsWith("aaaaaaaaaa", Path.GetFileName(path), StringComparison.Ordinal);
        Assert.EndsWith("a - bar 2.gp", path, StringComparison.Ordinal);
        Assert.True(Path.GetFullPath(path).Length <= FileNamer.MaxPathLength, path);
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void ATimeSelectionOfTheRoll_NamesItsOwnBars()
    {
        var score = TestSongs.FromAlphaTex(Song);
        const long BarTicks = 3840;
        var options = new RollMidiExportOptions(RollMidiExportRange.TimeSelection);

        var part = RollMidiExport.Build(score, [], new RollTimeRange(BarTicks, 3 * BarTicks), 0, options, out string problem, out var bars);

        Assert.NotNull(part);
        Assert.Equal("", problem);
        Assert.Equal("Tune - bars 2-3.mid", RollMidiExport.SuggestedName("Tune", bars));
    }
}
