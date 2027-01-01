namespace GuitarProWizard.Core.Editing;

/// <summary>Which lines of the Editor's menus can be on or off, and what a screen reader says about them.</summary>
public static class MenuTicks
{
    /// <summary>False for a line that opens a window or a list or does something once: such a line has no tick.</summary>
    public static bool IsOnOff(MenuSetting setting) => setting is not (MenuSetting.None or MenuSetting.PartsWindow or MenuSetting.ExportWindow
        or MenuSetting.TextTabExport or MenuSetting.TextTabCopy or MenuSetting.MusicXmlExport or MenuSetting.AudioExport or MenuSetting.SaveTemplate
        or MenuSetting.PartChoice or MenuSetting.WriteLastTake or MenuSetting.BackingAudio);

    public static string StatusOf(bool isOn) => isOn ? "On" : "Off";
}
