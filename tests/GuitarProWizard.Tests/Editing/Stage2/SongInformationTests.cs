using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>The Song information window: the text fields of the song are kept by a Guitar Pro save, one undo step sets them, and a field that is too long is refused.</summary>
[Collection(AlphaTabCollection.Name)]
public class SongInformationTests
{
    private static readonly SongInformation Everything = new("A title", "A subtitle", "An artist", "An album", "The words", "The music", "(c) 2026 Me", "The transcriber",
        "First line\nSecond line", "Play it loud\nTwice");

    private static string Fields(Score score) =>
        string.Join("|", score.Title, score.SubTitle, score.Artist, score.Album, score.Words, score.Music, score.Copyright, score.Tab, score.Notices, score.Instructions);

    private static EditorScreen Open() => new(new EditorSong(Song(), "", SongPlace.New, [], []));

    [Fact]
    public void AllFields_AreKeptByASave_AndUndoPutsTheFileBack()
    {
        string applied = AssertKeptByASaveAndUndoneByUndo(Song(), new SongInformationCommand(Everything), Fields);

        Assert.Equal("A title|A subtitle|An artist|An album|The words|The music|(c) 2026 Me|The transcriber|First line\nSecond line|Play it loud\nTwice", applied);
    }

    [Fact]
    public void AnEmptyField_IsWrittenAsAnEmptyValue()
    {
        var score = Song();
        Assert.True(new SongInformationCommand(Everything).Apply(score).Success);

        var result = new SongInformationCommand(Everything with { Subtitle = "", Album = "" }).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("A title||An artist||The words|The music|(c) 2026 Me|The transcriber|First line\nSecond line|Play it loud\nTwice", Fields(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void AFieldOf200Characters_IsKept_AndOneOf201_IsRefusedWithAPlainSentence_AndNothingChanges()
    {
        var score = Song();
        string before = Fields(score);

        Assert.True(new SongInformationCommand(Everything with { Artist = new string('a', 200) }).Apply(score).Success);
        string kept = Fields(score);
        var refused = new SongInformationCommand(Everything with { Album = new string('b', 201) }).Apply(score);

        Assert.False(refused.Success);
        Assert.Equal("Album can have at most 200 characters; this one has 201.", refused.Message);
        Assert.Equal(kept, Fields(score));
        Assert.NotEqual(before, kept);
    }

    [Fact]
    public void TheSameInformation_IsRefused_NotAnEmptyUndoStep()
    {
        var screen = Open();

        var result = SongInformationTool.Run(screen, new ToolValues(SongInformationTool.StartWith(screen).ToDictionary(pair => pair.Key, pair => pair.Text)));

        Assert.False(result.Success);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void TheTool_OpensWithTheSongsOwnText_SetsThemAsOneUndoStepNamedSongInformation()
    {
        var screen = Open();
        var tool = EditorTools.Registry.ForAction(EditorAction.SongInformation)!;
        Assert.All(tool.Fields, field => Assert.Equal("", field.Problem(field.Default)));
        Assert.Equal("T", tool.StartWith!(screen).Single(pair => pair.Key == "title").Text);
        var typed = new ToolValues(tool.StartWith(screen).ToDictionary(pair => pair.Key, pair => pair.Text)).With("artist", "New artist").With("transcriber", "Me");

        Assert.True(tool.Run(screen, typed).Success);

        Assert.Equal(("New artist", "Me"), (screen.Score.Artist, screen.Score.Tab));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal("Undo Song information", screen.History.UndoText);
        Assert.True(screen.Undo().Success);
        Assert.Equal("", screen.Score.Artist ?? "");
    }

    [Fact]
    public void TheToolsDialog_RefusesATooLongField_WithTheSameSentence()
    {
        var field = EditorTools.Registry.ForAction(EditorAction.SongInformation)!.Fields.Single(candidate => candidate.Key == "copyright");

        Assert.Equal("", field.Problem(new string('c', 200)));
        Assert.Equal("Copyright can have at most 200 characters; this one has 201.", field.Problem(new string('c', 201)));
    }

    [Fact]
    public void NoticeAndInstructions_TakeLineBreaks_AndAreLongerThanTheOneLineFields()
    {
        var fields = EditorTools.Registry.ForAction(EditorAction.SongInformation)!.Fields;

        Assert.Equal(["notice", "instructions"], fields.Where(field => field.IsMultiline).Select(field => field.Key));
        var notice = fields.Single(field => field.Key == "notice");
        Assert.Equal("", notice.Problem(new string('n', 2000)));
        Assert.Equal("Notice can have at most 2000 characters; this one has 2001.", notice.Problem(new string('n', 2001)));
        var refused = new SongInformationCommand(Everything with { Instructions = new string('i', 2001) }).Apply(Song());
        Assert.Equal("Instructions can have at most 2000 characters; this one has 2001.", refused.Message);
    }

    [Fact]
    public void ALongNoticeThatCameWithTheSong_Stays_WhileTheTitleIsChanged()
    {
        var score = Song();
        score.Notices = new string('n', 3000);

        var result = new SongInformationCommand(SongInformation.Of(score) with { Title = "A new title" }).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("A new title", score.Title);
        Assert.Equal(3000, score.Notices.Length);
    }

    [Fact]
    public void ALongNotice_IsNotMadeLonger_AndTheWindowAcceptsTheTextItOpenedWith()
    {
        var score = Song();
        string opened = new('n', 3000);
        score.Notices = opened;
        var fields = EditorTools.Registry.ForAction(EditorAction.SongInformation)!.Fields;
        var notice = fields.Single(field => field.Key == "notice");

        var longer = new SongInformationCommand(SongInformation.Of(score) with { Notice = opened + "n" }).Apply(score);

        Assert.False(longer.Success);
        Assert.Equal("", notice.ProblemOnOk(opened, ToolValues.Defaults(fields).With("notice", opened)));
        Assert.NotEqual("", notice.ProblemOnOk(opened, ToolValues.Defaults(fields).With("notice", opened + "n")));
    }

    [Fact]
    public void TheFileMenu_HasTheLine_WithNoKey()
    {
        var file = EditorMenuBar.Menus.First(menu => menu.Title == "File");

        var line = file.Lines.Single(item => item.Action == EditorAction.SongInformation);

        Assert.Equal("Song information…", line.Label);
        Assert.Equal("", line.KeyText);
    }

    [Fact]
    public void AnUntouchedNotice_WithItsOwnLineBreaks_IsNoChange_AndKeepsThemBesideANewTitle()
    {
        var screen = Open();
        screen.Score.Notices = "one\r\ntwo";
        screen.Score.Artist = "A band ";
        var tool = EditorTools.Registry.ForAction(EditorAction.SongInformation)!;
        // As the window gives the texts back.
        var shown = new ToolValues(tool.StartWith!(screen).ToDictionary(pair => pair.Key, pair => pair.Text.Replace("\r\n", "\n", StringComparison.Ordinal).Trim()));

        var untouched = tool.Run(screen, shown);

        Assert.Equal("The song information is already like this.", untouched.Message);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.True(tool.Run(screen, shown.With("title", "New")).Success);
        Assert.Equal(("New", "A band ", "one\r\ntwo"), (screen.Score.Title, screen.Score.Artist, screen.Score.Notices));
        Assert.Equal(1, screen.History.UndoSteps);
    }
}
