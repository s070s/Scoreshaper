using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A link of the Compare list: in the open song it only jumps (R4-U04-003), and the Editor shows first (R3-D18-006).</summary>
public class CompareLinkTests
{
    private const string ViewModels = "ViewModels";

    [Theory]
    [InlineData(@"C:\Songs\Riff.gp", @"C:\SONGS\riff.GP", true)]
    [InlineData(@"C:\Songs\Riff.gp", @"C:\Songs\Other.gp", false)]
    [InlineData("", @"C:\Songs\Riff.gp", false)]
    public void TheOpenSong_IsKnownByItsFile(string openPath, string linked, bool expected) =>
        Assert.Equal(expected, EditorSongs.IsSameSong(openPath, linked));

    [Fact]
    public void APlaceInTheOpenSong_IsAJump_WithoutOpeningTheSongAgain()
    {
        string source = AppSource.File(ViewModels, "EditorViewModel.PianoRoll.cs");
        string open = AppSource.Method(source, "public void OpenPathInRoll(");
        string jump = AppSource.Method(source, "private void JumpInOpenSong(");

        Assert.True(open.IndexOf("JumpInOpenSong(place)", StringComparison.Ordinal) < open.IndexOf("OpenPath(path,", StringComparison.Ordinal));
        Assert.Contains("openings.DropAll();", jump);
        Assert.Contains("IsOpening = false;", jump);
        Assert.Contains("ShowCursorTrackAgain();", jump);
        Assert.DoesNotContain("OpenPath(", jump);
    }

    [Fact]
    public void ALink_ShowsTheEditorBeforeItOpensTheSong()
    {
        string source = AppSource.File(ViewModels, "EditorViewModel.Compare.cs");
        string follow = AppSource.Method(source, "private void FollowLink(");

        Assert.True(follow.IndexOf("ShowEditorInFront();", StringComparison.Ordinal) < follow.IndexOf("OpenPathInRoll(", StringComparison.Ordinal));
        Assert.Contains("FollowLink(firstPath,", source);
        Assert.Contains("FollowLink(secondPath,", source);
        Assert.Contains("Editor.ShowEditorInFront = ShowEditorInFront;", AppSource.File(ViewModels, "MainViewModel.cs"));
    }

    [Fact]
    public void TheRollsKeys_LeaveFaintNotesOut_AndEscStillClearsThem()
    {
        Assert.Contains("sync.OwnRollItems()", AppSource.File(ViewModels, "PianoRollViewModel.cs"));
        string clear = AppSource.Method(AppSource.File(ViewModels, "PianoRollViewModel.Keys.cs"), "private bool ClearSelectionByKey(");

        Assert.Contains("screen.Selection.IsEmpty", clear);
    }
}
