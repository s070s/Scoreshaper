using System.Globalization;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>What kind of control a tool setting has in the tool dialog.</summary>
public enum ToolFieldKind
{
    /// <summary>A whole number between Min and Max (a text box).</summary>
    Number,

    /// <summary>One of a list of words (a drop-down).</summary>
    Choice,

    /// <summary>On or off (a check box).</summary>
    Toggle,

    /// <summary>A note name such as E3 or C#4 (a text box); middle C is C4.</summary>
    Pitch,

    /// <summary>Free text (a text box); the field's own check says whether it is good.</summary>
    Text,

    /// <summary>A row of steps, each one of the Choices (a strum rhythm of D, U and -); kept as the steps written one after the other.</summary>
    StepPattern,

    /// <summary>The numbers 1 to Max in an order the musician picks (a string order); kept as the numbers with spaces between.</summary>
    OrderList,

    /// <summary>Some of the twelve notes of an octave counted from a root (a custom scale); kept as the number whose bit n is the note n semitones above the root, 1 to 4095.</summary>
    NoteSet,

    /// <summary>A list of notes, each a note and an octave (the notes of a tuning); kept as the note names with spaces between.</summary>
    NoteList,

    /// <summary>Pairs of "from" and "to" (a remap table); kept as the field's own text, which its check reads.</summary>
    PairList,

    /// <summary>A list of chords (a progression); kept as the chord names with spaces between.</summary>
    ChordList,

    /// <summary>The name of a saved item (a drop-down of the saved names, where a new name may be typed too).</summary>
    SavedName,

    /// <summary>A curve drawn on a graph (the bend graph) with a list of preset curves; kept as "position:height" pairs, Min and Max are the lowest and highest height.</summary>
    Curve,

    /// <summary>Tick boxes for things of the open song (the tracks), listed when the dialog opens (<see cref="EditorTool.SongChoices"/>); kept as the numbers at the start of the ticked choices, with spaces between.</summary>
    SongTicks,

    /// <summary>Tick boxes with fixed meanings (the maps a tool follows); kept as the fixed words of the ticked ones, with spaces between.</summary>
    Ticks,
}

/// <summary>
/// One setting of a tool, shown as one row of the tool dialog. Every value is kept as text (<see cref="ToolValues"/>), so the same
/// settings can be remembered, shown and replayed. Make one with <see cref="Number"/>, <see cref="Choice"/> or <see cref="Toggle"/>.
/// </summary>
public sealed record ToolField(string Key, string Label, ToolFieldKind Kind, string Default, int Min = 0, int Max = 0, IReadOnlyList<string>? Choices = null, Func<string, string>? Check = null)
{
    /// <summary>When the row is shown, from the other settings as chosen now (null: always). A hidden row keeps its value and is not checked.</summary>
    public Func<ToolValues, bool>? ShownWhen { get; init; }

    /// <summary>The choices of the drop-down read again each time the dialog opens or a saved list changes (the saved names), instead of <see cref="Choices"/>.</summary>
    public Func<IReadOnlyList<string>>? ChoicesSource { get; init; }

    /// <summary>
    /// A fixed key for each of <see cref="Choices"/>, in the same order (null: the shown words are saved). The tool and its dialog keep
    /// working with the shown words; only the saved file holds the key, so rewording a choice never resets what a musician saved.
    /// </summary>
    public IReadOnlyList<string>? ChoiceKeys { get; init; }

    /// <summary>
    /// The choices are names of things the program keeps as data (scale names, note names, techniques), so the name itself is what is
    /// saved: it is the thing's identity, not wording that a later fix rewords. See <see cref="NamesAreData"/>.
    /// </summary>
    public bool ChoicesAreNames { get; init; }

    /// <summary>A sentence that explains the row, shown as the row's tooltip (the label stays short); null: none.</summary>
    public string? Explanation { get; init; }

    /// <summary>True for a text box that opens with a text of the song, which may break the box's rule already (<see cref="ProblemOnOk"/>).</summary>
    public bool KeepsSongText { get; init; }

    /// <summary>The key of a tick box that, when ticked, makes this box unused, so it is not checked on OK; null: none.</summary>
    public string? UnusedWhenKey { get; init; }

    private const string On = "true";
    private const string Off = "false";

    public static ToolField Number(string key, string label, int defaultValue, int min, int max) =>
        new(key, label, ToolFieldKind.Number, defaultValue.ToString(CultureInfo.InvariantCulture), min, max);

    public static ToolField Choice(string key, string label, string defaultChoice, params string[] choices) =>
        new(key, label, ToolFieldKind.Choice, defaultChoice, Choices: choices);

    /// <summary>A drop-down whose choices may change while the program runs (a live list, such as the scale names with the saved scales).</summary>
    public static ToolField Choice(string key, string label, string defaultChoice, IReadOnlyList<string> choices) =>
        new(key, label, ToolFieldKind.Choice, defaultChoice, Choices: choices);

    /// <summary>
    /// A drop-down of names the program keeps as data (saved presets) that are read again each time the dialog opens; only one of them may be chosen, none at first.
    /// The names are what is saved (<see cref="ChoicesAreNames"/>).
    /// </summary>
    public static ToolField LiveChoice(string key, string label, Func<IReadOnlyList<string>> names) =>
        new(key, label, ToolFieldKind.Choice, "") { ChoicesSource = names, ChoicesAreNames = true };

    /// <summary>
    /// A drop-down whose choices come from the open song each time the dialog opens (<see cref="EditorTool.SongChoices"/>), such as the tracks. The tool reads the
    /// chosen text and refuses a wrong one, so the field itself checks nothing.
    /// </summary>
    public static ToolField SongChoice(string key, string label) =>
        new(key, label, ToolFieldKind.Choice, "") { ChoicesFromSong = true, ChoicesAreNames = true };

    /// <summary>Tick boxes for the tracks (or other things) of the open song, listed by <see cref="EditorTool.SongChoices"/> as "number: name"; kept as the ticked numbers, such as "2 3". The tool reads the text and refuses a wrong one.</summary>
    public static ToolField SongTicks(string key, string label) =>
        new(key, label, ToolFieldKind.SongTicks, "") { ChoicesFromSong = true };

    /// <summary>A tick box for each of <paramref name="choices"/>; <paramref name="saved"/> is the fixed word without spaces that is kept for each one.</summary>
    public static ToolField Ticks(string key, string label, IReadOnlyList<string> choices, IReadOnlyList<string> saved, string defaultText) =>
        new(key, label, ToolFieldKind.Ticks, defaultText, Choices: choices) { ChoiceKeys = saved };

    /// <summary>True for a <see cref="SongChoice"/>: the choices are not known to the field.</summary>
    public bool ChoicesFromSong { get; init; }

    public static ToolField Toggle(string key, string label, bool defaultValue) =>
        new(key, label, ToolFieldKind.Toggle, defaultValue ? On : Off);

    public static ToolField Pitch(string key, string label, string defaultName) =>
        new(key, label, ToolFieldKind.Pitch, defaultName);

    public static ToolField Text(string key, string label, string defaultText, Func<string, string>? check = null) =>
        new(key, label, ToolFieldKind.Text, defaultText, Check: check);

    /// <summary>Free text with line breaks (<see cref="ToolFieldKind.Text"/> drawn as a taller box where Enter starts a new line); the field's own check says whether it is good.</summary>
    public static ToolField MultilineText(string key, string label, string defaultText, Func<string, string>? check = null) =>
        new(key, label, ToolFieldKind.Text, defaultText, Check: check) { IsMultiline = true };

    /// <summary>For a box with line breaks: it shows a label left of each line, which the tool's <see cref="EditorTool.Following"/> gives under <see cref="LineLabelsKey"/>.</summary>
    public bool HasLineLabels { get; init; }

    /// <summary>The key under which the labels of this box's lines come, one label per line.</summary>
    public static string LineLabelsKey(string key) => key + "#lines";

    /// <summary>A curve on a graph from <paramref name="lowest"/> to <paramref name="highest"/> (<see cref="ToolFieldKind.Curve"/>); the field's own check says whether it is good.</summary>
    public static ToolField Curve(string key, string label, string defaultText, int lowest, int highest, Func<string, string>? check = null) =>
        new(key, label, ToolFieldKind.Curve, defaultText, lowest, highest, Check: check);

    /// <summary>For a curve: the text the curve takes when the other settings changed (null: it keeps its own). It lets the settings drive the graph; <see cref="SettingsFollowingCurve"/> lets the graph drive them.</summary>
    public Func<ToolValues, string?>? CurveFollowingSettings { get; init; }

    /// <summary>For a curve: the other settings (key and text) that follow a curve the graph changed.</summary>
    public Func<string, IReadOnlyList<(string Key, string Text)>>? SettingsFollowingCurve { get; init; }

    /// <summary>For a curve: the preset curves of its drop-down (null: the bend presets).</summary>
    public IReadOnlyList<BendGraphPreset>? CurvePresets { get; init; }

    /// <summary>For a text: the box takes line breaks (Enter); the other text boxes are one line and refuse Enter.</summary>
    public bool IsMultiline { get; init; }

    /// <summary>A set of the twelve notes from a root (<see cref="ToolFieldKind.NoteSet"/>), kept as its bit mask (bit 0 is the root).</summary>
    public static ToolField NoteSet(string key, string label, int defaultMask) =>
        new(key, label, ToolFieldKind.NoteSet, defaultMask.ToString(CultureInfo.InvariantCulture), 1, (1 << MusicLimits.SemitonesPerOctave) - 1);

    /// <summary>A row of steps (<see cref="ToolFieldKind.StepPattern"/>), each one of <paramref name="steps"/>, at most <paramref name="mostSteps"/>.</summary>
    public static ToolField StepPattern(string key, string label, string defaultText, IReadOnlyList<string> steps, int mostSteps, Func<string, string>? check = null) =>
        new(key, label, ToolFieldKind.StepPattern, defaultText, 0, mostSteps, steps, check);

    /// <summary>The numbers 1 to <paramref name="highest"/> in an order (<see cref="ToolFieldKind.OrderList"/>).</summary>
    public static ToolField OrderList(string key, string label, string defaultText, int highest, Func<string, string>? check = null) =>
        new(key, label, ToolFieldKind.OrderList, defaultText, 1, highest, Check: check);

    /// <summary>A list of up to <paramref name="mostNotes"/> notes (<see cref="ToolFieldKind.NoteList"/>), kept as note names with spaces between.</summary>
    public static ToolField NoteList(string key, string label, string defaultText, int mostNotes, Func<string, string>? check = null) =>
        new(key, label, ToolFieldKind.NoteList, defaultText, 0, mostNotes, Check: check);

    public static ToolField PairList(string key, string label, string defaultText, Func<string, string>? check = null) =>
        new(key, label, ToolFieldKind.PairList, defaultText, Check: check);

    /// <summary>A pair list whose left sides are <paramref name="names"/> (a keyswitch map: a technique and its note), kept as "Name=C1, Name=D1".</summary>
    public static ToolField NamedNotes(string key, string label, string defaultText, IReadOnlyList<string> names, Func<string, string>? check = null) =>
        new(key, label, ToolFieldKind.PairList, defaultText, Choices: names, Check: check);

    /// <summary>The name and note of each pair of a named-notes text ("Palm mute=C1, Staccato=D1"); a pair without = is left out.</summary>
    public static IReadOnlyList<(string Name, string Note)> NamedNotesOf(string text) =>
        [.. text.Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(part => part.Split('=', StringSplitOptions.TrimEntries)).Where(sides => sides.Length == 2).Select(sides => (sides[0], sides[1]))];

    /// <summary>
    /// A chord list (<see cref="ToolFieldKind.ChordList"/>); <paramref name="scaleKeys"/> name the scale, root and custom-notes fields its "Chords that fit"
    /// follow, and <paramref name="allowsNoChord"/> lets a bar have no chord ("-").
    /// </summary>
    public static ToolField ChordList(
        string key, string label, string defaultText, Func<string, string>? check, (string Scale, string Root, string Custom) scaleKeys, bool allowsNoChord) =>
        new(key, label, ToolFieldKind.ChordList, defaultText, Check: check) { ChordScaleKeys = scaleKeys, AllowsNoChord = allowsNoChord };

    /// <summary>For a chord list: the scale, root and custom-notes fields that "Chords that fit" follow.</summary>
    public (string Scale, string Root, string Custom)? ChordScaleKeys { get; init; }

    /// <summary>For a chord list: whether a bar may have no chord.</summary>
    public bool AllowsNoChord { get; init; }

    /// <summary>A saved item's name: the drop-down lists <paramref name="names"/> (read when the dialog opens); a new name may be typed.</summary>
    public static ToolField SavedName(string key, string label, Func<IReadOnlyList<string>> names) =>
        new(key, label, ToolFieldKind.SavedName, "") { ChoicesSource = names };

    /// <summary>This field with a tooltip sentence that explains it, so its label can stay short.</summary>
    public ToolField Explained(string explanation) => this with { Explanation = explanation };

    /// <summary>What saved settings or a saved pattern without this field mean: they were saved before it existed and keep what they did.</summary>
    public string? ValueWhenMissing { get; init; }

    /// <summary>The field with this <see cref="ValueWhenMissing"/>.</summary>
    public ToolField MissingMeans(string value) => this with { ValueWhenMissing = value };

    /// <summary>This text box, which opens with a text of the song.</summary>
    public ToolField MayKeepSongText() => this with { KeepsSongText = true };

    /// <summary>This field, not checked while the tick box <paramref name="key"/> is ticked.</summary>
    public ToolField UnusedWhenTicked(string key) => this with { UnusedWhenKey = key };

    /// <summary>This field, shown only while the setting <paramref name="key"/> is one of <paramref name="texts"/>.</summary>
    public ToolField ShownOnlyWhen(string key, params string[] texts) => ShownOnlyWhen(values => texts.Contains(values.Text(key)));

    /// <summary>This field, shown only while the rule holds (and any rule it had already).</summary>
    public ToolField ShownOnlyWhen(Func<ToolValues, bool> rule)
    {
        var before = ShownWhen;
        return this with { ShownWhen = values => (before?.Invoke(values) ?? true) && rule(values) };
    }

    /// <summary>This drop-down with a fixed key for each choice, in the order of the choices (see <see cref="ChoiceKeys"/>).</summary>
    public ToolField WithKeys(params string[] keys)
    {
        if (Choices is null || keys.Length != Choices.Count)
        {
            throw new ArgumentException($"{Key}: give exactly one key for each choice.", nameof(keys));
        }

        return this with { ChoiceKeys = keys };
    }

    /// <summary>
    /// This drop-down whose choices are names of data (a scale, a technique, a note name, a number): the name is saved as it is.
    /// Not for a choice that only describes what the tool does; give that a fixed key with <see cref="WithKeys"/>.
    /// </summary>
    public ToolField NamesAreData() => this with { ChoicesAreNames = true };

    /// <summary>This drop-down with fixed keys for its first choices (words such as "Any") and the names of data for the rest.</summary>
    public ToolField WithKeysThenNames(params string[] firstKeys)
    {
        if (Choices is null || firstKeys.Length > Choices.Count)
        {
            throw new ArgumentException($"{Key}: more keys than choices.", nameof(firstKeys));
        }

        return this with { ChoiceKeys = [.. firstKeys, .. Choices.Skip(firstKeys.Length)] };
    }

    /// <summary>The text the settings file keeps for a shown text: the choice's key, or the text itself for a field without keys.</summary>
    public string SavedTextOf(string shownText)
    {
        int index = ChoiceKeys is null || Choices is null || Kind == ToolFieldKind.Ticks ? -1 : IndexOf(Choices, shownText);
        return index < 0 ? shownText : ChoiceKeys![index];
    }

    /// <summary>
    /// The shown text of a text read from the settings file or the pattern library: the choice with that key, or the choice that an older version's word
    /// stands for (<see cref="OldWords"/>); any other text (a file saved before the keys, which holds the shown word) stays as it is.
    /// </summary>
    public string ShownTextOf(string savedText)
    {
        string words = EuclidTool.NewWordsOf(savedText);
        if (ChoiceKeys is null || Choices is null || Kind == ToolFieldKind.Ticks)
        {
            return words;
        }

        int index = IndexOf(ChoiceKeys, savedText);
        if (index < 0 && IndexOf(Choices, words) < 0)
        {
            index = IndexOfOldWord(words);
        }

        return index < 0 ? words : Choices[index];
    }

    private int IndexOfOldWord(string words) =>
        OldWords.TryGetValue(words, out string[]? keys) ? keys.Select(key => IndexOf(ChoiceKeys!, key)).FirstOrDefault(found => found >= 0, -1) : -1;

    /// <summary>
    /// The words that drop-downs showed in version 2.5 and older, with the keys they can stand for: files of that time hold the words. One word
    /// has another key in another field, so the field takes the key that it has.
    /// </summary>
    private static readonly Dictionary<string, string[]> OldWords = new(StringComparer.Ordinal)
    {
        ["Quarter"] = ["quarter"],
        ["Eighth"] = ["eighth"],
        ["Sixteenth"] = ["sixteenth"],
        ["Thirty-second"] = ["thirty-second"],
        ["Sixty-fourth"] = ["sixty-fourth"],
        ["Eighth triplet"] = ["eighth-triplet"],
        ["Sixteenth triplet"] = ["sixteenth-triplet"],
        ["Eighths"] = ["eighths"],
        ["Sixteenths"] = ["sixteenths"],
        ["Eighth triplets"] = ["eighth-triplets"],
        ["Sixteenth triplets"] = ["sixteenth-triplets"],
        ["Eighth notes"] = ["eighths", "eighth"],
        ["Sixteenth notes"] = ["sixteenths", "sixteenth"],
        ["Thirty-second notes"] = ["thirty-second"],
        ["Whole note"] = ["whole"],
        ["Half note"] = ["half"],
        ["Quarter note"] = ["quarter"],
        ["Eighth note"] = ["eighth"],
        ["Sixteenth note"] = ["sixteenth"],
        ["Thirty-second note"] = ["thirty-second"],
        ["Attack again"] = ["attack"],
        ["C#"] = ["pitch-class-1"],
        ["D#"] = ["pitch-class-3"],
        ["F#"] = ["pitch-class-6"],
        ["G#"] = ["pitch-class-8"],
        ["A#"] = ["pitch-class-10"],
    };

    private static int IndexOf(IReadOnlyList<string> texts, string text)
    {
        for (int index = 0; index < texts.Count; index++)
        {
            if (texts[index] == text)
            {
                return index;
            }
        }

        return -1;
    }

    public bool IsShown(ToolValues values) => ShownWhen?.Invoke(values) ?? true;

    /// <summary>The drop-down's choices now: the live source when there is one.</summary>
    public IReadOnlyList<string> CurrentChoices() => ChoicesSource?.Invoke() ?? Choices ?? [];

    /// <summary>The choices as the drop-down shows them: a scale list has the line that opens My scales.</summary>
    public IReadOnlyList<string> ShownChoices() => ScaleCatalog.WithMyScalesLine(CurrentChoices());

    /// <summary>The choices of one slot of a step pattern or an order list (the steps, or the numbers 1 to Max).</summary>
    public IReadOnlyList<string> SlotChoices => Kind == ToolFieldKind.OrderList
        ? [.. Enumerable.Range(Min, Max - Min + 1).Select(number => number.ToString(CultureInfo.InvariantCulture))]
        : Choices ?? [];

    /// <summary>The slots of a step pattern ("D-DU" is D, -, D, U; the longest step that fits is read first) or an order list ("6 5 4").</summary>
    public IReadOnlyList<string> SlotsOf(string text)
    {
        if (Kind is ToolFieldKind.OrderList or ToolFieldKind.NoteList)
        {
            return text.Split([' ', ',', '\t'], StringSplitOptions.RemoveEmptyEntries);
        }

        var steps = SlotChoices.OrderByDescending(step => step.Length).ToList();
        var slots = new List<string>();
        string rest = text.Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();
        while (rest.Length > 0 && steps.FirstOrDefault(step => rest.StartsWith(step, StringComparison.Ordinal)) is { } step)
        {
            slots.Add(step);
            rest = rest[step.Length..];
        }

        return slots;
    }

    /// <summary>The text of these slots, as the field keeps it: steps one after the other, numbers with spaces between.</summary>
    public string TextOfSlots(IEnumerable<string> slots) => string.Join(Kind == ToolFieldKind.StepPattern ? "" : " ", slots);

    /// <summary>"" when the text is a good value of this setting, else a plain sentence that says what to type.</summary>
    public string Problem(string text) => Kind switch
    {
        ToolFieldKind.Number when !IsWholeNumberInRange(text) => $"{Label}: type a whole number from {Min} to {Max}.",
        ToolFieldKind.NoteSet when !IsWholeNumberInRange(text) => $"{Label}: pick at least one note.",
        ToolFieldKind.Choice when !ChoicesFromSong && !CurrentChoices().Contains(text) => $"{Label}: pick one of the choices.",
        ToolFieldKind.Ticks when text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Except(ChoiceKeys ?? []).Any() => $"{Label}: tick the boxes again.",
        ToolFieldKind.Toggle when text != On && text != Off => $"{Label}: choose on or off.",
        ToolFieldKind.Pitch when !NoteNames.TryParse(text, out _) => $"{Label}: pick a note up to {NoteNames.ToName(MusicLimits.HighestMidiNumber)}.",
        ToolFieldKind.Text or ToolFieldKind.StepPattern or ToolFieldKind.OrderList or ToolFieldKind.NoteList or ToolFieldKind.PairList
            or ToolFieldKind.ChordList or ToolFieldKind.SavedName or ToolFieldKind.Curve => Check?.Invoke(text) ?? "",
        _ => "",
    };

    /// <summary>
    /// <see cref="Problem"/> for the OK button, with the text the window opened with: a text of the song that breaks the rule may stay or get shorter,
    /// and an unused box is not checked.
    /// </summary>
    public string ProblemOnOk(string opened, ToolValues values)
    {
        if (UnusedWhenKey is not null && values.Flag(UnusedWhenKey))
        {
            return "";
        }

        string text = values.Text(Key);
        return KeepsSongText ? BeatText.ProblemOfChange(opened, text, Problem) : Problem(text);
    }

    private bool IsWholeNumberInRange(string text) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) && number >= Min && number <= Max;

    /// <summary>The text of a toggle's state, as <see cref="ToolValues"/> keeps it.</summary>
    public static string ToggleText(bool isOn) => isOn ? On : Off;
}
