using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests;

/// <summary>The main window opens where it was left, never larger than the screen, and never out of sight.</summary>
public class WindowPlacementTests
{
    private const double DefaultWidth = 1280;
    private const double DefaultHeight = 860;
    private const double MinimumWidth = 1000;
    private const double MinimumHeight = 660;

    // A laptop screen at 150 % scaling (1280x720 units, 680 high above the taskbar) with a second screen on its right.
    private static readonly ScreenArea MainScreen = new(0, 0, 1280, 680);
    private static readonly ScreenArea SecondScreen = new(1280, 0, 1920, 1040);

    private static WindowPlacement Resolve(WindowPlacement? saved, params ScreenArea[] screens) =>
        WindowPlacement.Resolve(saved, screens, DefaultWidth, DefaultHeight, MinimumWidth, MinimumHeight);

    [Fact]
    public void Resolve_NothingSaved_CentresAndClampsTheDefaultSizeToTheWorkArea()
    {
        WindowPlacement place = Resolve(null, MainScreen);

        Assert.Null(place.Left);
        Assert.Null(place.Top);
        Assert.Equal(1280, place.Width);
        Assert.Equal(680, place.Height);
        Assert.False(place.IsMaximised);
    }

    [Fact]
    public void Resolve_BigScreen_KeepsTheDefaultSize()
    {
        WindowPlacement place = Resolve(null, SecondScreen);

        Assert.Equal(DefaultWidth, place.Width);
        Assert.Equal(DefaultHeight, place.Height);
    }

    [Fact]
    public void Resolve_ScreenSmallerThanTheMinimum_KeepsTheMinimumSize()
    {
        WindowPlacement place = Resolve(null, new ScreenArea(0, 0, 900, 600));

        Assert.Equal(MinimumWidth, place.Width);
        Assert.Equal(MinimumHeight, place.Height);
    }

    [Fact]
    public void Resolve_SavedPlaceOnScreen_IsRestoredWithMaximisedState()
    {
        var saved = new WindowPlacement(100, 5, 1100, 670, true);

        WindowPlacement place = Resolve(saved, MainScreen);

        Assert.Equal(saved, place);
    }

    [Fact]
    public void Resolve_SavedSizeLargerThanTheScreen_OpensClampedInsideIt()
    {
        var saved = new WindowPlacement(300, 100, 3000, 2000, false);

        WindowPlacement place = Resolve(saved, MainScreen);

        Assert.Equal(1280, place.Width);
        Assert.Equal(680, place.Height);
        Assert.Equal(0, place.Left);
        Assert.Equal(0, place.Top);
    }

    [Fact]
    public void Resolve_SavedPlaceHangingOverTheEdge_IsMovedInside()
    {
        var saved = new WindowPlacement(500, 400, 1100, 670, false);

        WindowPlacement place = Resolve(saved, MainScreen);

        Assert.Equal(180, place.Left);
        Assert.Equal(10, place.Top);
    }

    [Fact]
    public void Resolve_SavedPlaceOnTheSecondScreen_StaysThere()
    {
        var saved = new WindowPlacement(1500, 100, 1280, 860, false);

        WindowPlacement place = Resolve(saved, MainScreen, SecondScreen);

        Assert.Equal(saved, place);
    }

    [Fact]
    public void Resolve_SavedPlaceOnAnUnpluggedScreen_FallsBackToTheCentre()
    {
        var saved = new WindowPlacement(1500, 100, 1280, 860, true);

        WindowPlacement place = Resolve(saved, MainScreen);

        Assert.Null(place.Left);
        Assert.Null(place.Top);
        Assert.Equal(680, place.Height);
        Assert.False(place.IsMaximised);
    }

    [Fact]
    public void Resolve_SavedPlaceFarOffEveryScreen_FallsBackToTheCentre()
    {
        var saved = new WindowPlacement(-32000, -32000, 1280, 860, false);

        WindowPlacement place = Resolve(saved, MainScreen, SecondScreen);

        Assert.Null(place.Left);
        Assert.Null(place.Top);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-5, 700)]
    [InlineData(double.NaN, 500)]
    public void Resolve_SavedSizeThatMakesNoSense_FallsBackToTheCentre(double width, double height)
    {
        var saved = new WindowPlacement(10, 10, width, height, false);

        WindowPlacement place = Resolve(saved, MainScreen);

        Assert.Null(place.Left);
    }

    [Fact]
    public void Resolve_NoScreenKnown_KeepsTheDefaultSizeInTheCentre()
    {
        WindowPlacement place = Resolve(new WindowPlacement(10, 10, 1100, 700, true));

        Assert.Null(place.Left);
        Assert.Equal(DefaultWidth, place.Width);
    }

    [Fact]
    public void Store_SaveThenLoad_ReturnsTheSamePlace()
    {
        using var folder = new TempFolder("window");
        var store = new WindowPlacementStore(folder.Path);
        var saved = new WindowPlacement(12.5, -3, 1100, 700, true);

        store.Save(saved);

        Assert.Equal(saved, new WindowPlacementStore(folder.Path).Load());
    }

    [Fact]
    public void Store_NoFile_LoadsNull()
    {
        using var folder = new TempFolder("window");

        Assert.Null(new WindowPlacementStore(folder.Path).Load());
    }

    [Fact]
    public void Store_DamagedFile_LoadsNull()
    {
        using var folder = new TempFolder("window");
        File.WriteAllText(Path.Combine(folder.Path, "window.json"), "{ not json");

        Assert.Null(new WindowPlacementStore(folder.Path).Load());
    }

    [Fact]
    public void Store_FileWithoutPosition_OpensInTheCentre()
    {
        using var folder = new TempFolder("window");
        File.WriteAllText(Path.Combine(folder.Path, "window.json"), """{ "Width": 1100, "Height": 700 }""");

        WindowPlacement? saved = new WindowPlacementStore(folder.Path).Load();

        Assert.Null(Resolve(saved, MainScreen).Left);
    }

    [Fact]
    public void SettingsFileSavedByAnOlderVersion_StillLoadsWhenAWindowFileExists()
    {
        // The window place lives in window.json, so settings.json keeps the format every version reads.
        using var folder = new TempFolder("window");
        File.WriteAllText(Path.Combine(folder.Path, "settings.json"), """{ "PresetName": "Mine" }""");
        new WindowPlacementStore(folder.Path).Save(new WindowPlacement(0, 0, 1100, 700, false));

        WizardSettings settings = new SettingsStore(folder.Path).LoadLast();

        Assert.NotNull(settings);
        Assert.Equal(new WindowPlacement(0, 0, 1100, 700, false), new WindowPlacementStore(folder.Path).Load());
    }
}
