using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Editing;

/// <summary>New part takes out the jumps whose way back or target is not in the kept bars (R2-B14-003).</summary>
[Collection(AlphaTabCollection.Name)]
public class NewPartJumpTests
{
    private const string Bar = "0.6 2.6 3.6 5.6";

    private static Score EightBars(params (int Bar, Direction Sign)[] signs)
    {
        var score = TestSongs.FromAlphaTex("\\title \"Tune\" . :4 " + string.Join(" | ", Enumerable.Repeat(Bar, 8)) + " |");
        foreach (var (bar, sign) in signs)
        {
            score.MasterBars[bar].AddDirection(sign);
        }

        return score;
    }

    private static List<SelectedItem> Bars(int first, int last) =>
        [.. Enumerable.Range(first, last - first + 1).SelectMany(bar => Enumerable.Range(0, 4)
            .Select(beat => new SelectedItem(new BeatPosition(0, 0, bar, 0, beat), null)))];

    private static List<string> Signs(Score score) =>
        [.. score.MasterBars.SelectMany(bar => (bar.Directions?.ToList() ?? []).Select(sign => $"{bar.Index}:{sign}"))];

    [Fact]
    public void ADalSegnoWhoseSegnoIsOutside_IsSavedWithoutTheSign_AndSaysSo()
    {
        using var folder = new TempFolder("newpartjump");
        var score = EightBars((1, Direction.TargetSegno), (7, Direction.JumpDalSegno));

        string problem = NewPart.Write(score, Bars(4, 7), folder.Path, new SongSaver(isDemo: false), out _, out string warning);

        Assert.Equal("", problem);
        Assert.Contains("at bar 8 left out", warning, StringComparison.Ordinal);
        Assert.Empty(Signs(NewPart.Build(score, Bars(4, 7), out _)!));
    }

    [Fact]
    public void AWholeJump_IsKept()
    {
        var score = EightBars((1, Direction.TargetSegno), (7, Direction.JumpDalSegno));

        var part = NewPart.Build(score, Bars(1, 7), out string problem);

        Assert.Equal("", problem);
        Assert.Equal(["0:TargetSegno", "6:JumpDalSegno"], Signs(part!));
    }

    [Fact]
    public void ASelectionWithADaCapo_PlaysEachBarOnceInMidi()
    {
        var part = NewPart.Build(EightBars((7, Direction.JumpDaCapo)), Bars(4, 7), out string problem);

        Assert.Equal("", problem);
        var midi = MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(part!)));
        Assert.Equal(16, midi.GetNotes().Count);
    }
}
