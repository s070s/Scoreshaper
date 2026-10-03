using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>Problem messages by setting name, e.g. Errors[Split.BarsPerPart] in the window.</summary>
public sealed class FieldErrors
{
    public static readonly FieldErrors None = new([]);

    private readonly Dictionary<string, string> messages = [];

    public FieldErrors(IEnumerable<SettingsProblem> problems)
    {
        foreach (SettingsProblem problem in problems)
        {
            AddMessage(problem.Field, problem.Message);
        }
    }

    /// <summary>Returns "" when the setting has no problem, so the window shows nothing.</summary>
    public string this[string field] => messages.TryGetValue(field, out string? message) ? message : "";

    private void AddMessage(string field, string message)
    {
        if (messages.TryGetValue(field, out string? earlierMessage))
        {
            messages[field] = earlierMessage + Environment.NewLine + message;
            return;
        }

        messages[field] = message;
    }
}
