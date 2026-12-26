using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A sound change keeps its time when the beats around it are cleared, redivided, reordered or lengthened (R3-D02-002).</summary>
public class HeldSoundChangeTests
{
    private const string Bars = "0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |";
    private const string RestsInBarTwo = "0.6 2.6 3.6 5.6 | r.4 r.4 3.6 5.6 | 0.6 2.6 3.6 5.6 |";
    private const int SynthBass = 38;

    private static Score WithChangeAtBarTwo(string bars)
    {
        var score = TestSongs.FromAlphaTex(Song(bars));
        Assert.True(new SetSoundChangeCommand(0, 1, SynthBass).Apply(score).Success);
        return score;
    }

    private static string Sounds(Score score) => string.Join(" / ", SoundCarrier.ReadSoundsAtBarStarts(score.Tracks[0])
        .Select(sounds => string.Join(",", sounds.OrderBy(sound => sound.Key).Select(sound => $"{sound.Key}={sound.Value}"))));

    private static List<Beat> BarTwo(Score score) => [.. score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats];

    private static List<SelectedItem> WholeBarTwo() => Enumerable.Range(0, 4).Select(beat => new SelectedItem(Beat(1, beat), null)).ToList();

    private static IEditCommand Command(string name) => name switch
    {
        "clear" => new ClearBarsCommand([Beat(1, 0)]),
        "length" => new SetLengthCommand([Beat(1, 0), Beat(1, 1)], Duration.Half),
        "retrograde" => new RetrogradeCommand(WholeBarTwo()),
        _ => new DisplaceCommand(WholeBarTwo(), 960, DisplaceEdge.Wrap),
    };

    [Theory]
    [InlineData("clear", Bars)]
    [InlineData("length", RestsInBarTwo)]
    [InlineData("retrograde", Bars)]
    [InlineData("displace", Bars)]
    public void SoundChange_StaysAtTheStartOfItsBar(string name, string bars)
    {
        var score = WithChangeAtBarTwo(bars);
        string sounds = Sounds(score);
        string? words = BarTwo(score)[0].Text;

        var result = Command(name).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(sounds, Sounds(score));
        Assert.Equal(words, BarTwo(score)[0].Text);
        Assert.Single(BarTwo(score).SelectMany(beat => beat.Automations));
        EditTestHelper.AssertUndoRestoresBytes(WithChangeAtBarTwo(bars), Command(name));
    }

    [Fact]
    public void ChangeUnderALongerNote_GoesBehindIt()
    {
        static Score WithChangeOnTheRest()
        {
            var score = TestSongs.FromAlphaTex(Song("0.6 r 3.6 5.6 |"));
            score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Automations.Add(Automation.BuildInstrumentAutomation(false, 0, SynthBass));
            return score;
        }

        var changed = WithChangeOnTheRest();

        Assert.True(new SetLengthCommand([Beat(0, 0)], Duration.Half).Apply(changed).Success);

        var beats = changed.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Contains(beats[1].Automations, mark => (int)mark.Value == SynthBass);
        Assert.DoesNotContain(beats[0].Automations, mark => (int)mark.Value == SynthBass);
        EditTestHelper.AssertUndoRestoresBytes(WithChangeOnTheRest(), new SetLengthCommand([Beat(0, 0)], Duration.Half));
    }

    [Fact]
    public void SplitBar_ThatCutsARest_KeepsItsSoundOnTheFirstPiece()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" :2 0.6 2.6 | \\track \"B\" r.1 |");
        var rest = score.Tracks[1].Staves[0].Bars[0].Voices[0].Beats[0];
        rest.Automations.Add(Automation.BuildInstrumentAutomation(false, 0, SynthBass));
        int changes = rest.Automations.Count;

        var result = new SplitBarCommand(Beat(0, 1)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(changes, score.Tracks[1].Staves[0].Bars[0].Voices[0].Beats[0].Automations.Count);
    }
}
