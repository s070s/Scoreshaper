using System.Globalization;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>The words of the piano roll's status line about the selection and the note under the mouse.</summary>
public static class RollStatusWords
{
    private const double TicksPerQuarter = 960;

    // The space between the parts of the status line.
    private const string Gap = "   ";

    /// <summary>The line while the mouse is elsewhere: the chord ("" for none), how many notes are selected (nothing for none) and the hint.</summary>
    public static string Idle(string chord, int selected, string hint)
    {
        string count = selected switch { 0 => "", 1 => "1 note selected", _ => $"{selected} notes selected" };
        string[] parts = [chord, count, hint];
        return string.Join(Gap, parts.Where(part => part.Length > 0));
    }

    /// <summary>"string 2, fret 5, 1/4 long, velocity 95"; string and fret only on a track with strings (<paramref name="strings"/> null: without).</summary>
    public static string NoteFacts(RollNote note, RollStringView? strings)
    {
        var facts = new List<string>();
        if (strings is not null && note.StringNumber is { } number && note.Fret is { } fret)
        {
            facts.Add($"string {strings.DisplayNumber(number)}, fret {fret}");
        }

        facts.Add($"{LengthText(note.WrittenTicks)} long");
        facts.Add($"velocity {note.Velocity}");
        return string.Join(", ", facts);
    }

    /// <summary>The length as the grid list names it, else in quarter notes (a tie chain can be any length).</summary>
    private static string LengthText(int ticks) =>
        RollGrid.Steps.FirstOrDefault(step => step.Ticks == ticks) is { } step
            ? step.Name
            : $"{(ticks / TicksPerQuarter).ToString("0.##", CultureInfo.InvariantCulture)} quarter notes";
}
