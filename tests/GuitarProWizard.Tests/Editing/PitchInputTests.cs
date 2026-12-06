using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class PitchInputTests
{
    private const int MiddleC = 60;
    private const int NoSharpsOrFlats = 0;
    private const int OneSharp = 1;
    private const int TwoFlats = -2;
    private const int Up = 1;
    private const int Down = -1;

    [Theory]
    [InlineData('C', 62, 60)]
    [InlineData('c', 62, 60)]
    [InlineData('A', 60, 57)]
    [InlineData('G', 60, 55)]
    [InlineData('B', 60, 59)]
    [InlineData('E', 60, 64)]
    [InlineData('F', 60, 65)]
    public void FromLetter_TakesTheNoteNearestToThePreviousOne(char letter, int previous, int expected)
    {
        Assert.Equal(expected, PitchInput.FromLetter(letter, previous));
    }

    [Fact]
    public void FromLetter_ATritoneAwayGoesUp()
    {
        Assert.Equal(71, PitchInput.FromLetter('B', 65));
        Assert.Equal(77, PitchInput.FromLetter('F', 71));
    }

    [Fact]
    public void FromLetter_IsNullForAnotherCharacterAndStaysInTheMidiRange()
    {
        Assert.Null(PitchInput.FromLetter('H', MiddleC));
        Assert.Equal(11, PitchInput.FromLetter('B', 1));
        Assert.Equal(124, PitchInput.FromLetter('E', 127));
        Assert.Equal(122, PitchInput.FromLetter('D', 127));
    }

    [Fact]
    public void StepInKey_MovesOneScaleStep()
    {
        Assert.Equal(62, PitchInput.StepInKey(MiddleC, Up, NoSharpsOrFlats));
        Assert.Equal(59, PitchInput.StepInKey(MiddleC, Down, NoSharpsOrFlats));
        Assert.Equal(65, PitchInput.StepInKey(64, Up, NoSharpsOrFlats));
    }

    [Fact]
    public void StepInKey_UsesTheKeysScaleAndAPitchOutsideItGoesToTheNearestScaleNote()
    {
        // G major has F-sharp: F natural (65) is outside it, so it goes up to F-sharp or down to E.
        Assert.Equal(66, PitchInput.StepInKey(65, Up, OneSharp));
        Assert.Equal(64, PitchInput.StepInKey(65, Down, OneSharp));
        Assert.Equal(66, PitchInput.StepInKey(67, Down, OneSharp));
        // B-flat major (two flats): the step above A is B-flat, below B-flat is A.
        Assert.Equal(70, PitchInput.StepInKey(69, Up, TwoFlats));
        Assert.Equal(69, PitchInput.StepInKey(70, Down, TwoFlats));
        Assert.Equal(60, PitchInput.StepInKey(61, Down, NoSharpsOrFlats));
        Assert.Equal(62, PitchInput.StepInKey(61, Up, NoSharpsOrFlats));
    }

    [Fact]
    public void StepInKey_BeyondTheMidiRangeIsNull()
    {
        Assert.Null(PitchInput.StepInKey(127, Up, NoSharpsOrFlats));
        Assert.Null(PitchInput.StepInKey(0, Down, NoSharpsOrFlats));
    }

    [Fact]
    public void StepOctave_MovesTwelveSemitonesAndStopsAtTheEdges()
    {
        Assert.Equal(72, PitchInput.StepOctave(MiddleC, Up));
        Assert.Equal(48, PitchInput.StepOctave(MiddleC, Down));
        Assert.Null(PitchInput.StepOctave(120, Up));
        Assert.Null(PitchInput.StepOctave(11, Down));
    }
}
