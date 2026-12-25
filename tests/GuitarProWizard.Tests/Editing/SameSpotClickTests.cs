using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The fretboard and the keyboard under the music act on a whole click only: the button goes down and up on the same spot (R1-C14-012).</summary>
public class SameSpotClickTests
{
    private static readonly FretSpot Spot = new(2, 5);

    [Fact]
    public void PressAndReleaseOnOneSpot_ClicksOnce()
    {
        var click = new SameSpotClick<FretSpot>();

        click.Press(Spot);

        Assert.True(click.IsHeld);
        Assert.Equal(Spot, click.Release(Spot));
        Assert.Null(click.Release(Spot));
    }

    [Fact]
    public void ReleaseWithoutAPressThere_DoesNothing()
    {
        // A drop-down list closes on the press, and only the release reaches the board under it.
        var click = new SameSpotClick<FretSpot>();

        Assert.Null(click.Release(Spot));

        click.Press(null);
        Assert.False(click.IsHeld);
        Assert.Null(click.Release(Spot));
    }

    [Fact]
    public void ReleaseOnAnotherSpotOrBesideTheBoard_DoesNothing()
    {
        var click = new SameSpotClick<int>();

        click.Press(60);
        Assert.Null(click.Release(62));

        click.Press(60);
        Assert.Null(click.Release(null));
    }

    [Fact]
    public void ALostCapture_ForgetsThePress()
    {
        var click = new SameSpotClick<int>();
        click.Press(60);

        click.Forget();

        Assert.Null(click.Release(60));
    }

    [Theory]
    [InlineData("FretboardControl.cs")]
    [InlineData("PianoControl.cs")]
    public void BothPanes_TakeTheirClicksFromTheSharedRule(string file)
    {
        string code = AppSource.File(file);

        Assert.Contains("SameSpotMouse.Listen", code);
        Assert.DoesNotContain("OnMouseLeftButtonUp", code);
    }

    [Fact]
    public void TheSharedMouseRule_HoldsTheMouse_AndForgetsWhenItIsTakenAway()
    {
        string code = AppSource.File("SameSpotMouse.cs");

        Assert.Contains("CaptureMouse()", code);
        Assert.Contains("LostMouseCapture", code);
    }
}
