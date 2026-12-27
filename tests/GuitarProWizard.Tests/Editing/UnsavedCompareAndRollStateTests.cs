using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Help;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Compare says when unsaved changes are left out (R2-U04-006); the roll keeps the chosen scale and zoom right (R3-D18-005, R4-E15-006).</summary>
public class UnsavedCompareAndRollStateTests
{
    private const string Open = @"C:\Songs\Song.gp";
    private const string Copy = @"C:\Songs\Copy.gp";

    private static readonly HelpBlock[] Lines = [new HelpBlock(HelpBlockKind.Paragraph, "No bar differs.")];

    [Theory]
    [InlineData(Open, Copy)]
    [InlineData(Copy, @"c:\songs\song.gp")]
    public void Compare_OfTheOpenSongWithUnsavedChanges_SaysSoOnTop(string first, string second)
    {
        var shown = UnsavedCompare.WithNotice(Lines, first, second, Open, hasUnsavedChanges: true);

        Assert.Equal([UnsavedCompare.Sentence, "No bar differs."], shown.Select(line => line.Text));
    }

    [Theory]
    [InlineData(Open, Copy, Open, false)]
    [InlineData(Copy, @"C:\Songs\Other.gp", Open, true)]
    [InlineData(Open, Copy, "", true)]
    public void Compare_WithNoUnsavedChangesInIt_SaysNothingAboutThem(string first, string second, string openPath, bool hasUnsavedChanges)
    {
        var shown = UnsavedCompare.WithNotice(Lines, first, second, openPath, hasUnsavedChanges);

        Assert.Equal(["No bar differs."], shown.Select(line => line.Text));
    }

    [Fact]
    public void ASavedZoom_IsKept_WhenTheViewHoldsNoTimesOfTheSongBefore()
    {
        var shortSong = RollTimeMap.From(TestSongs.FromAlphaTex("\\title \"T\" . :1 r | r | r | r |"));
        var longSong = RollTimeMap.From(TestSongs.FromAlphaTex("\\title \"T\" . :1 " + string.Join(" | ", Enumerable.Repeat("r", 100))));
        var view = new RollViewport { Width = 1400, Height = 424 };
        view.SetSong(shortSong);

        view.SetSong(RollTimeMap.From(new AlphaTab.Model.Score()));
        view.BeatWidth = 20;
        view.SetSong(longSong);

        Assert.Equal(20, view.BeatWidth);
        view.SetSong(shortSong);
        Assert.True(view.BeatWidth > 60);
    }

    [Fact]
    public void TheApp_IsWiredForThem()
    {
        string compare = AppSource.File("ViewModels", "EditorViewModel.Compare.cs");
        string roll = AppSource.File("ViewModels", "PianoRollViewModel.cs");
        string setSong = AppSource.Method(roll, "public void SetSong(EditorScreen? newScreen)");
        string scales = AppSource.Method(AppSource.File("ViewModels", "PianoRollViewModel.Scale.cs"), "public void RefreshScaleChoices()");

        Assert.Contains("UnsavedCompare.WithNotice(", compare);
        Assert.Contains("View.SetSong(RollTimeMap.From(new AlphaTab.Model.Score()));", setSong);
        Assert.True(setSong.IndexOf("View.SetSong(", StringComparison.Ordinal) < setSong.IndexOf("View.BeatWidth = ", StringComparison.Ordinal));
        Assert.Contains("ScaleChanged();", scales);
    }
}
