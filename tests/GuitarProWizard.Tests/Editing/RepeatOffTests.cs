using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Repeat None in the side panel takes the whole repeat off, never half of it.</summary>
[Collection(AlphaTabCollection.Name)]
public class RepeatOffTests
{
    private const int Bars = 20;

    /// <summary>A song of 20 bars with these signs: "9:S 16:E" is a start on bar 9 and an end on bar 16 that plays twice.</summary>
    private static (EditorScreen Screen, EditorSidePanel Panel) Open(string signs, params (int Bar, int Passes)[] endings)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . " + string.Concat(Enumerable.Repeat(":4 3.6 0.5 2.4 | ", Bars)));
        foreach (string[] sign in signs.Split(' ').Select(sign => sign.Split(':')))
        {
            var masterBar = score.MasterBars[int.Parse(sign[0], CultureInfo.InvariantCulture) - 1];
            masterBar.IsRepeatStart |= sign[1] == "S";
            masterBar.RepeatCount = sign[1] == "E" ? 2 : masterBar.RepeatCount;
        }

        foreach (var (bar, passes) in endings)
        {
            score.MasterBars[bar - 1].AlternateEndings = (byte)passes;
        }

        score.RebuildRepeatGroups();
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        return (screen, new EditorSidePanel(screen, new EditorToolbar(screen)));
    }

    private static string Signs(Score score) => string.Join(" ", score.MasterBars.SelectMany(masterBar => new[]
    {
        masterBar.IsRepeatStart ? $"{masterBar.Index + 1}:S" : "",
        masterBar.IsRepeatEnd ? $"{masterBar.Index + 1}:E" : "",
    }).Where(sign => sign.Length > 0));

    private static EditResult None(EditorScreen screen, EditorSidePanel panel, int bar)
    {
        screen.Cursor.GoToBar(bar - 1);
        return panel.Set(PanelField.Repeat, EditorSidePanel.RepeatNone);
    }

    [Theory]
    [InlineData("9:S 16:E", 9, "", "The repeat of bars 9 to 16 is off.")]
    [InlineData("9:S 16:E", 16, "", "The repeat of bars 9 to 16 is off.")]
    [InlineData("2:S 3:E 9:S 16:E 18:S 19:E", 9, "2:S 3:E 18:S 19:E", "The repeat of bars 9 to 16 is off.")]
    [InlineData("2:S 3:E 9:S 16:E 18:S 19:E", 16, "2:S 3:E 18:S 19:E", "The repeat of bars 9 to 16 is off.")]
    [InlineData("9:S 11:S 13:E 16:E", 11, "9:S 16:E", "The repeat of bars 11 to 13 is off.")]
    [InlineData("9:S 11:S 13:E 16:E", 13, "9:S 16:E", "The repeat of bars 11 to 13 is off.")]
    [InlineData("9:S 12:E 16:E", 9, "", "The repeat of bars 9 to 16 is off.")]
    [InlineData("9:S 12:E 16:E", 12, "9:S 16:E", "")]
    [InlineData("9:S 12:E 16:E", 16, "9:S 12:E", "")]
    [InlineData("5:S 9:S 16:E", 9, "5:S 16:E", "The repeat now goes from bar 5 to bar 16.")]
    [InlineData("9:S 11:S 16:E", 9, "11:S 16:E", "")]
    [InlineData("16:E", 16, "", "")]
    [InlineData("1:S 4:E", 4, "", "The repeat of bars 1 to 4 is off.")]
    [InlineData("3:S 3:E", 3, "", "The repeat of bar 3 is off.")]
    public void None_TakesOffWhatBelongsTogether_AsOneUndoStep(string signs, int bar, string after, string message)
    {
        var (screen, panel) = Open(signs);
        var before = EditTestHelper.SavedContent(screen.Score);
        var playedBefore = PlayedBarOrder.Read(screen.Score);

        var result = None(screen, panel, bar);

        Assert.True(result.Success, result.Message);
        Assert.Equal(message, result.Message);
        Assert.Equal(after, Signs(screen.Score));
        Assert.Equal(PlayedBarOrder.Read(Open(after.Length > 0 ? after : "1:-").Screen.Score), PlayedBarOrder.Read(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(playedBefore, PlayedBarOrder.Read(screen.Score));
    }

    [Theory]
    [InlineData(9)]
    [InlineData(16)]
    public void None_OnARepeatWithEndings_IsRefused(int bar)
    {
        var (screen, panel) = Open("9:S 16:E", (16, 1), (17, 2));

        var result = None(screen, panel, bar);

        Assert.False(result.Success);
        Assert.Equal("The repeat of bars 9 to 16 has endings: take them off first (Bar menu, Ending).", result.Message);
        Assert.Equal("9:S 16:E", Signs(screen.Score));
        Assert.Equal(0, screen.History.UndoSteps);
    }
}
