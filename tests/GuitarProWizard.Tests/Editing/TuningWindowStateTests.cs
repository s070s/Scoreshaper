using GuitarProWizard.Core.Settings;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;

namespace GuitarProWizard.Tests.Editing;

/// <summary>These tests swap the one static saved-tunings store, so they never run beside another test of it (TuningToolTests).</summary>
[Collection(AlphaTabCollection.Name)]
public class TuningWindowStateTests
{
    // Standard tuning with a capo on fret 2; alphaTex writes strings from the highest (6 = the lowest).
    private const string Header = "\\title \"T\" . ";
    private const string Song = Header + "\\track \"Guitar\" \\instrument 25 \\capo 2 :4 0.6 2.6 3.5 0.1 |";
    private const string LowSong = Header + ":4 0.6 0.6 2.5 5.5 |";
    private static readonly int[] StandardPitches = [40, 45, 50, 55, 59, 64];
    private static readonly string[] StandardPlusFive = ["A2", "D3", "G3", "C4", "E4", "A4"];

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static List<int> Pitches(Score score) =>
        score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue).ToList();

    private static void SetAll(TuningWindowState state, string[] names)
    {
        for (int index = 0; index < names.Length; index++)
        {
            Assert.True(state.SetString(index, names[index]).Success);
        }
    }

    [Fact]
    public void State_ShowsTheStringsHighestFirstWithTheirNamesAndTheTuningName()
    {
        var state = new TuningWindowState(Open(Song).Score, 0);

        Assert.Equal(6, state.StringCount);
        Assert.Equal(("E2", "E4"), (state.NoteName(0), state.NoteName(5)));
        Assert.Equal((6, 1), (state.StringNumber(0), state.StringNumber(5)));
        Assert.Equal("Standard", state.TuningName);
        Assert.Equal("Guitar", state.TrackName);
        Assert.Contains("Drop D", state.NamedTunings);
    }

    [Fact]
    public void SavedTunings_ListAfterTheBuiltInOnesForThisStringCount_AndChooseNamedTakesThem()
    {
        using var folder = new TempFolder("tuningwindow");
        TuningTool.Store = new TuningStore(folder.Path);
        Assert.Equal("", TuningTool.Store.Save("Low C", [36, 43, 48, 53, 57, 62]));
        Assert.Equal("", TuningTool.Store.Save("Seven", [31, 36, 41, 46, 51, 55, 60]));
        var state = new TuningWindowState(Open(Song).Score, 0);

        Assert.Equal("Low C", state.NamedTunings[^1]);
        Assert.DoesNotContain("Seven", state.NamedTunings);
        Assert.True(state.ChooseNamed("Low C"));
        Assert.Equal(("C2", "D4"), (state.NoteName(0), state.NoteName(5)));
        Assert.False(state.ChooseNamed("Seven"));
    }

    [Fact]
    public void SaveAs_KeepsTheStringsUnderTheName_AndRefusesAnEmptyName()
    {
        using var folder = new TempFolder("tuningwindowsave");
        TuningTool.Store = new TuningStore(folder.Path);
        var state = new TuningWindowState(Open(Song).Score, 0);
        SetAll(state, ["D2", "A2", "D3", "G3", "B3", "E4"]);

        Assert.False(state.SaveAs("  ").Success);
        Assert.Empty(TuningTool.Store.Names);
        Assert.True(state.SaveAs("My D").Success);
        Assert.Equal("My D", state.NamedTunings[^1]);
        Assert.Equal([38, 45, 50, 55, 59, 64], TuningTool.Store.Find("My D")!);
    }

    [Fact]
    public void SetString_TakesANoteName_AndRefusesAnythingElse()
    {
        var state = new TuningWindowState(Open(Song).Score, 0);

        Assert.True(state.SetString(0, "D2").Success);
        Assert.Equal(("D2", "Drop D"), (state.NoteName(0), state.TuningName));
        var refused = state.SetString(1, "banana");
        Assert.False(refused.Success);
        Assert.Equal("Write string 5 as a note name like E2 or F#3.", refused.Message);
        Assert.Equal("A2", state.NoteName(1));
    }

    [Fact]
    public void ChooseNamed_SetsEveryString_AndRefusesAnUnknownName()
    {
        var state = new TuningWindowState(Open(Song).Score, 0);

        Assert.True(state.ChooseNamed("Drop D"));
        Assert.Equal(("D2", "Drop D"), (state.NoteName(0), state.TuningName));
        Assert.False(state.ChooseNamed("Nothing"));
    }

    [Fact]
    public void SetStringCount_AddsAStringAFourthBeyondTheLowEnd_OrTheHighEnd()
    {
        var state = new TuningWindowState(Open(Song).Score, 0);

        Assert.True(state.SetStringCount(7, atLowEnd: true).Success);
        Assert.Equal((7, "B1", "E4"), (state.StringCount, state.NoteName(0), state.NoteName(6)));

        Assert.True(state.SetStringCount(8, atLowEnd: false).Success);
        Assert.Equal((8, "B1", "A4"), (state.StringCount, state.NoteName(0), state.NoteName(7)));
        Assert.Equal(8, state.StringNumber(0));
    }

    [Fact]
    public void SetStringCount_TakesStringsFromTheChosenEnd()
    {
        var state = new TuningWindowState(Open(Song).Score, 0);

        Assert.True(state.SetStringCount(5, atLowEnd: true).Success);
        Assert.Equal((5, "A2", "E4"), (state.StringCount, state.NoteName(0), state.NoteName(4)));

        Assert.True(state.SetStringCount(3, atLowEnd: false).Success);
        Assert.Equal((3, "A2", "G3"), (state.StringCount, state.NoteName(0), state.NoteName(2)));
    }

    [Fact]
    public void SetStringCount_AcceptsEveryCountFromThreeToTen_AndApplyingFewerStringsKeepingFretsListsTheNotesThatNoLongerFit()
    {
        for (int count = Tunings.MinimumStrings; count <= Tunings.MostStrings; count++)
        {
            var state = new TuningWindowState(Open(Song).Score, 0);
            Assert.True(state.SetStringCount(count, atLowEnd: true).Success);
            Assert.Equal(count, state.StringCount);
        }

        var screen = Open(Song);
        var before = EditTestHelper.SavedContent(screen.Score);
        var fewer = new TuningWindowState(screen.Score, 0) { Keep = TuningKeep.Frets };
        Assert.True(fewer.SetStringCount(5, atLowEnd: false).Success);

        var refused = fewer.Apply(screen, null);

        Assert.False(refused.Success);
        Assert.Equal("1 note is on a string the new tuning does not have (bar 1, beat 4).", refused.Message);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void SetStringCount_RefusesACountOutsideThreeToTen_AndAnEndThatWouldLeaveTheMidiRange_ChangingNothing()
    {
        var state = new TuningWindowState(Open(Song).Score, 0);

        Assert.Equal("A track has 3 to 10 strings.", state.SetStringCount(2, true).Message);
        Assert.Equal("A track has 3 to 10 strings.", state.SetStringCount(11, false).Message);
        Assert.True(state.SetString(5, "G9").Success);
        var refused = state.SetStringCount(7, atLowEnd: false);

        Assert.False(refused.Success);
        Assert.Equal("A string added at the high end would be out of range. Add it at the other end.", refused.Message);
        Assert.Equal(6, state.StringCount);
        Assert.True(state.SetStringCount(7, atLowEnd: true).Success);
    }

    [Fact]
    public void SetStringCount_ThenApply_AddsTheStringKeepingTheSound_AndUndoGivesTheOldTuningBack()
    {
        var screen = Open(Song);
        var before = EditTestHelper.SavedContent(screen.Score);
        var sounds = Pitches(screen.Score);
        var state = new TuningWindowState(screen.Score, 0);
        Assert.True(state.SetStringCount(7, atLowEnd: true).Success);

        var result = state.Apply(screen, null);

        Assert.True(result.Success, result.Message);
        Assert.Equal(7, screen.Score.Tracks[0].Staves[0].Tuning.Count);
        Assert.Equal(sounds, Pitches(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(6, screen.Score.Tracks[0].Staves[0].Tuning.Count);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void Hear_IsOneNoteOfTheStringWithTheCapoOnTheTracksInstrument()
    {
        var state = new TuningWindowState(Open(Song).Score, 0);

        for (int index = 0; index < state.StringCount; index++)
        {
            using var stream = new MemoryStream(state.HearMidi(index)!);
            var chunk = MidiFile.Read(stream).GetTrackChunks().Single();
            Assert.Equal([StandardPitches[index] + 2], chunk.Events.OfType<NoteOnEvent>().Select(note => (int)note.NoteNumber));
            Assert.Equal(25, chunk.Events.OfType<ProgramChangeEvent>().Single().ProgramNumber);
        }
    }

    [Fact]
    public void Hear_FollowsTheTuningAsSetInTheWindow_NotTheTuningOfTheSong()
    {
        var screen = Open(Song);
        var state = new TuningWindowState(screen.Score, 0);
        Assert.True(state.ChooseNamed("Drop D"));
        Assert.True(state.SetString(5, "F4").Success);
        int[] dropDWithHighF = [38, 45, 50, 55, 59, 65];

        for (int index = 0; index < state.StringCount; index++)
        {
            using var stream = new MemoryStream(state.HearMidi(index)!);
            var played = MidiFile.Read(stream).GetTrackChunks().Single().Events.OfType<NoteOnEvent>().Select(note => (int)note.NoteNumber);
            Assert.Equal([dropDWithHighF[index] + 2], played);
        }

        Assert.Equal(StandardPitches, Tunings.LowToHigh(screen.Score.Tracks[0].Staves[0]));
    }

    [Fact]
    public void Apply_KeepSound_IsOneUndoStep_AndTheNotesSoundTheSame()
    {
        var screen = Open(Song);
        var before = EditTestHelper.SavedContent(screen.Score);
        var sounds = Pitches(screen.Score);
        var state = new TuningWindowState(screen.Score, 0);
        state.ChooseNamed("Drop D");

        var result = state.Apply(screen, null);

        Assert.True(result.Success, result.Message);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal(sounds, Pitches(screen.Score));
        Assert.Equal("Drop D", Tunings.NameOf(Tunings.LowToHigh(screen.Score.Tracks[0].Staves[0]), false));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void Apply_KeepFrets_LeavesTheFretsSoTheNotesSoundDifferent()
    {
        var screen = Open(Song);
        var sounds = Pitches(screen.Score);
        var state = new TuningWindowState(screen.Score, 0) { Keep = TuningKeep.Frets };
        state.ChooseNamed("Drop D");

        Assert.True(state.Apply(screen, null).Success);

        Assert.NotEqual(sounds, Pitches(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void Apply_WhenNotesCannotKeepTheirSound_AsksAndOnYesKeepsTheFrets()
    {
        var screen = Open(LowSong);
        var state = new TuningWindowState(screen.Score, 0);
        SetAll(state, StandardPlusFive);
        string? asked = null;

        var result = state.Apply(screen, question =>
        {
            asked = question;
            return true;
        });

        Assert.Equal("Keep the frets instead?\n\n2 notes cannot keep their sound (bar 1, beat 1; bar 1, beat 2). With Keep the frets every note of this track stays on its fret, also the ones that would fit, so the track sounds different. Undo takes it back.", asked);
        Assert.True(result.Success, result.Message);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal(6, screen.Score.Tracks[0].Staves[0].Tuning.Count);
        Assert.Equal(69, (int)screen.Score.Tracks[0].Staves[0].Tuning[0]);
    }

    [Fact]
    public void Apply_WhenNotesCannotKeepTheirSound_AndTheAnswerIsNo_ChangesNothing()
    {
        var screen = Open(LowSong);
        var before = EditTestHelper.SavedContent(screen.Score);
        var state = new TuningWindowState(screen.Score, 0);
        SetAll(state, StandardPlusFive);

        var result = state.Apply(screen, _ => false);

        Assert.False(result.Success);
        Assert.Equal("The tuning was not changed.", result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void SetAll_KeepsTwoChangedNotesAtOnce()
    {
        var state = new TuningWindowState(Open(Song).Score, 0);

        var result = state.SetAll(["D2", "A2", "D3", "G3", "B3", "D4"]);

        Assert.True(result.Success);
        Assert.Equal([38, 45, 50, 55, 59, 62], state.Pitches);
    }

    [Fact]
    public void SetAll_WithOneWrongNote_RefusesAndChangesNothing()
    {
        var state = new TuningWindowState(Open(Song).Score, 0);

        var result = state.SetAll(["D2", "A2", "D3", "G3", "B3", "nonsense"]);

        Assert.False(result.Success);
        Assert.Equal("Write string 1 as a note name like E2 or F#3.", result.Message);
        Assert.Equal(StandardPitches, state.Pitches);
    }

    [Fact]
    public void IsSaved_IsTrueForASavedNameInAnyCaseAndStringCount_AndFalseForANewOne()
    {
        using var folder = new TempFolder("tuningwindowissaved");
        TuningTool.Store = new TuningStore(folder.Path);
        Assert.Equal("", TuningTool.Store.Save("Seven", [31, 36, 41, 46, 51, 55, 60]));

        Assert.True(TuningWindowState.IsSaved("Seven"));
        Assert.True(TuningWindowState.IsSaved(" sEVEN "));
        Assert.False(TuningWindowState.IsSaved("Eight"));
    }

    // ----- Strings taken off and added again -----

    private static TuningWindowState DropDWindow()
    {
        var state = new TuningWindowState(Open(Song).Score, 0);
        Assert.True(state.SetString(0, "D2").Success);
        return state;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStringTakenOffAtTheLowEnd_ComesBackWithItsNote(bool isEveryStringSetInBetween)
    {
        var state = DropDWindow();
        Assert.True(state.SetStringCount(5, atLowEnd: true).Success);
        if (isEveryStringSetInBetween)
        {
            // The window writes every box back before it changes the count.
            Assert.True(state.SetAll([.. Enumerable.Range(0, state.StringCount).Select(state.NoteName)]).Success);
        }

        Assert.True(state.SetStringCount(6, atLowEnd: true).Success);

        Assert.Equal("D2", state.NoteName(0));
    }

    [Fact]
    public void StringsTakenOffAtTheHighEnd_ComeBackInTheirOrder()
    {
        var state = new TuningWindowState(Open(Song).Score, 0);

        Assert.True(state.SetStringCount(4, atLowEnd: false).Success);
        Assert.True(state.SetStringCount(6, atLowEnd: false).Success);

        Assert.Equal(("B3", "E4"), (state.NoteName(4), state.NoteName(5)));
    }

    [Fact]
    public void AfterAnotherTuningWasChosen_NoOldStringComesBack()
    {
        using var folder = new TempFolder("tuningtaken");
        TuningTool.Store = new TuningStore(folder.Path);
        Assert.Equal("", TuningTool.Store.Save("Five", [45, 50, 55, 59, 64]));
        var chosen = DropDWindow();
        var typed = DropDWindow();
        Assert.True(chosen.SetStringCount(5, atLowEnd: true).Success);
        Assert.True(typed.SetStringCount(5, atLowEnd: true).Success);
        Assert.True(chosen.ChooseNamed("Five"));
        Assert.True(typed.SetTuning([45, 50, 55, 59, 64]).Success);

        Assert.True(chosen.SetStringCount(6, atLowEnd: true).Success);
        Assert.True(typed.SetStringCount(6, atLowEnd: true).Success);

        Assert.Equal(("E2", "E2"), (chosen.NoteName(0), typed.NoteName(0)));
    }

    [Fact]
    public void AKeptStringThatNoLongerLiesBelowTheLowest_IsNotPutBack()
    {
        var state = new TuningWindowState(Open(Song).Score, 0);
        Assert.True(state.SetStringCount(5, atLowEnd: true).Success);
        Assert.True(state.SetString(0, "D2").Success);

        Assert.True(state.SetStringCount(6, atLowEnd: true).Success);

        Assert.Equal("A1", state.NoteName(0));
    }

    // ----- Four low strings are a bass, whatever the sound (SS-QB7-C03-C03) -----

    private const string LowFour = "\\title \"T\" . \\track \"A\" \\instrument 25 \\tuning F2 C2 G1 D1 :4 0.4 r r r |";

    private static IReadOnlyDictionary<(int Track, int Staff), NewTuning> Retuned(Score score, RetuneTarget target) =>
        PitchPlanner.Plan(score, KeyFinder.Find(score), new PitchSettings { Retune = target }, "").Plan.NewTunings;

    [Fact]
    public void FourLowStringsWithAGuitarSound_AreNamedAndRetunedAsABass()
    {
        var score = Open(LowFour).Score;
        var state = new TuningWindowState(score, 0);
        int[] dropD = [26, 33, 38, 43];

        Assert.Equal("D standard", state.TuningName);
        Assert.Equal(dropD, Retuned(score, RetuneTarget.DropD)[(0, 0)].LowToHigh);
        Assert.True(state.ChooseNamed("Drop D"));
        Assert.Equal(dropD, state.Pitches);
    }

    [Fact]
    public void FourLowStringsWithASynthSound_ShowTheBassTunings_AndTheNormalRuleLeavesThem()
    {
        var score = Open(LowFour.Replace("\\instrument 25", "\\instrument 81", StringComparison.Ordinal)).Score;

        var state = new TuningWindowState(score, 0);

        Assert.Contains("Drop D", state.NamedTunings);
        Assert.Empty(Retuned(score, RetuneTarget.Standard));
        Assert.True(state.ChooseNamed("Standard"));
        Assert.Equal([28, 33, 38, 43], state.Pitches);
    }

    [Theory]
    [InlineData("\\tuning A4 E4 C4 G4", "Ukulele")]
    [InlineData("\\tuning D4 B3 G3 D3 G4", "Banjo open G")]
    public void AUkuleleAndABanjo_GetNoBassTuning(string tuning, string name)
    {
        using var folder = new TempFolder("tuningnobass");
        TuningTool.Store = new TuningStore(folder.Path);
        var score = Open($"\\title \"T\" . \\track \"A\" {tuning} :4 0.1 r r r |").Score;

        Assert.False(Tunings.IsBass(score.Tracks[0]));
        Assert.Equal([name], new TuningWindowState(score, 0).NamedTunings);
    }

    [Fact]
    public void ADrumTrack_IsNeverABass()
    {
        var score = Open("\\title \"T\" . \\track \"Kit\" \\instrument percussion :4 36 r r r |").Score;

        Assert.False(Tunings.IsBass(score.Tracks[0]));
    }

    // ----- The list shows the name that was chosen or saved (SS-QB-C14-C08) -----

    [Fact]
    public void ListedName_IsTheNameSavedOrChosenLast_AlsoWhenABuiltInTuningHasTheSameStrings()
    {
        using var folder = new TempFolder("tuninglisted");
        TuningTool.Store = new TuningStore(folder.Path);
        var saving = DropDWindow();
        Assert.True(saving.SaveAs("My D").Success);
        var choosing = new TuningWindowState(Open(Song).Score, 0);
        Assert.True(choosing.ChooseNamed("My D"));

        Assert.Equal("My D", saving.ListedName);
        Assert.Equal("My D", choosing.ListedName);
        Assert.True(choosing.ChooseNamed("Drop D"));
        Assert.Equal("Drop D", choosing.ListedName);
    }

    [Fact]
    public void ListedName_FollowsTheStrings_BuiltInFirst_ThenSaved_ElseNone()
    {
        using var folder = new TempFolder("tuninglistedstrings");
        TuningTool.Store = new TuningStore(folder.Path);
        Assert.Equal("", TuningTool.Store.Save("Low", [36, 41, 50, 55, 59, 64]));
        var state = DropDWindow();

        Assert.Equal("Drop D", state.ListedName);
        Assert.True(state.SetString(0, "C2").Success);
        Assert.Null(state.ListedName);
        Assert.True(state.SetString(1, "F2").Success);
        Assert.Equal("Low", state.ListedName);
    }

    [Fact]
    public void TheTuningWindow_SelectsTheListedName() =>
        Assert.Contains("NamedBox.SelectedItem = state.ListedName;", AppSource.File("TuningWindow.xaml.cs"), StringComparison.Ordinal);
}
