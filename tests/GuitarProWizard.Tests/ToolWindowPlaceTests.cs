using GuitarProWizard.Core.Layout;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests;

/// <summary>A tool window opens beside the music on the owner's monitor and stays inside its work area (R1-C14-010). All places are device pixels.</summary>
public class ToolWindowPlaceTests
{
    private static readonly ScreenArea Main = new(0, 0, 1920, 1040);
    private static readonly ScreenArea Second = new(1920, 0, 2560, 1400, 1.5);

    [Fact]
    public void BesideAnOwnerOnTheMainScreen_AtItsRightEdge()
    {
        Assert.Equal((784d, 180d), ToolWindowPlace.Beside(Main, 1200, 100, 400, 500));
    }

    [Fact]
    public void AMaximisedOwnerOnTheSecondScreen_KeepsTheWindowThere_WithThatScreensGaps()
    {
        // A maximised window's own edges lie a few pixels outside the work area of its screen.
        Assert.Equal((3856d, 120d), ToolWindowPlace.Beside(Second, 4488, -8, 600, 750));
    }

    [Fact]
    public void AnOwnerAtTheLeftEdge_NeverSendsTheWindowToAnotherScreen()
    {
        Assert.Equal(1920, ToolWindowPlace.Beside(Second, 2000, 0, 600, 750).Left);
    }

    [Theory]
    [InlineData(600, 300, 600)]
    [InlineData(900, 300, 740)]
    [InlineData(900, 1200, 0)]
    public void AWindowThatGrew_MovesUpSoItsBottomStaysInside(double top, double height, double expected)
    {
        Assert.Equal(expected, ToolWindowPlace.TopInside(Main, top, height));
    }

    [Fact]
    public void TheHeightLimit_IsNineTenthsOfThatScreen_InWindowUnits()
    {
        Assert.Equal(936, ToolWindowPlace.MaxHeight(Main), 6);
        Assert.Equal(840, ToolWindowPlace.MaxHeight(Second), 6);
    }

    [Fact]
    public void TheToolDialog_PlacesItselfByTheOwnersScreen_AndAgainWhenItGrows()
    {
        string code = AppSource.File("ToolDialog.xaml.cs");

        Assert.DoesNotContain("SystemParameters.WorkArea", code);
        Assert.Contains("WindowPlacementKeeper.LimitHeight(this, Owner)", code);
        Assert.Contains("WindowPlacementKeeper.PlaceBeside(this, Owner)", code);
        Assert.Contains("WindowPlacementKeeper.KeepBottomInside(this)", code);
    }
}
