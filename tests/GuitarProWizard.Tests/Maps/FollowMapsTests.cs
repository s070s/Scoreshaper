using System.Text.RegularExpressions;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Maps;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Maps;

/// <summary>The setting Follow the maps: which maps a tool follows, what it takes from them, and that no tool is forgotten.</summary>
[Collection(AlphaTabCollection.Name)]
public partial class FollowMapsTests
{
    private const MapKinds All = MapKinds.Scale | MapKinds.Chords | MapKinds.Tempo | MapKinds.TimeSignature | MapKinds.Sections;

    private static readonly int[] TonesOfC = [0, 4, 7];
    private static readonly int[] TonesOfFSharp = [6, 10, 1];
    private static readonly ScaleChoice CMajor = new(ScaleTable.Find("Major")!, 0);
    private static readonly ScaleChoice EFlatMajor = new(ScaleTable.Find("Major")!, 3);

    /// <summary>C D E F in both bars; the scale of the map is C major in bar 1 and Eb major in bar 2.</summary>
    private static EditorScreen TwoScales(string bar = "3.5 0.4 2.4 3.4", string secondBar = "")
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"A\" :4 {bar} | {(secondBar.Length > 0 ? secondBar : bar)} |"), "", SongPlace.New, [], []));
        Assert.True(screen.Apply(new SetMapScaleCommand(default, CMajor)).Success);
        Assert.True(screen.Apply(new SetMapScaleCommand(new MapPlace(1, 0), EFlatMajor)).Success);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);
        return screen;
    }

    private static List<int> Pitches(EditorScreen screen, int bar) =>
        [.. screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats.SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue)];

    private static ToolValues Values(IReadOnlyList<ToolField> fields, MapKinds follow, params (string Key, string Text)[] changes) =>
        changes.Aggregate(ToolValues.Defaults(fields).With(FollowMaps.Key, FollowMaps.TextOf(follow)), (values, change) => values.With(change.Key, change.Text));

    private static ToolField FieldOf(EditorTool tool) => tool.Fields.Single(field => field.Key == FollowMaps.Key);

    private static bool IsIn(ScaleChoice scale, int pitch) => scale.Scale.Contains(scale.Root, pitch);

    [Fact]
    public void EachValue_ComesFromItsMapWhenItIsTicked_ElseFromTheTool()
    {
        var score = TestSongs.FromAlphaTex("\\tempo 90 . \\section \"Verse\" \\ts 3 4 :4 3.5 {ch \"F\"} 3.5 3.5 |");
        Assert.True(new SetMapScaleCommand(default, EFlatMajor).Apply(score).Success);
        var map = SongMap.Read(score);
        var own = BarChords.Parse("G");
        var ownMeter = new MapMeter(0, 7, 8);

        for (var followed = MapKinds.None; followed <= All; followed++)
        {
            var source = new HarmonySource(map, followed, _ => CMajor, _ => own);

            Assert.Equal(followed.HasFlag(MapKinds.Scale) ? EFlatMajor : CMajor, source.At(default).Scale);
            Assert.Equal(followed.HasFlag(MapKinds.Chords) ? 5 : 7, source.At(default).Chord!.Root);
            Assert.Equal(followed.HasFlag(MapKinds.Tempo) ? 90 : 120, source.TempoAt(default, 120));
            Assert.Equal(followed.HasFlag(MapKinds.TimeSignature) ? 3 : 7, source.MeterAt(0, ownMeter).Beats);
            Assert.Equal(followed.HasFlag(MapKinds.Sections) ? "Verse" : null, source.SectionAt(0)?.Name);
        }
    }

    [Fact]
    public void WhereATickedMapSaysNothing_TheToolCounts()
    {
        var own = BarChords.Parse("G");
        var source = new HarmonySource(SongMap.Read(TestSongs.FromAlphaTex(":4 3.5 3.5 3.5 {ch \"F\"} 3.5 |")), All, _ => CMajor, _ => own);

        Assert.Equal((CMajor, own), source.At(default));
        Assert.Equal(5, source.At(new MapPlace(0, 1920)).Chord!.Root);
        Assert.Equal([7, 5], source.ChordsIn(0, 1).Select(chord => chord!.Root));
        Assert.Null(source.SectionAt(0));
    }

    [Fact]
    public void SavedSettingsWithoutTheKey_HaveNoTick_AndANewToolStartsWithItsOwnTicks()
    {
        var ostinato = EditorTools.Registry.ForAction(EditorAction.Ostinato)!;
        var old = ToolValues.Defaults(ostinato.Fields).SavedTexts(ostinato.Fields);
        old.Remove(FollowMaps.Key);

        Assert.Equal(MapKinds.None, FollowMaps.Read(ToolValues.Merge(ostinato.Fields, old)));
        Assert.Equal(MapKinds.Scale | MapKinds.Chords, FollowMaps.Read(ToolValues.Merge(ostinato.Fields, null)));
        var chords = ToolValues.Defaults(ostinato.Fields).With(FollowMaps.Key, "chords");
        Assert.Equal("chords", ToolValues.Merge(ostinato.Fields, chords.SavedTexts(ostinato.Fields)).Text(FollowMaps.Key));
        Assert.NotEqual("", FieldOf(ostinato).Problem("tempo"));
    }

    [Fact]
    public void Generators_StartWithEveryTick_AndEveryOtherToolWithNone()
    {
        string[] generators = ["ostinato", "random-pattern", "euclid-pattern", "polymeter", "polyrhythm", "chord-progression"];
        foreach (var tool in EditorTools.Registry.All.Where(tool => tool.Fields.Any(field => field.Key == FollowMaps.Key)))
        {
            var field = FieldOf(tool);
            Assert.Equal(generators.Contains(tool.Id) ? string.Join(' ', field.ChoiceKeys!) : "", field.Default);
        }

        Assert.All(generators, id => Assert.Contains(EditorTools.Registry.ForId(id)!.Fields, field => field.Key == FollowMaps.Key));
    }

    /// <summary>Tools with a scale, chord, tempo or time signature setting that have no ticks, each with the reason.</summary>
    private static readonly Dictionary<string, string> Reasons = new()
    {
        ["build-chord"] = "The chord is an interval pattern built on the note itself.",
        ["stretch-to-tempo"] = "It gives the music the length it had at another tempo, always against the tempo of the song.",
        ["tempo"] = "It writes the tempo of the song, so it makes the map.",
        ["tempo-ramp"] = "It writes the tempo of the song, so it makes the map.",
        ["time-signature-from-bar"] = "It writes the time signature, so it makes the map.",
        ["key-signature-from-bar"] = "It writes the key signature, which follows the scale of the map.",
        ["select-by-criteria"] = "Keyswitch is a playing technique, not a key.",
        ["keyswitch"] = "Keyswitch is a playing technique, not a key.",
        ["computer-keyboard-velocity"] = "The key is one of the computer keyboard.",
    };

    [GeneratedRegex("scale|key|chord|tempo|bpm|signature|meter|beats in a bar", RegexOptions.IgnoreCase)]
    private static partial Regex MapWords();

    [Fact]
    public void EveryToolWithASettingOfAMap_HasTheTicks_OrAReason()
    {
        var users = EditorTools.Registry.All.Where(tool => tool.Fields.Any(field => field.Key != FollowMaps.Key && MapWords().IsMatch($"{field.Key} {field.Label}"))).ToList();
        var forgotten = users.Where(tool => tool.Fields.All(field => field.Key != FollowMaps.Key) && !Reasons.ContainsKey(tool.Id)).Select(tool => tool.Id);

        Assert.Empty(forgotten);
        // A reason that no tool needs any more goes.
        Assert.Empty(Reasons.Keys.Except(users.Where(tool => tool.Fields.All(field => field.Key != FollowMaps.Key)).Select(tool => tool.Id)));
        // A tool with a scale setting can follow the scale.
        var withScale = EditorTools.Registry.All.Where(tool => tool.Fields.Any(field => ScaleCatalog.IsScaleList(field.CurrentChoices())));
        Assert.All(withScale, tool => Assert.Contains("scale", FieldOf(tool).ChoiceKeys!));
    }

    [Fact]
    public void TransposeInScale_UsesTheScaleOfEachNote_AndUntickedTheOneOfTheWindow()
    {
        var followed = TwoScales();
        Assert.True(DiatonicTransposeTool.Run(followed, Values(DiatonicTransposeTool.Fields, MapKinds.Scale, ("steps", "2"), ("root", "C"), ("scale", "Major"))).Success);
        Assert.Equal([52, 53, 55, 57], Pitches(followed, 0));
        // C D E F in Eb major: E is no note of it and goes up to F first.
        Assert.Equal([51, 53, 56, 56], Pitches(followed, 1));

        var own = TwoScales();
        Assert.True(DiatonicTransposeTool.Run(own, Values(DiatonicTransposeTool.Fields, MapKinds.None, ("steps", "2"), ("root", "C"), ("scale", "Major"))).Success);
        Assert.Equal(Pitches(own, 0), Pitches(own, 1));
    }

    [Fact]
    public void HarmonizeAndMirror_UseTheScaleOfEachNote()
    {
        var harmonized = TwoScales("3.5 0.4 3.4 0.3");
        var values = Values(HarmonizeTool.Fields, MapKinds.Scale, ("scale", "Major"), ("root", "C"));
        Assert.Contains("in the scales of the song map", HarmonizeTool.Preview(harmonized, values));
        Assert.True(HarmonizeTool.Run(harmonized, values).Success);
        Assert.Contains(52, Pitches(harmonized, 0));
        Assert.Contains(51, Pitches(harmonized, 1));
        Assert.DoesNotContain(52, Pitches(harmonized, 1));

        var mirrored = TwoScales();
        Assert.True(InvertTool.Run(mirrored, Values(InvertTool.Fields, MapKinds.Scale, ("mode", "Diatonic"), ("scale", "Major"), ("root", "C"))).Success);
        Assert.Equal([48, 47, 45, 43], Pitches(mirrored, 0));
        Assert.All(Pitches(mirrored, 1), pitch => Assert.True(IsIn(EFlatMajor, pitch)));
    }

    [Fact]
    public void RemapTrillAndRandomize_UseTheScaleOfEachNote()
    {
        var remapped = TwoScales();
        Assert.True(ScaleRemapTool.Run(remapped, Values(ScaleRemapTool.Fields, MapKinds.Scale, ("sourceScale", "Major"), ("sourceRoot", "C"))).Success);
        Assert.Equal([48, 50, 52, 53], Pitches(remapped, 0));
        Assert.Equal([51, 53, 55, 56], Pitches(remapped, 1));

        var trilled = TwoScales();
        Assert.True(TrillTool.Run(trilled, Values(TrillTool.Fields, MapKinds.Scale, ("scale", "Major"), ("root", "C"))).Success);
        int TrillOf(int bar) => (int)trilled.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[1].Notes[0].TrillValue;
        Assert.Equal((52, 51), (TrillOf(0), TrillOf(1)));

        var random = TwoScales();
        Assert.True(RandomizeTool.Run(random, Values(RandomizeTool.Fields, MapKinds.Scale, ("velocityOn", "false"), ("pitchOn", "true"), ("pitchUnit", "Scale steps"), ("scale", "Major"), ("root", "C"),
            ("pitch", "5"))).Success);
        Assert.All(Pitches(random, 0), pitch => Assert.True(IsIn(CMajor, pitch)));
        Assert.Contains(Pitches(random, 1), pitch => !IsIn(CMajor, pitch));
    }

    [Fact]
    public void AHeldNote_KeepsOnePitchOverAScaleChange()
    {
        var screen = TwoScales("3.5 3.5 3.5 2.4", "-.4 3.5 3.5 3.5");

        Assert.True(DiatonicTransposeTool.Run(screen, Values(DiatonicTransposeTool.Fields, MapKinds.Scale, ("steps", "1"), ("root", "C"), ("scale", "Major"))).Success);

        Assert.Equal((53, 53), (Pitches(screen, 0)[3], Pitches(screen, 1)[0]));
        Assert.NotNull(screen.Score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Notes[0].TieOrigin);
    }

    [Fact]
    public void Ostinato_TakesTheChordOfEachNote_AndTheScaleOfEachBar()
    {
        const string song = "\\title \"T\" . \\track \"A\" :4 3.5 {ch \"C\"} 0.4 2.4 3.4 | r {ch \"C\"} r r {ch \"F\"} r |";
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);

        Assert.Contains("on the chords C C F", OstinatoTool.Preview(screen, Values(OstinatoTool.Fields, MapKinds.Chords, ("root", "C"))));
        Assert.True(OstinatoTool.Run(screen, Values(OstinatoTool.Fields, MapKinds.Chords, ("root", "C"))).Success);
        // From beat 3 on three steps up, to F.
        Assert.Equal([48, 50, 57, 59], Pitches(screen, 1));

        var scales = TwoScales();
        Assert.True(OstinatoTool.Run(scales, Values(OstinatoTool.Fields, MapKinds.Scale, ("root", "C"))).Success);
        Assert.Equal([48, 50, 52, 53], Pitches(scales, 0));
        Assert.Equal([51, 53, 55, 56], Pitches(scales, 1));
    }

    [Fact]
    public void RandomPattern_UsesTheScaleAndTheChordOfEachNote()
    {
        var screen = TwoScales();
        Assert.True(RandomPatternTool.Run(screen, Values(RandomPatternTool.Fields, MapKinds.Scale, ("density", "100"), ("scale", "Major"), ("root", "C"))).Success);
        Assert.All(Pitches(screen, 0), pitch => Assert.True(IsIn(CMajor, pitch)));
        Assert.All(Pitches(screen, 1), pitch => Assert.True(IsIn(EFlatMajor, pitch)));
        Assert.Contains(Pitches(screen, 1), pitch => !IsIn(CMajor, pitch));

        var chords = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . :2 3.5 {ch \"C\"} 3.5 {ch \"F#\"} |"), "", SongPlace.New, [], []));
        chords.Selection.SelectBars(chords.Score, 0, 0, 0, 0);
        Assert.True(RandomPatternTool.Run(chords, Values(RandomPatternTool.Fields, MapKinds.Chords, ("density", "100"), ("longest", "1"), ("source", "Chord tones only"))).Success);
        var pitches = Pitches(chords, 0);
        int half = pitches.Count / 2;
        Assert.All(pitches.Take(half), pitch => Assert.Contains(pitch % 12, TonesOfC));
        Assert.All(pitches.Skip(half), pitch => Assert.Contains(pitch % 12, TonesOfFSharp));
    }

    [Theory]
    [InlineData("euclid-pattern", "pitch")]
    [InlineData("polymeter", "pitch")]
    [InlineData("polyrhythm", "pitchA")]
    public void RhythmGenerators_PutEachHitOnTheNearestNoteOfTheScale_AndUntickedOnTheTypedPitch(string id, string pitchKey)
    {
        var tool = EditorTools.Registry.ForId(id)!;
        var followed = TwoScales();
        Assert.True(tool.Run(followed, Values(tool.Fields, MapKinds.Scale, (pitchKey, "E3"))).Success);
        Assert.Equal(52, Assert.Single(Pitches(followed, 0).Distinct()));
        Assert.Equal(51, Assert.Single(Pitches(followed, 1).Distinct()));

        var own = TwoScales();
        Assert.True(tool.Run(own, Values(tool.Fields, MapKinds.None, (pitchKey, "E3"))).Success);
        Assert.Equal(52, Assert.Single(Pitches(own, 1).Distinct()));
    }

    [Fact]
    public void ChordProgression_CountsItsNumeralsInTheScaleOfEachChord()
    {
        var screen = TwoScales();
        var values = Values(ProgressionTool.Fields, MapKinds.Scale, ("chords", "I"), ("scale", "Major"), ("root", "C"));

        Assert.True(ProgressionTool.Run(screen, values).Success);
        Assert.Equal(["C", "Eb"], ChordNames(screen));

        var own = TwoScales();
        Assert.True(ProgressionTool.Run(own, values.With(FollowMaps.Key, "")).Success);
        Assert.Equal(["C", "C"], ChordNames(own));

        var pentatonic = TwoScales();
        Assert.True(pentatonic.Apply(new SetMapScaleCommand(new MapPlace(1, 0), new ScaleChoice(ScaleTable.Find("Major Pentatonic")!, 0))).Success);
        Assert.Contains("needs a scale of seven notes", ProgressionTool.Run(pentatonic, values).Message);
    }

    private static List<string> ChordNames(EditorScreen screen) =>
        [.. screen.Score.Tracks[0].Staves[0].Bars.Select(bar => bar.Voices[0].Beats[0].Chord?.Name ?? "")];

    [Fact]
    public void ChordBuilder_WritesTheChordOfTheMapOnEachBeat()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . :2 3.5 3.5 {ch \"Am\"} | 3.5 {ch \"F\"} 3.5 |"), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);
        var values = Values(ChordBuilderTool.Fields, MapKinds.Chords, ("root", "G"));

        Assert.Equal("4 beats become G, Am and F.", ChordBuilderTool.Preview(screen, values));
        Assert.True(ChordBuilderTool.Run(screen, values).Success);
        var names = screen.Score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).Select(beat => beat.Chord?.Name);
        Assert.Equal(["G", "Am", "F", "F"], names);

        Assert.True(screen.Undo().Success);
        Assert.True(ChordBuilderTool.Run(screen, values.With(FollowMaps.Key, "")).Success);
        Assert.Equal(["G", "G"], ChordNames(screen));
    }

    [Fact]
    public void PatternLibrary_MovesEachNoteIntoTheScaleOfItsPlace()
    {
        var screen = TwoScales();
        var motif = new PatternNotes(7680, false, 0, "Major", [new PatternStep(0, 960, [48]), new PatternStep(3840, 960, [48])]);
        var pattern = new LibraryPattern("P", "", PatternKinds.Notes, new Dictionary<string, string>(), motif);
        var start = new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), null);

        Assert.True(screen.Apply(new InsertPatternCommand(pattern, [start], null) { MapScaleAt = (place, ticks) => place.Bar == 0 && ticks >= 3840 ? EFlatMajor : CMajor }).Success);

        Assert.Equal((48, 51), (Pitches(screen, 0)[0], Pitches(screen, 1)[0]));
        string insert = PatternLibraryTool.Fields[0].Default;
        Assert.True(FieldOf(EditorTools.Registry.ForId("pattern-library")!).IsShown(ToolValues.Defaults(PatternLibraryTool.Fields).With("action", insert)));
    }
}
