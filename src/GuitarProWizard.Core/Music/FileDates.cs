using System.Globalization;

namespace GuitarProWizard.Core.Music;

/// <summary>Dates written into files and file names.</summary>
public static class FileDates
{
    /// <summary>The time in the ordinary calendar, whatever calendar the language of Windows counts in (Thai, Arabic and Persian count other years).</summary>
    public static string Text(DateTime time, string format) => time.ToString(format, CultureInfo.InvariantCulture);
}
