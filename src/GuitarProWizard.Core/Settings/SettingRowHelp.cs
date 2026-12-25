namespace GuitarProWizard.Core.Settings;

/// <summary>What a screen reader is told about the control of a settings row, besides its name.</summary>
public static class SettingRowHelp
{
    /// <summary>The wrong value first, else why the row is greyed, else what the setting does.</summary>
    public static string Of(string? error, string? reason, string? description)
    {
        if (!string.IsNullOrEmpty(error))
        {
            return error;
        }

        return string.IsNullOrEmpty(reason) ? description ?? "" : reason;
    }
}
