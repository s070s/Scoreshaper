using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Batch;

/// <summary>
/// The sentences of a run name buttons and menus of the window. The command line has none of them, so here each such advice stands beside the
/// words the command line prints instead.
/// </summary>
public static class CommandLineNotices
{
    /// <summary>The advice as the window says it and as the command line says it.</summary>
    public sealed record Advice(string App, string CommandLine);

    public static readonly Advice ReplaceAdvice = new(
        "To make them again, choose \"Overwrite\" under If file exists (the gear, All settings, Output page), " +
        "or use the three-dot button next to Process, then Delete results…, to move the old results to the Recycle Bin first.",
        "To make them again, use a settings file (--settings) with \"If file exists\" set to Overwrite, or choose another output folder.");

    public static readonly Advice OldFilesAdvice = new(
        "To have only new ones, use the three-dot button next to Process, then Delete results…, and run again.",
        "To have only new ones, delete the old files or choose another output folder, then run again.");

    public static readonly Advice RunAgainAdvice = new("then press Process again.", "then run it again.");

    public static readonly Advice RenamedAdvice = new("and press Process.", "and run it again.");

    public static readonly Advice MissingSheetAdvice = new(
        "Select a part marked \"Done, sheet missing\": the details under the table say why.",
        "The Warnings column of report.csv says why.");

    private static readonly Advice[] All = [ReplaceAdvice, OldFilesAdvice, RunAgainAdvice, RenamedAdvice, MissingSheetAdvice];

    /// <summary>The notices of a run as the command line prints them. The unclear keys have lines of their own, with the option to type.</summary>
    public static List<string> Of(BatchResult result) =>
        result.Notices.Where(notice => result.ActionOf(notice) != NoticeAction.ChooseKeys).Select(ForCommandLine).ToList();

    /// <summary>The sentence with the command line's advice in place of the window's.</summary>
    public static string ForCommandLine(string sentence) =>
        All.Aggregate(sentence, (text, advice) => text.Replace(advice.App, advice.CommandLine, StringComparison.Ordinal));

    /// <summary>Signs that PowerShell reads as something else than themselves inside double quotes.</summary>
    private static readonly char[] SignsReadInDoubleQuotes = ['$', '`', '\u201C', '\u201D', '\u201E'];

    /// <summary>The signs PowerShell takes as a single quote; inside single quotes each is written twice.</summary>
    private const string SingleQuoteSigns = "'\u2018\u2019\u201A\u201B";

    /// <summary>
    /// The --key option to copy for a song. A song's name comes from outside and can hold a command, so such a name stands in single quotes,
    /// which cmd.exe does not know.
    /// </summary>
    public static string KeyOption(string relativePath)
    {
        string value = $"{relativePath}=<key>";
        if (relativePath.IndexOfAny(SignsReadInDoubleQuotes) < 0)
        {
            return $"--key \"{value}\"";
        }

        string doubled = string.Concat(value.Select(sign => SingleQuoteSigns.Contains(sign) ? $"{sign}{sign}" : $"{sign}"));
        return $"--key '{doubled}' (for PowerShell)";
    }

    /// <summary>What is said about a preset asked for by an old name.</summary>
    public static string OldPresetLine(string askedName, string currentName) => BuiltInPresets.KeepsOldSettings(askedName)
        ? $"Preset \"{askedName}\" is an old name. It still works as before; no preset of today makes the same files."
        : $"Preset \"{askedName}\" is now called \"{currentName}\".";
}
