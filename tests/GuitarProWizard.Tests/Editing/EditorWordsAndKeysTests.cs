using System.Text.RegularExpressions;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Tests.Editing.PianoRoll;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>
/// Small repairs of the Editor's keys and words: one name for Follow, the roll button, keys during a drag, Shift+arrows at the end of the song,
/// octave keys, lines that cannot work, the names of actions and number words.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class EditorWordsAndKeysTests
{
    private const string ThreeTracks =
        "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | \\track \"D\" \\instrument percussion :4 42 38 42 38 | \\track \"P\" \\instrument piano :4 C4 C4 C4 C4 |";

    private const int Guitar = 0;
    private const int Drums = 1;
    private const int Piano = 2;

    private static readonly EditorMenuState OnGuitar = new(true, true, true, true, true, true, true, true, true, HasSelection: true);

    private static (EditorScreen Screen, EditorKeyActions Keys) Open(string song = ThreeTracks, int track = Guitar)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        screen.Cursor.GoToBar(0, track);
        return (screen, new EditorKeyActions(screen, new EditorToolbar(screen)));
    }

    // ----- SS-QB6-C08-C07 -----

    [Fact]
    public void EveryPlayLineOfTheRollsMenu_HasTheNameOfTheMenuBarLine()
    {
        string source = AppSource.File("ViewModels", "PianoRollViewModel.Play.cs");
        var lines = Regex.Matches(source, "lines\\.Add\\(EditorActionLine\\((?<name>[^,]+), EditorAction\\.(?<action>\\w+)");

        Assert.True(lines.Count >= 6);
        foreach (Match line in lines)
        {
            var action = Enum.Parse<EditorAction>(line.Groups["action"].Value);
            string name = line.Groups["name"].Value;
            string words = name == "EditorMenuBar.FollowLine" ? EditorMenuBar.FollowLine : name.Trim('"');

            // Play the time selection keeps its name: the roll has a selection of time beside the selected notes.
            if (action != EditorAction.PlaySelection)
            {
                Assert.Equal(EditorMenuBar.LabelOf(action), words);
            }
        }
    }

    // ----- SS-QB6-C14-C05 -----

    [Fact]
    public void TheRollButton_IsPressedOnlyWithTheRollAlone()
    {
        Assert.Contains("get => MusicView == MusicViewKind.Roll;", AppSource.File("ViewModels", "EditorViewModel.PianoRoll.cs"), StringComparison.Ordinal);
        Assert.Contains("IsChecked=\"{Binding IsRollAlone}\"", AppSource.File("EditorView.xaml"), StringComparison.Ordinal);
    }

    // ----- SS-QB6-C14-C02 -----

    [Theory]
    [InlineData("Delete", false, true)]
    [InlineData("Insert", false, true)]
    [InlineData("F10", false, true)]
    [InlineData("LeftCtrl", false, false)]
    [InlineData("RightShift", false, false)]
    [InlineData("LWin", false, false)]
    [InlineData("System", true, false)]
    [InlineData("F4", true, false)]
    public void DuringADrag_OnlyLoneModifiersAndAltKeysGoOn(string key, bool alt, bool isHeldBack)
    {
        Assert.Equal(isHeldBack, EditorKeys.IsHeldBackByADrag(key, alt));
    }

    [Fact]
    public void TheRoll_HoldsKeysBackDuringADrag_AndEndsTheDragWhenTheSongChanged()
    {
        Assert.Contains("return EditorKeys.IsHeldBackByADrag(", AppSource.File("PianoRollView.xaml.cs"), StringComparison.Ordinal);
        Assert.Contains("if (refresh.NeedsPaint && IsGestureActive)", AppSource.File("ViewModels", "PianoRollViewModel.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void APress_ReadsTheSongBeforeItStartsAGesture()
    {
        string press = AppSource.Method(AppSource.File("ViewModels", "PianoRollViewModel.Mouse.cs"), "public bool MouseDown(");
        int firstRead = press.IndexOf("ReadModel();", StringComparison.Ordinal);
        int staffChange = press.IndexOf("SwitchToStaffOfNewNote(", StringComparison.Ordinal);
        int secondRead = press.LastIndexOf("ReadModel();", StringComparison.Ordinal);

        Assert.True(firstRead > 0 && firstRead < press.IndexOf("RulerMouseDown(", StringComparison.Ordinal));
        Assert.True(staffChange < secondRead && secondRead < press.IndexOf("roll.Press(", StringComparison.Ordinal));
    }

    [Fact]
    public void TheChangeToTheStaffOfAHand_IsReadOnce()
    {
        using var rig = new PianoRollTwoStaffRig(LowerStaffSongs.OpenPiano());
        rig.Sync.Refresh();

        Assert.True(rig.Sync.ChangeToStaffOfHand(40, 0));

        Assert.True(rig.Sync.Refresh().NeedsPaint);
        Assert.Equal(RollRefreshKind.Unchanged, rig.Sync.Refresh().Kind);
    }

    // ----- SS-QB6-C08-C03 -----

    [Fact]
    public void ShiftLeft_AtTheEndOfTheSong_SelectsBackwards_AndShiftRightStopsAtTheLastBeat()
    {
        var (screen, keys) = Open("\\title \"T\" . :4 3.6 3.6 3.6 3.6 |");
        screen.Cursor.LastItem();
        screen.Cursor.NextBeat();
        Assert.True(screen.Cursor.IsAtEnd);
        Assert.False(keys.Do(EditorAction.ExtendRight).Success);
        Assert.True(screen.Selection.IsEmpty);

        Assert.True(keys.Do(EditorAction.ExtendLeft).Success);
        Assert.Single(screen.Selection.Items);
        Assert.True(keys.Do(EditorAction.ExtendLeft).Success);
        Assert.Equal(2, screen.Selection.Items.Count);
        Assert.True(keys.Do(EditorAction.ExtendRight).Success);
        Assert.Single(screen.Selection.Items);
        Assert.True(keys.Do(EditorAction.ExtendRight).Success);
        Assert.Single(screen.Selection.Items);
        Assert.False(screen.Cursor.IsAtEnd);
        Assert.True(keys.Do(EditorAction.ExtendLeft).Success);
        Assert.Equal(2, screen.Selection.Items.Count);
    }

    // ----- SS-QB5-C08-C07 -----

    [Theory]
    [InlineData(EditorAction.OctaveUp)]
    [InlineData(EditorAction.OctaveDown)]
    public void AnOctaveKey_OnADrumTrackOrTheTab_ChangesNothingAndSaysWhy(EditorAction action)
    {
        var (screen, keys) = Open(track: Drums);
        int drum = screen.Cursor.Pitch;
        screen.Selection.SelectBeat(screen.Cursor.CurrentBeat!);

        var onDrums = keys.Do(action);

        Assert.False(onDrums.Success);
        Assert.Equal("Drums have no octaves: Up and Down choose the drum.", onDrums.Message);
        Assert.Equal(drum, screen.Cursor.Pitch);
        Assert.Single(screen.Selection.Items);

        (screen, keys) = Open();
        screen.Selection.SelectBeat(screen.Cursor.CurrentBeat!);
        var place = screen.Cursor.Place;

        var onTab = keys.Do(action);

        Assert.False(onTab.Success);
        Assert.Equal("On the tab there is no octave to move. Transpose (Ctrl+Shift+J) moves the selected notes by an octave.", onTab.Message);
        Assert.Equal(place, screen.Cursor.Place);
        Assert.Single(screen.Selection.Items);
    }

    [Fact]
    public void AnOctaveKey_OnAPitchedStaff_MovesTheCursorByAnOctave()
    {
        var (screen, keys) = Open(track: Piano);
        int pitch = screen.Cursor.Pitch;

        Assert.True(keys.Do(EditorAction.OctaveUp).Success);

        Assert.InRange(screen.Cursor.Pitch - pitch, 11, 13);
    }

    [Fact]
    public void TheCursorOctaveLines_AreGreyedOnDrumsAndOnTheTab_AndFindAToolOffersTranspose()
    {
        var line = EditorMenuBar.Menus.SelectMany(menu => menu.Lines).Single(item => item.Action == EditorAction.OctaveUp);
        var onDrums = OnGuitar with { IsDrumTrack = true };
        var onTab = OnGuitar with { IsOnTab = true };

        Assert.Equal("Cursor an octave up", line.Label);
        Assert.True(EditorMenuBar.IsEnabled(line, OnGuitar));
        Assert.False(EditorMenuBar.IsEnabled(line, onDrums));
        Assert.False(EditorMenuBar.IsEnabled(line, onTab));
        Assert.Equal(EditorKeyActions.DrumsHaveNoOctaves, EditorMenuBar.OffReason(line, onDrums));
        Assert.Equal(EditorKeyActions.NoOctaveOnTab, EditorMenuBar.OffReason(line, onTab));
        foreach (string words in new[] { "octave up", "octave higher", "octave down" })
        {
            Assert.Contains(ToolSearch.FindItems(EditorTools.Registry, words, OnGuitar, []), item => item.Line.Action == EditorAction.Transpose);
        }
    }

    // ----- SS-QB-C08-C01 -----

    [Theory]
    [InlineData("Palm mute", true, "This does not work on a drum track.")]
    [InlineData("Flam", false, "This works on a drum track only.")]
    public void ATechniqueLineOnTheWrongTrack_IsListedByFindATool_AsOffWithItsReason(string words, bool isDrumTrack, string reason)
    {
        var state = OnGuitar with { IsDrumTrack = isDrumTrack };

        var found = ToolSearch.FindItems(EditorTools.Registry, words, state, [])[0];

        Assert.StartsWith(words, found.Label, StringComparison.Ordinal);
        Assert.False(found.IsEnabled);
        Assert.Equal(reason, found.OffReason);
        Assert.Equal(reason, EditorMenuBar.OffReason(found.Line, state));
    }

    [Fact]
    public void GhostNote_StaysOnForDrums()
    {
        var found = ToolSearch.FindItems(EditorTools.Registry, "Ghost note", OnGuitar with { IsDrumTrack = true }, [])[0];

        Assert.True(found.IsEnabled, found.OffReason);
    }

    [Theory]
    [InlineData(Guitar, false)]
    [InlineData(Drums, true)]
    [InlineData(Piano, false)]
    public void TheRightClickMenu_HasKitMapOnADrumTrackOnly(int track, bool hasKitMap)
    {
        var (screen, keys) = Open(track: track);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), keys);

        Assert.Equal(hasKitMap, menu.Items(MenuTarget.Track).Any(entry => entry.Label == EditorMenuBar.KitMapLine));
    }

    // ----- SS-QB-C08-C10 -----

    [Fact]
    public void EveryActionWithAMenuLine_HasThatLinesNameOnTheKeysPage()
    {
        var lines = EditorMenuBar.Menus.SelectMany(menu => menu.Lines).Where(line => line.Action is not null).ToList();
        foreach (var action in EditorKeys.All.Select(row => row.Action).Distinct())
        {
            var own = lines.FirstOrDefault(line => line.Action == action);
            string name = EditorKeyBindings.ActionName(action);
            bool isMoveToVoice = action is >= EditorAction.MoveToVoice1 and <= EditorAction.MoveToVoice4;
            if (own is not null && !isMoveToVoice)
            {
                Assert.Equal(own.Label.Replace(EditorMenuBar.DialogMark, "", StringComparison.Ordinal), name);
                continue;
            }

            // A name of a menu line that does something else would send the reader to the wrong line.
            var namesakes = lines.Where(line => line.Label.Replace(EditorMenuBar.DialogMark, "", StringComparison.Ordinal) == name).ToList();
            Assert.True(namesakes.Count == 0 || namesakes.Any(line => line.Action == action), $"{action} is named like another line: {name}");
        }
    }

    [Fact]
    public void NoTwoRowsOfOneScope_HaveTheSameName()
    {
        foreach (var scope in Enum.GetValues<EditorKeyScope>())
        {
            var repeated = EditorKeys.All.Where(row => row.Scope == scope).Select(row => row.Action).Distinct()
                .GroupBy(EditorKeyBindings.ActionName).Where(group => group.Count() > 1).Select(group => group.Key);

            Assert.Empty(repeated);
        }
    }

    [Theory]
    [InlineData(EditorAction.NextToCheck, "Next unsure note")]
    [InlineData(EditorAction.RollPencil, "Pencil tool")]
    [InlineData(EditorAction.MoveToVoice1, "Move to voice 1")]
    public void ActionNames_AreTheWordsTheMenusUse(EditorAction action, string name)
    {
        Assert.Equal(name, EditorKeyBindings.ActionName(action));
    }

    [Theory]
    [InlineData(EditorAction.NewSong, "New song…")]
    [InlineData(EditorAction.InsertBarAfter, "Insert bar after…")]
    public void ALineThatAsksFirst_EndsInTheSign(EditorAction action, string label)
    {
        Assert.Equal(label, EditorMenuBar.LabelOf(action));
    }

    [Fact]
    public void TheTrackLinesThatAsk_EndInTheSign()
    {
        var lines = EditorMenuBar.Menus.Single(menu => menu.Title == "Track").Lines.Select(line => line.Label).ToList();

        Assert.Contains("Tuning…", lines);
        Assert.Contains("Delete track…", lines);
    }

    [Theory]
    [InlineData(1, "every grid step")]
    [InlineData(2, "every 2 grid steps")]
    public void FillDrumRow_NamesItsSteps(int steps, string words)
    {
        Assert.Equal(words, RollOperations.EveryGridSteps(steps));
    }

    [Theory]
    [InlineData("-1", "it is written as a 1/8 note.")]
    [InlineData("-1 -2", "they are written as 1/16 notes.")]
    public void GraceNotes_PreviewAgreesWithTheNumber(string steps, string ending)
    {
        var (screen, _) = Open();
        var tool = EditorTools.Registry.ForId("grace-notes")!;

        string preview = tool.Preview!(screen, ToolValues.Defaults(tool.Fields).With("steps", steps));

        Assert.EndsWith(ending, preview, StringComparison.Ordinal);
    }
}
