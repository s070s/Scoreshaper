using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Editing;
using Melanchall.DryWetMidi.Core;

namespace GuitarProWizard.Tests.Editing;

/// <summary>SS-ED4-TUNER-WINDOW: what the Tuner window shows (the logic behind it, with no window and no microphone): the strings of the track, the note and cents, Free tuning, and the reference notes.</summary>
public class TunerToolTests
{
    private const string Standard = "\\title \"T\" . \\track \"G\" :4 r r r r |";
    private const string Bass = "\\title \"T\" . \\track \"B\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 r r r r |";
    private const string Drums = "\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 36 42 38 42 |";

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static double Detuned(double hertz, double cents) => hertz * Math.Pow(2, cents / 1200);

    [Fact]
    public void AGuitarTrack_HasItsSixStrings_LowestFirst_WithTheirNoteNames()
    {
        var state = TunerTool.Open(Open(Standard));

        Assert.Equal(["E2", "A2", "D3", "G3", "B3", "E4"], state.Strings.Select(tuned => tuned.Name));
        Assert.False(state.IsFree);
    }

    [Fact]
    public void ABassTrack_HasItsFourStrings()
    {
        Assert.Equal(["E1", "A1", "D2", "G2"], TunerTool.Open(Open(Bass)).Strings.Select(tuned => tuned.Name));
    }

    [Fact]
    public void ATrackWithoutStrings_HasNoStrings_AndStartsInFreeTuning()
    {
        var state = TunerTool.Open(Open(Drums));

        Assert.Empty(state.Strings);
        Assert.True(state.IsFree);
    }

    [Theory]
    [InlineData(82.41, "E2", 0, true)]
    [InlineData(110, "A2", 0, true)]
    [InlineData(329.63, "E4", 0, true)]
    public void AnInTuneString_ShowsItsNote_AtZeroCents_InGreen(double hertz, string note, double cents, bool isInTune)
    {
        var reading = TunerTool.Open(Open(Standard)).Read(hertz);

        Assert.Equal(note, reading.Note);
        Assert.InRange(reading.Cents, cents - 0.5, cents + 0.5);
        Assert.Equal(isInTune, reading.IsInTune);
    }

    [Theory]
    // The edge of the green is 5 cents; the pitch is set a hair inside it, so rounding cannot decide the test.
    [InlineData(5, true)]
    [InlineData(-5, true)]
    [InlineData(6, false)]
    [InlineData(-6, false)]
    [InlineData(30, false)]
    public void TheNeedle_IsGreenWithin5Cents_AndNotBeyond(double cents, bool isInTune)
    {
        var reading = TunerTool.Open(Open(Standard)).Read(Detuned(TunerState.HertzOf(40), cents - (Math.Sign(cents) * 0.001)));

        Assert.Equal("E2", reading.Note);
        Assert.Equal(isInTune, reading.IsInTune);
        Assert.InRange(reading.Cents, cents - 0.1, cents + 0.1);
    }

    [Fact]
    public void AStringFarOffPitch_IsMeasuredFromTheNearestString_AndTheNeedleStopsAtTheEnd()
    {
        // 100 Hz is 165 cents under A2 and 256 over E2.
        var reading = TunerTool.Open(Open(Standard)).Read(100);

        Assert.Equal("A2", reading.Note);
        Assert.InRange(reading.Cents, -166, -164);
        Assert.Equal(-TunerState.NeedleCents, reading.NeedlePlace);
        Assert.False(reading.IsInTune);
    }

    private const double LowE = 82.41;

    private static string Tuned(string strings) => "\\title \"T\" . \\track \"G\" \\tuning " + strings + " :4 r r r r |";

    private const string CSharpStandard = "C#4 G#3 E3 B2 F#2 C#2";

    [Fact]
    public void FarFromEveryString_NamesTheNoteHeardAndTheNearestString_WithoutAdvice()
    {
        var state = TunerTool.Open(Open(Tuned(CSharpStandard)));

        var reading = state.Read(LowE);

        Assert.Equal("F#2", reading.Note);
        Assert.Equal("E2", reading.Title);
        Assert.Equal("Heard E2. Nearest string: F#2, 2 semitones higher. Click the string you are tuning.", reading.Words);
        Assert.Null(state.SentenceToSay(reading, TimeSpan.FromSeconds(1)));
        Assert.Equal(reading.Words, state.SentenceToSay(reading, TimeSpan.FromSeconds(2.1)));
    }

    [Theory]
    [InlineData(CSharpStandard, "C#2", "3 semitones too high, loosen the string", 300)]
    [InlineData("E4 B3 G3 D3 A2 C2", "C2", "4 semitones too high, loosen the string", 400)]
    public void TheAimedString_GetsTheWholeDistanceAndTheDirection(string strings, string aimed, string words, int cents)
    {
        var state = TunerTool.Open(Open(Tuned(strings)));
        state.Aim(state.Strings.Single(tuned => tuned.Name == aimed));

        var reading = state.Read(LowE);

        Assert.Equal(words, reading.Words);
        Assert.Equal($"{aimed}, string 6", reading.Title);
        Assert.InRange(reading.Cents, cents - 1, cents + 1);
        Assert.Equal(TunerState.NeedleCents, reading.NeedlePlace);
    }

    [Fact]
    public void InAutomaticMode_TheStringIsNamedWithItsNumber_SoAGreenNoteOnTheWrongStringShows()
    {
        var reading = TunerTool.Open(Open(Tuned("B3 F#3 D3 A2 E2 B1"))).Read(LowE);

        Assert.Equal("E2, string 5", reading.Title);
        Assert.True(reading.IsInTune);
    }

    [Theory]
    [InlineData(1, "+1 cent, in tune")]
    [InlineData(-1, "-1 cent, in tune")]
    public void AStringOneCentOff_IsSaidInTheSingular(int cents, string words)
    {
        var reading = TunerTool.Open(Open(Standard)).Read(Detuned(TunerState.HertzOf(40), cents));

        Assert.Equal(words, reading.Words);
    }

    [Fact]
    public void AStringAFewCentsOff_ReadsAsBefore()
    {
        var reading = TunerTool.Open(Open(Standard)).Read(Detuned(TunerState.HertzOf(40), -30));

        Assert.Equal("-30 cents, too low, tighten the string", reading.Words);
    }

    [Fact]
    public void ASecondClickOrAChosenMode_GoesBackToTheNearestString()
    {
        var state = TunerTool.Open(Open(Standard));
        var lowest = state.Strings[0];

        state.Aim(lowest);
        Assert.Same(lowest, state.Aimed);
        state.Aim(lowest);
        Assert.Null(state.Aimed);

        state.Aim(lowest);
        state.IsFree = false;
        Assert.Null(state.Aimed);
    }

    [Fact]
    public void WhileTheNoteOfAButtonSounds_ReadingsAreNotTaken()
    {
        var state = TunerTool.Open(Open(Standard));
        Assert.False(state.IsOwnNoteSounding(TimeSpan.Zero));

        state.NoteStarted(TimeSpan.FromSeconds(10));

        Assert.True(state.IsOwnNoteSounding(TimeSpan.FromSeconds(11)));
        Assert.False(state.IsOwnNoteSounding(TimeSpan.FromSeconds(12)));
    }

    [Fact]
    public void TheWindow_AimsAndMarksTheClickedString_AndWaitsForItsNote()
    {
        string code = AppSource.File("TunerWindow.xaml.cs");

        string click = AppSource.Method(code, "private void OnStringClick(");
        Assert.Contains("state.Aim(tuned);", click);
        Assert.Contains("Mark(button);", click);
        Assert.Contains("state.NoteStarted(", click);
        Assert.Contains("state.IsOwnNoteSounding(", code);
        Assert.Contains("Mark(null);", AppSource.Method(code, "private void OnModeChanged("));
    }

    [Fact]
    public void FreeTuning_ShowsTheNearestNote_WhateverItIs()
    {
        var state = TunerTool.Open(Open(Standard));
        state.IsFree = true;

        var reading = state.Read(100);

        Assert.Equal("G2", reading.Note);
        Assert.InRange(reading.Cents, 34, 36);
        Assert.Equal("A4", state.Read(440).Note);
        Assert.Equal("C#5", state.Read(Detuned(554.37, -12)).Note);
    }

    [Fact]
    public void TheCents_NeverLeaveMinus50ToPlus50()
    {
        var state = TunerTool.Open(Open(Standard));
        state.IsFree = true;

        foreach (double hertz in new[] { 70, 91, 123, 200, 333, 777, 999 })
        {
            Assert.InRange(state.Read(hertz).Cents, -TunerState.NeedleCents, TunerState.NeedleCents);
        }
    }

    [Fact]
    public void APitchFoundByTheTunerPitchCode_ShowsTheStringAndItsDetuning()
    {
        const int rate = 48000;
        double detuned = Detuned(110, 20);
        float[] samples = new float[TunerPitch.FrameLength(rate)];
        for (int index = 0; index < samples.Length; index++)
        {
            samples[index] = (float)(0.4 * Math.Sin(2 * Math.PI * detuned * index / rate));
        }

        var reading = TunerTool.Open(Open(Standard)).Read(TunerPitch.Find(samples, rate)!.Value);

        Assert.Equal("A2", reading.Note);
        Assert.InRange(reading.Cents, 19, 21);
    }

    [Fact]
    public void TheReferencePitch_IsA4At440_AndEveryStringsNoteIsPlayedAtItsOwnPitch()
    {
        Assert.Equal(440, TunerState.HertzOf(69), 6);
        Assert.Equal(82.407, TunerState.HertzOf(40), 3);
        var screen = Open(Standard);
        var state = TunerTool.Open(screen);

        foreach (var tuned in state.Strings)
        {
            var events = MidiFile.Read(new MemoryStream(state.ReferenceMidi(tuned)!)).GetTrackChunks().Single().Events;
            Assert.Equal(tuned.Pitch, events.OfType<NoteOnEvent>().Single().NoteNumber);
            Assert.Equal((int)screen.Score.Tracks[0].PlaybackInfo.Program, events.OfType<ProgramChangeEvent>().Single().ProgramNumber);
        }
    }

    [Fact]
    public void TunerTool_IsInTheStringsAndTuningGroup_AsAWindowWithoutAKey_AndTheRunnerShowsItsState()
    {
        using var folder = new TempFolder("tuner");
        var screen = Open(Standard);
        var tool = EditorTools.Registry.ForAction(EditorAction.Tuner)!;
        TunerState? shown = null;
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values) { ShowTuner = state => { shown = state; return ""; } };

        var result = runner.Run(tool, screen);

        Assert.True(result.Success, result.Message);
        Assert.Equal(6, shown!.Strings.Count);
        Assert.Equal("Tuner…", tool.MenuLabel);
        Assert.Equal("Strings and tuning", tool.Group);
        Assert.True(tool.NoTrial);
        Assert.Equal(ToolNeeds.Song, tool.Needs);
    }

    [Fact]
    public void TheTunerLine_IsInTheToolsMenu_AndThatMenuStaysWithin20Lines()
    {
        var tools = EditorMenuBar.Menus.Single(menu => menu.Title == EditorMenuBar.ToolsMenuTitle);

        var group = tools.Items.Single(item => item.IsGroup && item.Label == "Strings and tuning");
        var line = group.Children!.Single(item => item.Label == "Tuner…");

        Assert.Equal(EditorAction.Tuner, line.Action);
        Assert.InRange(group.Children!.Count, 1, 20);
        Assert.InRange(tools.Items.Count, 1, 20);
    }
}
