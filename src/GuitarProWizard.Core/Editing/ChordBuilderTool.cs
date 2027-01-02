using AlphaTab.Model;
using GuitarProWizard.Core.Maps;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Chord builder tool: every selected beat is rebuilt as the chord the settings describe
/// (<see cref="ChordBuilderCommand"/>). The root is a note name or the song's key note; the chord name or its Roman numeral in the song key
/// goes above each beat when asked (the default is the chord name).
/// </summary>
public static class ChordBuilderTool
{
    /// <summary>The group of the harmony tools in the Tools menus.</summary>
    public const string Group = "Harmony";

    private const string RootKey = "root";
    private const string QualityKey = "quality";
    private const string OmitRootKey = "omitRoot";
    private const string OmitThirdKey = "omitThird";
    private const string OmitFifthKey = "omitFifth";
    private const string AddedKey = "added";
    private const string BassKey = "bass";
    private const string InversionKey = "inversion";
    private const string VoicingKey = "voicing";
    private const string OctaveKey = "octave";
    private const string LabelKey = "label";
    private const string RootAsBass = "Chord root";
    internal const string NameLabel = "Chord name";
    internal const string RomanLabel = "Roman numeral";
    internal const string NoLabel = "No label";
    private const int MostInversion = 6;
    private const int HighestOctave = 8;

    internal static readonly (string Words, ChordVoicing Voicing)[] Voicings =
    [
        ("Guitar shape", ChordVoicing.GuitarShape),
        ("Close", ChordVoicing.Close),
        ("Open", ChordVoicing.Open),
        ("Drop 2", ChordVoicing.Drop2),
        ("Drop 3", ChordVoicing.Drop3),
    ];

    private static readonly string[] BassChoices = [RootAsBass, .. ScaleRemapTool.RootChoices.Skip(1)];

    /// <summary>The fixed keys of <see cref="Voicings"/> and of the three labels, which the progression tool shares.</summary>
    internal static readonly string[] VoicingKeys = ["guitar-shape", "close", "open", "drop-2", "drop-3"];
    internal static readonly string[] LabelKeys = ["chord-name", "roman-numeral", "none"];

    /// <summary>The settings of the Chord builder tool dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(RootKey, "Root note", ScaleRemapTool.SongKeyChoice, ScaleRemapTool.RootChoices).WithKeys(ScaleRemapTool.RootKeys),
        ToolField.Choice(QualityKey, "Chord", ChordQualities.All[0].Name, [.. ChordQualities.All.Select(quality => quality.Name)]).NamesAreData(),
        ToolField.Toggle(OmitRootKey, "Leave out the root", false),
        ToolField.Toggle(OmitThirdKey, "Leave out the third", false),
        ToolField.Toggle(OmitFifthKey, "Leave out the fifth", false),
        ToolField.Choice(AddedKey, "Add interval", ChordQualities.NoAddition, [.. ChordQualities.AdditionNames]).NamesAreData(),
        ToolField.Choice(BassKey, "Bass note", RootAsBass, BassChoices).WithKeys(["chord-root", .. ScaleRemapTool.RootKeys.Skip(1)]),
        ToolField.Number(InversionKey, "Inversion", 0, 0, MostInversion).Explained("0 = root position. Drop 2 and Drop 3 then move an inner tone to the bottom."),
        ToolField.Choice(VoicingKey, "Voicing", Voicings[0].Words, [.. Voicings.Select(voicing => voicing.Words)]).WithKeys(VoicingKeys),
        ToolField.Number(OctaveKey, "Root octave", 3, 0, HighestOctave).Explained("Middle C is C4.").ShownOnlyWhen(values => values.Text(VoicingKey) != Voicings[0].Words),
        ToolField.Choice(LabelKey, "Write above the beat", NameLabel, NameLabel, RomanLabel, NoLabel).WithKeys(LabelKeys),
        FollowMaps.Field(MapKinds.Chords).Explained("Each beat gets the chord of the song map at its own place. Where the map has no chord yet, the chord of this window counts."),
    ];

    /// <summary>Builds the chord on the selected beats, as one undo step. A success message names the beats that were skipped.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values)
    {
        var specOf = SpecOfEachBeat(screen, values);
        var bars = ScaleRemapTool.TouchedBars(screen);
        bool useFlats = SongKey(screen.Score, bars).UseFlats;
        Func<Beat, string>? labelOfEachBeat = values.Text(LabelKey) switch
        {
            NameLabel => beat => ChordLabel.Name(AsWritten(specOf(beat), beat), useFlats),
            RomanLabel => NumeralOfEachBar(screen.Score, bars, specOf, useFlats),
            _ => null,
        };
        return screen.Apply(new ChordBuilderCommand(screen.Selection.Items, Read(screen, values)) { LabelOf = labelOfEachBeat, SpecOf = specOf });
    }

    /// <summary>The chord of each beat: the one of the song map where the tool follows it, in the voicing and octave of the window, else the chord of the window.</summary>
    private static Func<Beat, ChordSpec> SpecOfEachBeat(EditorScreen screen, ToolValues values)
    {
        var own = Read(screen, values);
        var harmony = HarmonySource.Of(screen, values, default);
        return beat => harmony.MapChordAt(HarmonySource.PlaceOf(beat)) is { } mark
            ? mark.Chord with { Voicing = own.Voicing, RootOctave = own.RootOctave }
            : own;
    }

    /// <summary>
    /// The spec with the voicing that the chord written on the beat shows, which its name follows: not always the chosen one. The bass the spec asks
    /// for lies lowest in a close layout; with an inner tone lowest the chord is a drop voicing.
    /// </summary>
    private static ChordSpec AsWritten(ChordSpec spec, Beat beat)
    {
        int lowest = beat.Notes.Min(note => (int)note.RealValue);
        bool hasBassLowest = KeyNames.Modulo(lowest, MusicLimits.SemitonesPerOctave) == ChordVoicings.BassClass(spec);
        return spec with { Voicing = hasBassLowest ? ChordVoicing.Close : ChordVoicing.Drop2 };
    }

    /// <summary>
    /// The Roman numeral above each beat, counted in the key of its bar. A song written in minor counts from the minor key's first note (Am is "i" in A minor),
    /// as "Song key" does.
    /// </summary>
    private static Func<Beat, string> NumeralOfEachBar(Score score, List<int> bars, Func<Beat, ChordSpec> specOf, bool useFlats)
    {
        var scales = new SongScales(score);
        // Read before the command writes, so that a redo names the same numerals.
        bars.ForEach(bar => scales.At(bar));
        return beat => ChordLabel.Roman(AsWritten(specOf(beat), beat), scales.At((int)beat.Voice.Bar.Index), useFlats);
    }

    /// <summary>The sentence under the settings: the chord's name and how many selected beats can get it.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        var spec = Read(screen, values);
        string problem = spec.Problem();
        if (problem.Length > 0)
        {
            return problem;
        }

        var beats = new List<Beat>();
        problem = ChordWriting.CollectBeats(screen.Score, screen.Selection.Items, beats);
        if (problem.Length > 0)
        {
            return problem;
        }

        var shapes = new ShapeCache();
        int playable = 0;
        string fallback = "";
        var specOf = SpecOfEachBeat(screen, values);
        bool useFlats = SongKey(screen.Score, ScaleRemapTool.TouchedBars(screen)).UseFlats;
        var names = new List<string>();
        foreach (var beat in beats)
        {
            var beatSpec = specOf(beat);
            if (ChordWriting.PlaceOn(beat, beatSpec, out var usedVoicing, shapes) is null)
            {
                continue;
            }

            playable++;
            // The first beat with a chord names it: the name follows the voicing that was used.
            string beatName = ChordLabel.Name(beatSpec with { Voicing = usedVoicing }, useFlats);
            if (!names.Contains(beatName) && (names.Count == 0 || beatSpec != spec))
            {
                names.Add(beatName);
            }

            if (fallback.Length == 0)
            {
                fallback = FallbackNote(spec.Voicing, usedVoicing);
            }
        }

        string name = names.Count == 0 ? ChordLabel.Name(spec, useFlats) : Counts.Listed(names);
        string skipped = playable < beats.Count ? $", {beats.Count - playable} cannot be played there" : "";
        return $"{playable} {(playable == 1 ? "beat becomes" : "beats become")} {name}{(fallback.Length > 0 ? " " + fallback : "")}{skipped}.";
    }

    /// <summary>"(as Guitar shape: Drop 3 cannot be played here)" when the chord was written in another voicing than the chosen one; "" when it was written as chosen.</summary>
    internal static string FallbackNote(ChordVoicing chosen, ChordVoicing used)
    {
        if (chosen == used)
        {
            return "";
        }

        string WordsOf(ChordVoicing voicing) => Array.Find(Voicings, entry => entry.Voicing == voicing).Words;
        return $"(as {WordsOf(used)}: {WordsOf(chosen)} cannot be played here)";
    }

    private static ChordSpec Read(EditorScreen screen, ToolValues values)
    {
        string rootText = values.Text(RootKey);
        int root = rootText == ScaleRemapTool.SongKeyChoice ? DiatonicStep.SongRoot(screen.Score, ScaleRemapTool.TouchedBars(screen)) : Array.IndexOf(ScaleRemapTool.RootChoices, rootText) - 1;
        string bassText = values.Text(BassKey);
        return new ChordSpec(root, ChordQualities.Find(values.Text(QualityKey)) ?? ChordQualities.All[0])
        {
            OmitRoot = values.Flag(OmitRootKey),
            OmitThird = values.Flag(OmitThirdKey),
            OmitFifth = values.Flag(OmitFifthKey),
            Added = values.Text(AddedKey),
            Bass = bassText == RootAsBass ? null : Array.IndexOf(ScaleRemapTool.RootChoices, bassText) - 1,
            Inversion = values.Int(InversionKey),
            Voicing = Array.Find(Voicings, voicing => voicing.Words == values.Text(VoicingKey)).Voicing,
            RootOctave = values.Int(OctaveKey),
        };
    }

    /// <summary>The song's key as a chord tool uses it: the note of its major key (0-11) and whether its notes are written with flats.</summary>
    internal static (int Class, bool UseFlats) SongKey(Score score, IReadOnlyCollection<int>? touchedBars = null)
    {
        var key = DiatonicStep.KeyOfSong(score, touchedBars);
        return (key.Class, key.Signature < 0);
    }

    /// <summary>A chord name is spelled with the sharps or flats of its own bar; a bar without either follows the song's key.</summary>
    internal static bool UsesFlatsAt(Bar bar, bool songUsesFlats) => (int)bar.MasterBar.KeySignature == 0 ? songUsesFlats : KeySpelling.UsesFlats(bar);
}
