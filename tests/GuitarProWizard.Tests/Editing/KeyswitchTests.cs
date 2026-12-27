using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using Note = AlphaTab.Model.Note;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace GuitarProWizard.Tests.Editing;

[Collection(PatternStoreCollection.Name)]
public sealed class KeyswitchTests : IDisposable
{
    // Four notes with a technique each (palm mute, staccato, ghost) and a plain one.
    internal const string Techniques = "\\title \"K\" . \\track \"Guitar\" \\instrument 25 :4 3.6 {pm} 5.6 {st} 7.6 {g} 8.6 |";

    private readonly TempFolder folder = new("keyswitch");

    private readonly KeyswitchMapStore earlier = KeyswitchTool.Store;

    public KeyswitchTests() => KeyswitchTool.Store = new KeyswitchMapStore(folder.Path);

    public void Dispose()
    {
        KeyswitchTool.Store = earlier;
        folder.Dispose();
    }

    internal static KeyswitchMap Map(string text, int lead = KeyswitchMap.DefaultLeadTicks) =>
        KeyswitchMap.TryParse(text, lead, out var map, out string error) ? map : throw new ArgumentException(error);

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    [Fact]
    public void Map_TextRoundTrips_InTheOrderOfTheTechniques_AndEachNoteTakesTheFirstTechniqueItHas()
    {
        var map = Map("staccato=D1, Palm mute=c1", 20);

        Assert.Equal("Palm mute=C1, Staccato=D1", map.Text);
        Assert.Equal(20, map.LeadTicks);
        Assert.Equal([(NoteTechnique.PalmMute, 24), (NoteTechnique.Staccato, 26)], map.Entries);
        var notes = Open(Techniques).Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Select(beat => beat.Notes[0]).ToList();
        Assert.Equal([24, 26, null, null], notes.Select(map.PitchFor));
    }

    private const string Riff = "\\title \"K\" . \\track \"Guitar\" \\instrument 25 ";

    private static List<Note> NotesOfBar(EditorScreen screen) =>
        [.. screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes)];

    private static List<int?> AddToBar(EditorScreen screen, KeyswitchMap map)
    {
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var result = screen.Apply(new SetKeyswitchesCommand(0, screen.Selection.Items, map));
        Assert.True(result.Success, result.Message);
        return [.. NotesOfBar(screen).Select(note => NotePerformances.Get(note)?.Keyswitch)];
    }

    [Theory]
    [InlineData(":4 3.6{pm} 5.6{pm} 7.6 8.6 |", new[] { 24, 24, 12, 12 })]
    [InlineData(":4 3.6{st} 5.6{pm} 7.6{g} 8.6 |", new[] { 12, 24, 12, 12 })]
    public void Add_WithANormalLine_GivesEveryOtherNoteTheNormalSwitch(string bar, int[] expected)
    {
        var screen = Open(Riff + bar);

        Assert.Equal(expected.Cast<int?>(), AddToBar(screen, Map("Normal=C0, Palm mute=C1")));
    }

    [Fact]
    public void AChordWithOneMutedNote_GetsNoNormalSwitch_AlsoWhenTheMuteCameLater()
    {
        var screen = Open(Riff + ":4 (3.6 5.5) r r r |");
        var map = Map("Palm mute=C1, Normal=C0");
        Assert.Equal([12, 12], AddToBar(screen, map));

        NotesOfBar(screen)[0].IsPalmMute = true;

        Assert.Equal([24, null], AddToBar(screen, map));
    }

    [Fact]
    public void ATiedNote_GetsNoNormalSwitch_AndAMuteTakenOffGivesNormalOnTheNextRun()
    {
        var screen = Open(Riff + ":4 3.6{pm} -.6 r r |");
        var map = Map("Palm mute=C1, Normal=C0");
        Assert.Equal([24, null], AddToBar(screen, map));

        NotesOfBar(screen)[0].IsPalmMute = false;
        NotesOfBar(screen)[1].IsPalmMute = false;

        Assert.Equal([12, null], AddToBar(screen, map));
    }

    [Fact]
    public void AnotherLeadTimeAlone_IsAChange_AndTheSameMapAgainIsNamed()
    {
        var screen = Open(Riff + ":4 3.6{st} 5.6{st} r r |");
        AddToBar(screen, Map("Staccato=C1", 20));

        AddToBar(screen, Map("Staccato=C1", 40));
        Assert.Equal(40, KeyswitchMaps.LeadTicksOf(screen.Score.Tracks[0]));
        var again = screen.Apply(new SetKeyswitchesCommand(0, screen.Selection.Items, Map("Staccato=C1", 40)));

        Assert.False(again.Success);
        Assert.Equal("The selected notes already have these keyswitches.", again.Message);
        screen.History.Undo();
        Assert.Equal(20, KeyswitchMaps.LeadTicksOf(screen.Score.Tracks[0]));
    }

    [Fact]
    public void TheNormalLine_IsReadLast_AndComesBackFromTheSavedMaps()
    {
        var map = Map("normal=C0, palm mute=C1");

        Assert.Equal("Palm mute=C1, Normal=C0", map.Text);
        Assert.Equal("", new KeyswitchMapStore(folder.Path).Save("Library", map));
        Assert.Equal("Palm mute=C1, Normal=C0", new KeyswitchMapStore(folder.Path).Find("Library")!.Text);
        var mapRow = KeyswitchTool.Fields.Single(field => field.Key == "map");
        Assert.EndsWith("Tick Normal too, so that the instrument goes back to its usual sound.", mapRow.Explanation);
    }

    [Fact]
    public void MidiOfAMutedAndAnOpenNote_HasTheNormalSwitchBeforeTheOpenNote()
    {
        var screen = Open(Riff + ":4 3.6{pm} 5.6 r r |");
        _ = AddToBar(screen, Map("Palm mute=C1, Normal=C0"));

        var notes = MidiNotes(GuitarProWizard.Core.Export.MidiWriter.ToBytes(screen.Score));

        var normal = Assert.Single(notes, note => note.NoteNumber == 12);
        Assert.Equal(960 - KeyswitchMap.DefaultLeadTicks, normal.Time);
    }

    [Theory]
    [InlineData("Palm mute", 11, "\"Palm mute\": write a technique and a note")]
    [InlineData("Banjo=C1", 11, "\"Banjo=C1\": write a technique and a note")]
    [InlineData("Slide=H9", 11, "\"Slide=H9\": write a technique and a note")]
    [InlineData("Slide=C1, slide=D1", 11, "Slide is in the map twice.")]
    [InlineData("Slide=C1", 1, "The lead time is 2 to 960 ticks (960 ticks = a quarter note).")]
    public void Map_ABadTextOrLeadSaysWhy(string text, int lead, string start)
    {
        Assert.False(KeyswitchMap.TryParse(text, lead, out _, out string error));
        Assert.StartsWith(start, error);
    }

    [Fact]
    public void SetCommand_GivesTheTrackTheMap_UndoAndRedoGoBack_ARepeatOrADrumTrackIsRefused()
    {
        var screen = Open(Techniques);
        var before = EditTestHelper.SavedContent(screen.Score);
        var map = Map("Palm mute=C1");

        Assert.True(screen.Apply(new SetKeyswitchMapCommand(0, map)).Success);
        Assert.Same(map, KeyswitchMaps.Of(screen.Score.Tracks[0]));
        Assert.Equal("The track already has this keyswitch map.", screen.Apply(new SetKeyswitchMapCommand(0, Map("Palm mute=C1"))).Message);

        Assert.True(screen.Undo().Success);
        Assert.Null(KeyswitchMaps.Of(screen.Score.Tracks[0]));
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.True(screen.Redo().Success);
        Assert.Same(map, KeyswitchMaps.Of(screen.Score.Tracks[0]));

        var drums = Open("\\title \"D\" . \\track \"Drums\" \\instrument percussion :4 36 42 38 46 |");
        Assert.Equal("A drum track has no keyswitches.", drums.Apply(new SetKeyswitchMapCommand(0, map)).Message);
    }

    [Fact]
    public void Store_SavedMapsRoundTripThroughTheFile_RenameAndDeleteKeepTheOthers()
    {
        var store = new KeyswitchMapStore(folder.Path);
        Assert.Equal("", store.Save("Guitar library", Map("Palm mute=C1, Staccato=D1", 20)));
        Assert.Equal("", store.Save("Other", Map("Slide=E1")));
        Assert.Equal("", store.Save("Third", Map("Bend=F1")));

        var reopened = new KeyswitchMapStore(folder.Path);
        Assert.Equal(["Guitar library", "Other", "Third"], reopened.Names);
        Assert.Equal(("Palm mute=C1, Staccato=D1", 20), (reopened.Find("GUITAR LIBRARY")!.Text, reopened.Find("Guitar library")!.LeadTicks));

        Assert.Equal("", reopened.Rename("Other", "Slides"));
        Assert.Equal("A map called third is already saved.", reopened.Rename("Slides", "third"));
        Assert.Equal("", reopened.Delete("Third"));
        Assert.Equal("There is no saved map called Third.", reopened.Delete("Third"));
        Assert.Equal(["Guitar library", "Slides"], new KeyswitchMapStore(folder.Path).Names);
        Assert.Equal("Give the map a name of 1 to 40 letters.", reopened.Save(" ", Map("Bend=F1")));
    }

    private static List<SelectedItem> WholeBar(Score score) =>
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Select(beat => new SelectedItem(BeatPosition.Of(beat), null)).ToList();

    private static int? KeyswitchOf(Score score, int beat) => NotePerformances.Get(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[beat].Notes[0])?.Keyswitch;

    private static List<Melanchall.DryWetMidi.Interaction.Note> MidiNotes(byte[] bytes) => [.. MidiFile.Read(new MemoryStream(bytes)).GetNotes()];

    [Fact]
    public void Add_GivesEachNoteTheKeyswitchOfItsTechnique_LeavesTheOthers_AndOneUndoStepTakesItAllBack()
    {
        var screen = Open(Techniques);
        var before = EditTestHelper.SavedContent(screen.Score);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        var result = screen.Apply(new SetKeyswitchesCommand(0, screen.Selection.Items, Map("Palm mute=C1, Staccato=D1", 20)));

        Assert.True(result.Success, result.Message);
        Assert.Equal([24, 26, null, null], Enumerable.Range(0, 4).Select(beat => KeyswitchOf(screen.Score, beat)));
        Assert.Equal(20, KeyswitchMaps.LeadTicksOf(screen.Score.Tracks[0]));
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal([null, null, null, null], Enumerable.Range(0, 4).Select(beat => KeyswitchOf(screen.Score, beat)));
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void Remove_TakesTheKeyswitchOffTheSelectedNotes_AndNothingToDoIsRefused()
    {
        var screen = Open(Techniques);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        Assert.Equal("No selected note has a keyswitch.", screen.Apply(new SetKeyswitchesCommand(0, screen.Selection.Items, null)).Message);
        Assert.Equal("No selected note has a technique that the map gives a keyswitch.", screen.Apply(new SetKeyswitchesCommand(0, screen.Selection.Items, Map("Bend=E1"))).Message);
        Assert.True(screen.Apply(new SetKeyswitchesCommand(0, screen.Selection.Items, Map("Palm mute=C1"))).Success);

        Assert.True(screen.Apply(new SetKeyswitchesCommand(0, screen.Selection.Items, null)).Success);

        Assert.Equal([null, null, null, null], Enumerable.Range(0, 4).Select(beat => KeyswitchOf(screen.Score, beat)));
    }

    [Theory]
    [InlineData(KeyswitchMap.DefaultLeadTicks)]
    [InlineData(40)]
    [InlineData(KeyswitchMap.ShortestLeadTicks)]
    public void MidiSave_HasTheKeyswitchBeforeTheNoteByTheLeadTime_ExactlyAndOnTheNotesChannel(int lead)
    {
        var screen = Open(Techniques);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        Assert.True(screen.Apply(new SetKeyswitchesCommand(0, screen.Selection.Items, Map("Staccato=D1", lead))).Success);
        string path = Path.Combine(folder.Path, "song.mid");

        Assert.Equal("", new SongSaver(isDemo: false).Save(screen.Score, path));

        var notes = MidiNotes(File.ReadAllBytes(path));
        var keyswitch = Assert.Single(notes, note => note.NoteNumber == 26);
        var played = notes.Single(note => note.Time == 960 && note.NoteNumber != 26);
        Assert.Equal(960 - lead, keyswitch.Time);
        Assert.Equal(959, keyswitch.EndTime);
        Assert.Equal(played.Channel, keyswitch.Channel);
        Assert.Equal(5, notes.Count);
    }

    [Theory]
    [InlineData(KeyswitchMap.DefaultLeadTicks)]
    [InlineData(960)]
    public void AKeyswitchOnTheVeryFirstNote_StartsBeforeIt_AndEnds(int lead)
    {
        var screen = Open(":4 1.6{st} 1.6 r r |");
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        Assert.True(screen.Apply(new SetKeyswitchesCommand(0, screen.Selection.Items, Map("Staccato=D1", lead))).Success);

        byte[] midi = GuitarProWizard.Core.Export.MidiWriter.ToBytes(screen.Score);

        var keyswitch = Assert.Single(MidiNotes(midi), note => note.NoteNumber == 26);
        Assert.Equal(0, keyswitch.Time);
        Assert.True(keyswitch.Length >= 1);
        var noteOns = MidiFile.Read(new MemoryStream(midi)).GetTimedEvents()
            .Where(timed => timed.Time == 0 && timed.Event is NoteOnEvent).Select(timed => (int)((NoteOnEvent)timed.Event).NoteNumber).ToList();
        Assert.Equal(26, noteOns[0]);
    }

    [Fact]
    public void GuitarProSave_KeepsOnlyTheTechniqueMarking_TheKeyswitchIsDroppedWithOneWarning()
    {
        var screen = Open(Techniques);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        Assert.True(screen.Apply(new SetKeyswitchesCommand(0, screen.Selection.Items, Map("Palm mute=C1, Staccato=D1"))).Success);
        string path = Path.Combine(folder.Path, "song.gp");

        Assert.Equal("", new SongSaver(isDemo: false).Save(screen.Score, path, null, out string warning));

        Assert.Contains("keyswitch dropped", warning);
        var reopened = ScoreReader.LoadFile(path);
        var firstNote = reopened.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        Assert.True(firstNote.IsPalmMute);
        Assert.Equal(4, ScoreFacts.CountNotes(reopened));
        Assert.Null(NotePerformances.Get(firstNote));
    }

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.Keyswitch)!;

    private static ToolValues Values(string action, string map = "", string lead = "11", string name = "", string newName = "") =>
        ToolValues.Defaults(Tool().Fields).With("keyswitchAction", action).With("map", map).With("lead", lead).With("mapName", name).With("newName", newName);

    [Fact]
    public void Tool_IsInTheInstrumentMenusWithCtrlF10_OkAddsTheKeyswitchesCancelChangesNothing()
    {
        var screen = Open(Techniques);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values.With("map", "Palm mute=C1, Staccato=D1"));
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Keyswitch…");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == "Strings and tuning").Children!.Single(item => item.Label == "Keyswitch…");

        Assert.Equal("Ctrl+F10", barLine.KeyText);
        Assert.Equal(EditorAction.Keyswitch, EditorKeys.Find("F10", true, false)!.Action);
        Assert.Equal("Ctrl+F10", line.Shortcut);
        Assert.True(EditorMenuBar.IsEnabled(barLine, new EditorMenuState(true, true, true, true, true, true, true, true, true)));
        Assert.True(EditorMenuBar.IsEnabled(barLine, new EditorMenuState(true, true, true, true, true, true, true, true, true, HasSelection: true)));

        Assert.True(new ToolRunner(new ToolSettingsStore(folder.Path), _ => null).Run(Tool(), screen).Success);
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(line.Run!().Success);
        Assert.Equal([24, 26, null, null], Enumerable.Range(0, 4).Select(beat => KeyswitchOf(screen.Score, beat)));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void Tool_AddsWithTheTrackMapWhenNoneIsTyped_RemovesThem_AndPreviewsTheCount()
    {
        var screen = Open(Techniques);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        Assert.Equal("Action", Tool().Fields[0].Label);
        Assert.StartsWith("Check a technique under Map", Tool().Run(screen, Values("Add keyswitches")).Message);

        Assert.Equal("2 notes get a keyswitch 20 ticks before the note (960 ticks = a quarter note).", Tool().Preview!(screen, Values("Add keyswitches", "Palm mute=C1, Staccato=D1", "20")));
        Assert.True(Tool().Run(screen, Values("Only set the track's map", "Palm mute=C1", "20")).Success);
        Assert.Equal(20, KeyswitchMaps.LeadTicksOf(screen.Score.Tracks[0]));
        Assert.True(Tool().Run(screen, Values("Add keyswitches", lead: "30")).Success);
        Assert.Equal([24, null, null, null], Enumerable.Range(0, 4).Select(beat => KeyswitchOf(screen.Score, beat)));
        Assert.Equal(30, KeyswitchMaps.LeadTicksOf(screen.Score.Tracks[0]));

        Assert.Equal("1 note loses its keyswitch.", Tool().Preview!(screen, Values("Remove keyswitches")));
        Assert.True(Tool().Run(screen, Values("Remove keyswitches")).Success);
        Assert.Equal([null, null, null, null], Enumerable.Range(0, 4).Select(beat => KeyswitchOf(screen.Score, beat)));
    }

    [Fact]
    public void Tool_SavesRenamesLoadsAndDeletesNamedMaps()
    {
        var screen = Open(Techniques);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        Assert.True(Tool().Run(screen, Values("Save the map", "Staccato=D1", "25", "Library")).Success);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.True(Tool().Run(screen, Values("Rename the saved map", name: "Library", newName: "Strings")).Success);
        Assert.Equal(["Strings"], KeyswitchTool.Store.Names);

        Assert.True(Tool().Run(screen, Values("Add with the saved map", name: "Strings")).Success);
        Assert.Equal([null, 26, null, null], Enumerable.Range(0, 4).Select(beat => KeyswitchOf(screen.Score, beat)));
        Assert.Equal(25, KeyswitchMaps.LeadTicksOf(screen.Score.Tracks[0]));

        Assert.True(Tool().Run(screen, Values("Delete the saved map", name: "Strings")).Success);
        Assert.Empty(KeyswitchTool.Store.Names);
        Assert.Equal("There is no saved map called Strings.", Tool().Run(screen, Values("Add with the saved map", name: "Strings")).Message);
    }

    [Fact]
    public void Tool_NeedsOnlyASong_SetTheMapWorksWithNoSelection_AddAndRemoveSayNoNoteIsSelected()
    {
        var screen = Open(Techniques);
        var tool = EditorTools.Registry.ForId("keyswitch")!;

        Assert.True(screen.Selection.IsEmpty);
        Assert.True(EditorTools.IsEnabled(tool, new EditorMenuState(true, false, false, false, false, false, false, false, false)));
        Assert.True(tool.Run(screen, Values("Only set the track's map", "Palm mute=C1")).Success);
        Assert.False(tool.Run(screen, Values("Add keyswitches", "Palm mute=C1")).Success);
        Assert.False(tool.Run(screen, Values("Remove keyswitches", "Palm mute=C1")).Success);
    }

    /// <summary>Adds the keyswitches of the map to every note of bar 1 and gives the MIDI notes of the whole song.</summary>
    private static List<Melanchall.DryWetMidi.Interaction.Note> MidiOfBarWithKeyswitches(string song)
    {
        var screen = Open(song);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var added = screen.Apply(new SetKeyswitchesCommand(0, screen.Selection.Items, Map("Palm mute=C1, Staccato=D1")));
        Assert.True(added.Success, added.Message);
        return MidiNotes(GuitarProWizard.Core.Export.MidiWriter.ToBytes(screen.Score));
    }

    private static List<int> SwitchKeys(List<Melanchall.DryWetMidi.Interaction.Note> notes) =>
        [.. notes.Select(note => (int)note.NoteNumber).Where(key => key is 24 or 26).Order()];

    [Theory]
    [InlineData(":4 r (3.6{pm} 5.5{pm}) r r |")]
    [InlineData(":4 r (3.6{pm} 5.5{pm}){bd 120} r r |")]
    public void AChord_GetsOneSwitchNote_BeforeItsFirstString(string bar)
    {
        var notes = MidiOfBarWithKeyswitches("\\title \"K\" . \\track \"Guitar\" \\instrument 25 " + bar);

        var keyswitch = Assert.Single(notes, note => note.NoteNumber == 24);
        long firstString = notes.Where(note => note.NoteNumber != 24).Min(note => note.Time);
        Assert.Equal(firstString - KeyswitchMap.DefaultLeadTicks, keyswitch.Time);
    }

    [Fact]
    public void AChordWithTwoTechniques_GetsBothSwitchNotes()
    {
        var notes = MidiOfBarWithKeyswitches("\\title \"K\" . \\track \"Guitar\" \\instrument 25 :4 r (3.6{pm} 5.5{st}) r r |");

        Assert.Equal([24, 26], SwitchKeys(notes));
    }

    [Fact]
    public void AChordInARepeatedBar_GetsOneSwitchNoteEachTime()
    {
        var notes = MidiOfBarWithKeyswitches("\\title \"K\" . \\track \"Guitar\" \\instrument 25 \\ro \\rc 2 :4 r (3.6{pm} 5.5{pm}) r r |");

        Assert.Equal([24, 24], SwitchKeys(notes));
    }


    [Theory]
    [InlineData("Add keyswitches", "A keyswitch goes on the notes of a pitched track.")]
    [InlineData("Only set the track's map", "A drum track has no keyswitches.")]
    public void Preview_OnADrumTrack_IsTheRefusal(string action, string refusal)
    {
        var drums = Open("\\title \"D\" . \\track \"Drums\" \\instrument percussion :4 36 42 38 46 |");
        drums.Selection.SelectBars(drums.Score, 0, 0, 0, 0);
        var values = ToolValues.Defaults(KeyswitchTool.Fields).With("keyswitchAction", action).With("map", "Palm mute=C1");

        Assert.Equal(refusal, KeyswitchTool.Preview(drums, values));
    }

    [Fact]
    public void TheWindow_OpensWithTheTracksOwnMapAndLeadTime_AndLeavesATrackWithoutOneToTheLastMap()
    {
        var screen = Open("\\title \"K\" . \\track \"A\" :4 3.6 r r r | \\track \"B\" :4 3.6 r r r |");
        KeyswitchMaps.Set(screen.Score.Tracks[0], Map("Palm mute=C1", 40));

        var own = KeyswitchTool.StartWith(screen);

        Assert.Equal(new[] { ("map", Map("Palm mute=C1", 40).Text), ("lead", "40") }, own);
        KeyswitchMaps.Set(screen.Score.Tracks[0], null);
        Assert.Empty(KeyswitchTool.StartWith(screen));
        Assert.NotNull(EditorTools.Registry.ForAction(EditorAction.Keyswitch)!.StartWith);
    }
}
