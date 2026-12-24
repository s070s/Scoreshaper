using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A paste moves notes only: the sound changes of the tracks stay where they are.</summary>
public class ClipboardSoundTests
{
    private const string GuitarAndBass =
        "\\title \"Sounds\" . \\track \"Guitar\" \\instrument 27 :4 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 | 7.6 7.6 7.6 7.6 | 7.6 7.6 7.6 7.6 | "
        + "\\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4 0.4 0.4 0.4 | 0.4 0.4 0.4 0.4 | 0.4 0.4 0.4 0.4 | 0.4 0.4 0.4 0.4 |";

    private static Score Song() => TestSongs.FromAlphaTex(GuitarAndBass);

    private static Beat BeatAt(Score score, int track, int bar, int beat) => score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static List<SelectedItem> WholeBar(int track, int bar) =>
        Enumerable.Range(0, 4).Select(beat => new SelectedItem(new BeatPosition(track, 0, bar, 0, beat), null)).ToList();

    /// <summary>The sound, volume and pan of every track at every bar start, as one text.</summary>
    private static string Sounds(Score score) => string.Join(" / ", score.Tracks.Select(track => string.Join(" | ",
        SoundCarrier.ReadSoundsAtBarStarts(track).Select(sounds => string.Join(",", sounds.OrderBy(sound => sound.Key).Select(sound => $"{sound.Key}={sound.Value}"))))));

    private static PasteCommand PasteGuitarBar(Score score, int fromBar, int toBassBar)
    {
        var copied = ClipboardContent.Copy(score, WholeBar(0, fromBar), out string problem);
        Assert.Equal("", problem);
        return new PasteCommand(copied!, new BeatPosition(1, 0, toBassBar, 0, 0));
    }

    private static void AssertPasteKeepsTheSounds(Score score, int fromBar, int toBassBar)
    {
        var command = PasteGuitarBar(score, fromBar, toBassBar);
        var before = EditTestHelper.SavedContent(score);
        string sounds = Sounds(score);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(sounds, Sounds(score));
        command.Undo(score);
        Assert.Equal(sounds, Sounds(score));
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Paste_OfTheFirstBarOfATrack_DoesNotBringItsSound()
    {
        AssertPasteKeepsTheSounds(Song(), fromBar: 0, toBassBar: 2);
    }

    [Fact]
    public void Paste_OverTheFirstBeatOfATrack_KeepsTheTracksOwnSound()
    {
        AssertPasteKeepsTheSounds(Song(), fromBar: 0, toBassBar: 0);
    }

    [Fact]
    public void Paste_OverABeatWithASoundChange_KeepsTheChangeAndItsName()
    {
        var score = Song();
        Assert.True(new SetSoundChangeCommand(1, 2, 38).Apply(score).Success);
        string? name = BeatAt(score, 1, 2, 0).Text;

        AssertPasteKeepsTheSounds(score, fromBar: 0, toBassBar: 2);

        Assert.True(PasteGuitarBar(score, 0, 2).Apply(score).Success);
        Assert.Equal(name, BeatAt(score, 1, 2, 0).Text);
    }

    [Fact]
    public void Paste_OverASoundChangeInsideABar_PutsItOnThePastedBeatAtThatTime()
    {
        var score = Song();
        // The third quarter stands in the middle of the bar, as in an opened song.
        BeatAt(score, 1, 2, 2).Automations.Add(new Automation { Type = AutomationType.Instrument, Value = 38, IsVisible = true, RatioPosition = 0.5 });

        AssertPasteKeepsTheSounds(score, fromBar: 0, toBassBar: 2);

        Assert.True(PasteGuitarBar(score, 0, 2).Apply(score).Success);
        Assert.Equal(38, Assert.Single(BeatAt(score, 1, 2, 2).Automations).Value);
    }

    [Fact]
    public void Paste_OfABarWithASoundChange_BringsNeitherTheChangeNorItsName()
    {
        var score = Song();
        Assert.True(new SetSoundChangeCommand(0, 1, 29).Apply(score).Success);

        AssertPasteKeepsTheSounds(score, fromBar: 1, toBassBar: 2);

        Assert.True(PasteGuitarBar(score, 1, 2).Apply(score).Success);
        Assert.True(string.IsNullOrEmpty(BeatAt(score, 1, 2, 0).Text));
    }
}
