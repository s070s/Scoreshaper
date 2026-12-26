using AlphaTab.Model;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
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
        Assert.Equal(Path.Combine(folder.Path, "Tune part.gp"), path);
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

        Assert.Equal(["Tune part.gp", "Tune part 2.gp", "Tune part 3.gp"], new[] { first, second, third }.Select(Path.GetFileName));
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
}
