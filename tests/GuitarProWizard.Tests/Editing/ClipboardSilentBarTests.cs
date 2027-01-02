using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A copy keeps the bars in which a voice is silent: the paste counts them and empties the bar it goes to.</summary>
public class ClipboardSilentBarTests
{
    private const string Header = "\\title \"T\" . ";
    private const string Notes = "1.6 2.6 3.6 4.6";
    private const string Old = "7.6 7.6 7.6 7.6";
    private const string Rests = "r r r r";

    private static readonly string NotesText = Quarters(1, 2, 3, 4);
    private static readonly string OldText = Quarters(7, 7, 7, 7);

    private static string Quarters(params int[] frets) => string.Join(" ", frets.Select(fret => $"{fret}/4"));

    /// <summary>The song, with voice 1 of the named bars (track, bar; 0-based) made one empty quarter, as an old file has it.</summary>
    private static Score SongWithEmptyBars(string alphaTex, params (int Track, int Bar)[] emptyBars)
    {
        var score = TestSongs.FromAlphaTex(alphaTex);
        foreach (var (track, bar) in emptyBars)
        {
            var target = score.Tracks[track].Staves[0].Bars[bar];
            target.Voices[0].Beats[0].IsEmpty = true;
            BarRules.Finish([target]);
            Assert.True(target.Voices[0].IsEmpty);
        }

        return score;
    }

    private static List<SelectedItem> WholeBars(Score score, int firstTrack, int lastTrack, int firstBar, int lastBar)
    {
        var selection = new Selection();
        selection.SelectBars(score, firstTrack, lastTrack, firstBar, lastBar);
        return [.. selection.Items];
    }

    private static ClipboardContent Copy(Score score, List<SelectedItem> items)
    {
        var copied = ClipboardContent.Copy(score, items, out string problem);
        Assert.Equal("", problem);
        return copied!;
    }

    /// <summary>One bar as text: a note "fret/length", a rest "r", empty space "-".</summary>
    private static string Bar(Score score, int track, int bar, int voice = 0) =>
        string.Join(" ", score.Tracks[track].Staves[0].Bars[bar].Voices[voice].Beats.Select(beat =>
            beat.IsEmpty ? "-" : beat.Notes.Count == 0 ? "r" : $"{beat.Notes[0].Fret}/{(int)beat.Duration}"));

    /// <summary>Applies the paste, after a check that Undo and Redo give the same songs back, and gives the pasted song.</summary>
    private static Score Pasted(Score score, PasteCommand command)
    {
        EditTestHelper.AssertUndoAndRedo(score, command);
        var result = command.Apply(score);
        Assert.True(result.Success, result.Message);
        return score;
    }

    [Fact]
    public void Paste_OfEmptyBarsBeforeMusic_KeepsTheMusicTwoBarsLater()
    {
        string song = Header + $":4 r | r | {Notes} | {Old} | {Old} | {Old} | {Old} |";
        var score = SongWithEmptyBars(song, (0, 0), (0, 1));
        var copied = Copy(score, WholeBars(score, 0, 0, 0, 2));
        Assert.Equal(3, copied.BarCount);

        var pasted = Pasted(score, new PasteCommand(copied, new BeatPosition(0, 0, 4, 0, 0)));

        Assert.Equal([Rests, Rests, NotesText], Enumerable.Range(4, 3).Select(bar => Bar(pasted, 0, bar)));
    }

    [Fact]
    public void Paste_OfAnEmptyBarInTheMiddleAndAtTheEnd_EmptiesTheOldNotesThere()
    {
        string song = Header + $":4 {Notes} | r | {Notes} | r | {Old} | {Old} | {Old} | {Old} |";
        var score = SongWithEmptyBars(song, (0, 1), (0, 3));

        var pasted = Pasted(score, new PasteCommand(Copy(score, WholeBars(score, 0, 0, 0, 3)), new BeatPosition(0, 0, 4, 0, 0)));

        Assert.Equal([NotesText, Rests, NotesText, Rests], Enumerable.Range(4, 4).Select(bar => Bar(pasted, 0, bar)));
    }

    [Fact]
    public void Paste_PastTheEnd_AddsABarForEveryCopiedEmptyBarToo()
    {
        var score = SongWithEmptyBars(Header + $":4 {Notes} | r | {Old} |", (0, 1));

        var pasted = Pasted(score, new PasteCommand(Copy(score, WholeBars(score, 0, 0, 0, 1)), new BeatPosition(0, 0, 2, 0, 0)));

        Assert.Equal(4, pasted.MasterBars.Count);
        Assert.Equal(NotesText, Bar(pasted, 0, 2));
    }

    [Fact]
    public void Paste_WhenTheFirstTrackIsEmptyInAllCopiedBars_LandsTheMusicOnTheSecondTrack()
    {
        string song = Header + $"\\track \"A\" :4 r | r | {Old} | {Old} | \\track \"B\" :4 {Notes} | {Notes} | {Old} | {Old} |";
        var score = SongWithEmptyBars(song, (0, 0), (0, 1));

        var pasted = Pasted(score, new PasteCommand(Copy(score, WholeBars(score, 0, 1, 0, 1)), new BeatPosition(0, 0, 2, 0, 0)));

        Assert.Equal([Rests, Rests], [Bar(pasted, 0, 2), Bar(pasted, 0, 3)]);
        Assert.Equal([NotesText, NotesText], [Bar(pasted, 1, 2), Bar(pasted, 1, 3)]);
    }

    [Fact]
    public void Paste_ASilentBarOfAGuitarGoesIntoADrumTrackWithoutAPieceOrAStringCheck()
    {
        var from = SongWithEmptyBars(Header + $"\\track \"A\" :4 r | \\track \"B\" :4 {Notes} |", (0, 0));
        var score = TestSongs.FromAlphaTex(Header + $"\\track \"Drums\" \\instrument percussion :4 36 38 36 38 | \\track \"C\" :4 {Old} |");
        var copied = Copy(from, WholeBars(from, 0, 1, 0, 0));
        var cursor = new BeatPosition(0, 0, 0, 0, 0);
        Assert.Null(copied.PieceStaff(score, cursor));

        var pasted = Pasted(score, new PasteCommand(copied, cursor));

        Assert.All(pasted.Tracks[0].Staves[0].Bars[0].Voices[0].Beats, beat => Assert.Empty(beat.Notes));
        Assert.Equal(NotesText, Bar(pasted, 1, 0));
    }

    [Fact]
    public void Copy_OfBarsThatRepeatThePreviousBar_TakesTheNotesTheyPlay()
    {
        var score = SongWithEmptyBars(Header + $":4 {Notes} | r | r | {Old} | {Old} | {Old} |", (0, 1), (0, 2));
        score.Tracks[0].Staves[0].Bars[1].SimileMark = SimileMark.Simple;
        score.Tracks[0].Staves[0].Bars[2].SimileMark = SimileMark.Simple;

        var pasted = Pasted(score, new PasteCommand(Copy(score, WholeBars(score, 0, 0, 0, 2)), new BeatPosition(0, 0, 3, 0, 0)));

        Assert.Equal([NotesText, NotesText, NotesText], Enumerable.Range(3, 3).Select(bar => Bar(pasted, 0, bar)));
    }

    [Fact]
    public void Paste_KeepsASectionMarkerOnItsBarAfterAnEmptyOne()
    {
        var score = SongWithEmptyBars(Header + $":4 r | \\section \"B\" \"Solo\" {Notes} | {Old} | {Old} |", (0, 0));

        var pasted = Pasted(score, new PasteCommand(Copy(score, WholeBars(score, 0, 0, 0, 1)), new BeatPosition(0, 0, 2, 0, 0)));

        Assert.False(pasted.MasterBars[2].IsSectionStart);
        Assert.Equal("Solo", pasted.MasterBars[3].Section?.Text);
    }

    [Fact]
    public void Copy_OfEmptyBarsOnly_SaysToSelectSomething()
    {
        var score = SongWithEmptyBars(Header + ":4 r | r |", (0, 0), (0, 1));

        Assert.Null(ClipboardContent.Copy(score, WholeBars(score, 0, 0, 0, 1), out string problem));
        Assert.Equal("Select notes or rests to copy first.", problem);
    }

    [Fact]
    public void Paste_OfTheNotesAroundAnEmptyBar_LeavesThatBarAsItIs()
    {
        var score = SongWithEmptyBars(Header + $":4 {Notes} | r | {Notes} | {Old} | {Old} | {Old} |", (0, 1));
        var selection = new Selection();
        selection.SelectNotes(ScoreFacts.AllNotes(score).Where(note => note.Beat.Voice.Bar.Index <= 2));

        var pasted = Pasted(score, new PasteCommand(Copy(score, [.. selection.Items]), new BeatPosition(0, 0, 3, 0, 0)));

        Assert.Equal([NotesText, OldText, NotesText], Enumerable.Range(3, 3).Select(bar => Bar(pasted, 0, bar)));
    }

    [Fact]
    public void Paste_OfOneVoiceIntoVoice2_EmptiesVoice2Only()
    {
        string song = Header + $":4 {Notes} | r | {Notes} | {Old} | {Old} | {Old} | \\voice r.1 | r.1 | r.1 | 5.5.2 5.5.2 | 5.5.2 5.5.2 | 5.5.2 5.5.2 |";
        var score = SongWithEmptyBars(song, (0, 1));
        var items = Enumerable.Range(0, 4).Select(beat => new SelectedItem(new BeatPosition(0, 0, 0, 0, beat), null))
            .Append(new SelectedItem(new BeatPosition(0, 0, 1, 0, 0), null))
            .Concat(Enumerable.Range(0, 4).Select(beat => new SelectedItem(new BeatPosition(0, 0, 2, 0, beat), null)))
            .ToList();

        var pasted = Pasted(score, new PasteCommand(Copy(score, items), new BeatPosition(0, 0, 3, 1, 0)));

        Assert.Equal([OldText, OldText, OldText], Enumerable.Range(3, 3).Select(bar => Bar(pasted, 0, bar)));
        Assert.Equal([NotesText, "r r", NotesText], Enumerable.Range(3, 3).Select(bar => Bar(pasted, 0, bar, voice: 1)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Paste_OfMusicThatStandsOnlyInVoice2_IntoOneVoice_LeavesTheOtherAsItIs(int voice)
    {
        string song = Header + $":4 r | r | {Old} | {Old} | \\voice :4 {Notes} | {Notes} | 5.5.2 5.5.2 | 5.5.2 5.5.2 |";
        var score = SongWithEmptyBars(song, (0, 0), (0, 1));
        var items = Enumerable.Range(0, 2)
            .SelectMany(bar => Enumerable.Range(0, 4).Select(beat => new SelectedItem(new BeatPosition(0, 0, bar, 1, beat), null)))
            .ToList();
        string other = voice == 0 ? "5/2 5/2" : OldText;

        var pasted = Pasted(score, new PasteCommand(Copy(score, items), new BeatPosition(0, 0, 2, voice, 0)));

        Assert.Equal([NotesText, NotesText], [Bar(pasted, 0, 2, voice), Bar(pasted, 0, 3, voice)]);
        Assert.Equal([other, other], [Bar(pasted, 0, 2, 1 - voice), Bar(pasted, 0, 3, 1 - voice)]);
    }
}
