using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Join bars and Split bar (SS-ED4-JOIN-SPLIT): exact note lists before and after, undo and redo, a refusal each, and no key.</summary>
public class BarToolsJoinSplitTests
{
    private const string Header = "\\title \"T\" . ";
    private const string TwoTracks = Header +
        "\\track \"A\" \\ks D :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 | 1.6 1.6 1.6 1.6 | 3.6 3.6 3.6 3.6 | " +
        "\\track \"B\" \\ks A :4 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 | 4.6 4.6 4.6 4.6 | r r r r |";

    private static EditorScreen Open(string alphaTex) => new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    private static EditResult Run(EditorScreen screen, string toolId) => EditorTools.Registry.ForId(toolId)!.Run(screen, new ToolValues());

    private static Dictionary<string, string> Content(EditorScreen screen) => EditTestHelper.SavedContent(screen.Score);

    private static List<Beat> Beats(EditorScreen screen, int track, int bar, int voice = 0) => screen.Score.Tracks[track].Staves[0].Bars[bar].Voices[voice].Beats.ToList();

    /// <summary>Each bar of the track as its beats: "fret" for a note, "r" for a rest, "_" for empty space, with the length of the beat in ticks.</summary>
    private static List<string> Bars(EditorScreen screen, int track) =>
        [.. screen.Score.Tracks[track].Staves[0].Bars.Select(bar => string.Join(" ", bar.Voices[0].Beats.Select(beat =>
            $"{(beat.IsEmpty ? "_" : beat.Notes.Count == 0 ? "r" : ((int)beat.Notes[0].Fret).ToString(CultureInfo.InvariantCulture))}/{(int)beat.DisplayDuration}")))];

    private static void GoToBeat(EditorScreen screen, int bar, int beat)
    {
        screen.Cursor.GoToBar(bar, 0);
        for (int step = 0; step < beat; step++)
        {
            screen.Cursor.NextBeat();
        }
    }

    private static void SelectBars(EditorScreen screen, int first, int last) => screen.Selection.SelectBars(screen.Score, 0, screen.Score.Tracks.Count - 1, first, last);

    // ----- Join bars -----

    [Fact]
    public void Join_MakesTheSelectedBarsOneBar_InEveryTrack_WithExactNotes_AndTheTimeSignaturesAddedUp()
    {
        var screen = Open(TwoTracks);
        var before = Content(screen);
        SelectBars(screen, 0, 1);

        var result = Run(screen, "join-bars");

        Assert.True(result.Success, result.Message);
        Assert.Equal(3, screen.Score.MasterBars.Count);
        Assert.Equal((8, 4), ((int)screen.Score.MasterBars[0].TimeSignatureNumerator, (int)screen.Score.MasterBars[0].TimeSignatureDenominator));
        Assert.Equal(["0/960 2/960 3/960 0/960 5/960 5/960 5/960 5/960", "1/960 1/960 1/960 1/960", "3/960 3/960 3/960 3/960"], Bars(screen, 0));
        Assert.Equal(["2/960 2/960 2/960 2/960 3/960 3/960 3/960 3/960", "4/960 4/960 4/960 4/960", "r/960 r/960 r/960 r/960"], Bars(screen, 1));
        Assert.Equal(7680, screen.Score.MasterBars[0].CalculateDuration());
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Content(screen));
        Assert.Equal(4, screen.Score.MasterBars.Count);
        Assert.True(screen.Redo().Success);
        Assert.Equal(3, screen.Score.MasterBars.Count);
        Assert.Equal("0/960 2/960 3/960 0/960 5/960 5/960 5/960 5/960", Bars(screen, 0)[0]);
    }

    [Fact]
    public void Join_KeepsEmptySpaceAsEmptySpace()
    {
        var screen = Open(Header + "\\track \"A\" :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 | \\track \"B\" :4 2.6 2.6 2.6 2.6 | 3.6 r r 3.6 |");
        Assert.True(screen.Apply(DeleteBeatsCommand.LeaveSpace([new BeatPosition(1, 0, 1, 0, 1), new BeatPosition(1, 0, 1, 0, 2)])).Success);
        Assert.Equal(["2/960 2/960 2/960 2/960", "3/960 _/960 _/960 3/960"], Bars(screen, 1));
        SelectBars(screen, 0, 1);

        var result = Run(screen, "join-bars");

        Assert.True(result.Success, result.Message);
        Assert.Equal(["2/960 2/960 2/960 2/960 3/960 _/960 _/960 3/960"], Bars(screen, 1));
        Assert.True(screen.Undo().Success);
        Assert.Equal(["2/960 2/960 2/960 2/960", "3/960 _/960 _/960 3/960"], Bars(screen, 1));
    }

    [Fact]
    public void Join_IsRefusedForAnotherTimeSignatureARepeatBetweenTheBarsAnotherKeyMoreThanSixteenBeatsOrOneBar_AndChangesNothing()
    {
        string differentTime = Header + "\\track \"A\" :4 0.6 0.6 0.6 0.6 | \\ts 3 4 :4 0.6 0.6 0.6 |";
        string repeatBetween = Header + "\\track \"A\" :4 0.6 0.6 0.6 0.6 | \\ro :4 0.6 0.6 0.6 0.6 | \\rc 2 :4 0.6 0.6 0.6 0.6 |";
        string repeatEndBetween = Header + "\\track \"A\" :4 0.6 0.6 0.6 0.6 | \\rc 2 :4 0.6 0.6 0.6 0.6 | :4 0.6 0.6 0.6 0.6 |";
        string manyBars = Header + "\\track \"A\" " + string.Concat(Enumerable.Repeat(":4 0.6 0.6 0.6 0.6 | ", 5));

        foreach (var (song, last, words) in new[] { (differentTime, 1, "time signature"), (repeatBetween, 2, "repeat"), (repeatEndBetween, 2, "repeat"), (manyBars, 4, "20 beats") })
        {
            var screen = Open(song);
            var before = Content(screen);
            SelectBars(screen, 0, last);

            var result = Run(screen, "join-bars");

            Assert.False(result.Success);
            Assert.Contains(words, result.Message, StringComparison.Ordinal);
            Assert.Equal(0, screen.History.UndoSteps);
            Assert.Equal(before, Content(screen));
        }

        var oneBar = Open(TwoTracks);
        SelectBars(oneBar, 1, 1);
        Assert.Contains("two or more bars", Run(oneBar, "join-bars").Message, StringComparison.Ordinal);
        Assert.Contains("two or more bars", Run(Open(TwoTracks), "join-bars").Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Join_MovesTheRepeatEndAndTheTempoChangeOfALaterBar_ToTheirTimeInTheJoinedBar()
    {
        var screen = Open(Header + "\\track \"A\" \\tempo 100 :4 0.6 0.6 0.6 0.6 | \\tempo 140 \\rc 2 :4 0.6 0.6 0.6 0.6 |");
        SelectBars(screen, 0, 1);

        Assert.True(Run(screen, "join-bars").Success);

        var joined = screen.Score.MasterBars[0];
        Assert.Equal(2, joined.RepeatCount);
        Assert.Equal([0.0, 0.5], joined.TempoAutomations.Select(tempo => tempo.RatioPosition).Order());
        Assert.Equal([100.0, 140.0], joined.TempoAutomations.Select(tempo => tempo.Value).Order());
        Assert.True(screen.Undo().Success);
        Assert.Equal(0, screen.Score.MasterBars[0].RepeatCount);
        Assert.Equal([0.0], screen.Score.MasterBars[0].TempoAutomations.Select(tempo => tempo.RatioPosition));
        Assert.Equal(2, screen.Score.MasterBars[1].RepeatCount);
    }

    // ----- Split bar -----

    [Fact]
    public void Split_CutsTheBarInFrontOfTheCursor_InEveryTrack_WithExactNotes_AndTheSecondBarKeepsTheKeyOnEveryTrack()
    {
        var screen = Open(TwoTracks);
        var before = Content(screen);
        GoToBeat(screen, 0, 2);

        var result = Run(screen, "split-bar");

        Assert.True(result.Success, result.Message);
        Assert.Equal(5, screen.Score.MasterBars.Count);
        Assert.Equal([(2, 4), (2, 4), (4, 4)], screen.Score.MasterBars.Take(3).Select(bar => ((int)bar.TimeSignatureNumerator, (int)bar.TimeSignatureDenominator)));
        Assert.Equal(["0/960 2/960", "3/960 0/960", "5/960 5/960 5/960 5/960", "1/960 1/960 1/960 1/960", "3/960 3/960 3/960 3/960"], Bars(screen, 0));
        Assert.Equal(["2/960 2/960", "2/960 2/960", "3/960 3/960 3/960 3/960", "4/960 4/960 4/960 4/960", "r/960 r/960 r/960 r/960"], Bars(screen, 1));
        Assert.All(screen.Score.Tracks, track => Assert.Equal(track.Staves[0].Bars[0].KeySignature, track.Staves[0].Bars[1].KeySignature));
        Assert.Equal([KeySignature.D, KeySignature.A], screen.Score.Tracks.Select(track => track.Staves[0].Bars[1].KeySignature));
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Content(screen));
        Assert.True(screen.Redo().Success);
        Assert.Equal(5, screen.Score.MasterBars.Count);
    }

    [Fact]
    public void Split_CutsARestThatCrossesTheCut_IntoTwo_AndEmptySpaceStaysEmptySpace()
    {
        var screen = Open(Header + "\\track \"A\" :4 0.6 2.6 3.6 0.6 | \\track \"B\" :2 r :4 2.6 2.6 | \\track \"C\" :1 r |");
        Assert.True(screen.Apply(DeleteBeatsCommand.LeaveSpace([new BeatPosition(2, 0, 0, 0, 0)])).Success);
        GoToBeat(screen, 0, 1);

        var result = Run(screen, "split-bar");

        Assert.True(result.Success, result.Message);
        Assert.Equal([(1, 4), (3, 4)], screen.Score.MasterBars.Select(bar => ((int)bar.TimeSignatureNumerator, (int)bar.TimeSignatureDenominator)));
        Assert.Equal(["r/960", "r/960 2/960 2/960"], Bars(screen, 1));
        Assert.Equal(["_/960", "_/2880"], Bars(screen, 2));
        Assert.True(screen.Undo().Success);
        Assert.Equal(["r/1920 2/960 2/960"], Bars(screen, 1));
        Assert.Equal(["_/3840"], Bars(screen, 2));
    }

    [Fact]
    public void Split_IsRefusedForANoteOrTupletAcrossTheCutAPickupTheFirstBeatOrATieIntoTheNextBar_AndChangesNothing()
    {
        string noteAcross = Header + "\\track \"A\" :4 0.6 2.6 3.6 0.6 | 1.6 1.6 1.6 1.6 | \\track \"B\" :2 2.6 3.6 | 1.6 1.6 |";
        string tupletAcross = Header + "\\track \"A\" :4 0.6 :8 2.6 {tu 3} 3.6 {tu 3} 0.6 {tu 3} :4 0.6 0.6 | \\track \"B\" :4 2.6 :8 3.6 {tu 3} 3.6 {tu 3} 3.6 {tu 3} :4 2.6 2.6 |";
        string tieAcross = Header + "\\track \"A\" :4 0.6 2.6 3.6 0.6 | -.6 2.6 3.6 0.6 |";
        foreach (var (song, beat, words) in new[] { (noteAcross, 1, "passes the place"), (tupletAcross, 2, "tuplet"), (TwoTracks, 0, "second or a later beat"), (tieAcross, 2, "tie") })
        {
            var screen = Open(song);
            GoToBeat(screen, 0, beat);
            var before = Content(screen);

            var result = Run(screen, "split-bar");

            Assert.False(result.Success, song);
            Assert.Contains(words, result.Message, StringComparison.Ordinal);
            Assert.Equal(0, screen.History.UndoSteps);
            Assert.Equal(before, Content(screen));
        }
    }

    [Fact]
    public void BothTools_AreInTheBarsAndRepeatsGroup_WithNoKeys()
    {
        foreach (string id in new[] { "join-bars", "split-bar" })
        {
            var tool = EditorTools.Registry.ForId(id)!;
            Assert.Equal(BarTools.Group, tool.Group);
            Assert.Equal("", EditorKeys.ShortcutOf(tool.Action));
        }
    }
}
