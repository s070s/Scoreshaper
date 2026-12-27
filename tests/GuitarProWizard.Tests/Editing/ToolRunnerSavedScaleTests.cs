using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Pitch;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Repeat last tool with a scale of "My scales". The saved scales live in one static place while the program runs, so this runs alone.</summary>
[Collection(CustomScaleCollection.Name)]
public sealed class ToolRunnerSavedScaleTests : IDisposable
{
    private const string ScaleName = "My penta";

    private readonly TempFolder folder = new("repeatscale");

    public void Dispose()
    {
        ScaleCatalog.UseCustomScales(null);
        folder.Dispose();
    }

    [Theory]
    [InlineData(ScaleName, true)]
    [InlineData(ScaleName, false)]
    [InlineData("Major", false)]
    public void RepeatLast_IsRefusedForARenamedScale_AndRunsForOneThatIsStillThere(string scale, bool isRenamed)
    {
        var store = new CustomScaleStore(folder.Path);
        Assert.Equal("", store.Save(ScaleName, CustomScaleStore.MaskOf([0, 3, 5, 7, 10])));
        ScaleCatalog.UseCustomScales(store);
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . :4 3.6 r r r |"), "", SongPlace.New, [], []));
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values.With("scale", scale).With("steps", "1"));
        screen.Selection.SelectNote(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0]);
        Assert.True(runner.Run(EditorTools.Registry.ForId("transpose-diatonically")!, screen).Success);
        if (isRenamed)
        {
            Assert.Equal("", store.Rename(ScaleName, "Other"));
        }

        screen.Selection.SelectNote(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0]);
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = runner.RepeatLast(screen, EditorTools.Registry);

        Assert.Equal(!isRenamed, result.Success);
        Assert.Equal(isRenamed, before.SequenceEqual(EditTestHelper.SavedContent(screen.Score)));
        if (isRenamed)
        {
            Assert.Equal("The scale My penta is no longer saved: open the tool and choose a scale.", result.Message);
        }
    }
}
