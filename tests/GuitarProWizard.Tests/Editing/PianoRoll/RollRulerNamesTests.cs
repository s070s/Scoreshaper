using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>SS-QB15-C11-C01: a chord or section name that is too long for the ruler ends with an ellipsis, and the status line names both.</summary>
[Collection(AlphaTabCollection.Name)]
public class RollRulerNamesTests
{
    private const int BarTicks = 3840;
    private const string Name = "C#m7b5";

    [Fact]
    public void AName_IsWholeShortenedOrLeftOut_ByItsRoom()
    {
        using var font = RollDrawing.NewFont(RollDrawing.SmallSize);

        Assert.Equal(Name, RollDrawing.FittedName(Name, font, 200, RollDrawing.Ellipsis));

        string cut = RollDrawing.FittedName(Name, font, 26, RollDrawing.Ellipsis);
        Assert.EndsWith(RollDrawing.Ellipsis, cut);
        Assert.StartsWith("C", cut);
        Assert.Equal("", RollDrawing.FittedName(Name, font, 5, RollDrawing.Ellipsis));
    }

    [Fact]
    public void TheStatusLineOverTheRuler_NamesTheSectionAndTheChord()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . r.1 | r.1 | r.1");
        var time = RollTimeMap.From(score);
        var marks = new RollRulerMarks([], [], [], [(1, "Chorus")]) { Chords = [(0, "Am"), (BarTicks + 960, "C#m7")] };

        Assert.Equal("Am", marks.NamesAt(time, 0));
        Assert.Equal("Chorus   Am", marks.NamesAt(time, BarTicks));
        Assert.Equal("Chorus   C#m7", marks.NamesAt(time, 2 * BarTicks));
        Assert.Equal("", RollRulerMarks.None.NamesAt(time, 0));
    }

    [Fact]
    public void TheRoll_AsksForTheNamesOverTheRuler()
    {
        Assert.Contains("marks.NamesAt(model.Time, hit.Tick)", AppSource.File("ViewModels", "PianoRollViewModel.cs"));
    }
}
