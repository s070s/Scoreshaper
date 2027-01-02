using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Maps;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Chord progression tool: a typed progression (Roman numerals in a key and scale, or chord names; <see cref="ChordProgression"/>)
/// is written over the selected bars (their music is replaced): <c>perBar</c> chords share each bar equally and repeat from the start of the typed list as the
/// bars need; each chord fills its time with one held chord, a chord on every beat or on every half beat. The chords use the Chord builder's voicing and octave,
/// and the chord name (or its Roman numeral) is written above the chord's first beat (<see cref="ProgressionCommand"/>).
/// </summary>
public static class ProgressionTool
{
    /// <summary>The group of the generator tools in the Tools menus.</summary>
    public const string Group = PatternLibraryTool.Group;

    internal const string ToolName = "Chord progression";

    private const string LibraryFolder = "Chord progressions";
    private const string ChordsKey = "chords";
    private const string ScaleKey = "scale";
    private const string RootKey = "root";
    private const string CustomKey = "custom";
    private const string PerBarKey = "perBar";
    private const string RhythmKey = "rhythm";
    private const string VoicingKey = "voicing";
    private const string OctaveKey = "octave";
    private const string LabelKey = "label";
    private const string Held = "Held";
    private const string EachBeat = "Each beat";
    private const string EachHalfBeat = "Each half beat";
    private const int MostChordsPerBar = 8;
    private const int MostUnplayableNamed = 8;
    private const int HighestOctave = 8;
    private const string DefaultProgression = "I-vi-IV-V";

    /// <summary>The settings of the Chord progression dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.ChordList(ChordsKey, "Chords", DefaultProgression, ChordProgression.TypedProblem, (ScaleKey, RootKey, CustomKey), false),
        ToolField.Choice(ScaleKey, "Scale", ScaleRemapTool.SongKeyChoice, ScaleRemapTool.ScaleNames).NamesAreData(),
        ToolField.Choice(RootKey, "Root note", ScaleRemapTool.SongKeyChoice, ScaleRemapTool.RootChoices).WithKeys(ScaleRemapTool.RootKeys),
        ToolField.NoteSet(CustomKey, "Custom notes", ScaleRemapTool.MajorScaleMask).Explained(ScaleRemapTool.CustomNotesHint).ShownOnlyWhen(ScaleKey, ScaleTable.CustomName),
        ToolField.Number(PerBarKey, "Chords per bar", 1, 1, MostChordsPerBar),
        ToolField.Choice(RhythmKey, "Rhythm of each chord", Held, Held, EachBeat, EachHalfBeat).WithKeys("held", "each-beat", "each-half-beat"),
        ToolField.Choice(VoicingKey, "Voicing", ChordBuilderTool.Voicings[0].Words, [.. ChordBuilderTool.Voicings.Select(voicing => voicing.Words)]).WithKeys(ChordBuilderTool.VoicingKeys),
        ToolField.Number(OctaveKey, "Root octave", 3, 0, HighestOctave).Explained("Middle C is C4.")
            .ShownOnlyWhen(values => values.Text(VoicingKey) != ChordBuilderTool.Voicings[0].Words),
        ToolField.Choice(LabelKey, "Write above the chord", ChordBuilderTool.NameLabel, ChordBuilderTool.NameLabel, ChordBuilderTool.RomanLabel, ChordBuilderTool.NoLabel).WithKeys(ChordBuilderTool.LabelKeys),
        FollowMaps.Field(MapKinds.Scale, MapKinds.Scale).Explained("Roman numerals count in the scale of the song map at the place of each chord. Where the map says nothing, the scale of this window counts."),
        .. ToolLibrary.Fields,
    ];

    /// <summary>The settings a saved progression holds: everything.</summary>
    private static readonly string[] SettingKeys = [ChordsKey, ScaleKey, RootKey, CustomKey, PerBarKey, RhythmKey, VoicingKey, OctaveKey, LabelKey, FollowMaps.Key];

    /// <summary>The tool's patterns in the library, for the dialog's Load, Save, Rename and Delete buttons.</summary>
    public static ISavedToolItems Saved => ToolLibrary.Saved(PatternKinds.Progression, LibraryFolder, Fields, SettingKeys);

    /// <summary>
    /// Writes the progression over the selected bars (with the settings of the library pattern they name, when asked), as one undo step; the settings can be saved to
    /// the Pattern library first. A success message names the chords that could not be played.
    /// </summary>
    public static EditResult Run(EditorScreen screen, ToolValues dialogValues)
    {
        var (values, problem) = ToolLibrary.Resolve(PatternKinds.Progression, LibraryFolder, Fields, SettingKeys, dialogValues, saves: true);
        var plan = problem.Length > 0 ? null : Plan(screen, values, out problem);
        if (plan is null)
        {
            return EditResult.Refused(problem);
        }

        var replaced = plan.Value.Span.OtherBeats;
        var written = screen.Apply(new ProgressionCommand(plan.Value.Rhythm, plan.Value.Span.Start, plan.Value.Slots, replaced));
        var result = GeneratorSpan.Say(written, GeneratorSpan.OtherVoicesSentence(replaced, isReplaced: true));
        return result.Success && plan.Value.Notes.Length > 0 ? result with { Message = $"{plan.Value.Notes} {result.Message}".Trim() } : result;
    }

    /// <summary>The sentence under the settings: the chords in the order they are written and over how many bars.</summary>
    public static string Preview(EditorScreen screen, ToolValues dialogValues)
    {
        var (values, problem) = ToolLibrary.Resolve(PatternKinds.Progression, LibraryFolder, Fields, SettingKeys, dialogValues, saves: false);
        var plan = problem.Length > 0 ? null : Plan(screen, values, out problem);
        if (plan is null)
        {
            return problem;
        }

        int bars = plan.Value.Span.BarTicks.Count;
        string names = string.Join(" ", plan.Value.Slots.Take(MostChordsPerBar).Select(slot => NameAsPlaced(plan.Value.Span.Staff, slot.Spec, plan.Value.UseFlats)));
        string sentence = $"{Counts.Of(plan.Value.Slots.Count, "chord")} over {Counts.Of(bars, "bar")}, from {names}, {(plan.Value.Slots.Count == 1 ? "goes" : "go")} into the selected bars.";
        string voices = GeneratorSpan.OtherVoicesSentence(plan.Value.Span.OtherBeats, isReplaced: true);
        return GeneratorSpan.Joined(GeneratorSpan.Joined(sentence, voices), plan.Value.Fallback);
    }

    /// <summary>The name follows the voicing the track can play, which is not always the chosen one.</summary>
    private static string NameAsPlaced(Staff staff, ChordSpec spec, bool useFlats)
    {
        _ = ChordPlacement.Place(staff, spec, 0, out var usedVoicing);
        return ChordLabel.Name(spec with { Voicing = usedVoicing }, useFlats);
    }

    private static (PatternNotes Rhythm, GeneratorSpan Span, List<ProgressionSlot> Slots, bool UseFlats, string Notes, string Fallback)? Plan(EditorScreen screen, ToolValues values, out string problem)
    {
        var span = GeneratorSpan.From(screen.Score, screen.Selection.Items, out problem);
        if (span is null)
        {
            return null;
        }

        if (!span.Staff.IsStringed)
        {
            problem = "A chord progression goes into a track with strings: select its bars.";
            return null;
        }

        var key = ScaleRemapTool.ReadChoice(screen, values, ScaleKey, RootKey, CustomKey);
        return Slots(screen, span, key, values, out problem);
    }

    /// <summary>The typed chords with their numerals counted in this key, or null with the sentence that says what is wrong.</summary>
    private static List<ChordSpec>? SpecsIn(ScaleChoice key, ToolValues values, out string problem)
    {
        var voicing = Array.Find(ChordBuilderTool.Voicings, entry => entry.Words == values.Text(VoicingKey)).Voicing;
        return ChordProgression.Parse(values.Text(ChordsKey), key, out problem)?.Select(chord => chord with { Voicing = voicing, RootOctave = values.Int(OctaveKey) }).ToList();
    }

    /// <summary>The rhythm of the progression and a slot for each chord that can be played; a chord the track cannot play stays a rest and is named.</summary>
    private static (PatternNotes Rhythm, GeneratorSpan Span, List<ProgressionSlot> Slots, bool UseFlats, string Notes, string Fallback)? Slots(
        EditorScreen screen, GeneratorSpan span, ScaleChoice key, ToolValues values, out string problem)
    {
        int perBar = values.Int(PerBarKey);
        var harmony = HarmonySource.Of(screen, values, key);
        bool useFlats = UsesFlats(screen, values, key, harmony.MapScaleAt(span.PlaceAt(0))?.Choice);
        // The same chords are read once for each scale they are counted in.
        var specsOfKeys = new Dictionary<ScaleChoice, List<ChordSpec>>();
        var steps = new List<PatternStep>();
        var slots = new List<ProgressionSlot>();
        // Each chord name with the first bar it was left out of.
        var unplayable = new Dictionary<string, int>();
        // The chords repeat through the song, so each one is placed on the strings once (a search for every slot is slow for a whole song).
        var placedChords = new Dictionary<ChordSpec, (IReadOnlyList<ChordPlace>? Places, ChordVoicing Used)>();
        // What the window says when a chord gets another voicing than the chosen one: the first such case.
        string fallback = "";
        // With "Song key" the numeral above a chord is counted in the key of its bar, as it is read again from there.
        bool isSongKey = values.Text(ScaleKey) == ScaleRemapTool.SongKeyChoice && values.Text(RootKey) == ScaleRemapTool.SongKeyChoice;
        var songScales = new SongScales(screen.Score);
        int barStart = 0;
        for (int bar = 0; bar < span.BarTicks.Count; bar++)
        {
            var masterBar = screen.Score.MasterBars[span.Start.Bar + bar];
            int beatTicks = BeatChunker.BeatTicksFor((int)masterBar.TimeSignatureNumerator, (int)masterBar.TimeSignatureDenominator);
            int slotTicks = span.BarTicks[bar] / perBar;
            int stepTicks = StepTicks(values.Text(RhythmKey), slotTicks, beatTicks);
            if (span.BarTicks[bar] % perBar != 0 || slotTicks % stepTicks != 0 || !CanWrite(stepTicks, values.Text(RhythmKey) == Held))
            {
                problem = $"Bar {span.Start.Bar + bar + 1} cannot be shared by {perBar} {(perBar == 1 ? "chord" : "chords")} of a written length: change the chords per bar or the rhythm.";
                return null;
            }

            for (int slot = 0; slot < perBar; slot++)
            {
                int slotStart = barStart + slot * slotTicks;
                var mapScale = harmony.MapScaleAt(span.PlaceAt(slotStart))?.Choice;
                var slotKey = mapScale ?? key;
                if (!specsOfKeys.TryGetValue(slotKey, out var specs))
                {
                    specs = SpecsIn(slotKey, values, out problem);
                    if (specs is null)
                    {
                        return null;
                    }

                    specsOfKeys[slotKey] = specs;
                }

                var spec = specs[(bar * perBar + slot) % specs.Count];
                bool slotUsesFlats = mapScale is null ? useFlats : UsesFlats(screen, values, key, mapScale);
                if (!placedChords.TryGetValue(spec, out var placed))
                {
                    var found = ChordPlacement.Place(span.Staff, spec, 0, out var usedVoicing);
                    placed = (found, usedVoicing);
                    placedChords[spec] = placed;
                    fallback = fallback.Length > 0 ? fallback : ChordBuilderTool.FallbackNote(spec.Voicing, usedVoicing);
                }

                var places = placed.Places;
                if (places is null)
                {
                    _ = unplayable.TryAdd(ChordLabel.Name(spec, slotUsesFlats), span.Start.Bar + bar + 1);
                    continue;
                }

                // A held chord whose length is no single written value is written as tied pieces (a chord on every beat has its own step length).
                var pieces = BeatChunker.RestPieces(stepTicks);
                var starts = new List<int>();
                var tiedStarts = new List<int>();
                for (int stepStart = slotStart; stepStart < slotStart + slotTicks; stepStart += stepTicks)
                {
                    int pieceStart = stepStart;
                    foreach (var piece in pieces)
                    {
                        (pieceStart == stepStart ? starts : tiedStarts).Add(pieceStart);
                        steps.Add(new PatternStep(pieceStart, piece.Ticks, [places.Min(place => place.Pitch)]));
                        pieceStart += piece.Ticks;
                    }
                }

                starts.AddRange(tiedStarts);
                slots.Add(new ProgressionSlot(spec, Label(values.Text(LabelKey), spec with { Voicing = placed.Used }, mapScale ?? (isSongKey ? songScales.At(span.Start.Bar + bar) : key), slotUsesFlats), starts, tiedStarts));
            }

            barStart += span.BarTicks[bar];
        }

        problem = steps.Count == 0 ? "None of the chords can be played on this track." : "";
        string notes = LeftOutSentence(unplayable);
        return steps.Count == 0 ? null : (new PatternNotes(span.Ticks, false, 0, "Major", steps), span, slots, useFlats, notes, fallback);
    }

    private static string LeftOutSentence(Dictionary<string, int> unplayable)
    {
        if (unplayable.Count == 0)
        {
            return "";
        }

        string named = string.Join(", ", unplayable.Take(MostUnplayableNamed).Select(chord => $"{chord.Key} (bar {chord.Value})"));
        string more = unplayable.Count > MostUnplayableNamed ? $" and {unplayable.Count - MostUnplayableNamed} more" : "";
        return $"Left out, because this track cannot play them: {named}{more}.";
    }

    /// <summary>
    /// Flats or sharps for every name the run writes. The signs of the typed chord names come first; without them, or with both, the chosen scale
    /// decides; with no root note or signs chosen, the key of the song as it is.
    /// </summary>
    private static bool UsesFlats(EditorScreen screen, ToolValues values, ScaleChoice key, ScaleChoice? mapScale)
    {
        var words = ChordToken.Words(values.Text(ChordsKey));
        bool hasFlat = words.Any(word => BarChords.HasSign(word, 'b'));
        bool hasSharp = words.Any(word => BarChords.HasSign(word, '#'));
        if (hasFlat != hasSharp)
        {
            return hasFlat;
        }

        if (mapScale is { } scale)
        {
            return ChordFit.UsesFlats(scale);
        }

        bool isScaleChosen = hasFlat || values.Text(RootKey) != ScaleRemapTool.SongKeyChoice;
        return isScaleChosen ? ChordFit.UsesFlats(key) : ChordBuilderTool.SongKey(screen.Score, ScaleRemapTool.TouchedBars(screen)).UseFlats;
    }

    private static int StepTicks(string rhythm, int slotTicks, int beatTicks)
    {
        int stepTicks = rhythm switch { EachBeat => beatTicks, EachHalfBeat => beatTicks / 2, _ => slotTicks };
        return Math.Min(stepTicks, slotTicks);
    }

    /// <summary>A held chord may be several tied pieces; a chord on every beat needs one written length.</summary>
    private static bool CanWrite(int stepTicks, bool mayBeTied)
    {
        var pieces = BeatChunker.RestPieces(stepTicks);
        return stepTicks > 0 && (mayBeTied ? pieces.Sum(piece => piece.Ticks) == stepTicks : pieces is [var single] && single.Ticks == stepTicks);
    }

    private static string Label(string choice, ChordSpec spec, ScaleChoice key, bool useFlats) => choice switch
    {
        ChordBuilderTool.NameLabel => ChordLabel.Name(spec, useFlats),
        ChordBuilderTool.RomanLabel => ChordLabel.Roman(spec, key, useFlats),
        _ => "",
    };
}
