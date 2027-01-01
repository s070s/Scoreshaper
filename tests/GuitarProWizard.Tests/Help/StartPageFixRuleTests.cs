using AlphaTab.Model;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Help;

/// <summary>The small rules behind fixes of the window: the words of the notes strip, keys on a job's question, double clicks, lit notes, track colours and the Tracks page's song.</summary>
public class StartPageFixRuleTests
{
    [Theory]
    [InlineData(5, 5, "Bar 5 marked")]
    [InlineData(5, 8, "Bars 5 to 8 marked")]
    public void TheMark_IsSaidAsOneBarOrSeveral(int first, int last, string expected)
    {
        Assert.Equal(expected, StripWords.Marked(new BarRange(first, last)));
    }

    [Fact]
    public void NoMark_ThePlaceAndTheStatus_AreSaidInWords()
    {
        Assert.Equal("No bars marked", StripWords.Marked(null));
        Assert.Equal("Bar 12, beat 3", StripWords.Place(new BarBeat(12, 3)));
        Assert.Equal("Bar 12, beat 3, 0:12 / 1:45", StripWords.Status("Bar 12, beat 3", "0:12 / 1:45"));
        Assert.Equal("", StripWords.Status("", ""));
    }

    [Theory]
    [InlineData(300, false, true)]
    [InlineData(1500, false, false)]
    [InlineData(1500, true, true)]
    [InlineData(60000, true, true)]
    public void AJobsQuestion_TakesAKeyOnlyAfterASecondAndNeverAHeldOne(int milliseconds, bool isRepeat, bool isIgnored)
    {
        Assert.Equal(isIgnored, QuestionKeys.IsIgnored(TimeSpan.FromMilliseconds(milliseconds), isRepeat));
    }

    [Theory]
    [InlineData(true, false, 200, 0, true)]
    [InlineData(true, true, 200, 0, false)]
    [InlineData(true, false, 600, 0, false)]
    [InlineData(true, false, 200, 30, false)]
    [InlineData(false, false, 200, 0, false)]
    public void TheSecondPressOfADoubleClick_IsSwallowedOnlyOnAnotherThingAtThatPlace(
        bool firstHitButton, bool isSameButton, int milliseconds, int moved, bool isSwallowed)
    {
        bool answer = SecondPress.IsSwallowed(
            firstHitButton, isSameButton, TimeSpan.FromMilliseconds(milliseconds), TimeSpan.FromMilliseconds(500), moved, 0);

        Assert.Equal(isSwallowed, answer);
    }

    [Fact]
    public void ASoundingNote_HasAFrameInTheTextColourRoundItsOwnColour()
    {
        LitBox[] boxes = LitNoteBoxes.Of(10, 13, 4, 5, scale: 2, isContrastTheme: false);

        Assert.Equal([new LitBox(4.5, 1.5, 3, 2, LitInk.Text), new LitBox(5, 2, 2, 1, LitInk.Track)], boxes);
    }

    [Fact]
    public void WithAContrastTheme_AGapGoesRoundANoteInTheTextColour()
    {
        LitBox[] boxes = LitNoteBoxes.Of(10, 13, 4, 5, scale: 1, isContrastTheme: true);

        Assert.Equal([new LitBox(7, 1, 10, 8, LitInk.Ground), new LitBox(9, 3, 6, 4, LitInk.Text)], boxes);
    }

    [Theory]
    [InlineData(0x76, 0x76, 0x76, false)]
    [InlineData(0x4C, 0x4A, 0x48, false)]
    [InlineData(0x4C, 0x4A, 0x48, true)]
    public void AGreyMainColour_StillGivesSixTracksClearlyDifferentColours(byte red, byte green, byte blue, bool isDark)
    {
        var colours = Enumerable.Range(0, 6).Select(track => TrackHues.Of(new Rgb(red, green, blue), isDark, track)).ToList();

        for (int first = 0; first < colours.Count; first++)
        {
            for (int second = first + 1; second < colours.Count; second++)
            {
                Assert.True(Difference(colours[first], colours[second]) >= 40, $"tracks {first} and {second}");
            }
        }
    }

    [Fact]
    public void AColouredMainColour_IsTheFirstTracksColour()
    {
        Assert.Equal(LookChoices.BlueOnLight, TrackHues.Of(LookChoices.BlueOnLight, isDark: false, track: 0));
    }

    private static int Difference(Rgb first, Rgb second) =>
        Math.Max(Math.Abs(first.Red - second.Red), Math.Max(Math.Abs(first.Green - second.Green), Math.Abs(first.Blue - second.Blue)));

    [Fact]
    public void TheTracksPage_TakesTheFirstSongThatCanBeRead()
    {
        string[] files = ["A.gp", "B.gp", "C.gp"];
        var opened = new List<string>();

        var (place, song) = FirstReadableSong.Find(files, CancellationToken.None, file => Open(file, opened, damaged: "A.gp"));

        Assert.Equal(1, place);
        Assert.NotNull(song);
        Assert.Equal(["A.gp", "B.gp"], opened);
        Assert.Equal("Tracks of B.gp (A.gp could not be read)", FirstReadableSong.Title(files, place));
        Assert.Equal("Tracks of C.gp (2 files before it could not be read)", FirstReadableSong.Title(files, 2));
        Assert.Equal("Tracks of A.gp", FirstReadableSong.Title(files, 0));
    }

    [Fact]
    public void TheTracksPage_WithOnlyDamagedFiles_GivesNone()
    {
        var (place, song) = FirstReadableSong.Find(["A.gp"], CancellationToken.None, _ => throw new InvalidDataException());

        Assert.Equal(-1, place);
        Assert.Null(song);
        Assert.Equal("A.gp could not be read, so its tracks are not shown. Type a rule instead.", FirstReadableSong.NoneText("A.gp"));
    }

    private static Score Open(string file, List<string> opened, string damaged)
    {
        opened.Add(file);
        return file == damaged ? throw new InvalidDataException() : new Score();
    }
}
