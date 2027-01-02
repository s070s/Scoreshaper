using GuitarProWizard.Core.Music;
using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Library;

namespace GuitarProWizard.Core.Editing;

/// <summary>A bar that has a section marker, with the letter and name the marker is found by.</summary>
public sealed record SectionBar(int Bar, string Letter, string Name);

/// <summary>
/// Go to (VIE-007, Ctrl+G): the box takes a bar number or the name or letter of a section marker, in the one-line view and in the page view alike, and
/// moves the cursor to the start of that bar. The window then scrolls to the cursor (<see cref="EditorScreen.ShowCursor"/>). Ctrl+Alt+Left and
/// Ctrl+Alt+Right go to the previous and next section marker (<see cref="Step"/>).
/// </summary>
public static class EditorGoTo
{
    /// <summary>The box's label.</summary>
    public const string Prompt = "Bar number or section";

    /// <summary>The sentence when the song has no section markers.</summary>
    public const string NoSections = "The song has no section markers.";

    /// <summary>The bars that have a section marker (a letter or a name), in song order, with the words the marker is found by.</summary>
    public static IReadOnlyList<SectionBar> Sections(Score score) =>
    [
        .. score.MasterBars.Select(masterBar => (Bar: (int)masterBar.Index, Marker: SectionMarker.Of(masterBar))).Where(entry => entry.Marker.HasSection)
            .Select(entry => new SectionBar(entry.Bar, entry.Marker.Letter, entry.Marker.Name)),
    ];

    /// <summary>Moves the cursor as the text says (its selection ends); an unusable text or a number out of range is refused with a plain sentence and nothing moves.</summary>
    public static EditResult Run(EditorScreen screen, string text)
    {
        int barCount = screen.Score.MasterBars.Count;
        var sections = Sections(screen.Score);
        string sentence = barCount == 1 ? "This song has only one bar: write 1." : $"Write a bar number from 1 to {barCount}.";
        string wanted = text.Trim();
        if (!int.TryParse(wanted, NumberStyles.None, CultureInfo.InvariantCulture, out int number))
        {
            return FindSection(sections, wanted, screen.Cursor.Bar) is { } found
                ? GoToBar(screen, found)
                : EditResult.Refused(sections.Count == 0 ? sentence : $"{sentence[..^1]}, or the letter or name of a section.");
        }

        return number < 1 || number > barCount ? EditResult.Refused(sentence) : GoToBar(screen, number - 1);
    }

    /// <summary>The signs that may stand around a name ("[Chorus]", "Chorus:"): they do not count for the whole name.</summary>
    private static readonly char[] SignsAroundAName = ['[', ']', '(', ')', '{', '}', '"', '\'', '\u201C', '\u201D', ':', '.', '-', '\u2013', '\u2014', ' '];

    /// <summary>
    /// The marker whose letter is the text, else whose name is the text, else whose name has the text in it; capitals and the accents of a name do not matter. Of
    /// several the first after <paramref name="cursorBar"/>, so the same text again goes on; after the last one the first of the song. Null when none.
    /// </summary>
    private static int? FindSection(IReadOnlyList<SectionBar> sections, string text, int cursorBar)
    {
        if (text.Length == 0)
        {
            return null;
        }

        string bare = text.Trim(SignsAroundAName);
        return NextAfter(sections, cursorBar, entry => FitsInAnyLetters(entry.Letter, text, (letter, wanted) => string.Equals(letter, wanted, StringComparison.OrdinalIgnoreCase)))
            ?? NextAfter(sections, cursorBar, entry => bare.Length > 0 && FitsInAnyLetters(entry.Name.Trim(SignsAroundAName), bare, ShownText.IsSame))
            ?? NextAfter(sections, cursorBar, entry => FitsInAnyLetters(entry.Name, text, ShownText.Contains));
    }

    /// <summary>As typed, or with the letters of another keyboard that look like Latin ones: as typed first, because a small Greek letter has no Latin twin.</summary>
    private static bool FitsInAnyLetters(string name, string text, Func<string, string, bool> fits) =>
        fits(name, text) || fits(LookAlikeLetters.ToLatin(name), LookAlikeLetters.ToLatin(text));

    private static int? NextAfter(IReadOnlyList<SectionBar> sections, int cursorBar, Func<SectionBar, bool> fits)
    {
        var found = sections.Where(fits).ToList();
        return (found.FirstOrDefault(entry => entry.Bar > cursorBar) ?? found.FirstOrDefault())?.Bar;
    }

    /// <summary>The cursor goes to the previous (<paramref name="direction"/> -1) or next (1) section marker before or after its bar; with none, or none that way, a plain sentence and nothing moves.</summary>
    public static EditResult Step(EditorScreen screen, int direction)
    {
        var sections = Sections(screen.Score);
        if (sections.Count == 0)
        {
            return EditResult.Refused(NoSections);
        }

        int bar = screen.Cursor.Bar;
        var target = direction < 0 ? sections.LastOrDefault(entry => entry.Bar < bar) : sections.FirstOrDefault(entry => entry.Bar > bar);
        if (target is null)
        {
            return EditResult.Refused(direction < 0 ? "There is no section before this bar." : "There is no section after this bar.");
        }

        return GoToBar(screen, target.Bar);
    }

    private static EditResult GoToBar(EditorScreen screen, int bar)
    {
        screen.Selection.Clear();
        screen.Cursor.GoToBar(bar);
        return EditResult.Done([]);
    }
}
