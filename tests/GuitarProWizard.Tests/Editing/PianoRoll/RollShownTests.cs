using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>The tools of a roll that is hidden again refuse; the App is pinned by its source.</summary>
public class RollShownTests
{
    private const string ShowFirst = "Show the piano roll first (F3).";

    [Fact]
    public void AHiddenRollOrNoRoll_IsRefused_AShownOneIsNot()
    {
        var model = RollModel.Build(TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 0.6 0.6 0.6 |"), 0, 0);

        Assert.Equal(ShowFirst, RollShown.Refusal(model, false));
        Assert.Equal(ShowFirst, RollShown.Refusal(null, true));
        Assert.Equal("", RollShown.Refusal(model, true));
    }

    [Fact]
    public void WhetherATrackIsADrumTrack_IsAskedOfItsStaff()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" :4 0.6 0.6 0.6 0.6 | \\track \"Drums\" \\instrument percussion :4 36 42 38 46 |");

        Assert.False(RollShown.IsDrumTrack(score, 0, 0));
        Assert.True(RollShown.IsDrumTrack(score, 1, 0));
        Assert.False(RollShown.IsDrumTrack(score, -1, 0));
        // A hidden roll may still hold the numbers of a track or staff that was deleted meanwhile.
        Assert.False(RollShown.IsDrumTrack(score, 2, 0));
        Assert.False(RollShown.IsDrumTrack(score, 1, 1));
    }

    [Theory]
    [InlineData("PianoRollViewModel.Play.cs", "EditResult IRollViewHost.TapTempo()")]
    [InlineData("PianoRollViewModel.Guitar.cs", "EditResult IRollViewHost.ToggleHideEmptyDrumRows()")]
    [InlineData("PianoRollViewModel.Input.cs", "EditResult IRollViewHost.ToggleComputerKeyboard()")]
    [InlineData("PianoRollViewModel.Input.cs", "EditResult IRollViewHost.ToggleKeyboardEntry()")]
    [InlineData("PianoRollViewModel.Input.cs", "EditResult IRollViewHost.MergeMidiFile()")]
    public void EachOfTheFiveToolsAsksWhetherTheRollIsShown(string file, string method)
    {
        string source = AppSource.File("ViewModels", file);
        int start = source.IndexOf(method, StringComparison.Ordinal);
        Assert.True(start >= 0);
        string body = source[start..source.IndexOf("\n    }\n", start, StringComparison.Ordinal)];

        Assert.Contains("RollRefusal()", body);
    }

    [Fact]
    public void TheRollAsksTheStaffOfItsTrack_NotTheDrawnRows()
    {
        Assert.Contains("RollShown.IsDrumTrack(screen.Score, ModelTrack, StaffIndex)", AppSource.File("ViewModels", "PianoRollViewModel.Mouse.cs"));
    }
}
