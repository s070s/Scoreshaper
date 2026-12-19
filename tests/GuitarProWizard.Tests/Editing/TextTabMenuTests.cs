using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The File menu's Export as text tab… and Copy as text tab lines: after Export…, no key, off in the Demo and on a track without strings.</summary>
public sealed class TextTabMenuTests
{
    private static readonly EditorMenuState Ready = new(true, true, true, true, true, true, true, true, true);

    private static MenuBarItem Line(MenuSetting setting) =>
        EditorMenuBar.Menus.Single(menu => menu.Title == "File").Lines.Single(item => item.Setting == setting);

    [Fact]
    public void FileMenu_HasBothLines_RightAfterExport_WithTheirWords_AndNoKey()
    {
        var labels = EditorMenuBar.Menus.Single(menu => menu.Title == "File").Lines.Select(item => item.Label).ToList();
        int export = labels.IndexOf(EditorMenuBar.ExportLine);

        Assert.Equal("Export as text tab…", labels[export + 1]);
        Assert.Equal("Copy as text tab", labels[export + 2]);
        Assert.Equal("", Line(MenuSetting.TextTabExport).KeyText);
        Assert.Equal("", Line(MenuSetting.TextTabCopy).KeyText);
        Assert.EndsWith(EditorMenuBar.DialogMark, Line(MenuSetting.TextTabExport).Label);
    }

    [Theory]
    [InlineData(MenuSetting.TextTabExport)]
    [InlineData(MenuSetting.TextTabCopy)]
    public void Lines_AreOnForAStringTrack_OffInTheDemo_OnATrackWithoutStrings_AndWithoutASong(MenuSetting setting)
    {
        var line = Line(setting);

        Assert.True(EditorMenuBar.IsEnabled(line, Ready));
        Assert.False(EditorMenuBar.IsEnabled(line, Ready with { CanSave = false }));
        Assert.Equal(EditorMenuBar.DemoDoesNotSaveReason, EditorMenuBar.OffReason(line, Ready with { CanSave = false }));
        Assert.False(EditorMenuBar.IsEnabled(line, Ready with { IsStringedTrack = false }));
        Assert.Equal(EditorMenuBar.NoStringsReason, EditorMenuBar.OffReason(line, Ready with { IsStringedTrack = false }));
        Assert.False(EditorMenuBar.IsEnabled(line, Ready with { HasSong = false }));
        Assert.Equal(EditorMenuBar.NeedsSongReason, EditorMenuBar.OffReason(line, Ready with { HasSong = false }));
    }
}
