using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Settings;

/// <summary>A template renamed to the name of another one is told so in the words of templates, before the song rename would speak of a song.</summary>
public static class TemplateRenameRules
{
    /// <summary>
    /// <paramref name="takenSentence"/> (name, path) when another file has the new name, else "". The path is the one the rename would use, which drops
    /// a typed ending; a change of upper and lower case stays allowed.
    /// </summary>
    public static string TakenProblem(string templatePath, string newName, Func<string, string, string> takenSentence)
    {
        string target = SongFiles.NewPathFor(templatePath, newName);
        bool isTaken = !SongFiles.SamePath(templatePath, target) && File.Exists(target);
        return isTaken ? takenSentence(Path.GetFileNameWithoutExtension(target), target) : "";
    }
}
