using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Nothing is asked about a choice that cannot be done: it is looked at first and the reason is said (R15-VS17-001).</summary>
[Collection(AlphaTabCollection.Name)]
public class QuestionAfterCheckTests
{
    private const string OneTrack = "\\title \"T\" . \\track \"Lead\" :4 1.6 r r r |";
    private const string TiedOverTheBarLine = "\\title \"T\" . :4 1.6 r r 1.6 | -.6 r r r |";

    private static EditorScreen Screen(string alphaTex) =>
        new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    [Fact]
    public void DeleteTheOnlyTrack_IsRefused_AndNeverAsked()
    {
        var screen = Screen(OneTrack);
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        var toolbar = new EditorToolbar(screen);
        int asked = 0;
        var menu = new EditorMenu(screen, toolbar, new EditorKeyActions(screen, toolbar), _ =>
        {
            asked++;
            return true;
        });

        var result = menu.Items(MenuTarget.Track).Single(entry => entry.Label == "Delete track…").Run!();

        Assert.Equal("A song needs at least one track: the last track cannot be deleted.", result.Message);
        Assert.Equal(0, asked);
        Assert.Single(screen.Score.Tracks);
    }

    [Fact]
    public void APickupThatLeavesATiedNoteBehind_IsRefused_AndNeverAsked()
    {
        using var folder = new TempFolder("pickupcheck");
        int asked = 0;
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values.With("pickup", "4"))
        {
            Confirm = (_, _, _) =>
            {
                asked++;
                return true;
            },
        };

        var result = runner.Run(EditorTools.Registry.ForAction(EditorAction.PickupBar)!, Screen(TiedOverTheBarLine));

        Assert.False(result.Success);
        Assert.Equal("A tied note leaves the first bar after the pickup's end: take the tie off first.", result.Message);
        Assert.Equal(0, asked);
    }

    [Fact]
    public void AScaleWithNoNotesButItsRoot_IsRefusedByTheCheck_AndTheSavedOneStays()
    {
        using var folder = new TempFolder("scalecheck");
        var store = new CustomScaleStore(folder.Path);
        Assert.Equal("", store.Save("Test", 0b101));

        Assert.Equal("A scale needs its root and at least one other note.", CustomScaleStore.ProblemOfSave("Test", 1));
        Assert.Equal("", CustomScaleStore.ProblemOfSave("Test", 0b11));
        Assert.Equal([0, 2], store.Find("Test")!.Intervals);
    }

    [Fact]
    public void AKitThatCannotBeSaved_IsNamedByTheCheck()
    {
        KitPiece[] twoOnOneNumber = [new("Tom", 45, 2, KitHead.Normal), new("Low tom", 45, 3, KitHead.Normal)];

        Assert.NotEqual("", KitStore.ProblemOfSave("Mine", twoOnOneNumber));
        Assert.Equal("", KitStore.ProblemOfSave("Mine", [new KitPiece("Tom", 45, 2, KitHead.Normal)]));
    }

    [Theory]
    [InlineData("MyScalesWindow.xaml.cs", "CustomScaleStore.ProblemOfSave(")]
    [InlineData("KitMapWindow.xaml.cs", "state.ProblemOfSaveAs(")]
    public void TheWindowsThatSaveThemselves_LookBeforeTheyAsk(string file, string check)
    {
        string save = AppSource.Method(AppSource.File(file), "private void OnSaveClick(");

        int checkedAt = save.IndexOf(check, StringComparison.Ordinal);
        Assert.InRange(checkedAt, 0, save.IndexOf("Dialogs.Ask(", StringComparison.Ordinal));
    }
}
