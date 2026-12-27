using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>R13-P06-001: a command that makes the rests of several bars new keeps what stands on them, at its time.</summary>
[Collection(AlphaTabCollection.Name)]
public class RunRestMarksTests
{
    private const int Distortion = 30;
    private const int Volume = 8;
    private const int OtherSound = 38;

    private const string Bass = " \\track \"B\" \\instrument 33 \\tuning G2 D2 A1 E1 ";
    private const string PlainFirstBar = ":4 5.6 6.6 7.6 8.6";
    private const string TripletFirstBar = ":8 5.6 {tu 3} 6.6 {tu 3} 7.6 {tu 3} :4 8.6 8.6 8.6";
    private const string Marked = "r.1 {txt \"Fade out\" ch \"Am\"}";
    private const string RestsAtTheEnd = ":4 0.4 0.3 0.4 0.3 | 0.4 0.3 0.4 0.3 | " + Marked + " | r.1 |";
    private const string NotesBehind = ":4 0.4 0.3 0.4 0.3 | 0.4 0.3 0.4 0.3 | " + Marked + " | :4 0.4 0.3 0.4 0.3 |";

    private static Score Open(string firstBar, string bass) => TestSongs.FromAlphaTex(
        $"\\title \"T\" . \\track \"G\" {firstBar} | :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |{Bass}{bass}");

    private static Beat BeatOf(Score score, int track, int bar, int beat) => score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static void GiveSounds(Beat beat)
    {
        beat.Automations.Add(Automation.BuildInstrumentAutomation(false, 0, Distortion));
        beat.Automations.Add(new Automation { Type = AutomationType.Volume, Value = Volume });
    }

    private static Score WithMarksOnBarThree(string firstBar, string bass)
    {
        var score = Open(firstBar, bass);
        GiveSounds(BeatOf(score, 1, 2, 0));
        return score;
    }

    /// <summary>Every mark of the track with its time in ticks from the start of the song.</summary>
    private static List<string> Marks(Score score, int track, int voice = 0)
    {
        var marks = new List<string>();
        double barStart = 0;
        foreach (var bar in score.Tracks[track].Staves[0].Bars)
        {
            foreach (var beat in bar.Voices[voice].Beats)
            {
                double time = barStart + beat.DisplayStart;
                marks.AddRange(beat.Automations.Where(mark => mark.Type == AutomationType.Volume && (int)mark.Value == Volume).Select(_ => $"{time} volume"));
                marks.AddRange(beat.Automations.Where(mark => mark.Type == AutomationType.Instrument && (int)mark.Value == Distortion).Select(_ => $"{time} sound"));
                if (!string.IsNullOrEmpty(beat.Text))
                {
                    marks.Add($"{time} text {beat.Text}");
                }

                if (!string.IsNullOrEmpty(beat.ChordId))
                {
                    marks.Add($"{time} chord {beat.Chord?.Name}");
                }
            }

            barStart += bar.MasterBar.CalculateDuration();
        }

        return [.. marks.Order()];
    }

    private static List<string> MarksAt(int time) => [$"{time} chord Am", $"{time} sound", $"{time} text Fade out", $"{time} volume"];

    [Theory]
    [InlineData(6, PlainFirstBar, RestsAtTheEnd)]
    [InlineData(6, TripletFirstBar, RestsAtTheEnd)]
    [InlineData(2, PlainFirstBar, RestsAtTheEnd)]
    [InlineData(2, TripletFirstBar, RestsAtTheEnd)]
    [InlineData(3, PlainFirstBar, RestsAtTheEnd)]
    [InlineData(6, PlainFirstBar, NotesBehind)]
    [InlineData(2, PlainFirstBar, NotesBehind)]
    public void ANewTimeSignature_KeepsEveryMarkOfABarOfRestAtItsTime(int beats, string firstBar, string bass)
    {
        var score = WithMarksOnBarThree(firstBar, bass);
        Assert.Equal(MarksAt(7680), Marks(score, 1));

        var result = new TimeSignatureCommand(0, beats, 4).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(MarksAt(7680), Marks(score, 1));
        Assert.Equal(Distortion, SoundCarrier.ReadSoundsAtBarStarts(score.Tracks[1])[^1][AutomationType.Instrument]);
        EditTestHelper.AssertUndoAndRedo(WithMarksOnBarThree(firstBar, bass), new TimeSignatureCommand(0, beats, 4));
    }

    [Fact]
    public void ANewTimeSignature_LeavesASilentTrackOneRestInEveryBar()
    {
        var score = Open(PlainFirstBar, ":4 r r r r | r.1 | r.1 | r.1 |");

        Assert.True(new TimeSignatureCommand(0, 3, 4).Apply(score).Success);

        Assert.All(score.Tracks[1].Staves[0].Bars, bar => Assert.Empty(Assert.Single(bar.Voices[0].Beats).Notes));
    }

    [Fact]
    public void ArrangeIntoBars_KeepsTheMarksOfTheRestsAfterTheLastNote()
    {
        Score InShorterBars()
        {
            var score = WithMarksOnBarThree(PlainFirstBar, RestsAtTheEnd);
            score.MasterBars.ToList().ForEach(masterBar => masterBar.TimeSignatureNumerator = 3);
            return score;
        }

        ArrangeIntoBarsCommand Arrange() => new([.. Enumerable.Range(0, 4).Select(bar => new SelectedItem(new BeatPosition(1, 0, bar, 0, 0), null))]);
        var arranged = InShorterBars();

        var result = Arrange().Apply(arranged);

        Assert.True(result.Success, result.Message);
        Assert.Equal(MarksAt(7680), Marks(arranged, 1));
        EditTestHelper.AssertUndoAndRedo(InShorterBars(), Arrange());
    }

    [Fact]
    public void RepeatSelected_PutsTheMarksOfTheRestsAfterTheLastNoteLaterByTheCopies()
    {
        static Score Song()
        {
            var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" :4 1.6 2.6 3.6 4.6 | " + Marked + " | r.1 |" + Bass + ":4 0.4 0.3 0.4 0.3 | 0.4 0.3 0.4 0.3 | 0.4 0.3 0.4 0.3 |");
            GiveSounds(BeatOf(score, 0, 1, 0));
            return score;
        }

        static RepeatSelectedCommand Repeat() => new([.. Enumerable.Range(0, 4).Select(beat => new SelectedItem(new BeatPosition(0, 0, 0, 0, beat), null))], 1);
        var score = Song();

        var result = Repeat().Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(MarksAt(7680), Marks(score, 0));
        EditTestHelper.AssertUndoAndRedo(Song(), Repeat());
    }

    [Fact]
    public void RepeatSelected_LeavesAMarkBeforeTheEndOfTheSelectionAtItsTime_InAVoiceThatGoesAlong()
    {
        static Score Song()
        {
            var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" :4 1.6 2.6 3.6 4.6 | r.1 | \\voice :4 5.5 r r r | :4 5.5 r r r |");
            var rest = score.Tracks[0].Staves[0].Bars[0].Voices[1].Beats[1];
            GiveSounds(rest);
            rest.Text = "Fade out";
            return score;
        }

        static RepeatSelectedCommand Repeat() => new([.. Enumerable.Range(2, 2).Select(beat => new SelectedItem(new BeatPosition(0, 0, 0, 0, beat), null))], 1);
        var score = Song();

        var result = Repeat().Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(["960 sound", "960 text Fade out", "960 volume"], Marks(score, 0, voice: 1));
        EditTestHelper.AssertUndoAndRedo(Song(), Repeat());
    }

    [Fact]
    public void RepeatSelected_KeepsAMarkOnASelectedRest_AtItsTime()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" :4 1.6 r r r | r.1 |" + Bass + ":4 0.4 0.3 0.4 0.3 | 0.4 0.3 0.4 0.3 |");
        BeatOf(score, 0, 0, 1).Text = "Fade out";
        var repeat = new RepeatSelectedCommand([.. Enumerable.Range(0, 3).Select(beat => new SelectedItem(new BeatPosition(0, 0, 0, 0, beat), null))], 1);

        var result = repeat.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Contains("960 text Fade out", Marks(score, 0));
    }

    private const string PickupSong = "\\title \"T\" . \\track \"A\" :4 1.6 2.6 3.6 4.6 | 5.6 6.6 7.6 8.6 |" + Bass
        + ":4 0.4 r.4 r.2 {txt \"Fade out\" ch \"Am\"} | :4 0.4 0.3 0.4 0.3 |";

    private static Score Pickup(bool secondBarHasASound)
    {
        var score = TestSongs.FromAlphaTex(PickupSong);
        GiveSounds(BeatOf(score, 1, 0, 2));
        if (secondBarHasASound)
        {
            BeatOf(score, 1, 1, 0).Automations.Add(Automation.BuildInstrumentAutomation(false, 0, OtherSound));
        }

        return score;
    }

    [Fact]
    public void APickup_PutsATextPastItsEndOnItsLastBeat_AndTheSoundAndVolumeOnBarTwo()
    {
        var score = Pickup(secondBarHasASound: false);

        var result = new PickupBarCommand(8).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(["1920 sound", "1920 volume", "960 chord Am", "960 text Fade out"], Marks(score, 1));
        EditTestHelper.AssertUndoAndRedo(Pickup(secondBarHasASound: false), new PickupBarCommand(8));
    }

    [Fact]
    public void APickup_LeavesTheSoundThatBarTwoHasAlready()
    {
        var score = Pickup(secondBarHasASound: true);

        Assert.True(new PickupBarCommand(8).Apply(score).Success);

        var first = BeatOf(score, 1, 1, 0);
        Assert.Equal(OtherSound, (int)Assert.Single(first.Automations, mark => mark.Type == AutomationType.Instrument).Value);
        Assert.Contains(first.Automations, mark => mark.Type == AutomationType.Volume && (int)mark.Value == Volume);
    }
}
