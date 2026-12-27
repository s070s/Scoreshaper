using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Tuplet groups and grace notes move whole (or as two halves) with Repeat selected, Half/double time, Rhythmic displacement and Close gaps.</summary>
[Collection(AlphaTabCollection.Name)]
public class MovedGroupsTests
{
    private const int Eighth = 480;
    private const int Quarter = 960;
    private const string Header = "\\title \"T\" . \\track \"A\" ";
    private const string Triplet = "2.6.8{tu 3} 3.6.8{tu 3} 4.6.8{tu 3}";
    private const string Septuplet = "1.5.16{tu 7} 2.5.16{tu 7} 3.5.16{tu 7} 4.5.16{tu 7} 5.5.16{tu 7} 6.5.16{tu 7} 7.5.16{tu 7}";
    private const string Ninth = "1.5.32{tu 9} 2.5.32{tu 9} 3.5.32{tu 9} 4.5.32{tu 9} 5.5.32{tu 9} 6.5.32{tu 9} 7.5.32{tu 9} 8.5.32{tu 9} 9.5.32{tu 9}";

    /// <summary>The bar's beats as "fret/duration" ("r" for a rest), with "~" before a tied note, "t" for a tuplet and "g" for a grace note.</summary>
    private static string Bar(Score score, int bar, int voice = 0, int track = 0) =>
        string.Join(" ", score.Tracks[track].Staves[0].Bars[bar].Voices[voice].Beats.Select(Describe));

    private static string Describe(Beat beat)
    {
        string note = beat.Notes.Count == 0 ? "r" : $"{(beat.Notes[0].IsTieDestination ? "~" : "")}{(int)beat.Notes[0].Fret}";
        string tuplet = beat.TupletNumerator > 1 ? "t" : "";
        string grace = beat.GraceType != GraceType.None ? "g" : "";
        return $"{note}/{(int)beat.Duration}{tuplet}{grace}";
    }

    private static List<SelectedItem> Beats(int bar, int from, int to, int track = 0, int voice = 0) =>
        [.. Enumerable.Range(from, to - from + 1).Select(beat => new SelectedItem(new BeatPosition(track, 0, bar, voice, beat), null))];

    private static void AssertSound(Score score)
    {
        Assert.Empty(BarRules.FindLengthProblems(score));
        var voices = score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices);
        Assert.All(voices.SelectMany(voice => TupletGroups.Of(voice.Beats)),
            group => Assert.True(TupletGroups.IsComplete([.. group.Where(beat => beat.GraceType == GraceType.None)])));
    }

    /// <summary>Applies on a fresh song, checks bars and groups, then Undo gives the same content and Redo the same result again.</summary>
    private static Score Applied(string song, IEditCommand command)
    {
        var score = TestSongs.FromAlphaTex(song);
        var history = new EditHistory(score);
        var before = EditTestHelper.SavedContent(score);
        var result = history.Do(command);
        Assert.True(result.Success, result.Message);
        AssertSound(score);
        var after = EditTestHelper.SavedContent(score);
        Assert.True(history.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.True(history.Redo().Success);
        Assert.Equal(after, EditTestHelper.SavedContent(score));
        return score;
    }

    private static List<long> MidiStarts(Score score) =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes().Select(note => note.Time).Order()];

    [Fact]
    public void Repeat_MovesATripletASeptupletAndAGraceNoteInLaterBarsOneBarOn()
    {
        string song = Header + $":4 1.6 2.6 3.6 4.6 | {Triplet} 5.6.4 6.6.4 7.6.4 | {Septuplet} 8.6.4 9.6.4 10.6.4 | 1.4.32{{gr}} 2.4.4 3.4.4 4.4.4 5.4.4 |";
        var original = TestSongs.FromAlphaTex(song);

        var score = Applied(song, new RepeatSelectedCommand(Beats(0, 0, 3), 1));

        Assert.Equal(5, score.MasterBars.Count);
        Assert.Equal(Bar(original, 0), Bar(score, 1));
        Assert.Equal(Bar(original, 1), Bar(score, 2));
        Assert.Equal(Bar(original, 2), Bar(score, 3));
        Assert.Equal(Bar(original, 3), Bar(score, 4));
        Assert.Equal(ScoreFacts.AllNotes(original).Count() + 4, ScoreFacts.AllNotes(score).Count());
    }

    [Theory]
    [InlineData(Septuplet, 7)]
    [InlineData(Ninth, 9)]
    public void Repeat_CountsAGroupBeforeTheSelectionAtItsExactLength(string group, int notes)
    {
        var score = Applied(Header + $"{group} 1.6.4 2.6.4 3.6.4 |", new RepeatSelectedCommand(Beats(0, notes, notes + 2), 1));

        Assert.Equal("1/4 2/4 3/4 r/4", Bar(score, 1));
        Assert.EndsWith("1/4 2/4 3/4", Bar(score, 0));
    }

    [Fact]
    public void Repeat_RefusesWhenATripletWouldLieOverABarLine()
    {
        AssertRefused(Header + ":4 1.6 2.6 3.6 4.6 | 5.6.4 6.6.4 7.6.4{tu 3} 8.6.4{tu 3} 9.6.4{tu 3} |", new RepeatSelectedCommand(Beats(0, 0, 0), 1),
            "The music after the selection has to move, and a tuplet in bar 2 of A is in the way of a new bar line, so nothing was changed: make its notes plain first.");
    }

    [Fact]
    public void Repeat_RefusesPartOfATripletAndANoteWithoutItsGraceNote()
    {
        AssertRefused(Header + $"{Triplet} 5.6.4 6.6.4 7.6.4 |", new RepeatSelectedCommand(Beats(0, 1, 3), 1),
            "The selection has only part of a tuplet in bar 1 of A, so nothing was changed: select the whole tuplet.");
        AssertRefused(Header + ":4 1.6 3.6.32{gr} 2.6.4 3.6.4 4.6.4 |", new RepeatSelectedCommand(Beats(0, 2, 4), 1),
            "The selection has only one of a grace note and its note in bar 1 of A, so nothing was changed: select both.");
    }

    [Fact]
    public void Repeat_KeepsVoiceTwoItsGraceNoteAndTheHammerOnAndTieOfTheMovedMusic()
    {
        string song = Header + ":4 1.1 2.1 3.1 4.1 | 5.1{h}.4 7.1.4 -.1.4 8.1.4 | \\voice 3.6.4 3.6.4 3.6.4 3.6.4 | 4.6.32{gr} 5.6.4 6.6.4 7.6.4 8.6.4 |";

        var score = Applied(song, new RepeatSelectedCommand([.. Beats(0, 0, 3), .. Beats(0, 0, 3, voice: 1)], 1));

        Assert.Equal("4/8g 5/4 6/4 7/4 8/4", Bar(score, 2, voice: 1));
        var moved = score.Tracks[0].Staves[0].Bars[2].Voices[0].Beats;
        Assert.Same(moved[1].Notes[0], moved[0].Notes[0].HammerPullDestination);
        Assert.Same(moved[1].Notes[0], moved[2].Notes[0].TieOrigin);
    }

    [Fact]
    public void Repeat_MovesTripletsOnBothStaves()
    {
        const string song = "\\title \"P\" . \\track \"Piano\" \\instrument 0 :4 c5 c3 e4 g2 | :8 c5{tu 3} c3{tu 3} e4{tu 3} :4 g2 c5 c3 |";
        var score = TestSongs.FromAlphaTex(song);
        Assert.True(new SetStavesCommand(0, true).Apply(score).Success);
        int notes = ScoreFacts.AllNotes(score).Count();
        var selected = Enumerable.Range(0, 2).SelectMany(staff => Enumerable.Range(0, 4).Select(beat => new SelectedItem(new BeatPosition(0, staff, 0, 0, beat), null))).ToList();

        var result = new RepeatSelectedCommand(selected, 1).Apply(score);

        Assert.True(result.Success, result.Message);
        AssertSound(score);
        Assert.Equal(notes + 4, ScoreFacts.AllNotes(score).Count());
        Assert.Equal(3, score.MasterBars.Count);
    }

    [Fact]
    public void HalfTime_MovesATripletTwoBarsLaterAsOnePiece()
    {
        string song = Header + $":4 1.6 2.6 3.6 4.6 | 5.6 6.6 7.6 8.6 | {Septuplet} 8.6.4 9.6.4 r.4 |";

        var score = Applied(song, new HalfDoubleCommand(Beats(0, 0, 0), true));

        Assert.Equal("1/2 2/4 3/4", Bar(score, 0));
        Assert.Equal("4/4 5/4 6/4 7/4", Bar(score, 1));
        Assert.StartsWith("8/4 1/16t 2/16t", Bar(score, 2));
        Assert.EndsWith("7/16t 8/4 9/4", Bar(score, 2));
    }

    [Fact]
    public void DoubleTime_KeepsAGraceNoteWithItsNote()
    {
        var score = Applied(Header + ":4 1.6 2.6 3.6.32{gr} 4.6.4 5.6.4 |", new HalfDoubleCommand(Beats(0, 0, 0), false));

        Assert.Equal("1/8 2/4 3/8g 4/4 5/4 r/8", Bar(score, 0));
    }

    [Theory]
    [InlineData(Quarter, "4/4 1/4 2/8t 3/8t 4/8t 3/4")]
    [InlineData(-Quarter, "2/8t 3/8t 4/8t 3/4 4/4 1/4")]
    public void Displace_MovesATripletWholeInsideABar(int shift, string expected)
    {
        var score = Applied(Header + $"1.6.4 {Triplet} 3.6.4 4.6.4 |", new DisplaceCommand(Beats(0, 0, 5), shift, DisplaceEdge.Wrap));

        Assert.Equal(expected, Bar(score, 0));
    }

    [Fact]
    public void Displace_AnEighthOverABarLineInTheMiddleOfATripletWritesTwoGroupsTied()
    {
        string song = Header + $":4 1.6 5.6 6.6 {Triplet} | 7.6.4 8.6.4 9.6.4 r.4 |";

        var score = Applied(song, new DisplaceCommand([.. Beats(0, 0, 5), .. Beats(1, 0, 3)], Eighth, DisplaceEdge.Cut));

        Assert.Equal("r/8 1/4 5/4 6/4 2/8t 3/16t", Bar(score, 0));
        Assert.Equal("~3/16t 4/8t 7/4 8/4 9/4 r/8", Bar(score, 1));
    }

    [Theory]
    [InlineData(Eighth, DisplaceEdge.Wrap, "3/16t 4/8t 1/4 5/4 6/4 2/8t 3/16t")]
    [InlineData(Eighth, DisplaceEdge.Cut, "r/8 1/4 5/4 6/4 2/8t 3/16t")]
    public void Displace_ATripletHalfPastTheEndIsStruckAgainAtTheStartOrCutOff(int shift, DisplaceEdge edge, string expected)
    {
        var score = Applied(Header + $":4 1.6 5.6 6.6 {Triplet} |", new DisplaceCommand(Beats(0, 0, 5), shift, edge));

        Assert.Equal(expected, Bar(score, 0));
    }

    [Fact]
    public void Displace_EarlierWithCutKeepsTheHalfOfATripletThatStaysInside_AndDropsAGroupWhollyPastTheEdge()
    {
        string song = Header + $"{Triplet} 1.6.4 5.6.4 6.6.4 |";

        var half = Applied(song, new DisplaceCommand(Beats(0, 0, 5), -Eighth, DisplaceEdge.Cut));
        var gone = Applied(song, new DisplaceCommand(Beats(0, 0, 5), -Quarter, DisplaceEdge.Cut));

        Assert.Equal("3/16t 4/8t 1/4 5/4 6/4 r/8", Bar(half, 0));
        Assert.Equal("1/4 5/4 6/4 r/4", Bar(gone, 0));
    }

    [Fact]
    public void Displace_ASeptupletOverABarLineInItsMiddleWritesTwoGroups()
    {
        string song = Header + $":4 1.6 2.6 3.6 {Septuplet} | 8.6.4 9.6.4 10.6.4 r.4 |";

        var score = Applied(song, new DisplaceCommand([.. Beats(0, 0, 9), .. Beats(1, 0, 3)], Eighth, DisplaceEdge.Cut));

        Assert.Equal("r/8 1/4 2/4 3/4 1/16t 2/16t 3/16t 4/32t", Bar(score, 0));
        Assert.StartsWith("~4/32t 5/16t 6/16t 7/16t 8/4", Bar(score, 1));
    }

    [Fact]
    public void Displace_RefusesAnEdgeElsewhereInATripletAndASelectionInsideOne()
    {
        string song = Header + $":4 1.6 5.6 6.6 {Triplet} |";

        AssertRefused(song, new DisplaceCommand(Beats(0, 0, 5), 240, DisplaceEdge.Wrap),
            "A tuplet in bar 1 of A would be cut at the edge of the selection, so nothing was changed: use another shift, or select more music.");
        AssertRefused(song, new DisplaceCommand(Beats(0, 0, 4), Eighth, DisplaceEdge.Wrap),
            "The selection has only part of a tuplet in bar 1 of A, so nothing was changed: select the whole tuplet.");
        AssertRefused(Header + $":4 1.6 5.6 6.6 {Triplet} | 7.6.4 8.6.4 9.6.4 r.4 |", new DisplaceCommand([.. Beats(0, 0, 5), .. Beats(1, 0, 3)], 240, DisplaceEdge.Cut),
            "A tuplet in bar 1 of A would be cut by a new bar line, so nothing was changed: move or delete it first.");
    }

    [Fact]
    public void Displace_AGraceNoteAtTheStartOfTheRangeGoesWithItsNote()
    {
        var score = Applied(Header + "3.6.32{gr} 1.6.4 2.6.4 4.6.4 5.6.4 |", new DisplaceCommand(Beats(0, 0, 4), Quarter, DisplaceEdge.Wrap));

        Assert.Equal("5/4 3/8g 1/4 2/4 4/4", Bar(score, 0));
    }

    [Fact]
    public void Displace_TwoTracksOfWhichOneHasTriplets_BothSoundExactlyAQuarterLater()
    {
        string song = Header + $":4 1.6 {Triplet} 3.6.4 r.4 | \\track \"B\" :4 1.5 2.5 3.5 r |";
        var before = MidiStarts(TestSongs.FromAlphaTex(song));

        var score = Applied(song, new DisplaceCommand([.. Beats(0, 0, 5), .. Beats(0, 0, 3, track: 1)], Quarter, DisplaceEdge.Cut));

        var after = MidiStarts(score);
        Assert.Equal(before.Count, after.Count);
        Assert.All(before.Zip(after), pair => Assert.InRange(pair.Second - pair.First, Quarter - 2, Quarter + 2));
    }

    [Fact]
    public void CloseGaps_ClosesTheRestBeforeATriplet_ButNotTheOneInsideIt()
    {
        string song = Header + ":4 1.6 r.4 r.8{tu 3} 3.6.8{tu 3} 4.6.8{tu 3} 5.6.4 |";

        var score = Applied(song, new CloseGapsCommand(Beats(0, 0, 5)));

        Assert.Equal("1/4 r/8t 3/8t 4/8t 5/4 r/4", Bar(score, 0));
    }

    [Fact]
    public void CloseGaps_ATripletThatArrivesOverABarLineInItsMiddleIsWrittenAsTwoGroups()
    {
        string song = Header + $":4 1.6 2.6 3.6 r.8 5.6.8 | {Triplet} 7.6.4 8.6.4 9.6.4 |";

        var score = Applied(song, new CloseGapsCommand(Beats(0, 0, 4)));

        Assert.Equal("1/4 2/4 3/4 5/8 2/8t 3/16t", Bar(score, 0));
        Assert.Equal("~3/16t 4/8t 7/4 8/4 9/4 r/8", Bar(score, 1));
    }
}
