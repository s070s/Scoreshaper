using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The screen stays on while a song plays, and the PC does not go to sleep during a run (R14-U05-001).</summary>
public class StayAwakeWishesTests
{
    private const uint Nothing = StayAwakeWishes.Continuous;
    private const uint Work = StayAwakeWishes.Continuous | StayAwakeWishes.SystemRequired;
    private const uint Screen = Work | StayAwakeWishes.DisplayRequired;

    private readonly List<uint> asked = [];

    private StayAwakeWishes New() => new(asked.Add);

    [Fact]
    public void TheScreen_IsAskedForOnceAtTheStart_AndLetGoOnceAtTheStop()
    {
        var wishes = New();

        wishes.WantScreen(true);
        wishes.WantScreen(true);
        wishes.WantScreen(false);
        wishes.WantScreen(false);

        Assert.Equal([Screen, Nothing], asked);
    }

    [Fact]
    public void ScreenOff_WhileARunGoesOn_LeavesTheWishForWork()
    {
        var wishes = New();

        wishes.BeginWork();
        wishes.WantScreen(true);
        wishes.WantScreen(false);
        wishes.EndWork();

        Assert.Equal([Work, Screen, Work, Nothing], asked);
    }

    [Fact]
    public void OffWithoutOn_AsksNothing()
    {
        var wishes = New();

        wishes.WantScreen(false);
        wishes.EndWork();

        Assert.Empty(asked);
        wishes.BeginWork();
        Assert.Equal([Work], asked);
    }

    [Fact]
    public void ARunThatWaitsForAnAnswer_DoesNotKeepThePcAwake_UntilItIsAnswered()
    {
        var wishes = New();
        wishes.BeginWork();

        bool answer = wishes.WhileAsking(() =>
        {
            Assert.Equal(Nothing, asked[^1]);
            return true;
        });

        Assert.True(answer);
        Assert.Equal([Work, Nothing, Work], asked);
    }

    [Fact]
    public void AQuestionOfOneJob_LeavesTheWishOfAnotherJob()
    {
        var wishes = New();
        wishes.BeginWork();
        wishes.BeginWork();

        wishes.WhileAsking(() => true);

        Assert.Equal([Work], asked);
    }

    [Theory]
    [InlineData("EditorViewModel.cs", "private void ShowPlayState(", "KeepScreenOn();")]
    [InlineData("EditorViewModel.cs", "public void SetWindowMinimised(", "KeepScreenOn();")]
    [InlineData("EditorViewModel.cs", "public void SetPageShown(", "KeepScreenOn();")]
    [InlineData("MainViewModel.Run.cs", "partial void OnIsRunningChanged(", "BeginWork();")]
    [InlineData("AudioViewModel.Job.cs", "private async Task FindNotesAsync(", "EndWork();")]
    [InlineData("MainViewModel.RunSize.cs", "private static RecycleBinQuestion NewRecycleBinQuestion(", "WhileAsking(")]
    public void TheApp_TellsWindows(string file, string method, string call) =>
        Assert.Contains(call, AppSource.Method(AppSource.File("ViewModels", file), method));
}
