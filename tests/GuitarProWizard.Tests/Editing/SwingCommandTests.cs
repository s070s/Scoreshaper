using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace GuitarProWizard.Tests.Editing;

public class SwingCommandTests
{
    private const string Eighths = "\\title \"T\" . \\track \"A\" :8 0.6 2.6 3.6 5.6 0.6 2.6 3.6 5.6 |";
    private const string Sixteenths = "\\title \"T\" . \\track \"A\" :16 0.6 2.6 3.6 5.6 0.6 2.6 3.6 5.6 0.6 2.6 3.6 5.6 0.6 2.6 3.6 5.6 |";

    private static List<SelectedItem> Beats(int count) => [.. Enumerable.Range(0, count).Select(beat => new SelectedItem(NoteCommandTests.Beat(0, beat), null))];

    private static SwingCommand Swing(SwingUnit unit, int amount, int count = 8) => new(Beats(count), unit, amount);

    private static int[] Offsets(Score score) => [.. ScoreFacts.AllNotes(score).Select(note => NotePerformances.Get(note)?.OffsetTicks ?? 0)];

    private static string SaveAs(Score score, string path, out string warning) =>
        new SongSaver(file => { File.Delete(file); return ""; }, _ => true, null, false).Save(score, path, null, out warning);

    [Theory]
    [InlineData(50, 0)]
    [InlineData(60, 96)]
    [InlineData(75, 240)]
    public void Swing_OnlyTheOffBeatEighthsGetTheDelay_50PercentChangesNothing(int amount, int delay)
    {
        var score = TestSongs.FromAlphaTex(Eighths);

        var result = Swing(SwingUnit.Eighth, amount).Apply(score);

        Assert.Equal(delay > 0, result.Success);
        Assert.Equal([0, delay, 0, delay, 0, delay, 0, delay], Offsets(score));
    }

    [Fact]
    public void Swing_ASecondSwingReplacesTheEarlierOne_AndFiftyTakesItAway()
    {
        var score = TestSongs.FromAlphaTex(Eighths);
        Assert.True(Swing(SwingUnit.Eighth, 60).Apply(score).Success);

        Assert.True(Swing(SwingUnit.Eighth, 66).Apply(score).Success);
        Assert.Equal([0, 153, 0, 153, 0, 153, 0, 153], Offsets(score));

        Assert.True(Swing(SwingUnit.Eighth, 50).Apply(score).Success);
        Assert.Equal([0, 0, 0, 0, 0, 0, 0, 0], Offsets(score));
    }

    [Fact]
    public void Swing_ASecondSwingOfTheOtherUnitKeepsTheEarlierDelay()
    {
        var score = TestSongs.FromAlphaTex(Sixteenths);
        Assert.True(Swing(SwingUnit.Eighth, 60, 16).Apply(score).Success);

        Assert.True(Swing(SwingUnit.Sixteenth, 60, 16).Apply(score).Success);

        Assert.Equal([.. Enumerable.Range(0, 16).Select(index => index % 2 == 1 ? 48 : index % 4 == 2 ? 96 : 0)], Offsets(score));
    }

    [Fact]
    public void Swing_SixteenthsDelayTheSecondOfEveryPair_AndTheNotationAndPitchStay()
    {
        var score = TestSongs.FromAlphaTex(Sixteenths);
        var factsBefore = EditTestHelper.NoteFacts(score);

        Assert.True(Swing(SwingUnit.Sixteenth, 60, 16).Apply(score).Success);

        Assert.Equal([.. Enumerable.Range(0, 16).Select(index => index % 2 == 1 ? 48 : 0)], Offsets(score));
        Assert.Equal(factsBefore, EditTestHelper.NoteFacts(score));
    }

    [Fact]
    public void Swing_AddsToTheOffsetTheNoteHas_AndOnlyTouchesTheSelectedNotes()
    {
        var score = TestSongs.FromAlphaTex(Eighths);
        NotePerformances.Set(ScoreFacts.AllNotes(score).ElementAt(1), new NotePerformance(OffsetTicks: 10));

        Assert.True(new SwingCommand([new SelectedItem(NoteCommandTests.Beat(0, 1), null), new SelectedItem(NoteCommandTests.Beat(0, 2), null)], SwingUnit.Eighth, 60).Apply(score).Success);

        Assert.Equal([0, 106, 0, 0, 0, 0, 0, 0], Offsets(score));
    }

    [Fact]
    public void Swing_RefusesWhenNoSelectedNoteIsOffBeat_AndWithNothingSelected()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" :4 0.6 2.6 3.6 5.6 |");

        var result = new SwingCommand(Beats(4), SwingUnit.Eighth, 66).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("No selected note is an off-beat note that swings with this amount.", result.Message);
        Assert.Equal("Nothing is selected.", new SwingCommand([], SwingUnit.Eighth, 66).Apply(score).Message);
    }

    [Theory]
    [InlineData(52, TripletFeel.NoTripletFeel)]
    [InlineData(60, TripletFeel.Triplet8th)]
    [InlineData(67, TripletFeel.Triplet8th)]
    [InlineData(75, TripletFeel.Dotted8th)]
    public void Swing_GuitarProSaveCarriesTheNearestTripletFeel_AndWarnsOnce(int amount, TripletFeel expected)
    {
        using var folder = new TempFolder("swinggp");
        var score = TestSongs.FromAlphaTex(Eighths);
        Assert.True(Swing(SwingUnit.Eighth, amount).Apply(score).Success);
        string path = Path.Combine(folder.Path, "swing.gp");

        Assert.Equal("", SaveAs(score, path, out string warning));

        Assert.Equal(expected, ScoreReader.LoadFile(path).MasterBars[0].TripletFeel);
        Assert.Equal(TripletFeel.NoTripletFeel, score.MasterBars[0].TripletFeel);
        Assert.Equal(1, warning.Split("rounded").Length - 1);
        Assert.Equal(expected != TripletFeel.NoTripletFeel, warning.Contains("triplet-feel mark (1 bar)", StringComparison.Ordinal));
    }

    [Fact]
    public void Swing_SixteenthSwingGivesTheSixteenthTripletFeelInGuitarPro()
    {
        using var folder = new TempFolder("swinggp16");
        var score = TestSongs.FromAlphaTex(Sixteenths);
        Assert.True(Swing(SwingUnit.Sixteenth, 67, 16).Apply(score).Success);
        string path = Path.Combine(folder.Path, "swing16.gp");

        Assert.Equal("", SaveAs(score, path, out _));

        Assert.Equal(TripletFeel.Triplet16th, ScoreReader.LoadFile(path).MasterBars[0].TripletFeel);
    }

    [Fact]
    public void Swing_MidiSaveIsExact_NoTripletFeelIsWritten_AndNoWarning()
    {
        using var folder = new TempFolder("swingmidi");
        var score = TestSongs.FromAlphaTex(Eighths);
        string before = Path.Combine(folder.Path, "before.mid");
        Assert.Equal("", SaveAs(score, before, out _));
        Assert.True(Swing(SwingUnit.Eighth, 60).Apply(score).Success);
        string after = Path.Combine(folder.Path, "after.mid");

        Assert.Equal("", SaveAs(score, after, out string warning));

        Assert.Equal("", warning);
        var startsBefore = MidiFile.Read(before).GetTimedEvents().Where(timed => timed.Event is NoteOnEvent).Select(timed => timed.Time).Order().ToList();
        var startsAfter = MidiFile.Read(after).GetTimedEvents().Where(timed => timed.Event is NoteOnEvent).Select(timed => timed.Time).Order().ToList();
        Assert.Equal([0L, 96, 0, 96, 0, 96, 0, 96], startsAfter.Zip(startsBefore, (later, earlier) => later - earlier));
    }

    [Fact]
    public void Swing_UndoRestoresTheFileAndTheBarMarks()
    {
        var score = TestSongs.FromAlphaTex(Eighths);

        EditTestHelper.AssertUndoRestoresBytes(score, Swing(SwingUnit.Eighth, 66));

        Assert.Null(SwingMarks.Get(score.MasterBars[0]));
        Assert.DoesNotContain(ScoreFacts.AllNotes(score), NotePerformances.Has);
    }
}
