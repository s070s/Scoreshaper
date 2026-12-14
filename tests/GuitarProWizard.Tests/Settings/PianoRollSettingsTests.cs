using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.SettingsChecks;

public sealed class PianoRollSettingsTests
{
    [Fact]
    public void NewSettings_ShowTheScoreWithTheRollAtItsFirstSizes()
    {
        var editor = new WizardSettings().Editor;

        Assert.Equal(MusicViewKind.Score, editor.MusicView);
        Assert.Equal(0.5, editor.RollSplitShare);
        Assert.Equal(60, editor.RollBeatWidth);
        Assert.Equal(14, editor.RollRowHeight);
        Assert.Equal(RollTool.Pencil, editor.RollTool);
        Assert.Equal("1/16", editor.RollGridStep);
        Assert.True(editor.RollSnaps);
        AssertLaneScaleAndStampDefaults(editor);
    }

    private static void AssertLaneScaleAndStampDefaults(EditorSettings editor)
    {
        Assert.False(editor.RollHideEmptyDrumRows);
        Assert.True(editor.RollLaneShown);
        Assert.Equal(120, editor.RollLaneHeight);
        Assert.Equal(RollScaleMode.Off, editor.RollScaleMode);
        Assert.Equal(0, editor.RollScaleRoot);
        Assert.Equal("Major", editor.RollScaleName);
        Assert.False(editor.RollScaleLock);
        Assert.Equal("Major", editor.RollStampChord);
        Assert.Equal(0, editor.RollStampInversion);
        Assert.Equal(ChordVoicing.GuitarShape, editor.RollStampVoicing);
        Assert.False(editor.RollTipShown);
    }

    [Fact]
    public void HideEmptyStaves_IsTheEditorsOwnSetting_OffAtFirst_AndSavedAndReadBack()
    {
        using var temp = new TempFolder("hidestaves");
        var settings = new WizardSettings();
        Assert.False(settings.Editor.HideEmptyStaves);
        settings.Editor.HideEmptyStaves = true;
        settings.Sheets.HideEmptyStaves = false;

        new SettingsStore(temp.Path).SaveLast(settings);
        var read = new SettingsStore(temp.Path).LoadLast();

        Assert.True(read.Editor.HideEmptyStaves);
        Assert.False(read.Sheets.HideEmptyStaves);
    }

    [Fact]
    public void SettingsFile_WithoutTheRollSettings_LoadsTheDefaults()
    {
        using var temp = new TempFolder("rollsettings");
        File.WriteAllText(Path.Combine(temp.Path, "settings.json"), "{ \"Editor\": { \"ZoomPercent\": 120 } }");

        var editor = new SettingsStore(temp.Path).LoadLast().Editor;

        Assert.Equal(120, editor.ZoomPercent);
        Assert.Equal(MusicViewKind.Score, editor.MusicView);
        Assert.Equal(0.5, editor.RollSplitShare);
        Assert.Equal(60, editor.RollBeatWidth);
        Assert.Equal(14, editor.RollRowHeight);
        Assert.Equal(RollTool.Pencil, editor.RollTool);
        Assert.Equal("1/16", editor.RollGridStep);
        Assert.True(editor.RollSnaps);
        AssertLaneScaleAndStampDefaults(editor);
    }

    [Fact]
    public void RollSettings_AreSavedAndReadBack()
    {
        using var temp = new TempFolder("rollsettings");
        var settings = new WizardSettings();
        settings.Editor.MusicView = MusicViewKind.Split;
        settings.Editor.RollSplitShare = 0.35;
        settings.Editor.RollBeatWidth = 90;
        settings.Editor.RollRowHeight = 20;
        settings.Editor.RollTool = RollTool.Erase;
        settings.Editor.RollGridStep = "1/8 triplet";
        settings.Editor.RollSnaps = false;
        settings.Editor.RollHideEmptyDrumRows = true;
        settings.Editor.RollLaneShown = false;
        settings.Editor.RollLaneHeight = 180;
        settings.Editor.RollScaleMode = RollScaleMode.Chosen;
        settings.Editor.RollScaleRoot = 9;
        settings.Editor.RollScaleName = "Natural Minor";
        settings.Editor.RollScaleLock = true;
        settings.Editor.RollStampChord = "Minor 7";
        settings.Editor.RollStampInversion = 2;
        settings.Editor.RollStampVoicing = ChordVoicing.Drop2;
        settings.Editor.RollTipShown = true;

        new SettingsStore(temp.Path).SaveLast(settings);
        var editor = new SettingsStore(temp.Path).LoadLast().Editor;

        Assert.Equal(MusicViewKind.Split, editor.MusicView);
        Assert.Equal(0.35, editor.RollSplitShare);
        Assert.Equal(90, editor.RollBeatWidth);
        Assert.Equal(20, editor.RollRowHeight);
        Assert.Equal(RollTool.Erase, editor.RollTool);
        Assert.Equal("1/8 triplet", editor.RollGridStep);
        Assert.False(editor.RollSnaps);
        Assert.True(editor.RollHideEmptyDrumRows);
        Assert.False(editor.RollLaneShown);
        Assert.Equal(180, editor.RollLaneHeight);
        Assert.Equal(RollScaleMode.Chosen, editor.RollScaleMode);
        Assert.Equal(9, editor.RollScaleRoot);
        Assert.Equal("Natural Minor", editor.RollScaleName);
        Assert.True(editor.RollScaleLock);
        Assert.Equal("Minor 7", editor.RollStampChord);
        Assert.Equal(2, editor.RollStampInversion);
        Assert.Equal(ChordVoicing.Drop2, editor.RollStampVoicing);
        Assert.True(editor.RollTipShown);
    }
}
