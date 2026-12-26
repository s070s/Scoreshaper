using System.Text.RegularExpressions;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// alphaTab's writer counts an open string of a chord box from the start of the box like a fretted one, which gives a negative number in a box high on the
/// neck. The file means 0 by an open string.
/// </summary>
internal static partial class GpifOpenStrings
{
    [GeneratedRegex("(?<start><Fret string=\"[0-9]+\" fret=\")-[0-9]+\"")]
    private static partial Regex NegativeFret();

    public static string Write(string scoreText) => NegativeFret().Replace(scoreText, "${start}0\"");
}
