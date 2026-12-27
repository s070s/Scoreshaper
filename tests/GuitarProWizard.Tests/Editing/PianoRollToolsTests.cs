using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>
/// ScoreShaper's existing tools in the piano roll (BR-GD, FR-H06, H07, H09, H10, H20, J01, J02, J05): the roll's Q and G keys, the roll's names for
/// Quantize, Strum and Arpeggio, the Editor's tool keys while the roll has the keyboard, the arpeggio's velocity, and the roll redrawing while a
/// tool dialog shows its change. The roll selects single notes, so every test selects notes the way the roll does.
/// </summary>
public sealed class PianoRollToolsTests
{
    // A half-note chord of E2, B2 and E3, then two quarter notes.
    private const string WithChord = "\\title \"Roll\" . :4 (0.6 2.5 2.4).2 3.6.4 5.6.4 |";

    private static EditorScreen OpenWithAllNotesSelected(string alphaTex = WithChord)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));
        var notes = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes).ToList();
        screen.Selection.SelectNotes(notes);
        return screen;
    }

    private static List<Beat> Beats(EditorScreen screen) => screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.ToList();

    private static EditorTool Tool(EditorAction action) => EditorTools.Registry.ForAction(action)!;

    private static ToolValues Defaults(EditorAction action) => ToolValues.Defaults(Tool(action).Fields);

    private static (EditorMenu Menu, ToolRunner Runner, List<EditorTool> Asked) OpenMenu(EditorScreen screen, TempFolder folder)
    {
        var asked = new List<EditorTool>();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request =>
        {
            asked.Add(request.Tool);
            return request.Values;
        });
        var toolbar = new EditorToolbar(screen);
        return (new EditorMenu(screen, toolbar, new EditorKeyActions(screen, toolbar), null, runner), runner, asked);
    }

    // ----- Keys -----

    [Theory]
    [InlineData("Q", false, EditorAction.RollQuantize)]
    [InlineData("Q", true, EditorAction.RollQuantizeSettings)]
    [InlineData("G", false, EditorAction.RollStrum)]
    [InlineData("G", true, EditorAction.RollStrumSettings)]
    public void RollKeys_QuantizeAndStrum_AreFoundInTheRollsScope_AndTheEditorsKeysStayAsTheyWere(string key, bool shift, EditorAction expected)
    {
        Assert.Equal(expected, EditorKeys.Find(key, false, shift, EditorKeyScope.Roll)?.Action);
        Assert.NotEqual(expected, EditorKeys.Find(key, false, shift)?.Action);
        Assert.Equal(EditorAction.RotatePitches, EditorKeys.Find("Q", true, true)?.Action);
        Assert.Equal(EditorAction.Retrograde, EditorKeys.Find("G", true, true)?.Action);
    }

    [Fact]
    public void EveryEditorToolKey_ReachesItsToolWhileTheRollHasFocus()
    {
        foreach (var tool in EditorTools.Registry.All.Where(tool => tool.Key.Scope == EditorKeyScope.Editor))
        {
            string key = EditorKeys.KeysOf(tool.Key).First();

            // The roll looks at its own keys first (no Ctrl): none may take the key, except plain P (owner 2026-12-17: the Point tool wins in the roll, Palm mute is P in the score)
            // and plain B (the Bend window is B in the score; in the roll B stays the Brush tool).
            if (tool.Action is not (EditorAction.PalmMute or EditorAction.GuitarBend))
            {
                Assert.Null(tool.Key.Ctrl ? null : EditorKeys.Find(key, false, tool.Key.Shift, EditorKeyScope.Roll));
            }

            // Then the window runs the tool's key from anywhere in the Editor.
            Assert.Equal(tool.Action, EditorKeys.Find(key, tool.Key.Ctrl, tool.Key.Shift)?.Action);
            Assert.True(EditorKeys.IsRunByWindow(tool.Action), $"{tool.Id} is not run by the window.");
        }
    }

    // ----- The roll's names for the tools -----

    [Fact]
    public void RollLines_HaveTheNamesAndKeysOfTheRequirements()
    {
        using var folder = new TempFolder("rolltools");
        var (menu, _, _) = OpenMenu(OpenWithAllNotesSelected(), folder);

        Assert.Equal(("Quantize selected notes", "Q"), (menu.RollEntryFor(EditorAction.RollQuantize)!.Label, menu.RollEntryFor(EditorAction.RollQuantize)!.Shortcut));
        Assert.Equal(("Quantize settings…", "Shift+Q"), (menu.RollEntryFor(EditorAction.RollQuantizeSettings)!.Label, menu.RollEntryFor(EditorAction.RollQuantizeSettings)!.Shortcut));
        Assert.Equal(("Strum a chord", "G"), (menu.RollEntryFor(EditorAction.RollStrum)!.Label, menu.RollEntryFor(EditorAction.RollStrum)!.Shortcut));
        Assert.Equal(("Strum settings…", "Shift+G"), (menu.RollEntryFor(EditorAction.RollStrumSettings)!.Label, menu.RollEntryFor(EditorAction.RollStrumSettings)!.Shortcut));
        Assert.Equal("Arpeggio settings…", menu.RollEntryFor(EditorAction.Arpeggio)!.Label);
        Assert.Equal("Arpeggiate a chord", EditorTools.Registry.ForAction(EditorAction.ArpeggioLast)!.Label);
        Assert.Null(menu.RollEntryFor(EditorAction.Delete));
    }

    [Fact]
    public void QuantizeSelectedNotes_RunsAtOnceWithTheSavedSettings_AsOneUndoStep_AndTheSettingsLineAsksFirst()
    {
        using var folder = new TempFolder("rolltools");
        var screen = OpenWithAllNotesSelected();
        var firstNote = Beats(screen)[1].Notes[0];
        NotePerformances.Set(firstNote, new NotePerformance(OffsetTicks: 50));
        var (menu, _, asked) = OpenMenu(screen, folder);

        var result = menu.RollEntryFor(EditorAction.RollQuantize)!.Run!();

        Assert.True(result.Success, result.Message);
        Assert.Empty(asked);
        Assert.Equal(0, NotePerformances.Get(firstNote)?.OffsetTicks ?? 0);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(50, NotePerformances.Get(Beats(screen)[1].Notes[0])!.OffsetTicks);

        menu.RollEntryFor(EditorAction.RollQuantizeSettings)!.Run!();
        Assert.Equal([Tool(EditorAction.Quantize)], asked);
    }

    [Fact]
    public void StrumAChord_RunsAtOnce_AndWithNothingSelectedSaysSo()
    {
        using var folder = new TempFolder("rolltools");
        var screen = OpenWithAllNotesSelected();
        var (menu, _, asked) = OpenMenu(screen, folder);

        var result = menu.RollEntryFor(EditorAction.RollStrum)!.Run!();

        Assert.True(result.Success, result.Message);
        Assert.Empty(asked);
        Assert.Equal(BrushType.BrushDown, Beats(screen)[0].BrushType);

        screen.Selection.Clear();
        var refused = menu.RollEntryFor(EditorAction.RollStrum)!.Run!();
        Assert.False(refused.Success);
        Assert.NotEqual("", refused.Message);
    }

    [Fact]
    public void RollNoteMenuTools_ListEveryRegisteredToolInItsGroup_ForTheToolsOfTheRequirements()
    {
        using var folder = new TempFolder("rolltools");
        var (menu, _, _) = OpenMenu(OpenWithAllNotesSelected(), folder);

        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        // The piano roll's tools are one level deeper, in the Piano roll submenu; its Slide line is left out because Slides is the same tool.
        var listed = tools.Children!.SelectMany(group => group.Children!.SelectMany(child => child.Children ?? [child])).Select(entry => entry.Action).ToHashSet();

        Assert.All(EditorTools.Registry.All.Where(tool => tool.Action != EditorAction.RollSlide), tool => Assert.Contains(tool.Action, listed));
        EditorAction[] required =
        [
            EditorAction.InvertSelection, EditorAction.SelectByPitch, EditorAction.SelectByCriteria, EditorAction.SelectOddEven,
            EditorAction.SelectWithOffset, EditorAction.Humanize, EditorAction.Randomize, EditorAction.ChangeVelocity, EditorAction.SetVelocity,
            EditorAction.RampVelocity, EditorAction.CompressVelocity, EditorAction.EuclidPattern, EditorAction.RandomPattern, EditorAction.Ostinato,
            EditorAction.Polymeter, EditorAction.Polyrhythm, EditorAction.PatternLibrary, EditorAction.Quantize, EditorAction.Strum, EditorAction.Arpeggio,
        ];
        Assert.All(required, action => Assert.Contains(action, listed));
    }

    [Fact]
    public void NoteMenu_HoldsEveryGuitarTechniqueInTheGuitarSubmenu_AndGroupsTheRestLikeTheToolsMenu()
    {
        var techniques = EditorTools.Registry.All.Where(tool => tool.Group == RollNoteTools.TechniqueGroup).Select(tool => tool.Action).ToList();
        EditorAction[] anyTrack = [EditorAction.RollAccent, EditorAction.RollStaccato];

        Assert.All(techniques.Except(anyTrack), action => Assert.Contains(action, RollNoteTools.GuitarMenuActions));
        Assert.All(anyTrack, action => Assert.Contains(action, RollNoteTools.NoteMenuActions));
        Assert.Empty(RollNoteTools.GuitarMenuActions.Intersect(RollNoteTools.NoteMenuActions));
        Assert.Equal(["Roll rhythm", "Pitch", "Pitch bend"], RollNoteTools.NoteMenuSubmenuGroups);
        Assert.All(RollNoteTools.NoteMenuSubmenuGroups, group => Assert.Contains(EditorTools.Registry.All, tool => tool.Group == group && RollNoteTools.NoteMenuActions.Contains(tool.Action)));
    }

    // ----- Arpeggio velocity and length -----

    [Fact]
    public void Arpeggio_VelocityStartsFromTheSource_AndTheValueShowsOnlyWhenFixedOrAccented()
    {
        var fields = Tool(EditorAction.Arpeggio).Fields;
        var defaults = ToolValues.Defaults(fields);

        Assert.Equal("From the source notes", defaults.Text("velocity"));
        Assert.False(fields.Single(field => field.Key == "velocityValue").IsShown(defaults));
        Assert.True(fields.Single(field => field.Key == "velocityValue").IsShown(defaults.With("velocity", "Accented")));
    }

    // Sixteenths, so the half-note chord becomes the eight notes these tests count.
    private static ToolValues Sixteenths() => Defaults(EditorAction.Arpeggio).With("subdivision", "1/16");

    [Fact]
    public void Arpeggio_FromTheSourceKeepsTheChordsVelocity()
    {
        var screen = OpenWithAllNotesSelected();
        foreach (var note in Beats(screen)[0].Notes)
        {
            NotePerformances.Set(note, new NotePerformance(Velocity: 70));
        }

        Assert.True(Tool(EditorAction.Arpeggio).Run(screen, Sixteenths()).Success);

        Assert.All(Beats(screen).Take(8), beat => Assert.Equal(70, NotePerformances.Get(beat.Notes[0])?.Velocity));
    }

    [Fact]
    public void Arpeggio_Fixed_GivesEveryNoteTheValue_AndUndoPutsTheChordBack()
    {
        var screen = OpenWithAllNotesSelected();
        var values = Sixteenths().With("velocity", "Fixed").With("velocityValue", "90");

        Assert.True(Tool(EditorAction.Arpeggio).Run(screen, values).Success);

        Assert.All(Beats(screen).Take(8), beat => Assert.Equal(90, NotePerformances.Get(beat.Notes[0])?.Velocity));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(3, Beats(screen).Count);
        Assert.All(Beats(screen)[0].Notes, note => Assert.Null(NotePerformances.Get(note)?.Velocity));
    }

    [Fact]
    public void Arpeggio_Accented_MakesTheFirstNoteOfEachPassLouder()
    {
        var screen = OpenWithAllNotesSelected();
        var values = Sixteenths().With("velocity", "Accented").With("velocityValue", "110");

        Assert.True(Tool(EditorAction.Arpeggio).Run(screen, values).Success);

        int soft = 110 - ArpeggioCommand.AccentDrop;
        int[] expected = [110, soft, soft, 110, soft, soft, 110, soft];
        Assert.Equal(expected, Beats(screen).Take(8).Select(beat => NotePerformances.Get(beat.Notes[0])!.Velocity!.Value));
    }

    [Fact]
    public void Arpeggio_Accented_UpDownAccentsWhereTheRoundStarts_WhichIsTwoNotesLessThanTwiceTheChord()
    {
        var screen = OpenWithAllNotesSelected();
        var values = Sixteenths().With("pattern", "Up-Down").With("velocity", "Accented").With("velocityValue", "110");

        Assert.True(Tool(EditorAction.Arpeggio).Run(screen, values).Success);

        // Three notes: a round is up, middle, top, middle again = four notes, not three.
        int soft = 110 - ArpeggioCommand.AccentDrop;
        int[] expected = [110, soft, soft, soft, 110, soft, soft, soft];
        Assert.Equal(expected, Beats(screen).Take(8).Select(beat => NotePerformances.Get(beat.Notes[0])!.Velocity!.Value));
        Assert.Equal([4, 6, 2, 3], new[] { ArpeggioCommand.RoundLength(ArpeggioPattern.UpDown, 3, 0), ArpeggioCommand.RoundLength(ArpeggioPattern.DownUp, 4, 0), ArpeggioCommand.RoundLength(ArpeggioPattern.Custom, 3, 2), ArpeggioCommand.RoundLength(ArpeggioPattern.Up, 3, 0) });
    }

    [Fact]
    public void Arpeggio_RepeatsThePatternToFillTheWholeLengthOfTheChord()
    {
        var screen = OpenWithAllNotesSelected();

        Assert.True(Tool(EditorAction.Arpeggio).Run(screen, Sixteenths()).Success);

        // Three notes in sixteenths over a half note: eight notes, the pattern round again after three.
        int[] pitches = [.. Beats(screen).Take(8).Select(beat => (int)beat.Notes[0].RealValue)];
        Assert.Equal([40, 47, 52, 40, 47, 52, 40, 47], pitches);
    }

    // ----- Quantize options -----

    [Fact]
    public void Quantize_KeepsLengthsByDefault_AndMovesFullyOntoTheGrid()
    {
        var defaults = Defaults(EditorAction.Quantize);

        Assert.False(defaults.Flag("ends"));
        Assert.Equal(100, defaults.Int("strength"));
        Assert.Equal("1/16", defaults.Text("grid"));
    }

    [Fact]
    public void Quantize_StrengthMovesOnlyPartOfTheWay_AndEndsAreMovedOnRequest()
    {
        var screen = OpenWithAllNotesSelected();
        var note = Beats(screen)[1].Notes[0];
        NotePerformances.Set(note, new NotePerformance(OffsetTicks: 100));

        Assert.True(Tool(EditorAction.Quantize).Run(screen, Defaults(EditorAction.Quantize).With("strength", "50")).Success);

        Assert.Equal(50, NotePerformances.Get(Beats(screen)[1].Notes[0])?.OffsetTicks);
        Assert.Null(NotePerformances.Get(Beats(screen)[1].Notes[0])?.LengthTicks);
    }

    // ----- Live change while the settings are open -----

    [Fact]
    public void ToolDialogTrial_ChangesTheHistoryOnEveryShowAndTakeBack_SoTheRollReadsTheNotesAgain()
    {
        var screen = OpenWithAllNotesSelected();
        int changes = 0;
        screen.History.Changed += () => changes++;
        var trial = new ToolTrial(screen, Tool(EditorAction.Arpeggio));

        Assert.True(trial.Try(Sixteenths()).Success);
        int afterShow = changes;
        Assert.True(afterShow > 0);
        Assert.Equal(10, Beats(screen).Count);

        trial.Cancel();

        Assert.True(changes > afterShow);
        Assert.Equal(3, Beats(screen).Count);
        Assert.Equal(5, screen.Selection.Items.Count);
        Assert.All(screen.Selection.Items, item => Assert.NotNull(item.NoteKey));
    }
}
