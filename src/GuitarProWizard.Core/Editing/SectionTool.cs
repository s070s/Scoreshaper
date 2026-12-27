using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The marker of one bar (Guitar Pro's section marker on the master bar, so it belongs to every track): a letter (the rehearsal mark, up to
/// <see cref="MostLetterCharacters"/> characters) and a name, and the signs Segno, Coda, Fine and Double Coda (one of each kind per bar).
/// </summary>
public sealed record SectionMarker(string Letter, string Name, bool Segno = false, bool Coda = false, bool Fine = false, bool DoubleCoda = false)
{
    public const int MostLetterCharacters = 4;
    public const int MostNameCharacters = 100;

    /// <summary>The signs a bar can carry, with the words the song's messages use for them.</summary>
    internal static readonly (Direction Direction, string Words)[] Signs =
    [
        (Direction.TargetSegno, "Segno"), (Direction.TargetCoda, "Coda"), (Direction.TargetFine, "Fine"), (Direction.TargetDoubleCoda, "Double Coda"),
    ];

    public static SectionMarker None { get; } = new("", "");

    /// <summary>Letter and name together ("A Verse"), or the one of them there is: what the sheet, the strips and the parts call the section.</summary>
    public string Title => $"{Letter} {Name}".Trim();

    /// <summary>The <see cref="Title"/> of the section; "" when there is none.</summary>
    public static string TitleOf(Section? section) => new SectionMarker((section?.Marker ?? "").Trim(), (section?.Text ?? "").Trim()).Title;

    public bool HasSection => Letter.Length > 0 || Name.Length > 0;

    public bool IsEmpty => !HasSection && !Segno && !Coda && !Fine && !DoubleCoda;

    /// <summary>How the undo steps call it: the name, else the letter, else the signs ("Add section Verse").</summary>
    public string Label => Name.Length > 0 ? Name : Letter.Length > 0 ? Letter : string.Join(" ", SignWords);

    /// <summary>The words of the signs the bar carries, in the order Segno, Coda, Fine, Double Coda.</summary>
    public IEnumerable<string> SignWords => Signs.Where(sign => Has(sign.Direction)).Select(sign => sign.Words);

    /// <summary>What the bar holds now (a letter or name alphaTab leaves unset reads as empty).</summary>
    public static SectionMarker Of(MasterBar masterBar) => new(
        (masterBar.Section?.Marker ?? "").Trim(), (masterBar.Section?.Text ?? "").Trim(),
        Holds(masterBar, Direction.TargetSegno), Holds(masterBar, Direction.TargetCoda), Holds(masterBar, Direction.TargetFine), Holds(masterBar, Direction.TargetDoubleCoda));

    /// <summary>Puts the marker on the bar, replacing what it held (an empty marker clears it); the jump instructions of the bar stay.</summary>
    internal void WriteTo(MasterBar masterBar)
    {
        masterBar.Section = HasSection ? new Section { Marker = Letter, Text = Name } : null;
        foreach (var (direction, _) in Signs)
        {
            if (Has(direction))
            {
                masterBar.AddDirection(direction);
            }
            else
            {
                masterBar.Directions?.Delete(direction);
            }
        }
    }

    /// <summary>Undo: the marker and the very section the bar had, also one with nothing in it or with blanks around its name, so the song is the same as before.</summary>
    internal void PutBack(MasterBar masterBar, Section? section)
    {
        WriteTo(masterBar);
        masterBar.Section = section;
    }

    /// <summary>"" when the letter and the name may be a marker's (empty is good), else the plain sentence that says why not.</summary>
    public static string Problem(string letter, string name) => LetterProblem(letter).Length > 0 ? LetterProblem(letter) : NameProblem(name);

    public static string LetterProblem(string letter)
    {
        if (letter.Any(char.IsControl))
        {
            return "The letter is one line: it cannot have line breaks, tabs or other control characters.";
        }

        return letter.Length > MostLetterCharacters ? $"The letter can have at most {MostLetterCharacters} characters; this one has {letter.Length}." : "";
    }

    public static string NameProblem(string name)
    {
        if (name.Any(char.IsControl))
        {
            return "The name is one line: it cannot have line breaks, tabs or other control characters.";
        }

        return name.Length > MostNameCharacters ? $"The name can have at most {MostNameCharacters} characters; this one has {name.Length}." : "";
    }

    private bool Has(Direction direction) => direction switch
    {
        Direction.TargetSegno => Segno,
        Direction.TargetCoda => Coda,
        Direction.TargetFine => Fine,
        _ => DoubleCoda,
    };

    private static bool Holds(MasterBar masterBar, Direction direction) => masterBar.Directions?.Has(direction) == true;
}

/// <summary>The letters of the markers: A to Z, then AA, AB and on (the next one nobody uses yet).</summary>
public static class SectionLetters
{
    private const int LettersInAlphabet = 26;

    /// <summary>The letter at this place of the row (1 is A, 26 is Z, 27 is AA).</summary>
    public static string At(int place)
    {
        var letters = new System.Text.StringBuilder();
        for (int rest = place; rest > 0; rest = (rest - 1) / LettersInAlphabet)
        {
            letters.Insert(0, (char)('A' + ((rest - 1) % LettersInAlphabet)));
        }

        return letters.ToString();
    }

    /// <summary>The first letter of the row that no bar of the song uses.</summary>
    public static string NextFree(Score score)
    {
        // A name that is a letter takes it too ("A: Intro").
        var used = score.MasterBars.SelectMany(masterBar => new[] { (masterBar.Section?.Marker ?? "").Trim(), Analysis.SectionLetterNames.LetterIn(masterBar.Section?.Text) })
            .Where(letter => letter.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int place = 1;
        while (used.Contains(At(place)))
        {
            place++;
        }

        return At(place);
    }

    /// <summary>One part of the save warning for each letter that two or more bars use ("section letter A is on bars 1, 5"); none when every letter is used once.</summary>
    public static List<string> DuplicateParts(Score score) =>
    [
        .. score.MasterBars
            .Where(masterBar => !string.IsNullOrWhiteSpace(masterBar.Section?.Marker))
            .GroupBy(masterBar => masterBar.Section!.Marker.Trim(), StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1)
            .Select(group => $"section letter {group.Key} is on bars {string.Join(", ", group.Select(masterBar => masterBar.Index + 1))}"),
    ];
}

/// <summary>
/// Sets, moves or deletes the marker of a bar as one undo step named "Add section Verse", "Change section Verse", "Move section Verse" or "Delete section Verse".
/// <paramref name="marker"/> null (or an empty one) deletes the marker of the bar. With <paramref name="movedFrom"/> the marker of that bar goes to the bar
/// (which must have none). Letters may repeat: a duplicate only warns on a save.
/// </summary>
public sealed class SetSectionCommand(int bar, SectionMarker? marker, int? movedFrom = null) : IEditCommand
{
    private readonly SectionMarker wanted = marker ?? SectionMarker.None;
    private SectionMarker barBefore = SectionMarker.None;
    private SectionMarker fromBefore = SectionMarker.None;
    private Section? barSection;
    private Section? fromSection;
    private string name = "Section";

    public string Description => name;

    public EditResult Apply(Score score)
    {
        string problem = Check(score);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var target = score.MasterBars[bar];
        (barBefore, barSection) = (SectionMarker.Of(target), target.Section);
        if (movedFrom is { } from)
        {
            var source = score.MasterBars[from];
            (fromBefore, fromSection) = (SectionMarker.Of(source), source.Section);
            SectionMarker.None.WriteTo(source);
            name = $"Move section {wanted.Label}";
        }
        else
        {
            name = wanted.IsEmpty ? $"Delete section {barBefore.Label}" : barBefore.IsEmpty ? $"Add section {wanted.Label}" : $"Change section {wanted.Label}";
        }

        wanted.WriteTo(target);
        return EditResult.Done(movedFrom is { } other ? [Math.Min(bar, other), Math.Max(bar, other)] : [bar]);
    }

    public void Undo(Score score)
    {
        barBefore.PutBack(score.MasterBars[bar], barSection);
        if (movedFrom is { } from)
        {
            fromBefore.PutBack(score.MasterBars[from], fromSection);
        }
    }

    private string Check(Score score)
    {
        var bars = score.MasterBars;
        if (bar < 0 || bar >= bars.Count || (movedFrom is { } from && (from < 0 || from >= bars.Count)))
        {
            return BarLayout.NoSuchBar(score);
        }

        // A moved marker brings the texts of the bar it comes from.
        var comesFrom = SectionMarker.Of(bars[movedFrom ?? bar]);
        string letterProblem = BeatText.ProblemOfChange(comesFrom.Letter, wanted.Letter, SectionMarker.LetterProblem);
        string text = letterProblem.Length > 0 ? letterProblem : BeatText.ProblemOfChange(comesFrom.Name, wanted.Name, SectionMarker.NameProblem);
        if (text.Length > 0)
        {
            return text;
        }

        var now = SectionMarker.Of(bars[bar]);
        if (movedFrom is not null)
        {
            return now.IsEmpty ? "" : $"Bar {bar + 1} has a marker already: delete it first, or move this one to another bar.";
        }

        if (wanted.IsEmpty)
        {
            return now.IsEmpty ? $"Bar {bar + 1} has no marker to delete." : "";
        }

        return now == wanted ? $"Bar {bar + 1} has this marker already." : "";
    }
}

/// <summary>
/// The settings and the run of the Section window (Bar menu): the marker of the cursor's bar. It opens with that bar's marker (or the next free letter on
/// a bar with none); a different bar number moves the marker there, and Delete marker (or an empty marker) removes it.
/// </summary>
public static class SectionTool
{
    internal const string BarKey = "bar";
    internal const string LetterKey = "letter";
    internal const string NameKey = "name";
    internal const string SegnoKey = "segno";
    internal const string CodaKey = "coda";
    internal const string FineKey = "fine";
    internal const string DoubleCodaKey = "double-coda";
    internal const string DeleteKey = "delete";

    private const int MostBars = 99999;

    private static bool KeepsTheMarker(ToolValues values) => !values.Flag(DeleteKey);

    /// <summary>The settings of the window.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Number(BarKey, "Bar", 1, 1, MostBars).Explained("The bar the marker is on. Another number moves the marker to that bar."),
        ToolField.Text(LetterKey, "Letter", "", SectionMarker.LetterProblem).MayKeepSongText().UnusedWhenTicked(DeleteKey).Explained("The rehearsal mark, up to 4 characters. A letter may be used twice: a save only warns.").ShownOnlyWhen(KeepsTheMarker),
        ToolField.Text(NameKey, "Name", "", SectionMarker.NameProblem).MayKeepSongText().UnusedWhenTicked(DeleteKey).Explained("The name of the section, such as Verse; Splitting by sections reads it.").ShownOnlyWhen(KeepsTheMarker),
        ToolField.Toggle(SegnoKey, "Segno", false).ShownOnlyWhen(KeepsTheMarker),
        ToolField.Toggle(CodaKey, "Coda", false).ShownOnlyWhen(KeepsTheMarker),
        ToolField.Toggle(FineKey, "Fine", false).ShownOnlyWhen(KeepsTheMarker),
        ToolField.Toggle(DoubleCodaKey, "Double Coda", false).ShownOnlyWhen(KeepsTheMarker),
        ToolField.Toggle(DeleteKey, "Delete marker", false).Explained("Take the marker off the bar."),
    ];

    /// <summary>The window never remembers what was typed: it always opens with the song's own marker.</summary>
    public static IReadOnlyList<string> ForgottenKeys { get; } = [.. Fields.Select(field => field.Key)];

    /// <summary>The window opens with the marker of the cursor's bar; a bar with none gets the next free letter (unless it holds a sign).</summary>
    public static IReadOnlyList<(string Key, string Text)> StartWith(EditorScreen screen)
    {
        int bar = screen.Cursor.BarInSong;
        var now = SectionMarker.Of(screen.Score.MasterBars[bar]);
        string letter = now.IsEmpty ? SectionLetters.NextFree(screen.Score) : now.Letter;
        return
        [
            (BarKey, (bar + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)), (LetterKey, letter), (NameKey, now.Name),
            (SegnoKey, ToolField.ToggleText(now.Segno)), (CodaKey, ToolField.ToggleText(now.Coda)), (FineKey, ToolField.ToggleText(now.Fine)),
            (DoubleCodaKey, ToolField.ToggleText(now.DoubleCoda)), (DeleteKey, ToolField.ToggleText(false)),
        ];
    }

    public static EditResult Run(EditorScreen screen, ToolValues values)
    {
        int bar = values.Int(BarKey) - 1;
        int cursorBar = screen.Cursor.BarInSong;
        var marker = new SectionMarker(values.Text(LetterKey).Trim(), values.Text(NameKey).Trim(), values.Flag(SegnoKey), values.Flag(CodaKey), values.Flag(FineKey), values.Flag(DoubleCodaKey));
        if (values.Flag(DeleteKey))
        {
            return screen.Apply(new SetSectionCommand(bar, null));
        }

        bool cursorHasMarker = !SectionMarker.Of(screen.Score.MasterBars[cursorBar]).IsEmpty;
        // The window showed the cursor's bar, so the marker of the other bar was never seen: it is not written over.
        bool typedHasMarker = screen.Score.MasterBars.ElementAtOrDefault(bar) is { } typed && !SectionMarker.Of(typed).IsEmpty;
        if (bar != cursorBar && !cursorHasMarker && typedHasMarker)
        {
            return EditResult.Refused($"Bar {bar + 1} has a marker already: put the cursor in that bar to change it.");
        }

        bool isMove = bar != cursorBar && cursorHasMarker && !marker.IsEmpty;
        return screen.Apply(new SetSectionCommand(bar, marker, isMove ? cursorBar : null));
    }
}
