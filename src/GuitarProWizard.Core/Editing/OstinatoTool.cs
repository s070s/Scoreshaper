using GuitarProWizard.Core.Maps;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Ostinato tool: a motif (the first selected bar, or a note pattern of the Pattern library) is repeated over the selected
/// bars and, in each bar, moved diatonically in the key to the root of that bar's chord (<see cref="OstinatoPattern"/>). The chords come from a typed progression
/// or the chord names of the song (<see cref="BarChords"/>; a bar without a chord keeps the chord before it, and before the first chord the motif stays as
/// written). The result goes into the selected bars (their music is replaced) or a new track (<see cref="WritePatternCommand"/>).
/// </summary>
public static class OstinatoTool
{
    /// <summary>The group of the generator tools in the Tools menus.</summary>
    public const string Group = PatternLibraryTool.Group;

    internal const string ToolName = "Ostinato";

    private const string LibraryFolder = "Ostinatos";
    private const string MotifKey = "motif";
    private const string MotifNameKey = "motifName";
    private const string ScaleKey = "scale";
    private const string RootKey = "root";
    private const string CustomKey = "custom";
    private const string ChordsKey = "chords";
    private const string FirstBarChoice = "First selected bar";
    private const string LibraryChoice = "Pattern from the library";
    private const string OnlyRests = "The first selected bar has only rests.";

    /// <summary>The most bars without a chord named in the message; the rest are counted.</summary>
    private const int MostBarsNamed = 5;
    private const int MostChordsNamed = 8;

    /// <summary>The settings a saved ostinato holds: everything.</summary>
    private static readonly string[] SettingKeys = [MotifKey, MotifNameKey, ScaleKey, RootKey, CustomKey, ChordsKey, FollowMaps.Key, GeneratorSpan.TargetKey];

    /// <summary>The tool's patterns in the library, for the dialog's Load, Save, Rename and Delete buttons.</summary>
    public static ISavedToolItems Saved => ToolLibrary.Saved(PatternKinds.Ostinato, LibraryFolder, Fields, SettingKeys);

    /// <summary>The settings of the Ostinato dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(MotifKey, "Motif", FirstBarChoice, FirstBarChoice, LibraryChoice).WithKeys("first-bar", "library"),
        ToolField.SavedName(MotifNameKey, "Motif pattern", () => PatternLibraryTool.Store.Names(PatternKinds.Notes)).ShownOnlyWhen(MotifKey, LibraryChoice),
        ToolField.Choice(ScaleKey, "Scale", ScaleRemapTool.SongKeyChoice, ScaleRemapTool.ScaleNames).NamesAreData(),
        ToolField.Choice(RootKey, "Root note", ScaleRemapTool.SongKeyChoice, ScaleRemapTool.RootChoices).WithKeys(ScaleRemapTool.RootKeys),
        ToolField.NoteSet(CustomKey, "Custom notes", ScaleRemapTool.MajorScaleMask).Explained(ScaleRemapTool.CustomNotesHint).ShownOnlyWhen(ScaleKey, ScaleTable.CustomName),
        ToolField.ChordList(ChordsKey, "Chords", "", BarChords.TypedProblem, (ScaleKey, RootKey, CustomKey), true).Explained("With no chords added, the chord names of the song are used."),
        FollowMaps.Field(MapKinds.Scale | MapKinds.Chords, MapKinds.Scale | MapKinds.Chords),
        GeneratorSpan.TargetField,
        .. ToolLibrary.Fields,
    ];

    /// <summary>
    /// Writes the ostinato over the selected bars (with the settings of the library pattern they name, when asked), as one undo step; the settings can be saved
    /// to the Pattern library first. A success message names the bars that have no chord and what could not be written.
    /// </summary>
    public static EditResult Run(EditorScreen screen, ToolValues dialogValues)
    {
        var (values, problem) = ToolLibrary.Resolve(PatternKinds.Ostinato, LibraryFolder, Fields, SettingKeys, dialogValues, saves: true);
        var plan = problem.Length > 0 ? null : Plan(screen, values, out problem);
        if (plan is null)
        {
            return EditResult.Refused(problem);
        }

        // A motif read from the selected bar comes from one voice only, so the other voice is not in the new music and stays.
        bool isReplaced = values.Text(MotifKey) == LibraryChoice;
        IReadOnlyList<SelectedItem> replaced = isReplaced ? plan.Value.Span.ReplacedBy(values) : [];
        var written = screen.Apply(new WritePatternCommand(ToolName, plan.Value.Pattern, plan.Value.Span.Start, GeneratorSpan.IsNewTrack(values), replaced));
        var result = GeneratorSpan.Say(written, GeneratorSpan.OtherVoicesSentence(plan.Value.Span.ReplacedBy(values), isReplaced));
        return result.Success && plan.Value.Notes.Length > 0 ? result with { Message = $"{plan.Value.Notes} {result.Message}".Trim() } : result;
    }

    /// <summary>The sentence under the settings: how many bars, the chords they follow and where the notes go.</summary>
    public static string Preview(EditorScreen screen, ToolValues dialogValues)
    {
        var (values, problem) = ToolLibrary.Resolve(PatternKinds.Ostinato, LibraryFolder, Fields, SettingKeys, dialogValues, saves: false);
        var plan = problem.Length > 0 ? null : Plan(screen, values, out problem);
        if (plan is null)
        {
            return problem;
        }

        int bars = plan.Value.Span.BarTicks.Count;
        string where = GeneratorSpan.IsNewTrack(values) ? "a new track" : "the selected bars";
        var touched = ScaleRemapTool.TouchedBars(screen);
        bool useFlats = ChordBuilderTool.SongKey(screen.Score, touched).UseFlats;
        int chordsNotNamed = plan.Value.Chords.Count - MostChordsNamed;
        string chords = BarChords.Names(plan.Value.Chords.Take(MostChordsNamed), useFlats) + (chordsNotNamed > 0 ? $" and {chordsNotNamed} more" : "");
        var key = ScaleRemapTool.ReadChoice(screen, values, ScaleKey, RootKey, CustomKey);
        string note = BarChords.LoweredNumeralNote(screen.Score, values.Text(ChordsKey), key, useFlats, touched);
        string sentence = $"The motif repeats over {bars} {(bars == 1 ? "bar" : "bars")} on the chords {chords} and goes into {where}.";
        string voices = GeneratorSpan.OtherVoicesSentence(plan.Value.Span.ReplacedBy(values), values.Text(MotifKey) == LibraryChoice);
        return string.Join(" ", new[] { sentence, voices, plan.Value.Several, note }.Where(part => part.Length > 0));
    }

    private static (PatternNotes Pattern, GeneratorSpan Span, IReadOnlyList<ChordSpec?> Chords, string Several, string Notes)? Plan(EditorScreen screen, ToolValues values, out string problem)
    {
        var span = GeneratorSpan.From(screen.Score, screen.Selection.Items, out problem);
        if (span is null)
        {
            return null;
        }

        if (!span.Staff.IsStringed)
        {
            problem = "An ostinato goes into a track with strings: select its bars.";
            return null;
        }

        var key = ScaleRemapTool.ReadChoice(screen, values, ScaleKey, RootKey, CustomKey);
        var ownChords = new List<ChordSpec?>();
        var harmony = HarmonySource.Of(screen, values, key, place => ownChords[place.Bar - span.Start.Bar]);
        var motifKey = harmony.MapScaleAt(span.PlaceAt(0))?.Choice ?? key;
        var motif = values.Text(MotifKey) == LibraryChoice ? LibraryMotif(values.Text(MotifNameKey), motifKey, out problem) : BarMotif(screen, span, out problem);
        if (motif is null)
        {
            return null;
        }

        var unknown = new List<string>();
        var severalChords = new List<int>();
        var named = BarChords.Read(screen.Score, span.Staff, span.Start.Bar, span.BarTicks.Count, values.Text(ChordsKey), unknown, key, severalChords);
        ownChords.AddRange(BarChords.CarryForward(named));
        // On the chord map each note takes the chord of its own place, so no chord of a bar is left out.
        bool followsChords = harmony.MapChordAt(span.PlaceAt(span.Ticks - 1)) is not null;
        string several = followsChords ? "" : SeveralChords(severalChords);
        var chords = harmony.ChordsIn(span.Start.Bar, span.BarTicks.Count);
        var bare = Enumerable.Range(span.Start.Bar, span.BarTicks.Count).Where(bar => harmony.ChordsIn(bar, 1).All(chord => chord is null)).Select(bar => bar + 1).ToList();
        var sentences = new List<string>();
        AddSentence(sentences, unknown.Count > 0, $"Not chords, so the bars keep the chord before: {string.Join(", ", unknown)}.");
        AddSentence(sentences, several.Length > 0, several);
        AddSentence(sentences, bare.Count > 0, $"{BarsWithoutChord(bare)}: the motif stays as written there.");
        return (OstinatoPattern.Build(motif, motifKey, span.BarTicks, (_, tick) => harmony.At(span.PlaceAt(tick))), span, chords, several, string.Join(" ", sentences));
    }

    /// <summary>"Bars 1 and 2 have no chord yet" (five bars named at most, then "and 3 more"); "Bar 4 has no chord yet" for one.</summary>
    internal static string BarsWithoutChord(List<int> bars)
    {
        if (bars.Count == 0)
        {
            return "";
        }

        string list = BarList(bars);
        return bars.Count == 1 ? $"Bar {list} has no chord yet" : $"Bars {list} have no chord yet";
    }

    /// <summary>The sentence about the bars with more than one chord name, of which only the first counts; "" when there are none.</summary>
    internal static string SeveralChords(List<int> bars)
    {
        if (bars.Count == 0)
        {
            return "";
        }

        string start = bars.Count == 1 ? $"Bar {BarList(bars)} has" : $"Bars {BarList(bars)} have";
        return $"{start} more than one chord: the first one is used for the whole bar.";
    }

    /// <summary>"1", "1 and 2" or "1, 2, 3, 4, 5 and 3 more".</summary>
    internal static string BarList(List<int> bars)
    {
        var named = bars.Take(MostBarsNamed).Select(bar => bar.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList();
        if (bars.Count > MostBarsNamed)
        {
            return $"{string.Join(", ", named)} and {bars.Count - MostBarsNamed} more";
        }

        return named.Count == 1 ? named[0] : $"{string.Join(", ", named.Take(named.Count - 1))} and {named[^1]}";
    }

    /// <summary>
    /// The notes of the whole first selected bar, in the track and voice of the selection. Every beat of the bar counts, selected or not: the motif is written
    /// back from the bar line, so it must begin there.
    /// </summary>
    internal static PatternNotes? BarMotif(EditorScreen screen, GeneratorSpan span, out string problem)
    {
        var voices = screen.Score.Tracks[span.Start.Track].Staves[span.Start.Staff].Bars[span.Start.Bar].Voices;
        int beatCount = span.Start.Voice < voices.Count ? voices[span.Start.Voice].Beats.Count : 0;
        if (beatCount == 0)
        {
            problem = OnlyRests;
            return null;
        }

        var wholeBar = Enumerable.Range(0, beatCount).Select(beat => new SelectedItem(span.Start with { Beat = beat }, null)).ToList();
        return PatternCapture.FromSelection(screen.Score, wholeBar, out problem, OnlyRests);
    }

    /// <summary>The melodic notes of a library pattern, moved from the key it was saved in to <paramref name="key"/>, degree by degree.</summary>
    private static PatternNotes? LibraryMotif(string name, ScaleChoice key, out string problem)
    {
        problem = "";
        if (name.Trim().Length == 0)
        {
            problem = "Choose the saved pattern first.";
            return null;
        }

        if (PatternLibraryTool.Store.Find(PatternKinds.Notes, name)?.Notes is not { } saved)
        {
            problem = $"There is no saved note pattern called {name.Trim()}.";
            return null;
        }

        if (saved.IsDrum)
        {
            problem = "A drum pattern cannot be an ostinato motif.";
            return null;
        }

        var source = new ScaleChoice(ScaleCatalog.Find(saved.Scale) ?? key.Scale, saved.Root);
        var steps = saved.Steps.Select(step => step.Moved(pitch => ScaleRemap.Map(pitch, source, key, OutOfScaleRule.Keep))).ToList();
        return saved with { Steps = steps };
    }

    private static void AddSentence(List<string> sentences, bool add, string sentence)
    {
        if (add)
        {
            sentences.Add(sentence);
        }
    }
}
