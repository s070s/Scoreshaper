using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The File menu's Export as MusicXML… line: after the two text tab lines, no key, a window follows, off in the Demo and without a song.</summary>
public sealed class MusicXmlMenuTests
{
    private static readonly EditorMenuState Ready = new(true, true, true, true, true, true, true, true, true);

    private static MenuBarItem Line() =>
        EditorMenuBar.Menus.Single(menu => menu.Title == "File").Lines.Single(item => item.Setting == MenuSetting.MusicXmlExport);

    [Fact]
    public void FileMenu_HasTheLine_AfterCopyAsTextTab_WithItsWords_AndNoKey()
    {
        var labels = EditorMenuBar.Menus.Single(menu => menu.Title == "File").Lines.Select(item => item.Label).ToList();

        Assert.Equal(EditorMenuBar.ExportMusicXmlLine, labels[labels.IndexOf(EditorMenuBar.CopyTextTabLine) + 1]);
        Assert.Equal("Export as MusicXML…", EditorMenuBar.ExportMusicXmlLine);
        Assert.Equal("", Line().KeyText);
        Assert.EndsWith(EditorMenuBar.DialogMark, Line().Label);
    }

    [Fact]
    public void Line_IsOnForAnySong_EvenAnyTrack_OffInTheDemo_AndWithoutASong()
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
