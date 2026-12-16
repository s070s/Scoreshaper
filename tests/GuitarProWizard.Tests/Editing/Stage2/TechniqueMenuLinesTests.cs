using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>Every line of the Technique menu does something when the menu runs it in the score: it changes the song, or says in a sentence why not (no line is silently dead).</summary>
[Collection(AlphaTabCollection.Name)]
public class TechniqueMenuLinesTests
{
    public static TheoryData<string> LineIds
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (string id in TechniqueMenu.Groups.SelectMany(group => group.ToolIds))
            {
                data.Add(id);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(LineIds))]
    public void EachTechniqueLine_RunsAsAMenuLine_AndChangesTheSongOrGivesASentence(string id)
    {
        var tool = EditorTools.Registry.ForId(id)!;
        bool isDrumLine = TechniqueMenu.Groups.Single(group => group.ToolIds.Contains(id)).IsForDrums;
        int track = isDrumLine ? DrumTrack : GuitarTrack;
        using var folder = new TempFolder("techniquelines");
        var screen = new EditorScreen(new EditorSong(WithStandardDrumList(Song()), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, track, track, 0, 0);
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

        Assert.True(EditorKeys.IsRunAsMenuLine(tool.Action), $"{id}: the menu bar would press a key that does nothing");
        var line = menu.EntryFor(tool.Action);
        Assert.NotNull(line);
        var result = line.Run!();

        bool changedTheSong = screen.History.UndoSteps > 0;
        bool saidWhy = !result.Success && result.Message.Length > 0;
        Assert.True(changedTheSong || saidWhy, $"{id}: nothing changed and no sentence was given ({result.Message})");
    }

    [Theory]
    [InlineData("roll-tapping", false)]
    [InlineData("flam", true)]
    [InlineData("rim-shot", true)]
    [InlineData("hi-hat-state", true)]
    public void TheFormerlyDeadLines_ChangeTheSelectionOfTheScore_AsOneUndoStep(string id, bool isDrumLine)
    {
        int track = isDrumLine ? DrumTrack : GuitarTrack;
        using var folder = new TempFolder("techniquelines");
        var screen = new EditorScreen(new EditorSong(WithStandardDrumList(Song()), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, track, track, 0, 0);
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

        var result = menu.EntryFor(EditorTools.Registry.ForId(id)!.Action)!.Run!();

        Assert.True(result.Success, result.Message);
        Assert.Equal(1, screen.History.UndoSteps);
    }
}
