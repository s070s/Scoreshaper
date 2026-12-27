using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Export;

/// <summary>A crescendo or diminuendo that a part or an exported selection cuts goes on where the line stands in the song.</summary>
[Collection(AlphaTabCollection.Name)]
public class CutHairpinTests
{
    private const string Quarters = "\\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |";
    private const string HeldNote = "\\track \"G\" :1 5.6 | -.6 | -.6 | -.6 |";

    private static SelectedItem Item(int bar, int beat) => new(new BeatPosition(0, 0, bar, 0, beat), null);

    private static Score WithLine(string alphaTex, SelectedItem first, SelectedItem last, CrescendoType type = CrescendoType.Crescendo)
    {
        var score = TestSongs.FromAlphaTex(alphaTex);
        Assert.True(new HairpinCommand([first, last], type).Apply(score).Success);
        return score;
    }

    private static Score Part(Score song, params int[] bars)
    {
        var pool = new BarPool(new ScoreSource(TestSongs.ToGuitarProBytes(song)));
        return ScoreBuilder.Build(pool, bars, [0], new KeepSettings()).Score;
    }

    private static List<int> Velocities(Score score) =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes().OrderBy(note => note.Time).Select(note => (int)note.Velocity)];

    /// <summary>The values of the expression controller below "full", which only a line over a held note writes.</summary>
    private static List<int> Expression(Score score) =>
    [
        .. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetTimedEvents().Select(timed => timed.Event).OfType<ControlChangeEvent>()
            .Where(change => change.ControlNumber == 11 && change.ControlValue != 127).Select(change => (int)change.ControlValue),
    ];

    [Fact]
    public void ALineCutBetweenTwoBars_GivesTheVelocitiesOfTheSong()
    {
        var song = WithLine(Quarters, Item(0, 0), Item(1, 3));
        var whole = Velocities(song);

        Assert.Equal(whole.Take(4), Velocities(Part(song, 0)));
        Assert.Equal(whole.Skip(4), Velocities(Part(song, 1)));
    }

    [Fact]
    public void OneBeatOfALine_AloneInAPart_IsAsLoudAsInTheSong()
    {
        var song = WithLine(Quarters, Item(0, 3), Item(1, 1));

        Assert.Equal(Velocities(song).Take(4), Velocities(Part(song, 0)));
    }

    [Fact]
    public void ExportOfTheSecondBar_HasItsLastFourVelocities()
    {
        var song = WithLine(Quarters, Item(0, 0), Item(1, 3));

        var part = NewPart.Build(song, [Item(1, 0), Item(1, 1), Item(1, 2), Item(1, 3)], out string problem);

        Assert.Equal("", problem);
        Assert.Equal(Velocities(song).Skip(4), Velocities(part!));
    }

    [Fact]
    public void TheWholeSong_IsPlayedAsBefore()
    {
        var song = WithLine(HeldNote, Item(0, 0), Item(3, 0));
        byte[] bytes = TestSongs.ToGuitarProBytes(song);

        var remembered = new BarPool(new ScoreSource(bytes)).Template;

        Assert.Equal(MidiWriter.ToBytes(ScoreReader.Load(bytes)), MidiWriter.ToBytes(remembered));
    }

    // 95 is the softest value, 127 full: a quarter of the line is 8 of them.
    [Theory]
    [InlineData(CrescendoType.Crescendo, 0, 95, 110)]
    [InlineData(CrescendoType.Crescendo, 2, 111, 126)]
    [InlineData(CrescendoType.Decrescendo, 0, 111, 126)]
    [InlineData(CrescendoType.Decrescendo, 2, 95, 111)]
    public void ALineOverAHeldNote_GoesOnFromPartToPart(CrescendoType type, int firstBar, int lowest, int highest)
    {
        var song = WithLine(HeldNote, Item(0, 0), Item(3, 0), type);

        var values = Expression(Part(song, firstBar, firstBar + 1));

        Assert.InRange(values.Min(), lowest, lowest + 1);
        Assert.InRange(values.Max(), highest - 1, highest + 1);
    }

    [Fact]
    public void ExportOfTheThirdBarOfAHeldNote_HasItsShareOfTheLine()
    {
        var song = WithLine(HeldNote, Item(0, 0), Item(3, 0));

        var part = NewPart.Build(song, [Item(2, 0)], out _);

        var values = Expression(part!);
        Assert.Equal(111, values.Min());
        Assert.InRange(values.Max(), 118, 119);
    }

    [Fact]
    public void StruckNotesBeforeAHeldOne_DoNotMakeThePartOfItAHeldLine()
    {
        var song = WithLine("\\track \"G\" :4 5.6 6.6 7.6 8.6 | :1 5.6 | -.6 |", Item(0, 0), Item(2, 0));

        var part = Part(song, 1, 2);

        Assert.Empty(Expression(part));
        Assert.Equal(Velocities(song).Skip(4), Velocities(part));
    }
}
