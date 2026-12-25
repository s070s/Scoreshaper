using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>
/// The wiring the tests cannot run (they cannot create the Editor's view model), read from its source: warnings of finished edits are shown
/// (SS-QB-C13-B11), the copied music outlives the song (SS-QB-C13-B12) and the spoken line can say a sentence again (SS-QB-C13-B06).
/// </summary>
public class EditorMessagesWindowRulesTests
{
    private static string AppFile(params string[] names)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "GuitarProWizard.sln")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        return File.ReadAllText(Path.Combine([folder.FullName, "src", "GuitarProWizard.App", .. names]));
    }

    private static string ViewModel(string part) => AppFile("ViewModels", $"EditorViewModel{part}.cs");

    [Theory]
    [InlineData("")]
    [InlineData(".Actions")]
    [InlineData(".Panes")]
    [InlineData(".PianoRoll")]
    [InlineData(".PianoRollCurve")]
    [InlineData(".Review")]
    public void NoRoute_EmptiesTheMessageOfAnEditThatWorked(string part)
    {
        string text = ViewModel(part);

        Assert.DoesNotContain(" Message = result.Success ? \"\"", text);
        Assert.Contains("ShowResult(", text);
    }

    [Fact]
    public void TheMessageLine_TakesItsWordsFromTheSharedChoice_AndARollEditKeepsItsWarning()
    {
        Assert.Contains("EditMessage.Of(result)", ViewModel(""));
        Assert.Contains("ShowRollResult(result, command.Notice)", ViewModel(".PianoRoll"));
    }

    [Fact]
    public void ClosingASong_KeepsTheCopiedMusic_AndTheNextSongGetsIt()
    {
        string text = ViewModel("");
        int keeps = text.IndexOf("keptClipboard = EditorClipboard;", StringComparison.Ordinal);

        Assert.InRange(keeps, 0, text.IndexOf("keys = null;", StringComparison.Ordinal));
        Assert.Contains("Clipboard = EditorClipboard,", text);
        Assert.Contains("keys?.Clipboard ?? keptClipboard", ViewModel(".PianoRoll"));
    }

    [Fact]
    public void TheSpokenLine_KeepsOneWaitingAnnouncement_AndCanSayASentenceAgain()
    {
        string liveText = AppFile("LiveText.cs");

        Assert.Contains("IsWaitingProperty", liveText);
        Assert.Contains("public static void SayAgain(", liveText);
        Assert.Contains("toolbar.TakeNewAnswer()", ViewModel(""));
        Assert.Contains("Status with { Spoken = \"\" }", ViewModel(""));
    }

    [Theory]
    [InlineData(nameof(EditorAction.SlowerPlay), "PlaySettingWords.Speed(")]
    [InlineData(nameof(EditorAction.ToggleLoop), "PlaySettingWords.Loop(")]
    [InlineData(nameof(EditorAction.ToggleMetronome), "PlaySettingWords.Metronome(")]
    [InlineData(nameof(EditorAction.ToggleCountIn), "PlaySettingWords.CountIn(")]
    [InlineData(nameof(EditorAction.SelectBar), "SpokenAnswers.OfSelection(")]
    public void TheWindowsOwnKeys_SayTheirNewState(string action, string words)
    {
        string text = ViewModel("") + ViewModel(".Actions");

        Assert.Contains($"EditorAction.{action}", text);
        Assert.Contains(words, text);
    }
}
