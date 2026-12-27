using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// A drum roll and tremolo picking are marks of the beat, so the notes of the beat that were not chosen repeat too. This finds them and words the
/// sentence that says so.
/// </summary>
internal static class UnchosenNotes
{
    private const int MostPlaces = 3;

    /// <summary>The struck notes of the beat that are not among the chosen ones (a tied note is not struck again).</summary>
    public static List<Note> Of(Beat beat, IReadOnlyList<Note> chosen) => [.. beat.Notes.Where(note => !note.IsTieDestination && !chosen.Contains(note))];

    /// <summary>"The roll is for the whole beat: the kick in bar 5 rolls too.", at most three places named; "" when there is no such hit.</summary>
    public static string RollSentence(IReadOnlyList<Note> others)
    {
        if (others.Count == 0)
        {
            return "";
        }

        var places = others.OrderBy(BarNumberOf).GroupBy(PlaceOf).ToList();
        var named = places.Take(MostPlaces).Select(place => place.Key).ToList();
        int unnamed = places.Skip(MostPlaces).Sum(place => place.Count());
        if (unnamed > 0)
        {
            named.Add(unnamed == 1 ? "1 more hit" : $"{unnamed} more hits");
        }

        string verb = named.Count == 1 ? "rolls" : "roll";
        return $"The roll is for the whole beat: {Listed(named)} {verb} too.";
    }

    /// <summary>"The tremolo is for the whole chord: 2 more notes in bar 5 repeat too."; "" when there is no such note.</summary>
    public static string TremoloSentence(IReadOnlyList<Note> others)
    {
        if (others.Count == 0)
        {
            return "";
        }

        var bars = others.Select(BarNumberOf).Distinct().Order().Select(bar => bar.ToString(CultureInfo.InvariantCulture)).ToList();
        string where = bars.Count switch
        {
            1 => $"bar {bars[0]}",
            <= MostPlaces => $"bars {Listed(bars)}",
            _ => $"{bars.Count} bars",
        };
        string notes = others.Count == 1 ? "1 more note" : $"{others.Count} more notes";
        string verb = others.Count == 1 ? "repeats" : "repeat";
        return $"The tremolo is for the whole chord: {notes} in {where} {verb} too.";
    }

    /// <summary>The result of an edit that worked, with the sentence after what it said already.</summary>
    public static EditResult WithSentence(EditResult result, string sentence) =>
        !result.Success || sentence.Length == 0
            ? result
            : result with { Message = string.Join(" ", new[] { result.Message, sentence }.Where(part => part.Length > 0)) };

    private static int BarNumberOf(Note note) => (int)note.Beat.Voice.Bar.Index + 1;

    private static string PlaceOf(Note note) =>
        $"the {RollDrumRows.NameOf(EditorCursor.SoundOf(note)).ToLowerInvariant()} in bar {BarNumberOf(note)}";

    private static string Listed(List<string> parts) =>
        parts.Count == 1 ? parts[0] : $"{string.Join(", ", parts.Take(parts.Count - 1))} and {parts[^1]}";
}
