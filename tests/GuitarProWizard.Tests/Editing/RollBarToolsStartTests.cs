using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Bar time signature, Bar key signature, Insert bars and Delete bars open with the bar you are in or the selected bars (SS-QB-C08-B02).</summary>
public class RollBarToolsStartTests
{
    private const string EightBars =
        "\\title \"Bars\" . \\track \"Guitar\" :1 0.6 | 1.6 | 2.6 | 3.6 | 4.6 | 5.6 | 6.6 | 7.6 |";

    private const string Delete = "delete-bars-from-ruler";
    private const string Insert = "insert-bars-from-ruler";

    private static EditorScreen Open()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(EightBars), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        return screen;
    }

    /// <summary>Opens the tool's window and closes it with Cancel: what it was asked to show.</summary>
    private static ToolRequest Opened(EditorScreen screen, string toolId, TempFolder folder, string? rulerBar = null)
    {
        var tool = EditorTools.Registry.ForId(toolId)!;
        var settings = new ToolSettingsStore(folder.Path);
        // What the last run elsewhere left behind.
        settings.Save(tool, ToolValues.Defaults(tool.Fields).With("bar", "2").With("count", "8"));
        ToolRequest? asked = null;
        var runner = new ToolRunner(settings, request =>
        {
            asked = request;
            return null;
        });
        if (rulerBar is not null)
        {
            runner.StartNextRunWith([("bar", rulerBar)]);
        }

        runner.Run(tool, screen);
        return asked!;
    }

    [Theory]
    [InlineData("time-signature-from-bar")]
    [InlineData("key-signature-from-bar")]
    [InlineData(Insert)]
    [InlineData(Delete)]
    public void EachTool_OpensAtTheCursorsBar(string toolId)
    {
        using var folder = new TempFolder("barstart");
        var screen = Open();
        screen.Cursor.GoToBar(5);

        Assert.Equal("6", Opened(screen, toolId, folder).Values.Text("bar"));
    }

    [Fact]
    public void DeleteBars_StartsWithTheSelectedBars_ElseOneBar()
    {
        using var folder = new TempFolder("barstart");
        var screen = Open();

        Assert.Equal("1", Opened(screen, Delete, folder).Values.Text("count"));
        screen.Selection.SelectBars(screen.Score, 0, 0, 2, 4);
        var values = Opened(screen, Delete, folder).Values;

        Assert.Equal(("3", "3"), (values.Text("bar"), values.Text("count")));
        Assert.Equal("3", Opened(screen, Insert, folder).Values.Text("bar"));
    }

    [Fact]
    public void TheRulersBar_StillWins()
    {
        using var folder = new TempFolder("barstart");
        var screen = Open();
        screen.Cursor.GoToBar(5);

        Assert.Equal("4", Opened(screen, "time-signature-from-bar", folder, rulerBar: "4").Values.Text("bar"));
    }

    [Theory]
    [InlineData(Delete, "3", "2", "Bars 3 to 4 are taken out of every track.")]
    [InlineData(Delete, "3", "1", "Bar 3 is taken out of every track.")]
    [InlineData(Delete, "7", "9", "Bars 7 to 8 are taken out of every track.")]
    [InlineData(Delete, "9", "1", "The song has bars 1 to 8.")]
    [InlineData(Insert, "3", "2", "2 empty bars go in before bar 3.")]
    [InlineData(Insert, "1", "1", "1 empty bar goes in before bar 1.")]
    [InlineData(Insert, "9", "2", "2 empty bars go in at the end of the song.")]
    [InlineData(Insert, "10", "1", "The song has bars 1 to 8.")]
    public void TheSentenceUnderTheSettings_SaysWhichBars(string toolId, string bar, string count, string sentence)
    {
        using var folder = new TempFolder("barstart");
        var request = Opened(Open(), toolId, folder);

        Assert.Equal(sentence, request.Preview(request.Values.With("bar", bar).With("count", count)));
    }
}
