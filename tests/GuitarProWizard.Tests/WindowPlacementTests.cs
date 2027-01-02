using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests;

/// <summary>The main window opens where it was left, never larger than the screen, and never out of sight.</summary>
public class WindowPlacementTests
{
    private const double DefaultWidth = 1280;
    private const double DefaultHeight = 860;
    private const double MinimumWidth = 1090;
    private const double MinimumHeight = 660;

    // All sizes are device pixels. A 1366x768 laptop at 125 % scaling: 1093x566 window units above the taskbar.
    private static readonly ScreenArea SmallLaptop = new(0, 0, 1366, 708, 1.25);
    // A full-HD screen at 100 % (taskbar 40 px) with a second 4K screen at 150 % on its right.
    private static readonly ScreenArea MainScreen = new(0, 0, 1920, 1040);
    private static readonly ScreenArea SecondScreen = new(1920, 0, 3840, 2120, 1.5);

    private static WindowPlacement Saved(double left, double top, double width, double height, bool maximised = false) =>
        new(left, top, width, height, maximised, WindowPlacement.CurrentVersion);

    private static WindowPlacement.Start Resolve(WindowPlacement? saved, params ScreenArea[] screens) =>
        WindowPlacement.Resolve(saved, screens, DefaultWidth, DefaultHeight, MinimumWidth, MinimumHeight);

    private static void AssertInside(WindowPlacement place, ScreenArea screen)
    {
        Assert.True(place.Width <= screen.Width, $"width {place.Width} > {screen.Width}");
        Assert.True(place.Height <= screen.Height, $"height {place.Height} > {screen.Height}");
        Assert.True(place.Left >= screen.Left, $"left {place.Left} < {screen.Left}");
        Assert.True(place.Top >= screen.Top, $"top {place.Top} < {screen.Top}");
        Assert.True(place.Left + place.Width <= screen.Right, "right edge outside the screen");
        Assert.True(place.Top + place.Height <= screen.Bottom, "bottom edge outside the screen");
    }

    [Fact]
    public void Resolve_NothingSaved_CentresTheDefaultSizeOnTheMainScreen()
    {
        WindowPlacement place = Resolve(null, MainScreen).Place;

        Assert.Equal(DefaultWidth, place.Width);
        Assert.Equal(DefaultHeight, place.Height);
        Assert.Equal(320, place.Left);
        Assert.Equal(90, place.Top);
        Assert.True(place.IsMaximised);
    }

    [Fact]
    public void Resolve_NothingSaved_DefaultSizeIsCutToTheWorkAreaOfASmallLaptop()
    {
        WindowPlacement.Start start = Resolve(null, SmallLaptop);

        AssertInside(start.Place, SmallLaptop);
        Assert.Equal(1366, start.Place.Width);
        Assert.Equal(708, start.Place.Height);
    }

    [Fact]
    public void Resolve_SmallLaptop_LowersTheMinimumSoTheWindowFitsTheScreen()
    {
        WindowPlacement.Start start = Resolve(null, SmallLaptop);

        Assert.True(start.MinimumWidth <= 1093, $"minimum width {start.MinimumWidth}");
        Assert.True(start.MinimumHeight <= 566.4, $"minimum height {start.MinimumHeight}");
    }

    [Theory]
    [InlineData(640, 1.0, 2.0, 1280)]
    [InlineData(1280, 2.0, 1.0, 640)]
    [InlineData(900, 1.5, 1.5, 900)]
    [InlineData(640, 0, 2.0, 640)] // a file from before the scale was kept
    public void Resolve_OnAScreenWithAnotherScale_KeepsTheSizeForTheEye(double width, double savedScale, double screenScale, double expected)
    {
        var screen = new ScreenArea(0, 0, 3840, 2080, screenScale);
        var saved = new WindowPlacement(100, 100, width, width, IsMaximised: false, WindowPlacement.CurrentVersion, savedScale);

        WindowPlacement place = WindowPlacement.Resolve(saved, [screen], 640, 600, 200, 200).Place;

        Assert.Equal((expected, expected), (place.Width, place.Height));
    }

    [Fact]
    public void Resolve_SavedSmallWindowOnASmallLaptop_StaysInsideTheScreen()
    {
        // The saved window is wider and taller than this screen (it was saved on a bigger monitor).
        WindowPlacement.Start start = Resolve(Saved(40, 30, 2000, 1500), SmallLaptop);

        AssertInside(start.Place, SmallLaptop);
        Assert.True(start.MinimumWidth <= 1093);
        Assert.True(start.MinimumHeight <= 566.4);
    }

    [Fact]
    public void Resolve_ScreenSmallerThanTheMinimum_NeverGivesAWindowLargerThanTheScreen()
    {
        var tiny = new ScreenArea(100, 50, 900, 600);

        WindowPlacement.Start fromNothing = Resolve(null, tiny);
        WindowPlacement.Start fromSaved = Resolve(Saved(150, 80, 1200, 700), tiny);

        AssertInside(fromNothing.Place, tiny);
        AssertInside(fromSaved.Place, tiny);
        Assert.Equal(900, fromNothing.MinimumWidth);
        Assert.Equal(600, fromSaved.MinimumHeight);
    }

    [Fact]
    public void Resolve_BigScreen_KeepsTheNormalMinimum()
    {
        WindowPlacement.Start start = Resolve(null, MainScreen);

        Assert.Equal(MinimumWidth, start.MinimumWidth);
        Assert.Equal(MinimumHeight, start.MinimumHeight);
    }

    [Fact]
    public void Resolve_SavedPlaceOnScreen_IsRestoredWithMaximisedState()
    {
        WindowPlacement saved = Saved(100, 5, 1100, 700, true);

        Assert.Equal(saved, Resolve(saved, MainScreen).Place);
    }

    [Fact]
    public void Resolve_SavedPlaceThatWasNotMaximised_OpensMaximisedAndKeepsItsSizeForUnMaximising()
    {
        WindowPlacement saved = Saved(100, 5, 1100, 700, false);

        WindowPlacement place = Resolve(saved, MainScreen).Place;

        Assert.True(place.IsMaximised);
        Assert.Equal(saved with { IsMaximised = true }, place);
    }

    [Fact]
    public void Resolve_SavedSizeLargerThanTheScreen_OpensClampedInsideIt()
    {
        WindowPlacement place = Resolve(Saved(300, 100, 6000, 4000), MainScreen).Place;

        AssertInside(place, MainScreen);
        Assert.Equal(1920, place.Width);
        Assert.Equal(1040, place.Height);
    }

    [Fact]
    public void Resolve_SavedPlaceHangingOverTheEdge_IsMovedInside()
    {
        WindowPlacement place = Resolve(Saved(1000, 600, 1100, 700), MainScreen).Place;

        Assert.Equal(820, place.Left);
        Assert.Equal(340, place.Top);
    }

    [Fact]
    public void Resolve_SavedPlaceOnTheSecondScreen_StaysThereAndUsesItsScale()
    {
        WindowPlacement saved = Saved(2200, 100, 1900, 1300);

        WindowPlacement.Start start = Resolve(saved, MainScreen, SecondScreen);

        Assert.Equal(saved with { IsMaximised = true }, start.Place);
        Assert.Equal(MinimumWidth, start.MinimumWidth);
    }

    [Fact]
    public void Resolve_SavedPlaceOnAnUnpluggedScreen_FallsBackToTheCentre()
    {
        WindowPlacement place = Resolve(Saved(2200, 100, 1900, 1300, true), MainScreen).Place;

        Assert.Equal(320, place.Left);
        Assert.Equal(90, place.Top);
        Assert.Equal(DefaultWidth, place.Width);
        Assert.True(place.IsMaximised);
    }

    [Fact]
    public void Resolve_SavedPlaceFarOffEveryScreen_FallsBackToTheCentre()
    {
        WindowPlacement place = Resolve(Saved(-32000, -32000, 1280, 860), MainScreen, SecondScreen).Place;

        Assert.Equal(320, place.Left);
        AssertInside(place, MainScreen);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-5, 700)]
    [InlineData(double.NaN, 500)]
    public void Resolve_SavedSizeThatMakesNoSense_FallsBackToTheCentre(double width, double height)
    {
        WindowPlacement place = Resolve(Saved(10, 10, width, height), MainScreen).Place;

        Assert.Equal(320, place.Left);
        Assert.Equal(DefaultWidth, place.Width);
    }

    [Fact]
    public void Resolve_NoScreenKnown_KeepsTheDefaultSize()
    {
        WindowPlacement place = Resolve(Saved(10, 10, 1100, 700, true)).Place;

        Assert.Equal(DefaultWidth, place.Width);
        Assert.True(place.IsMaximised);
    }

    [Fact]
    public void Store_SaveThenLoad_ReturnsTheSamePlace()
    {
        using var folder = new TempFolder("window");
        WindowPlacement saved = Saved(12.5, -3, 1100, 700, true);

        new WindowPlacementStore(folder.Path).Save(saved);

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
    public void Store_FileFromAnEarlierBuildInWindowUnits_OpensInTheCentre()
    {
        // The first version saved window units without a Version; those numbers are not pixels.
        using var folder = new TempFolder("window");
        File.WriteAllText(Path.Combine(folder.Path, "window.json"),
            """{"Left":2200,"Top":100,"Width":1400,"Height":900,"IsMaximised":true}""");

        WindowPlacement? saved = new WindowPlacementStore(folder.Path).Load();
        WindowPlacement place = Resolve(saved, MainScreen, SecondScreen).Place;

        Assert.Equal(320, place.Left);
        Assert.Equal(DefaultWidth, place.Width);
        Assert.True(place.IsMaximised);
    }

    [Fact]
    public void IsOnAScreen_SavedPlaceOnAScreen_IsTrue_ButNotWhenNothingIsSavedOrTheScreenIsUnplugged()
    {
        Assert.True(WindowPlacement.IsOnAScreen(Saved(100, 100, 600, 400), [MainScreen]));
        Assert.False(WindowPlacement.IsOnAScreen(null, [MainScreen]));
        Assert.False(WindowPlacement.IsOnAScreen(Saved(2200, 100, 600, 400), [MainScreen]));
        Assert.False(WindowPlacement.IsOnAScreen(Saved(100, 100, 600, 400), []));
    }

    [Fact]
    public void Store_ADialogFile_IsKeptApartFromTheMainWindowFile()
    {
        using var folder = new TempFolder("window");

        new WindowPlacementStore(folder.Path).Save(Saved(0, 0, 1100, 700, true));
        new WindowPlacementStore(folder.Path, "kit-map-window.json").Save(Saved(50, 60, 640, 500));

        Assert.Equal(Saved(50, 60, 640, 500), new WindowPlacementStore(folder.Path, "kit-map-window.json").Load());
        Assert.Equal(Saved(0, 0, 1100, 700, true), new WindowPlacementStore(folder.Path).Load());
    }

    [Fact]
    public void SettingsFileSavedByAnOlderVersion_StillLoadsWhenAWindowFileExists()
    {
        // The window place lives in window.json, so settings.json keeps the format every version reads.
        using var folder = new TempFolder("window");
        File.WriteAllText(Path.Combine(folder.Path, "settings.json"), """{ "PresetName": "Mine" }""");
        new WindowPlacementStore(folder.Path).Save(Saved(0, 0, 1100, 700, false));

        WizardSettings settings = new SettingsStore(folder.Path).LoadLast();

        Assert.NotNull(settings);
        Assert.Equal(Saved(0, 0, 1100, 700, false), new WindowPlacementStore(folder.Path).Load());
    }
}
