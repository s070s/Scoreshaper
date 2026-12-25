using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A beat put into the middle of a crescendo or an 8va line belongs to the line (R11-M12-003); at the end of a line the line does not grow.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class RunningMarksTests
{
    private const string TwoBars = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |";
    private const string DottedBars = "\\title \"T\" . \\track \"G\" :4 5.6{d} 6.6.8 7.6.4 8.6.4 | 5.6 6.6 7.6 8.6 |";
    private const string HalfBars = "\\title \"T\" . \\track \"G\" :2 5.6 6.6 | 7.6 8.6 |";
    private const string DrumBars = "\\title \"T\" . \\track \"D\" \\instrument percussion :4 38 38 38 38 | 38 38 38 38 |";

    private static SelectedItem Item(int bar, int beat) => new(Beat(bar, beat), null);

    private static List<Beat> Beats(Score score) => [.. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats)];

    private static bool IsMarked(Beat beat, bool isOctave) => isOctave ? beat.Ottava == Ottavia._8va : beat.Crescendo == CrescendoType.Crescendo;

    /// <summary>One "x" for a beat on the line and one "-" for a beat off it, in time order.</summary>
    private static string Marks(Score score, bool isOctave) => string.Concat(Beats(score).Select(beat => IsMarked(beat, isOctave) ? "x" : "-"));

    /// <summary>Draws the line from the first to the last beat, as the menu does.</summary>
    private static Score WithLine(string song, bool isOctave, SelectedItem first, SelectedItem last)
    {
        var score = TestSongs.FromAlphaTex(song);
        IEditCommand line = isOctave ? new OctaveLineCommand([first, last], Ottavia._8va) : new HairpinCommand([first, last], CrescendoType.Crescendo);
        Assert.True(line.Apply(score).Success);
        return score;
    }

    /// <summary>Runs the step, checks that the line is one piece of so many beats, then that one Undo gives the same bytes.</summary>
    private static void AssertOneLine(Score score, bool isOctave, IEditCommand step, int beatsOnTheLine)
    {
        var before = EditTestHelper.SavedContent(score);
        var history = new EditHistory(score);

        var result = history.Do(step);

        Assert.True(result.Success, result.Message);
        string marks = Marks(score, isOctave);
        Assert.Equal(new string('x', beatsOnTheLine).PadRight(marks.Length, '-'), marks);
        history.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    [InlineData(false, 3)]
    [InlineData(true, 3)]
    public void AShorterNote_LeavesOneLine_AlsoAcrossABarLine(bool isOctave, int beat)
    {
        var score = WithLine(TwoBars, isOctave, Item(0, 0), Item(1, 1));

        AssertOneLine(score, isOctave, new SetLengthCommand([Beat(0, beat)], Duration.Eighth), 7);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADotTakenOff_LeavesOneLine(bool isOctave)
    {
        var score = WithLine(DottedBars, isOctave, Item(0, 0), Item(1, 1));

        AssertOneLine(score, isOctave, new DotCommand([Beat(0, 0)], 0), 7);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ABeatPutInInInsertMode_LeavesOneLine(bool isOctave)
    {
        var score = WithLine(TwoBars, isOctave, Item(0, 0), Item(1, 1));

        AssertOneLine(score, isOctave, new InsertBeatCommand(Beat(0, 2), Duration.Quarter), 7);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APushThatPadsABarWithARest_LeavesOneLine(bool isOctave)
    {
        var score = WithLine(HalfBars, isOctave, Item(0, 0), Item(1, 0));

        // The new quarter rest and the rest that pads bar 1 both lie between notes of the line.
        AssertOneLine(score, isOctave, new InsertBeatCommand(Beat(0, 1), Duration.Quarter), 5);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AGraceNote_LeavesOneLine(bool isOctave)
    {
        var score = WithLine(TwoBars, isOctave, Item(0, 0), Item(1, 1));

        AssertOneLine(score, isOctave, new GraceNoteCommand([Item(0, 1)]), 7);
    }

    [Fact]
    public void AFlam_LeavesOneHairpin()
    {
        var score = WithLine(DrumBars, isOctave: false, Item(0, 0), Item(1, 1));

        AssertOneLine(score, isOctave: false, new FlamCommand([Item(0, 1)], isOn: true), 7);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MoveToVoice_LeavesOneLineInTheOldVoice(bool isOctave)
    {
        var score = WithLine(TwoBars, isOctave, Item(0, 0), Item(1, 1));

        AssertOneLine(score, isOctave, new MoveToVoiceCommand([Item(0, 1), Item(0, 2)], 2), 6);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ANoteTypedOnTheNewRest_IsOnTheLine(bool isOctave)
    {
        var score = WithLine(TwoBars, isOctave, Item(0, 0), Item(1, 1));
        Assert.True(new SetLengthCommand([Beat(0, 1)], Duration.Eighth).Apply(score).Success);

        Assert.True(new SetFretCommand(Beat(0, 2), LowestString, 3).Apply(score).Success);

        Assert.True(IsMarked(Beats(score)[2], isOctave));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AShorterLastNoteOfTheLine_DoesNotMakeItLonger(bool isOctave)
    {
        var score = WithLine(TwoBars, isOctave, Item(0, 0), Item(0, 2));

        AssertOneLine(score, isOctave, new SetLengthCommand([Beat(0, 2)], Duration.Eighth), 3);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ABeatPutInAfterTheLine_DoesNotMakeItLonger(bool isOctave)
    {
        var score = WithLine(TwoBars, isOctave, Item(0, 0), Item(0, 2));

        AssertOneLine(score, isOctave, new InsertBeatCommand(Beat(0, 3), Duration.Quarter), 3);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AGraceNoteBeforeTheNoteAfterTheLine_DoesNotMakeItLonger(bool isOctave)
    {
        var score = WithLine(TwoBars, isOctave, Item(0, 0), Item(0, 2));

        AssertOneLine(score, isOctave, new GraceNoteCommand([Item(0, 3)]), 3);
    }

    [Fact]
    public void AFlamBeforeTheHitAfterTheLine_DoesNotMakeItLonger()
    {
        var score = WithLine(DrumBars, isOctave: false, Item(0, 0), Item(0, 2));

        AssertOneLine(score, isOctave: false, new FlamCommand([Item(0, 3)], isOn: true), 3);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MoveToVoiceOfTheLastNoteOfTheLine_DoesNotMakeItLonger(bool isOctave)
    {
        var score = WithLine(TwoBars, isOctave, Item(0, 0), Item(0, 2));

        AssertOneLine(score, isOctave, new MoveToVoiceCommand([Item(0, 2)], 2), 2);
    }

    [Fact]
    public void UnderACrescendo_TheNotesStillGetLouderOneByOne_AfterOneIsMadeShorter()
    {
        var score = WithLine("\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | r.1 |", isOctave: false, Item(0, 0), Item(0, 3));

        Assert.True(new SetLengthCommand([Beat(0, 1)], Duration.Eighth).Apply(score).Success);

        var played = MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes()
            .OrderBy(note => note.Time).Select(note => (int)note.Velocity).ToList();
        Assert.Equal(4, played.Count);
        Assert.All(played.Zip(played.Skip(1)), pair => Assert.True(pair.Second > pair.First, string.Join(",", played)));
    }
}
