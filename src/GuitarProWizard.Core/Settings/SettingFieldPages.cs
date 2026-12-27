namespace GuitarProWizard.Core.Settings;

/// <summary>
/// Which page of All settings shows the red line of a field. The numbers are those of the App's SettingsPages list; the pages are
/// Songs and files, Split, Repeats (with Match), Tracks, Pitch (with Practice speeds), Notation, Output, Library.
/// </summary>
public static class SettingFieldPages
{
    public const int None = -1;
    public const int SongsAndFiles = 0;
    public const int Split = 1;
    public const int Repeats = 2;
    public const int Tracks = 3;
    public const int Pitch = 4;
    public const int Notation = 5;
    public const int Output = 6;
    public const int Library = 7;

    public static int Of(string field)
    {
        // These rows stand on Songs and files, not on the page their group's name says.
        if (field is "Output.OutputFolder" or "Output.BackupMinutes" or "Editor.VelocityStep")
        {
            return SongsAndFiles;
        }

        return field.Split('.')[0] switch
        {
            "Input" => SongsAndFiles,
            "Split" => Split,
            "Match" or "Duplicates" => Repeats,
            "Tracks" => Tracks,
            "Pitch" or "Practice" => Pitch,
            "Sheets" => Notation,
            "Output" => Output,
            "Library" => Library,
            _ => None,
        };
    }
}
