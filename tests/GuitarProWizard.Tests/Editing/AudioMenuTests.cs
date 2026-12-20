using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The File menu's Export as audio… line: after Export as MusicXML…, no key, a window follows, off in the Demo and without a song.</summary>
public sealed class AudioMenuTests
{
    private static readonly EditorMenuState Ready = new(true, true, true, true, true, true, true, true, true);

    private static MenuBarItem Line() =>
        EditorMenuBar.Menus.Single(menu => menu.Title == "File").Lines.Single(item => item.Setting == MenuSetting.AudioExport);

    [Fact]
    public void FileMenu_HasTheLine_AfterExportAsMusicXml_WithItsWords_AndNoKey_AndStaysUnderTwentyLines()
    {
        var file = EditorMenuBar.Menus.Single(menu => menu.Title == "File").Lines;
        var labels = file.Select(item => item.Label).ToList();

        Assert.Equal(EditorMenuBar.ExportAudioLine, labels[labels.IndexOf(EditorMenuBar.ExportMusicXmlLine) + 1]);
        Assert.Equal("Export as audio…", EditorMenuBar.ExportAudioLine);
        Assert.Equal("", Line().KeyText);
        Assert.EndsWith(EditorMenuBar.DialogMark, Line().Label);
        Assert.InRange(EditorMenuBar.ExportAudioLine.Split(' ').Length, 1, 5);
        Assert.InRange(file.Count(), 1, 20);
    }

    [Fact]
    public void Line_IsOnForAnySong_OffInTheDemo_AndWithoutASong_EachWithItsReason()
    {
        var line = Line();

        Assert.True(EditorMenuBar.IsEnabled(line, Ready));
        Assert.True(EditorMenuBar.IsEnabled(line, Ready with { IsStringedTrack = false }));
        Assert.False(EditorMenuBar.IsEnabled(line, Ready with { CanSave = false }));
        Assert.Equal(EditorMenuBar.DemoDoesNotSaveReason, EditorMenuBar.OffReason(line, Ready with { CanSave = false }));
        Assert.False(EditorMenuBar.IsEnabled(line, Ready with { HasSong = false }));
        Assert.Equal(EditorMenuBar.NeedsSongReason, EditorMenuBar.OffReason(line, Ready with { HasSong = false }));
    }
}
