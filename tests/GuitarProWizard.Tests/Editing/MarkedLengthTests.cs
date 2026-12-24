using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Playback;
using GuitarProWizard.Core.Export;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A palm mute, dead note, staccato, let ring or legato slide decides how long a note sounds; the tools that shape a length leave such a note's.</summary>
public class MarkedLengthTests
{
    private static Score Tex(string bars) => TestSongs.FromAlphaTex("\\title \"T\" . " + bars);

    // Palm mute, dead note, staccato, let ring and, last, a plain note; all different pitches.
    private const string Marked = ":8 5.6{pm} x.4 7.4{st} 5.3{lr} 3.6 r r r |";
    private const int MarkedNotes = 4;

    private static List<SelectedItem> Beats(int count) => [.. Enumerable.Range(0, count).Select(beat => new SelectedItem(Beat(0, beat), null))];

    private static IEditCommand Tool(string name, List<SelectedItem> items) => name switch
    {
        "humanize" => new HumanizeCommand(items, 10, 15, 20, 7),
        "length" => new RandomizeCommand(items, new RandomizeSettings(LengthPercent: 40), 7),
        "velocity" => new RandomizeCommand(items, new RandomizeSettings(VelocityPoints: 20), 7),
        "starts" => new RandomizeCommand(items, new RandomizeSettings(StartTicks: 40), 7),
        "ends" => new RandomizeCommand(items, new RandomizeSettings(EndTicks: 40), 7),
        "quantize" => new QuantizeCommand(items, new QuantizeSettings(QuantizeGrid.Ticks("1/4"), 100, IncludeEnds: true)),
        _ => new ChangeDurationCommand(items, true, 50, true),
    };

    private static List<NotePerformance?> Values(Score score) => [.. ScoreFacts.AllNotes(score).Select(NotePerformances.Get)];

    private static List<long> Lengths(Score score) =>
        [.. SoundProbe.NotesOfFile(MidiWriter.ToBytes(score)).OrderBy(note => note.Key).Select(note => note.LengthTicks)];

    /// <summary>A song whose notes all start a little late, so Quantize has something to move.</summary>
    private static Score Late(string song)
    {
        var score = Tex(song);
        foreach (var note in ScoreFacts.AllNotes(score))
        {
            NotePerformances.Set(note, new NotePerformance(OffsetTicks: 25));
        }

        return score;
    }

    [Theory]
    [InlineData("humanize")]
    [InlineData("length")]
    [InlineData("velocity")]
    [InlineData("starts")]
    [InlineData("ends")]
    [InlineData("quantize")]
    [InlineData("percent")]
    public void Tool_LeavesTheLengthOfAMarkedNote_AndOneUndoPutsAllBack(string name)
    {
        var score = Late(Marked);
        var before = Values(score);
        var lengthsBefore = Lengths(score);
        var command = Tool(name, Beats(MarkedNotes + 1));

        var result = command.Apply(score);

        Assert.True(result.Success || name == "percent", result.Message);
        Assert.All(ScoreFacts.AllNotes(score).Take(MarkedNotes), note => Assert.Null(NotePerformances.Get(note)?.LengthTicks));
        // 3.6 is the lowest key and so first; the marked notes are the others.
        Assert.Equal(lengthsBefore.Skip(1), Lengths(score).Skip(1));
        if (name is "length" or "percent")
        {
            Assert.NotNull(NotePerformances.Get(ScoreFacts.AllNotes(score).Last())!.LengthTicks);
        }

        if (result.Success)
        {
            command.Undo(score);
        }

        Assert.Equal(before, Values(score));
    }

    [Fact]
    public void GuitarProSave_AfterHumanize_AddsNoLetRingToAMutedOrStaccatoNote()
    {
        using var folder = new TempFolder("markedgp");
        var score = Tex(Marked);
        Assert.True(Tool("humanize", Beats(MarkedNotes)).Apply(score).Success);
        string path = Path.Combine(folder.Path, "marked.gp");

        Assert.Equal("", new SongSaver(file => { File.Delete(file); return ""; }, _ => true, null, false).Save(score, path, null, out _));

        Assert.All(ScoreFacts.AllNotes(ScoreReader.LoadFile(path)).Take(MarkedNotes - 1), note => Assert.False(note.IsLetRing));
    }

    [Fact]
    public void SetToALength_StillSetsTheLengthOfAMutedNote()
    {
        var score = Tex(Marked);

        Assert.True(new ChangeDurationCommand(Beats(1), false, 240, true).Apply(score).Success);

        Assert.Equal(240, NotePerformances.Get(ScoreFacts.AllNotes(score).First())!.LengthTicks);
    }

    [Theory]
    [InlineData(":4 5.3{sl} 7.3 r r |", 2)]
    [InlineData(":4 5.3{sl} 7.3{sl} 9.3 r |", 3)]
    [InlineData(":4 5.3 -.3{sl} 7.3 r |", 3)]
    public void Tool_LeavesTheLengthOfANoteThatSlidesOnLegato(string song, int count)
    {
        foreach (string name in new[] { "humanize", "length", "starts", "ends", "quantize", "percent" })
        {
            var score = Late(song);
            var before = Values(score);
            var lengthsBefore = Lengths(score);
            var command = Tool(name, Beats(count));

            var result = command.Apply(score);

            Assert.Single(lengthsBefore);
            Assert.Null(NotePerformances.Get(ScoreFacts.AllNotes(score).First())?.LengthTicks);
            Assert.Equal(lengthsBefore, Lengths(score));
            if (result.Success)
            {
                command.Undo(score);
            }

            Assert.Equal(before, Values(score));
        }
    }

    [Fact]
    public void Tool_ChangesTheLengthOfAShiftSlideAsBefore()
    {
        var score = Tex(":4 5.3{ss} 7.3 r r |");

        Assert.True(Tool("percent", Beats(2)).Apply(score).Success);

        Assert.All(ScoreFacts.AllNotes(score), note => Assert.Equal(480, NotePerformances.Get(note)!.LengthTicks));
    }
}
