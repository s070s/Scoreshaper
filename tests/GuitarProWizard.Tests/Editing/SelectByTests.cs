using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class SelectByTests
{
    // Standard tuning. Track 0, bar 0 (quarters): C3 48, C4 60, C5 72, E3 52. Bar 1: E4 64 and E4 64 with palm mute (eighths),
    // A2 45 with vibrato (quarter), a half rest. Track 1: one E2 40.
    private const string Song =
        "\\title \"By\" . \\track \"A\" :4 3.5 1.2 8.1 7.5 | :8 0.1 0.1 {pm} :4 5.6 {v} :2 r | \\track \"B\" :4 0.6 |";

    // The exact velocity of the seven notes of track 0, in song order.
    private static readonly int[] Velocities = [30, 80, 100, 127, 50, 60, 70];

    private static EditorScreen Open()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Song), "", SongPlace.New, [], []));
        var notes = ScoreFacts.AllNotes(screen.Score).Where(note => note.Beat.Voice.Bar.Staff.Track.Index == 0).ToList();
        for (int index = 0; index < Velocities.Length; index++)
        {
            NotePerformances.Set(notes[index], new NotePerformance(Velocity: Velocities[index]));
        }

        return screen;
    }

    private static Beat BeatAt(EditorScreen screen, int track, int bar, int beat) => screen.Score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats[beat];

    /// <summary>The found items as "track.bar.beat:pitch" (R for a rest), in song order.</summary>
    private static string[] Found(EditorScreen screen, SelectByCriteria criteria, PitchSelectScope scope = PitchSelectScope.ActiveTrack) =>
        Describe(screen, SelectBy.Find(screen.Score, screen.Selection, screen.ActiveTrack, criteria, scope));

    private static string[] Describe(EditorScreen screen, IEnumerable<SelectedItem> items) =>
        items.Select(item => $"{item.Position.Track}.{item.Position.Bar}.{item.Position.Beat}:{PitchOf(screen, item)}").ToArray();

    private static string PitchOf(EditorScreen screen, SelectedItem item) =>
        item.IsWholeBeat
            ? "R"
            : ((int)BeatAt(screen, item.Position.Track, item.Position.Bar, item.Position.Beat).Notes.First(note => (int)note.String == item.NoteKey).RealValue).ToString(CultureInfo.InvariantCulture);

    [Fact]
    public void Pitch_AnyOctaveOrOneExactOctave_AndRangesOnlyNarrow()
    {
        var screen = Open();

        // C in any octave, then C in octave 4 only (C4 = middle C = 60).
        Assert.Equal(["0.0.0:48", "0.0.1:60", "0.0.2:72"], Found(screen, new SelectByCriteria { PitchClass = 0 }));
        Assert.Equal(["0.0.1:60"], Found(screen, new SelectByCriteria { PitchClass = 0, Octave = 4 }));

        // An octave alone is its 12 notes: octave 4 is MIDI 60 to 71; octave 3 is 48 to 59.
        Assert.Equal(["0.0.1:60", "0.1.0:64", "0.1.1:64"], Found(screen, new SelectByCriteria { Octave = 4 }));
        Assert.Equal(["0.0.0:48", "0.0.3:52"], Found(screen, new SelectByCriteria { Octave = 3 }));

        // A pitch range with the ends kept; with an octave it only narrows it.
        Assert.Equal(["0.0.1:60", "0.0.3:52", "0.1.0:64", "0.1.1:64"], Found(screen, new SelectByCriteria { LowestPitch = 52, HighestPitch = 64 }));
        Assert.Equal(["0.0.1:60"], Found(screen, new SelectByCriteria { Octave = 4, HighestPitch = 63 }));
        Assert.Empty(Found(screen, new SelectByCriteria { Octave = 3, LowestPitch = 60 }));
    }

    [Fact]
    public void Velocity_ExactOrRange_ComesFromTheExactMidiVelocity()
    {
        var screen = Open();

        Assert.Equal(["0.0.1:60"], Found(screen, new SelectByCriteria { LowestVelocity = 80, HighestVelocity = 80 }));
        Assert.Equal(["0.0.1:60", "0.0.2:72", "0.1.1:64", "0.1.2:45"], Found(screen, new SelectByCriteria { LowestVelocity = 60, HighestVelocity = 100 }));
    }

    [Fact]
    public void Interval_DirectionAndSizeToTheNoteBefore_TheFirstNoteNeverMatches()
    {
        var screen = Open();

        // Steps from the note before: +12 +12 -20 | +12 0 -19.
        Assert.Equal(["0.0.1:60", "0.0.2:72", "0.1.0:64"], Found(screen, new SelectByCriteria { Interval = IntervalDirection.Up }));
        Assert.Equal(["0.0.3:52", "0.1.2:45"], Found(screen, new SelectByCriteria { Interval = IntervalDirection.Down }));
        Assert.Equal(["0.0.3:52", "0.1.2:45"], Found(screen, new SelectByCriteria { Interval = IntervalDirection.Down, SmallestInterval = 19, LargestInterval = 20 }));
        Assert.Equal(["0.1.1:64"], Found(screen, new SelectByCriteria { Interval = IntervalDirection.Any, SmallestInterval = 0, LargestInterval = 0 }));
        Assert.Equal(["0.0.1:60", "0.0.2:72", "0.0.3:52", "0.1.0:64", "0.1.1:64", "0.1.2:45"], Found(screen, new SelectByCriteria { Interval = IntervalDirection.Any }));
    }

    [Fact]
    public void Duration_PicksTheWrittenLengthRange_QuarterIs960Ticks()
    {
        var screen = Open();

        Assert.Equal(["0.1.0:64", "0.1.1:64"], Found(screen, new SelectByCriteria { ShortestTicks = 480, LongestTicks = 480 }));
        Assert.Equal(["0.0.0:48", "0.0.1:60", "0.0.2:72", "0.0.3:52", "0.1.2:45"], Found(screen, new SelectByCriteria { ShortestTicks = 960, LongestTicks = 960 }));
        Assert.Equal(["0.0.2:72", "0.1.0:64", "0.1.1:64"], Found(screen, new SelectByCriteria { LongestTicks = 960, LowestPitch = 61 }));
    }

    [Fact]
    public void Technique_PicksTheNotesThatHaveIt()
    {
        var screen = Open();

        Assert.Equal(["0.1.1:64"], Found(screen, new SelectByCriteria { Technique = NoteTechnique.PalmMute }));
        Assert.Equal(["0.1.2:45"], Found(screen, new SelectByCriteria { Technique = NoteTechnique.Vibrato }));
        Assert.Empty(Found(screen, new SelectByCriteria { Technique = NoteTechnique.Slide }));
    }

    [Fact]
    public void Keyswitch_AnyWithoutOrOneNote()
    {
        var screen = Open();
        NotePerformances.Set(BeatAt(screen, 0, 0, 0).Notes[0], new NotePerformance(Velocity: 30, Keyswitch: 24));
        NotePerformances.Set(BeatAt(screen, 0, 0, 1).Notes[0], new NotePerformance(Velocity: 80, Keyswitch: 30));

        Assert.Equal(["0.0.0:48", "0.0.1:60"], Found(screen, new SelectByCriteria { HasKeyswitch = true }));
        Assert.Equal(["0.0.1:60"], Found(screen, new SelectByCriteria { Keyswitch = 30 }));
        Assert.Equal(["0.0.2:72", "0.0.3:52", "0.1.0:64", "0.1.1:64", "0.1.2:45"], Found(screen, new SelectByCriteria { HasKeyswitch = false }));
    }

    [Fact]
    public void RestOrNote_PicksTheRestsAsWholeBeats_AndANoteRuleLeavesNoRest()
    {
        var screen = Open();

        Assert.Equal(["0.1.3:R"], Found(screen, new SelectByCriteria { Target = NoteFilterTarget.Rests }));
        Assert.Equal(["0.1.3:R"], Found(screen, new SelectByCriteria { Target = NoteFilterTarget.Rests, ShortestTicks = 1920 }));
        Assert.Empty(Found(screen, new SelectByCriteria { Target = NoteFilterTarget.Rests, LowestVelocity = 1 }));
        Assert.DoesNotContain("0.1.3:R", Found(screen, new SelectByCriteria()));
    }

    [Fact]
    public void SeveralCriteria_AllMustHold()
    {
        var screen = Open();

        // C in any octave (48 60 72) and velocity from 70 (30 80 100): 60 and 72; and the step up of 12 leaves the same two.
        var criteria = new SelectByCriteria { PitchClass = 0, LowestVelocity = 70, Interval = IntervalDirection.Up, SmallestInterval = 12, LargestInterval = 12 };
        Assert.Equal(["0.0.1:60", "0.0.2:72"], Found(screen, criteria));
        Assert.Equal(["0.0.2:72"], Found(screen, criteria with { LowestPitch = 61 }));
    }

    [Fact]
    public void Scope_SelectionOrActiveTrack()
    {
        var screen = Open();

        // E2 (40) is only in track 1; the active track is 0, so nothing is found there.
        var lowNote = new SelectByCriteria { HighestPitch = 40 };
        Assert.Empty(Found(screen, lowNote));
        screen.ActiveTrack = 1;
        Assert.Equal(["1.0.0:40"], Found(screen, lowNote));

        // Scope Selection stays inside the selected bar 0; scope Active track looks at the whole track.
        screen.ActiveTrack = 0;
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var octaveFour = new SelectByCriteria { Octave = 4 };
        Assert.Equal(["0.0.1:60"], Found(screen, octaveFour, PitchSelectScope.Selection));
        Assert.Equal(["0.0.1:60", "0.1.0:64", "0.1.1:64"], Found(screen, octaveFour));
    }

    [Fact]
    public void ToolDialog_DefaultsAskNothing_AndEachSettingBecomesItsCriterion()
    {
        var screen = Open();
        var tool = EditorTools.Registry.ForAction(EditorAction.SelectByCriteria)!;
        var defaults = ToolValues.Defaults(tool.Fields);

        Assert.All(SelectBy.Fields, field => Assert.Equal("", field.Problem(field.Default)));
        Assert.Equal("7 notes match.", tool.Preview!(screen, defaults));
        Assert.Equal("1 rest matches.", tool.Preview!(screen, defaults.With("target", "Rests")));
        Assert.Equal("1 note matches.", tool.Preview!(screen, defaults.With("noteName", "C").With("octave", "4")));

        var all = defaults.With("noteName", "E").With("octave", "4").With("lowestPitch", "C4").With("highestPitch", "G4").With("lowestVelocity", "60")
            .With("highestVelocity", "70").With("interval", "Either way").With("smallestInterval", "0").With("largestInterval", "0")
            .With("shortest", "1/8").With("longest", "1/4").With("technique", "Palm mute").With("keyswitch", "This note").With("keyswitchNote", "C1");
        var criteria = SelectBy.ReadCriteria(all);
        Assert.Equal(4, criteria.PitchClass);
        Assert.Equal(4, criteria.Octave);
        Assert.Equal((60, 67), (criteria.LowestPitch, criteria.HighestPitch));
        Assert.Equal((60, 70), (criteria.LowestVelocity, criteria.HighestVelocity));
        Assert.Equal((IntervalDirection.Any, 0, 0), (criteria.Interval, criteria.SmallestInterval, criteria.LargestInterval));
        Assert.Equal((480, 960), (criteria.ShortestTicks, criteria.LongestTicks));
        Assert.Equal((NoteTechnique.PalmMute, 24), (criteria.Technique, criteria.Keyswitch));

        var plain = SelectBy.ReadCriteria(defaults);
        Assert.Equal(new SelectByCriteria { SmallestInterval = 0, LargestInterval = 127 }, plain);
    }

    [Fact]
    public void Rests_WithANoteNameLeftFromTheLastSearch_FindsTheRests()
    {
        var screen = Open();
        var tool = EditorTools.Registry.ForAction(EditorAction.SelectByCriteria)!;
        var rests = ToolValues.Defaults(tool.Fields).With("target", "Rests").With("noteName", "E").With("technique", "Palm mute").With("keyswitch", "Has one");

        Assert.Equal("1 rest matches.", tool.Preview!(screen, rests));
    }

    [Fact]
    public void Rests_WithALeftoverLowestPitchAboveTheHighest_FindsTheRests()
    {
        var screen = Open();
        var tool = EditorTools.Registry.ForAction(EditorAction.SelectByCriteria)!;
        var rests = ToolValues.Defaults(tool.Fields).With("target", "Rests").With("lowestPitch", "C5").With("highestPitch", "C3");

        Assert.Equal("1 rest matches.", tool.Preview!(screen, rests));
    }

    [Fact]
    public void ContradictingRows_AreNamedByThePreviewAndTheRun_NotCountedAsNoMatch()
    {
        var screen = Open();
        var tool = EditorTools.Registry.ForAction(EditorAction.SelectByCriteria)!;
        var defaults = ToolValues.Defaults(tool.Fields);
        var wrong = defaults.With("lowestVelocity", "100").With("highestVelocity", "50");

        Assert.Equal("Lowest velocity is above Highest velocity.", tool.Preview!(screen, wrong));
        Assert.Equal("Lowest velocity is above Highest velocity.", tool.Run(screen, wrong).Message);
        Assert.Equal("Lowest pitch is above Highest pitch.", tool.Preview!(screen, defaults.With("lowestPitch", "C5").With("highestPitch", "C3")));
        Assert.Equal("Shortest length is longer than Longest length.", tool.Preview!(screen, defaults.With("shortest", "1/2").With("longest", "1/8")));
        Assert.Equal("7 notes match.", tool.Preview!(screen, defaults));
    }

    [Fact]
    public void LengthsAreWords_AndBlackKeysShowBothSpellings_WhileSavedSettingsStillRead()
    {
        var shortest = SelectBy.Fields.Single(field => field.Key == "shortest");
        var noteName = SelectBy.Fields.Single(field => field.Key == "noteName");

        Assert.Equal(["Any", "1/64", "1/32", "1/16", "1/8", "1/4", "1/2", "Whole"], shortest.Choices);
        Assert.Contains("A#/Bb", noteName.Choices!);
        Assert.DoesNotContain("A#", noteName.Choices!);

        // A settings file saved before the new words holds the old names; they read as the new words and the new words are saved under the old names.
        Assert.Equal("1/16", shortest.ShownTextOf("16th"));
        Assert.Equal("16th", shortest.SavedTextOf("1/16"));
        Assert.Equal("A#/Bb", noteName.ShownTextOf("A#"));
        Assert.Equal("A#", noteName.SavedTextOf("A#/Bb"));

        var defaults = ToolValues.Defaults(SelectBy.Fields);
        var criteria = SelectBy.ReadCriteria(defaults.With("noteName", "A#/Bb").With("shortest", "1/16").With("longest", "1/64"));
        Assert.Equal((10, 240, 60), (criteria.PitchClass, criteria.ShortestTicks, criteria.LongestTicks));
    }

    [Fact]
    public void SelectByCriteriaTool_IsInTheToolsMenuAndTheRightClickWithCtrlShiftH_OkSelectsAndCancelChangesNothing()
    {
        using var folder = new TempFolder("selectby");
        var screen = Open();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values.With("noteName", "C").With("octave", "4"));
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Select by criteria…");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == "Selection").Children!.Single(item => item.Label == "Select by criteria…");

        Assert.Equal("Ctrl+Shift+H", barLine.KeyText);
        Assert.Equal(EditorAction.SelectByCriteria, EditorKeys.Find("H", true, true)!.Action);
        Assert.Equal("Ctrl+Shift+H", line.Shortcut);
        Assert.True(line.Run!().Success);
        Assert.Equal(["0.0.1:60"], Describe(screen, screen.Selection.Items));
        Assert.Equal(0, screen.History.UndoSteps);

        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        screen.Selection.Clear();
        Assert.True(cancelled.Run(EditorTools.Registry.ForAction(EditorAction.SelectByCriteria)!, screen).Success);
        Assert.Empty(screen.Selection.Items);
    }

    [Fact]
    public void Run_JoinsTheMatchesInTheMode_AndNothingFoundLeavesTheSelection()
    {
        var screen = Open();
        screen.Selection.SelectBeat(BeatAt(screen, 0, 1, 2));

        screen.Selection.Mode = SelectionMode.Add;
        Assert.Equal("", SelectBy.Run(screen.Score, screen.Selection, 0, new SelectByCriteria { Octave = 3 }, PitchSelectScope.ActiveTrack));
        Assert.Equal(["0.0.0:48", "0.0.3:52", "0.1.2:45"], Describe(screen, screen.Selection.Items.OrderBy(item => item.Position.Bar).ThenBy(item => item.Position.Beat)));

        screen.Selection.Mode = SelectionMode.Subtract;
        Assert.Equal("", SelectBy.Run(screen.Score, screen.Selection, 0, new SelectByCriteria { Octave = 3 }, PitchSelectScope.ActiveTrack));
        Assert.Equal(["0.1.2:45"], Describe(screen, screen.Selection.Items));

        // Nothing matches (a lowest above its highest too): the sentence says so and the selection stays.
        Assert.NotEqual("", SelectBy.Run(screen.Score, screen.Selection, 0, new SelectByCriteria { LowestPitch = 90, HighestPitch = 80 }, PitchSelectScope.ActiveTrack));
        Assert.NotEqual("", SelectBy.Run(screen.Score, screen.Selection, 0, new SelectByCriteria { Technique = NoteTechnique.Slide }, PitchSelectScope.ActiveTrack));
        Assert.Equal(["0.1.2:45"], Describe(screen, screen.Selection.Items));
    }
}
