using System.Globalization;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>The words of the piano roll's status line about the selection and the note under the mouse.</summary>
public static class RollStatusWords
{
    private const double TicksPerQuarter = 960;

    // The space between the parts of the status line.
    private const string Gap = "   ";

    /// <summary>The line while the mouse is elsewhere: the chord ("" for none), how many notes are selected (nothing for none) and the hint.</summary>
    public static string Idle(string chord, int selected, string hint, string outside = "")
    {
        string count = selected switch { 0 => "", 1 => "1 note selected", _ => $"{selected} notes selected" };
        // What is wrong with a chosen note comes first and takes the hint's place: the line is too short for both.
        string[] parts = [outside, chord, count, outside.Length > 0 ? "" : hint];
        return string.Join(Gap, parts.Where(part => part.Length > 0));
    }

    /// <summary>A note the instrument of the track cannot play, which the roll paints red.</summary>
    public static bool IsOutside(RollNote note, PitchRange? range) => !note.IsDead && range is not null && !range.Contains(note.Pitch - note.HarmonicLift);

    /// <summary>Why a note under the mouse is red; "" when it is not.</summary>
    public static string OutsideOf(RollNote note, PitchRange? range) =>
        IsOutside(note, range) ? TrackRanges.OutsideSentence(range!, note.Pitch - note.HarmonicLift) : "";

    /// <summary>The same for the chosen notes: the one note by name, several by their number; "" when all are inside.</summary>
    public static string OutsideAmong(RollModel model, IReadOnlySet<SelectedItem> chosen, PitchRange? range)
    {
        if (chosen.Count == 0 || range is null)
        {
            return "";
        }

        var outside = Enumerable.Range(0, model.Time.BarCount).SelectMany(model.NotesInBar).Where(note => !note.IsRepeated && chosen.Contains(note.Item) && IsOutside(note, range)).ToList();
        return outside.Count switch
        {
            0 => "",
            1 => OutsideOf(outside[0], range),
            _ => $"{outside.Count} of the chosen notes are outside the range of this track ({range.Words})",
        };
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
