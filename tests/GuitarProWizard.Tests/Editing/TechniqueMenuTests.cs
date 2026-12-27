using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Editing.Stage2;

namespace GuitarProWizard.Tests.Editing;

public class TechniqueMenuTests
{
    private static readonly string[] GroupTitles = ["Pitch", "Slides", "Right hand", "Touch", "Accents", "Grace notes", "Loudness", "Marks", "Fingering", "Drums"];

    private static readonly EditorMenuState OnGuitar = new(true, true, true, true, true, true, true, true, true, HasSelection: true);

    private static MenuBarItem TechniqueInNoteMenu() =>
        EditorMenuBar.Menus.Single(menu => menu.Title == "Note").Items.Single(item => item.Label == TechniqueMenu.Title);

    private static IEnumerable<MenuBarItem> TechniqueLines() => TechniqueInNoteMenu().Children!.SelectMany(group => group.Children!);

    [Fact]
    public void NoteMenu_HasATechniqueSubmenuWithTheGroups_EachLineOneRegisteredTool()
    {
        var technique = TechniqueInNoteMenu();

        Assert.Equal(GroupTitles, technique.Children!.Select(group => group.Label));
        Assert.All(technique.Children!, group => Assert.NotEmpty(group.Children!));
        Assert.Equal(TechniqueMenu.Groups.Sum(group => group.ToolIds.Count), TechniqueLines().Count());
        Assert.Contains(TechniqueLines(), line => line.Label == "Palm mute");
        Assert.Contains(TechniqueLines(), line => line.Label == "Drum roll…");
    }

    [Fact]
    public void EveryTechniqueLine_IsFoundByFindATool_AndNoLineHasAnAccessKey()
    {
        foreach (var line in TechniqueLines())
        {
            var state = new EditorMenuState(true, true, true, true, true, true, true, true, true, HasSelection: true);
            var found = ToolSearch.FindItems(EditorTools.Registry, line.Label, state, []);
            Assert.Contains(found, item => item.Line.Action == line.Action);
            Assert.DoesNotContain('_', line.Label);
        }
    }

    [Fact]
    public void ALineThatOpensAWindow_HasExactlyOneEllipsis_AndOtherLinesNone()
    {
        foreach (var line in TechniqueLines())
        {
            var tool = EditorTools.Registry.ForAction(line.Action!.Value)!;
            int marks = line.Label.Count(letter => letter == '…');

            Assert.Equal(tool.Fields.Count > 0 ? 1 : 0, marks);
            Assert.DoesNotContain("...", line.Label);
        }
    }

    [Fact]
    public void OnADrumTrack_OnlyTheDrumLinesAreOn_AndOnAGuitarTheDrumLinesAreOff()
    {
        var onDrums = OnGuitar with { IsDrumTrack = true };
        var drumIds = TechniqueMenu.Groups.Where(group => group.IsForDrums).SelectMany(group => group.ToolIds).ToHashSet();
        var bothIds = TechniqueMenu.Groups.Where(group => group.IsOnDrumsToo).SelectMany(group => group.ToolIds).ToHashSet();

        foreach (var line in TechniqueLines())
        {
            string id = EditorTools.Registry.ForAction(line.Action!.Value)!.Id;
            bool isDrumLine = drumIds.Contains(id);
            bool isOnBoth = bothIds.Contains(id) || id == "ghost-note";

            Assert.Equal(isDrumLine || isOnBoth, EditorMenuBar.IsEnabled(line, onDrums));
            Assert.Equal(!isDrumLine, EditorMenuBar.IsEnabled(line, OnGuitar));
        }
    }

    [Fact]
    public void RightClickMenu_HasTheSameTechniqueGroups_AndGreysThemByTrackKind()
    {
        using var folder = new TempFolder("technique");
        var screen = new EditorScreen(new EditorSong(Stage2MarkHelper.Song(), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        var toolbar = new EditorToolbar(screen);
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, toolbar, new EditorKeyActions(screen, toolbar), null, runner);

        var onGuitar = menu.Items(MenuTarget.Note).Single(item => item.Label == TechniqueMenu.Title);
        Assert.Equal(GroupTitles, onGuitar.Children!.Select(group => group.Label));
        Assert.True(onGuitar.Children!.Single(group => group.Label == "Touch").IsEnabled);
        Assert.False(onGuitar.Children!.Single(group => group.Label == "Drums").IsEnabled);

        screen.Cursor.GoToBar(0, Stage2MarkHelper.DrumTrack);
        var onDrums = menu.Items(MenuTarget.Note).Single(item => item.Label == TechniqueMenu.Title);
        Assert.True(onDrums.IsEnabled);
        var touch = onDrums.Children!.Single(group => group.Label == "Touch");
        Assert.True(touch.IsEnabled);
        Assert.Equal(["Ghost note"], touch.Children!.Where(line => line.IsEnabled).Select(line => line.Label));
        Assert.All(onDrums.Children!.Single(group => group.Label == "Accents").Children!, line => Assert.True(line.IsEnabled));
        Assert.All(onDrums.Children!.Single(group => group.Label == "Drums").Children!, line => Assert.True(line.IsEnabled));
    }
    [Fact]
    public void OnADrumTrack_GhostNoteIsOnInTheNoteMenuAndTools_AndPalmMuteIsOff()
    {
        var onDrums = OnGuitar with { IsDrumTrack = true };
        static IEnumerable<MenuBarItem> Under(MenuBarItem item) => [item, .. (item.Children ?? []).SelectMany(Under)];
        var allLines = EditorMenuBar.Menus.SelectMany(menu => menu.Items).SelectMany(Under).ToList();
        var ghost = EditorTools.Registry.ForId("ghost-note")!.Action;
        var palmMute = EditorTools.Registry.ForId("palm-mute")!.Action;

        var ghostLines = allLines.Where(line => line.Action == ghost).ToList();

        Assert.True(ghostLines.Count >= 2, "Ghost note stands in Note > Technique and in Tools");
        Assert.All(ghostLines, line => Assert.True(EditorMenuBar.IsEnabled(line, onDrums)));
        Assert.All(allLines.Where(line => line.Action == palmMute), line => Assert.False(EditorMenuBar.IsEnabled(line, onDrums)));
    }
}
