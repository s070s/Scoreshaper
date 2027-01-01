using System.Globalization;
using System.Text;
using AlphaTab.Model;
using AlphaTab.Platform;
using AlphaTab.Rendering.Utils;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>
/// SS-ED3-WRITER-PROBE: which stage 3 rows alphaTab 1.8.4's Guitar Pro writer stores. Every row of the 182 is either probed (the change is made on a small
/// generated song, the song is written as .gp, reopened with the app's reader and compared), or listed as "not a file row" (pure app screen, export or
/// print), or listed as "no field" (the alphaTab model has no place for it, so nothing can be set or saved). The result is a Markdown table and a gap list
/// in the temporary folder; a lost row does not fail the test, only a row without a plan does.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3WriterProbeTests
{
    private const string Absent = "-";
    private const int BeatsPerBar = 4;
    private const int FirstFret = 5;
    private const int FretStep = 2;
    private const int ProbeString = 3;
    private const int Decimals = 3;
    private const int ExpectedRowCount = 182;
    private const int MostGapsShownPerRow = 3;
    private const string ReportName = "ss-ed3-writer-probe.md";

    // How the writer keeps each row; a row in none of the three lists is not stored at all. BAR-025 (pickup) is in none: the probe
    // marks a full bar as a pickup, and the reader takes that mark away (FullPickupFixer).
    private static readonly string[] RowsStored =
    [
        "FIL-024", "TRK-029", "NOT-025", "EDT-023", "RHY-007", "RHY-009",
        "RHY-011", "RHY-012", "RHY-015", "RHY-020", "BAR-021", "BAR-026",
        "REP-003", "REP-004", "VOI-001", "VOI-004", "VOI-005", "VOI-007",
        "VOI-011", "EXP-007", "TXT-028", "LAY-013", "LAY-018", "LAY-033",
        "LAY-040", "LAY-066",
    ];

    private static readonly string[] RowsRounded =
    [
        "TRK-011", "EDT-024", "EDT-032", "RHY-021", "EXP-001",
    ];

    private static readonly string[] RowsStoredInPart =
    [
        "SET-012", "TRK-012", "TRK-016", "TRK-023", "TRK-032", "TRK-033",
        "NOT-026", "BAR-007", "BAR-010", "BAR-012", "BAR-019", "BAR-020",
        "BAR-022", "BAR-030", "BAR-032", "REP-002", "REP-006", "REP-010",
        "EXP-010", "EXP-011", "EXP-013", "EXP-015", "EXP-016", "EXP-019",
        "EXP-024", "LAY-019", "LAY-025", "LAY-037", "LAY-041", "LAY-042",
        "LAY-051", "LAY-061", "VIE-023",
    ];
    private const string NoFieldReason = "alphaTab 1.8.4 has no field for it (Score, Staff, Bar, Beat, Note and RenderStylesheet were checked)";
    private const string SkipOrAppOnly = "Skip the row (settled E3-0473), or build it as an app-only look kept in a ScoreShaper settings file beside the song; the .gp keeps nothing";
    private const string PrintOnly = "Keep it only for ScoreShaper's own sheet and PDF (setting saved beside the song); the .gp has no place, or skip the row";
    private const string SkipMark = "Do not build the write: skip the row, or show it on screen and in the PDF only";
    private const string WarnOnSave = "Build the kept part; the save check warns about the rest in 'What a Guitar Pro save keeps' as in stage 2";

    private static readonly int[] HighToLowStandard = [64, 59, 55, 50, 45, 40];
    private static readonly int[] BanjoOpenG = [62, 59, 55, 50, 67];
    private static readonly Color Red = new(255, 0, 0, 255);

    /// <summary>One change: how it is put into the song, and how it is read (as one short text).</summary>
    private sealed record Probe(string Tag, int BarCount, Action<IReadOnlyList<Bar>>? ApplyBars, Func<IReadOnlyList<Bar>, string>? ReadBars, Action<Score>? ApplyScore, Func<Score, string>? ReadScore, bool OwnTrack = false);

    private static Probe OnBars(string tag, int count, Action<IReadOnlyList<Bar>> apply, Func<IReadOnlyList<Bar>, string> read) => new(tag, count, apply, read, null, null);

    private static Probe OnBar(string tag, Action<Bar> apply, Func<Bar, string> read) => OnBars(tag, 1, bars => apply(bars[0]), bars => read(bars[0]));

    private static Probe OnSong(string tag, Action<Score> apply, Func<Score, string> read) => new(tag, 0, null, null, apply, read);

    private static Probe OnTrack(string tag, Action<Track> apply, Func<Track, string> read) =>
        new(tag, 0, null, null, score => apply(TrackOf(score, tag)!), score => TrackOf(score, tag) is { } track ? read(track) : Absent, OwnTrack: true);

    private static Track? TrackOf(Score score, string name) => score.Tracks.FirstOrDefault(track => track.Name == name);

    // ---- reading helpers (same style as the stage 2 probe) ----

    private static List<Beat> Beats(Bar bar) => [.. bar.Voices[0].Beats.Where(beat => beat.GraceType == GraceType.None)];

    private static Note NoteAt(Bar bar, int beat) => Beats(bar)[beat].Notes[0];

    private static string Named<T>(T value) where T : struct, Enum => value.ToString() == "None" ? Absent : value.ToString();

    private static string Flag(bool on) => on ? "on" : Absent;

    private static string Number(double value) => Math.Round(value, Decimals).ToString(CultureInfo.InvariantCulture);

    private static string Text(string? text) => string.IsNullOrEmpty(text) ? Absent : text;

    private static string Rgb(Color? color) => color == null ? Absent : $"{Number(color.R)},{Number(color.G)},{Number(color.B)},{Number(color.A)}";

    // ---- building the song ----

    private static Bar AddBar(Staff staff, bool withNotes)
    {
        var bar = new Bar();
        var voice = new Voice();
        staff.AddBar(bar);
        bar.AddVoice(voice);
        for (int index = 0; index < BeatsPerBar; index++)
        {
            var beat = new Beat { Duration = Duration.Quarter };
            if (withNotes)
            {
                beat.AddNote(new Note { String = ProbeString, Fret = FirstFret + (index * FretStep) });
            }

            voice.AddBeat(beat);
        }

        return bar;
    }

    private static Track NewTrack(string name)
    {
        var track = new Track { Name = name, ShortName = name[..3].ToLowerInvariant() };
        var staff = new Staff { StringTuning = new Tuning("Standard", [.. HighToLowStandard.Select(pitch => (double)pitch)], true), ShowTablature = true };
        track.AddStaff(staff);
        return track;
    }

    private static void FillStaff(Score score, Staff staff)
    {
        foreach (var unused in score.MasterBars)
        {
            AddBar(staff, withNotes: true);
        }
    }

    private static Track AddProbeTrack(Score score, string name)
    {
        var track = NewTrack(name);
        score.AddTrack(track);
        FillStaff(score, track.Staves[0]);
        return track;
    }

    private sealed record BuiltSong(Score Score, int[] MasterBarOfProbe, string[] Baseline);

    private static string SafeRead(Func<string> read)
    {
        try
        {
            return read();
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return $"read failed: {error.GetType().Name}";
        }
    }

    private static BuiltSong Build(IReadOnlyList<Probe> probes)
    {
        var score = new Score();
        var guitar = NewTrack("Guitar");
        score.AddTrack(guitar);

        var masterOfProbe = new int[probes.Count];
        var baseline = new string[probes.Count];
        for (int index = 0; index < probes.Count; index++)
        {
            var probe = probes[index];
            masterOfProbe[index] = -1;
            if (probe.BarCount == 0)
            {
                continue;
            }

            var bars = new List<Bar>();
            for (int barIndex = 0; barIndex < probe.BarCount; barIndex++)
            {
                var master = new MasterBar();
                score.AddMasterBar(master);
                masterOfProbe[index] = barIndex == 0 ? (int)master.Index : masterOfProbe[index];
                bars.Add(AddBar(guitar.Staves[0], withNotes: true));
            }

            baseline[index] = SafeRead(() => probe.ReadBars!(bars));
            probe.ApplyBars!(bars);
        }

        score.MasterBars[0].TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = 120, IsLinear = false, RatioPosition = 0 });
        for (int index = 0; index < probes.Count; index++)
        {
            var probe = probes[index];
            if (probe.ApplyScore == null)
            {
                continue;
            }

            if (probe.OwnTrack)
            {
                AddProbeTrack(score, probe.Tag);
            }

            baseline[index] = SafeRead(() => probe.ReadScore!(score));
            probe.ApplyScore(score);
        }

        score.Finish(ScoreReader.CreateAlphaTabSettings());
        return new BuiltSong(score, masterOfProbe, baseline);
    }

    private static string Read(Probe probe, Score score, int masterBar)
    {
        if (probe.ReadScore != null)
        {
            return SafeRead(() => probe.ReadScore(score));
        }

        var bars = score.Tracks[0].Staves[0].Bars;
        if (masterBar < 0 || masterBar + probe.BarCount > bars.Count)
        {
            return Absent;
        }

        return SafeRead(() => probe.ReadBars!([.. bars.Skip(masterBar).Take(probe.BarCount)]));
    }

    // ---- save and reopen; a writer crash is narrowed down by halving the list until the one probe that crashes is found ----

    private sealed record Result(string Tag, string Baseline, string Before, string After, string? Error);

    private static List<Result> Run(IReadOnlyList<Probe> probes)
    {
        try
        {
            var built = Build(probes);
            var before = probes.Select((probe, index) => Read(probe, built.Score, built.MasterBarOfProbe[index])).ToList();
            var reopened = ScoreReader.Load(GuitarProWriter.ToBytes(built.Score));
            return [.. probes.Select((probe, index) => new Result(probe.Tag, built.Baseline[index], before[index], Read(probe, reopened, built.MasterBarOfProbe[index]), null))];
        }
        catch (Exception error) when (error is not OutOfMemoryException && probes.Count > 1)
        {
            int half = probes.Count / 2;
            return [.. Run([.. probes.Take(half)]), .. Run([.. probes.Skip(half)])];
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return [new Result(probes[0].Tag, string.Empty, string.Empty, string.Empty, $"{error.GetType().Name}: {error.Message}")];
        }
    }

    private enum Verdict
    {
        Kept,
        Rounded,
        Lost,
        NoEffect,
        WriterError,
    }

    private static Verdict VerdictOf(Result result)
    {
        if (result.Error != null)
        {
            return Verdict.WriterError;
        }

        if (result.Before == result.Baseline)
        {
            return Verdict.NoEffect;
        }

        if (result.Before == result.After)
        {
            return Verdict.Kept;
        }

        return result.After == result.Baseline ? Verdict.Lost : Verdict.Rounded;
    }

    // ---- the probes: voices and colours ----

    private static void AddVoices(Bar bar, int total, bool withNotes)
    {
        for (int index = 1; index < total; index++)
        {
            var voice = new Voice();
            bar.AddVoice(voice);
            for (int beatIndex = 0; beatIndex < BeatsPerBar; beatIndex++)
            {
                var beat = new Beat { Duration = Duration.Quarter };
                if (withNotes)
                {
                    beat.AddNote(new Note { String = ProbeString + index, Fret = FirstFret + (index * FretStep) });
                }

                voice.AddBeat(beat);
            }
        }
    }

    private static string VoiceText(Bar bar) => string.Join(" ; ", bar.Voices.Select((voice, index) =>
        $"v{index + 1}: {voice.Beats.Count} beats, {voice.Beats.Count(beat => beat.Notes.Count > 0)} with notes, first fret {(voice.Beats.Count > 0 && voice.Beats[0].Notes.Count > 0 ? Number(voice.Beats[0].Notes[0].Fret) : Absent)}"));

    private static IEnumerable<Probe> Voices()
    {
        foreach (int total in new[] { 2, 3, 4 })
        {
            yield return OnBar($"voices: {total} voices on one staff", bar => AddVoices(bar, total, withNotes: true), VoiceText);
        }

        yield return OnBar("voice rests: second voice holds only rests", bar => AddVoices(bar, 2, withNotes: false), VoiceText);
        yield return OnBar("voice dynamics: loud in voice 1, soft in voice 2", bar =>
        {
            AddVoices(bar, 2, withNotes: true);
            bar.Voices[0].Beats[0].Dynamics = DynamicValue.FF;
            bar.Voices[1].Beats[0].Dynamics = DynamicValue.PP;
        }, bar => string.Join(" / ", bar.Voices.Select(voice => voice.Beats.Count > 0 ? voice.Beats[0].Dynamics.ToString() : Absent)));
        yield return OnBar("voice colour: voice 2 red", bar =>
        {
            AddVoices(bar, 2, withNotes: true);
            var style = new VoiceStyle();
            style.Colors.Set(VoiceSubElement.Glyphs, Red);
            bar.Voices[1].Style = style;
        }, bar => bar.Voices.Count > 1 ? ColourOf(bar.Voices[1].Style?.Colors, VoiceSubElement.Glyphs) : Absent);
    }

    private static string ColourOf<TKey>(AlphaTab.Collections.IMap<TKey, Color?>? colours, TKey key) => colours != null && colours.Has(key) ? Rgb(colours.Get(key)) : Absent;

    private static IEnumerable<Probe> Colours()
    {
        yield return OnBar("colour: note head red", bar =>
        {
            var style = new NoteStyle();
            style.Colors.Set(NoteSubElement.StandardNotationNoteHead, Red);
            NoteAt(bar, 0).Style = style;
        }, bar => ColourOf(NoteAt(bar, 0).Style?.Colors, NoteSubElement.StandardNotationNoteHead));
        yield return OnBar("colour: beat stem red", bar =>
        {
            var style = new BeatStyle();
            style.Colors.Set(BeatSubElement.StandardNotationStem, Red);
            Beats(bar)[0].Style = style;
        }, bar => ColourOf(Beats(bar)[0].Style?.Colors, BeatSubElement.StandardNotationStem));
        yield return OnBar("colour: bar staff line red", bar =>
        {
            var style = new BarStyle();
            style.Colors.Set(BarSubElement.StandardNotationStaffLine, Red);
            bar.Style = style;
        }, bar => ColourOf(bar.Style?.Colors, BarSubElement.StandardNotationStaffLine));
        yield return OnTrack("colour: track name red", track =>
        {
            var style = new TrackStyle();
            style.Colors.Set(TrackSubElement.TrackName, Red);
            track.Style = style;
        }, track => ColourOf(track.Style?.Colors, TrackSubElement.TrackName));
        yield return OnTrack("colour: whole track red", track => track.Color = Red, track => Rgb(track.Color));
        yield return OnSong("colour: song title text red", score =>
        {
            var style = score.Style ?? new ScoreStyle();
            style.Colors.Set(ScoreSubElement.Title, Red);
            score.Style = style;
        }, score => ColourOf(score.Style?.Colors, ScoreSubElement.Title));
    }

    // ---- notes: heads, accidentals, ornaments, slurs, ties ----

    private static IEnumerable<Probe> Notes()
    {
        var heads = new (string Name, MusicFontSymbol Symbol)[]
        {
            ("crossed", MusicFontSymbol.NoteheadXBlack),
            ("diamond", MusicFontSymbol.NoteheadDiamondBlack),
            ("triangle up", MusicFontSymbol.NoteheadTriangleUpBlack),
            ("square", MusicFontSymbol.NoteheadSquareBlack),
            ("circle with cross", MusicFontSymbol.NoteheadCircleX),
            ("slashed", MusicFontSymbol.NoteheadSlashedBlack1),
            ("plus", MusicFontSymbol.NoteheadPlusBlack),
            ("shape-note round", MusicFontSymbol.NoteShapeRoundBlack),
        };
        foreach (var (name, symbol) in heads)
        {
            yield return OnBar($"notehead: {name}", bar => NoteAt(bar, 0).Style = new NoteStyle { NoteHead = symbol },
                bar => NoteAt(bar, 0).Style?.NoteHead is { } head ? head.ToString() : Absent);
        }

        yield return OnBar("hidden note: note is not shown", bar => NoteAt(bar, 0).IsVisible = false, bar => NoteAt(bar, 0).IsVisible ? Absent : "hidden");
        yield return OnBar("display length: shown as a half note, plays as a quarter", bar => Beats(bar)[0].OverrideDisplayDuration = 1920,
            bar => Beats(bar)[0].OverrideDisplayDuration is { } length ? Number(length) : Absent);

        foreach (var mode in Enum.GetValues<NoteAccidentalMode>().Where(mode => mode != NoteAccidentalMode.Default))
        {
            yield return OnBar($"accidental: {mode}", bar => NoteAt(bar, 0).AccidentalMode = mode, bar => NoteAt(bar, 0).AccidentalMode == NoteAccidentalMode.Default ? Absent : NoteAt(bar, 0).AccidentalMode.ToString());
        }

        foreach (var ornament in Enum.GetValues<NoteOrnament>().Where(ornament => ornament != NoteOrnament.None))
        {
            yield return OnBar($"ornament: {ornament}", bar => NoteAt(bar, 0).Ornament = ornament, bar => Named(NoteAt(bar, 0).Ornament));
        }

        yield return OnBar("slur: legato from beat 1 to beat 2", bar =>
        {
            Beats(bar)[0].IsLegatoOrigin = true;
        }, bar => $"{Flag(Beats(bar)[0].IsLegatoOrigin)},{Flag(Beats(bar)[1].IsLegatoDestination)}");
        yield return OnBar("slur: effect slur over three notes", bar =>
        {
            NoteAt(bar, 0).IsEffectSlurOrigin = true;
            NoteAt(bar, 0).EffectSlurDestination = NoteAt(bar, 2);
            NoteAt(bar, 2).EffectSlurOrigin = NoteAt(bar, 0);
        }, bar => $"{Flag(NoteAt(bar, 0).IsEffectSlurOrigin)},{Flag(NoteAt(bar, 2).IsEffectSlurDestination)}");
        yield return OnBar("tie: to the next note of the same pitch", bar =>
        {
            NoteAt(bar, 1).Fret = NoteAt(bar, 0).Fret;
            NoteAt(bar, 1).IsTieDestination = true;
        }, bar => Flag(NoteAt(bar, 1).IsTieDestination));
        yield return OnBars("tie: across a bar line", 2, bars =>
        {
            NoteAt(bars[1], 0).Fret = NoteAt(bars[0], BeatsPerBar - 1).Fret;
            NoteAt(bars[1], 0).IsTieDestination = true;
        }, bars => Flag(NoteAt(bars[1], 0).IsTieDestination));
    }

    // ---- marks: dynamics, hairpins, fermata, octave lines, pedal ----

    private static string FermataText(MasterBar master)
    {
        var fermata = master.Fermata is { } map && map.Has(0) ? map.Get(0) : null;
        return fermata == null ? Absent : $"{fermata.Type} length {Number(fermata.Length)}";
    }

    private static string BeamGroupText(MasterBar master)
    {
        var groups = master.BeamingRules?.Groups;
        var eighths = groups != null && groups.Has(Duration.Eighth) ? groups.Get(Duration.Eighth) : null;
        return eighths == null ? Absent : string.Join("+", eighths.Select(Number));
    }

    private static IEnumerable<Probe> Marks()
    {
        // F is alphaTab's default dynamic, so it always reads back and cannot be told apart from a lost mark.
        foreach (var value in Enum.GetValues<DynamicValue>().Where(value => value != DynamicValue.F))
        {
            yield return OnBar($"dynamic: {value}", bar => Beats(bar)[1].Dynamics = value, bar => Beats(bar)[1].Dynamics.ToString());
        }

        yield return OnBar("hairpin: crescendo over beats 1 and 2", bar => Beats(bar)[0].Crescendo = Beats(bar)[1].Crescendo = CrescendoType.Crescendo,
            bar => $"{Named(Beats(bar)[0].Crescendo)},{Named(Beats(bar)[1].Crescendo)}");
        yield return OnBar("hairpin: decrescendo over beats 3 and 4", bar => Beats(bar)[2].Crescendo = Beats(bar)[3].Crescendo = CrescendoType.Decrescendo,
            bar => $"{Named(Beats(bar)[2].Crescendo)},{Named(Beats(bar)[3].Crescendo)}");

        foreach (var type in Enum.GetValues<FermataType>())
        {
            yield return OnBar($"fermata: {type} on a note", bar => bar.MasterBar.AddFermata(0, new Fermata { Type = type, Length = 1 }),
                bar => FermataText(bar.MasterBar));
        }

        yield return OnBar("fermata: on a rest", bar =>
        {
            Beats(bar)[3].Notes.Clear();
            bar.MasterBar.AddFermata(0, new Fermata { Type = FermataType.Medium, Length = 1 });
        }, bar => $"{(Beats(bar)[3].Notes.Count == 0 ? "rest" : "note")} {(bar.MasterBar.Fermata != null && bar.MasterBar.Fermata.Has(0) ? "with fermata" : Absent)}");

        foreach (var line in Enum.GetValues<Ottavia>().Where(line => line != Ottavia.Regular))
        {
            yield return OnBar($"octave line: {line} on beat 1", bar => Beats(bar)[0].Ottava = line, bar => Beats(bar)[0].Ottava.ToString());
        }

        yield return OnBar("pedal: sustain down then up", bar =>
        {
            bar.SustainPedals.Add(new SustainPedalMarker { PedalType = SustainPedalMarkerType.Down, RatioPosition = 0, Bar = bar });
            bar.SustainPedals.Add(new SustainPedalMarker { PedalType = SustainPedalMarkerType.Up, RatioPosition = 0.5, Bar = bar });
        }, bar => bar.SustainPedals.Count == 0 ? Absent : string.Join(" ", bar.SustainPedals.Select(marker => $"{marker.PedalType}@{Number(marker.RatioPosition)}")));
    }

    // ---- rhythm: tuplets, beams, stems, slashes ----

    private static void ResetBeats(Bar bar, int count, Duration duration)
    {
        bar.Voices[0].Beats.Clear();
        for (int index = 0; index < count; index++)
        {
            var beat = new Beat { Duration = duration };
            beat.AddNote(new Note { String = ProbeString, Fret = FirstFret + (index % BeatsPerBar * FretStep) });
            bar.Voices[0].AddBeat(beat);
        }
    }

    private static Probe TupletProbe(string name, int numerator, int denominator, int beatCount, Duration duration) =>
        OnBar($"tuplet: {name} {numerator}:{denominator}", bar =>
        {
            ResetBeats(bar, beatCount, duration);
            foreach (var beat in Beats(bar))
            {
                beat.TupletNumerator = numerator;
                beat.TupletDenominator = denominator;
            }
        }, bar => $"{Beats(bar).Count(beat => beat.HasTuplet)} beats at {Number(Beats(bar)[0].TupletNumerator)}:{Number(Beats(bar)[0].TupletDenominator)}");

    private static IEnumerable<Probe> Rhythm()
    {
        yield return TupletProbe("triplet", 3, 2, 3, Duration.Eighth);
        yield return TupletProbe("quintuplet", 5, 4, 5, Duration.Sixteenth);
        yield return TupletProbe("septuplet", 7, 4, 7, Duration.Sixteenth);
        yield return TupletProbe("custom ratio", 5, 3, 5, Duration.Sixteenth);
        yield return TupletProbe("series of two triplets", 3, 2, 6, Duration.Eighth);

        foreach (var mode in Enum.GetValues<BeatBeamingMode>().Where(mode => mode != BeatBeamingMode.Auto))
        {
            yield return OnBar($"beam: {mode} at beat 1", bar =>
            {
                ResetBeats(bar, BeatsPerBar, Duration.Eighth);
                Beats(bar)[0].BeamingMode = mode;
            }, bar => Beats(bar)[0].BeamingMode.ToString());
        }

        yield return OnBar("beam rules: eighth notes grouped 2+2 in the time signature", bar =>
        {
            bar.MasterBar.BeamingRules = new BeamingRules();
            bar.MasterBar.BeamingRules.Groups.Set(Duration.Eighth, [2, 2]);
        }, bar => BeamGroupText(bar.MasterBar));

        yield return OnBar("stem: up", bar => Beats(bar)[0].PreferredBeamDirection = BeamDirection.Up, bar => Beats(bar)[0].PreferredBeamDirection?.ToString() ?? Absent);
        yield return OnBar("stem: down", bar => Beats(bar)[0].PreferredBeamDirection = BeamDirection.Down, bar => Beats(bar)[0].PreferredBeamDirection?.ToString() ?? Absent);
        yield return OnBar("stem: flipped", bar => Beats(bar)[0].InvertBeamDirection = true, bar => Flag(Beats(bar)[0].InvertBeamDirection));

        yield return OnBar("slash: beat marks on beats 1 and 2", bar => Beats(bar)[0].Slashed = Beats(bar)[1].Slashed = true, bar => $"{Flag(Beats(bar)[0].Slashed)},{Flag(Beats(bar)[1].Slashed)}");
    }

    // ---- bars: clefs, barlines, time, key, repeats, pickup, numbers, widths ----

    // alphaTab marks MasterBar.IsDoubleBar obsolete, but its writer still reads it (the writer writes no bar line styles); reflection keeps the warning rule untouched.
    private static System.Reflection.PropertyInfo DoubleBarFlag() => typeof(MasterBar).GetProperty("IsDoubleBar")!;

    private static IEnumerable<Probe> BarsAndClefs()
    {
        string ClefText(Bar bar) => $"{bar.Clef} {bar.ClefOttava}";
        foreach (var clef in new[] { Clef.C3, Clef.C4, Clef.F4, Clef.Neutral })
        {
            yield return OnBar($"clef: {clef}", bar => bar.Clef = clef, ClefText);
        }

        foreach (var (clef, line) in new[] { (Clef.G2, Ottavia._8vb), (Clef.G2, Ottavia._8va), (Clef.F4, Ottavia._8vb), (Clef.G2, Ottavia._15ma) })
        {
            yield return OnBar($"clef: {clef} with octave {line}", bar =>
            {
                bar.Clef = clef;
                bar.ClefOttava = line;
            }, ClefText);
        }

        foreach (var style in Enum.GetValues<BarLineStyle>().Where(style => style != BarLineStyle.Automatic))
        {
            yield return OnBar($"barline: right {style}", bar => bar.BarLineRight = style, bar => bar.BarLineRight.ToString());
        }

        yield return OnBar("barline: left heavy", bar => bar.BarLineLeft = BarLineStyle.Heavy, bar => bar.BarLineLeft.ToString());
        // The writer stores the pickup flag of the first bar only, so the probe sets it there.
        yield return OnSong("pickup: first bar is a pickup", score => score.MasterBars[0].IsAnacrusis = true, score => Flag(score.MasterBars[0].IsAnacrusis));
        yield return OnBar("barline: double bar (the marked-obsolete flag the writer reads)", bar => DoubleBarFlag().SetValue(bar.MasterBar, true), bar => Flag(DoubleBarFlag().GetValue(bar.MasterBar) is true));
        yield return OnBar("free time: bar without a time signature", bar => bar.MasterBar.IsFreeTime = true, bar => Flag(bar.MasterBar.IsFreeTime));
        yield return OnBar("short bar: three beats in four-four", bar => bar.Voices[0].Beats.RemoveAt(BeatsPerBar - 1), bar => $"{bar.Voices[0].Beats.Count} beats in {Number(bar.MasterBar.TimeSignatureNumerator)}/{Number(bar.MasterBar.TimeSignatureDenominator)}");

        foreach (var (numerator, denominator) in new[] { (3, 4), (5, 4), (7, 8), (12, 8), (6, 8), (2, 2), (15, 16), (32, 4), (1, 64) })
        {
            yield return OnBar($"time: {numerator}/{denominator}", bar =>
            {
                bar.MasterBar.TimeSignatureNumerator = numerator;
                bar.MasterBar.TimeSignatureDenominator = denominator;
            }, bar => $"{Number(bar.MasterBar.TimeSignatureNumerator)}/{Number(bar.MasterBar.TimeSignatureDenominator)}");
        }

        yield return OnBar("time: common time 4/4 shown as C", bar => bar.MasterBar.TimeSignatureCommon = true, bar => $"{Number(bar.MasterBar.TimeSignatureNumerator)}/{Number(bar.MasterBar.TimeSignatureDenominator)} common {Flag(bar.MasterBar.TimeSignatureCommon)}");
        yield return OnBar("time: cut time 2/2 shown as C", bar =>
        {
            bar.MasterBar.TimeSignatureNumerator = 2;
            bar.MasterBar.TimeSignatureDenominator = 2;
            bar.MasterBar.TimeSignatureCommon = true;
        }, bar => $"{Number(bar.MasterBar.TimeSignatureNumerator)}/{Number(bar.MasterBar.TimeSignatureDenominator)} common {Flag(bar.MasterBar.TimeSignatureCommon)}");

        foreach (var key in Enum.GetValues<KeySignature>().Where(key => key != KeySignature.C))
        {
            yield return OnBar($"key: {key} major", bar => bar.MasterBar.KeySignature = key, bar => $"{bar.MasterBar.KeySignature} {bar.MasterBar.KeySignatureType}");
        }

        foreach (var (name, key) in new[] { ("A minor (no sharps)", KeySignature.C), ("E minor (one sharp)", KeySignature.G), ("D minor (one flat)", KeySignature.F) })
        {
            yield return OnBar($"key: minor, {name}", bar =>
            {
                bar.MasterBar.KeySignature = key;
                bar.MasterBar.KeySignatureType = KeySignatureType.Minor;
            }, bar => $"{bar.MasterBar.KeySignature} {bar.MasterBar.KeySignatureType}");
        }

        yield return OnTrack("local key: one staff in D, the song in C", track => track.Staves[0].Bars[0].KeySignature = KeySignature.D, track => track.Staves[0].Bars[0].KeySignature.ToString());
    }

    private static string RepeatText(MasterBar master) => $"{(master.IsRepeatStart ? "start" : Absent)} {(master.IsRepeatEnd ? "end x" + Number(master.RepeatCount) : Absent)} ending {Number(master.AlternateEndings)}";

    private static IEnumerable<Probe> RepeatsAndNumbers()
    {
        yield return OnBar("repeat: start and end, three times", bar =>
        {
            bar.MasterBar.IsRepeatStart = true;
            bar.MasterBar.RepeatCount = 3;
        }, bar => RepeatText(bar.MasterBar));
        yield return OnBars("repeat: nested, inner twice and outer three times", 4, bars =>
        {
            bars[0].MasterBar.IsRepeatStart = true;
            bars[1].MasterBar.IsRepeatStart = true;
            bars[2].MasterBar.RepeatCount = 2;
            bars[3].MasterBar.RepeatCount = 3;
        }, bars => string.Join(" ; ", bars.Select(bar => RepeatText(bar.MasterBar))));
        yield return OnBars("repeat: joined end and start sign", 2, bars =>
        {
            bars[0].MasterBar.IsRepeatStart = true;
            bars[0].MasterBar.RepeatCount = 2;
            bars[1].MasterBar.IsRepeatStart = true;
            bars[1].MasterBar.RepeatCount = 2;
        }, bars => string.Join(" ; ", bars.Select(bar => RepeatText(bar.MasterBar))));
        yield return OnBars("ending: first and second ending", 3, bars =>
        {
            bars[0].MasterBar.IsRepeatStart = true;
            bars[1].MasterBar.AlternateEndings = 1;
            bars[1].MasterBar.RepeatCount = 2;
            bars[2].MasterBar.AlternateEndings = 2;
        }, bars => string.Join(" ; ", bars.Select(bar => RepeatText(bar.MasterBar))));

        yield return OnBars("bar repeat: one bar", 2, bars => bars[1].SimileMark = SimileMark.Simple, bars => Named(bars[1].SimileMark));
        yield return OnBars("bar repeat: two bars", 2, bars =>
        {
            bars[0].SimileMark = SimileMark.FirstOfDouble;
            bars[1].SimileMark = SimileMark.SecondOfDouble;
        }, bars => $"{Named(bars[0].SimileMark)},{Named(bars[1].SimileMark)}");

        foreach (var display in Enum.GetValues<BarNumberDisplay>().Where(display => display != BarNumberDisplay.AllBars))
        {
            yield return OnBar($"bar number: this bar {display}", bar => bar.BarNumberDisplay = display, bar => bar.BarNumberDisplay?.ToString() ?? Absent);
        }

        yield return OnBar("bar width: bar scale 2", bar => bar.DisplayScale = 2, bar => Number(bar.DisplayScale));
        yield return OnBar("bar width: bar width 400", bar => bar.DisplayWidth = 400, bar => Number(bar.DisplayWidth));
        yield return OnBar("bar width: song-wide bar scale 2", bar => bar.MasterBar.DisplayScale = 2, bar => Number(bar.MasterBar.DisplayScale));
    }

    // ---- tracks and staves ----

    private static IEnumerable<Probe> Staves()
    {
        yield return OnTrack("capo: fret 3", track => track.Staves[0].Capo = 3, track => Number(track.Staves[0].Capo));
        yield return OnTrack("capo: fret 3 shown at the sounding pitch", track =>
        {
            track.Staves[0].Capo = 3;
            track.Staves[0].DisplayTranspositionPitch = -3;
        }, track => $"capo {Number(track.Staves[0].Capo)} display {Number(track.Staves[0].DisplayTranspositionPitch)}");

        var shifts = new (string Name, int Written, int Display)[]
        {
            ("B flat instrument", -2, 0),
            ("alto saxophone", -9, 0),
            ("guitar written an octave up", 0, 12),
            ("instrument and display together", -2, -2),
        };
        foreach (var (name, written, display) in shifts)
        {
            yield return OnTrack($"transposition: {name}", track =>
            {
                track.Staves[0].TranspositionPitch = written;
                track.Staves[0].DisplayTranspositionPitch = display;
            }, track => $"transposition {Number(track.Staves[0].TranspositionPitch)} display {Number(track.Staves[0].DisplayTranspositionPitch)}");
        }

        yield return OnTrack("banjo: five strings with the short drone string", track => track.Staves[0].StringTuning = new Tuning("Banjo open G", [.. BanjoOpenG.Select(pitch => (double)pitch)], false),
            track => $"{Text(track.Staves[0].StringTuning.Name)} [{string.Join(" ", track.Staves[0].Tuning.Select(Number))}]");
        yield return OnTrack("double staff: standard staff and tab staff", track =>
        {
            var second = new Staff { ShowTablature = false, ShowStandardNotation = true };
            track.AddStaff(second);
            FillStaff(track.Score, second);
        }, track => string.Join(" ; ", track.Staves.Select(staff => $"{staff.Bars.Count} bars, standard {Flag(staff.ShowStandardNotation)}, tab {Flag(staff.ShowTablature)}")));
        yield return OnTrack("line count: three staff lines", track => track.Staves[0].StandardNotationLineCount = 3, track => Number(track.Staves[0].StandardNotationLineCount));
        yield return OnTrack("slash: staff shows slashes", track => track.Staves[0].ShowSlash = true, track => Flag(track.Staves[0].ShowSlash));
        yield return OnTrack("numbered: staff shows numbered notation", track => track.Staves[0].ShowNumbered = true, track => Flag(track.Staves[0].ShowNumbered));
        yield return OnTrack("track: hidden in the combined view", track => track.IsVisibleOnMultiTrack = false, track => Flag(track.IsVisibleOnMultiTrack));
    }

    // ---- page and score settings ----

    private static Probe Header(string name, ScoreSubElement element, string template, bool visible, TextAlign align) =>
        OnSong($"header: {name}", score =>
        {
            score.Style ??= new ScoreStyle();
            score.Style.HeaderAndFooter.Set(element, new HeaderFooterStyle(template, visible, align));
        }, score => HeaderText(score, element));

    private static string HeaderText(Score score, ScoreSubElement element)
    {
        var lines = score.Style?.HeaderAndFooter;
        if (lines == null || !lines.Has(element))
        {
            return Absent;
        }

        var style = lines.Get(element);
        if (style == null)
        {
            return Absent;
        }

        return $"{style.Template} | visible {style.IsVisible?.ToString() ?? Absent} | {style.TextAlign}";
    }

    private static Probe Sheet(string name, Action<RenderStylesheet> apply, Func<RenderStylesheet, string> read) =>
        OnSong($"sheet: {name}", score => apply(score.Stylesheet), score => read(score.Stylesheet));

    private static T Other<T>(T current) where T : struct, Enum => Enum.GetValues<T>().First(value => !value.Equals(current));

    private static IEnumerable<Probe> PageAndScore()
    {
        yield return Header("title line, right aligned", ScoreSubElement.Title, "Custom %TITLE% line", true, TextAlign.Right);
        yield return Header("copyright line hidden", ScoreSubElement.Copyright, "%COPYRIGHT% text", false, TextAlign.Left);
        yield return Header("words line centred", ScoreSubElement.Words, "Words: %WORDS%", true, TextAlign.Center);

        yield return OnSong("tempo text: text on the tempo mark", score => score.MasterBars[0].TempoAutomations[0].Text = "Allegro",
            score => Text(score.MasterBars[0].TempoAutomations.FirstOrDefault()?.Text));

        yield return OnSong("layout: systems, bars per line for the song", score => score.DefaultSystemsLayout = 5, score => Number(score.DefaultSystemsLayout));
        yield return OnSong("layout: systems, bars per line list", score => score.SystemsLayout.Add(4), score => string.Join(" ", score.SystemsLayout.Select(Number)));
        yield return OnTrack("layout: systems, bars per line for one track", track =>
        {
            track.DefaultSystemsLayout = 2;
            track.SystemsLayout.Add(3);
        }, track => $"default {Number(track.DefaultSystemsLayout)} list {string.Join(" ", track.SystemsLayout.Select(Number))}");
        yield return OnTrack("layout: breaks, line break before bar 2", track => track.AddLineBreaks(1), track => track.LineBreaks is { } breaks && breaks.Any() ? string.Join(" ", breaks.Select(Number)) : Absent);

        yield return Sheet("hide dynamics", sheet => sheet.HideDynamics = !sheet.HideDynamics, sheet => Flag(sheet.HideDynamics));
        yield return Sheet("brackets mode", sheet => sheet.BracketExtendMode = Other(sheet.BracketExtendMode), sheet => sheet.BracketExtendMode.ToString());
        yield return Sheet("brackets for single staves", sheet => sheet.ShowSingleStaffBrackets = !sheet.ShowSingleStaffBrackets, sheet => Flag(sheet.ShowSingleStaffBrackets));
        yield return Sheet("system divider", sheet => sheet.UseSystemSignSeparator = !sheet.UseSystemSignSeparator, sheet => Flag(sheet.UseSystemSignSeparator));
        yield return Sheet("tuning shown, whole song", sheet => sheet.GlobalDisplayTuning = !sheet.GlobalDisplayTuning, sheet => Flag(sheet.GlobalDisplayTuning));
        yield return Sheet("tuning shown, one track", sheet =>
        {
            var map = sheet.PerTrackDisplayTuning ?? new AlphaTab.Collections.ValueTypeMap<double, bool>();
            map.Set(0, !sheet.GlobalDisplayTuning);
            sheet.PerTrackDisplayTuning = map;
        }, sheet => sheet.PerTrackDisplayTuning is { } map && map.Has(0) ? (map.Get(0) == true ? "shown" : "hidden") : Absent);
        yield return Sheet("chord diagrams on top, whole song", sheet => sheet.GlobalDisplayChordDiagramsOnTop = !sheet.GlobalDisplayChordDiagramsOnTop, sheet => Flag(sheet.GlobalDisplayChordDiagramsOnTop));
        yield return Sheet("chord diagrams in the score", sheet => sheet.GlobalDisplayChordDiagramsInScore = !sheet.GlobalDisplayChordDiagramsInScore, sheet => Flag(sheet.GlobalDisplayChordDiagramsInScore));
        yield return Sheet("track name policy, one track", sheet => sheet.SingleTrackTrackNamePolicy = Other(sheet.SingleTrackTrackNamePolicy), sheet => sheet.SingleTrackTrackNamePolicy.ToString());
        yield return Sheet("track name policy, many tracks", sheet => sheet.MultiTrackTrackNamePolicy = Other(sheet.MultiTrackTrackNamePolicy), sheet => sheet.MultiTrackTrackNamePolicy.ToString());
        yield return Sheet("track name mode, first system", sheet => sheet.FirstSystemTrackNameMode = Other(sheet.FirstSystemTrackNameMode), sheet => sheet.FirstSystemTrackNameMode.ToString());
        yield return Sheet("track name mode, other systems", sheet => sheet.OtherSystemsTrackNameMode = Other(sheet.OtherSystemsTrackNameMode), sheet => sheet.OtherSystemsTrackNameMode.ToString());
        yield return Sheet("track name direction, first system", sheet => sheet.FirstSystemTrackNameOrientation = Other(sheet.FirstSystemTrackNameOrientation), sheet => sheet.FirstSystemTrackNameOrientation.ToString());
        yield return Sheet("track name direction, other systems", sheet => sheet.OtherSystemsTrackNameOrientation = Other(sheet.OtherSystemsTrackNameOrientation), sheet => sheet.OtherSystemsTrackNameOrientation.ToString());
        yield return Sheet("multi-bar rest, many tracks", sheet => sheet.MultiTrackMultiBarRest = !sheet.MultiTrackMultiBarRest, sheet => Flag(sheet.MultiTrackMultiBarRest));
        yield return Sheet("multi-bar rest, one track", sheet =>
        {
            var tracks = sheet.PerTrackMultiBarRest ?? new AlphaTab.Core.EcmaScript.Set<double>();
            tracks.Add(0);
            sheet.PerTrackMultiBarRest = tracks;
        }, sheet => Flag(sheet.PerTrackMultiBarRest?.Has(0) == true));
        yield return Sheet("extend barlines over the staves", sheet => sheet.ExtendBarLines = !sheet.ExtendBarLines, sheet => Flag(sheet.ExtendBarLines));
        yield return Sheet("empty staves hidden", sheet => sheet.HideEmptyStaves = !sheet.HideEmptyStaves, sheet => Flag(sheet.HideEmptyStaves));
        yield return Sheet("empty staves hidden in the first system", sheet => sheet.HideEmptyStavesInFirstSystem = !sheet.HideEmptyStavesInFirstSystem, sheet => Flag(sheet.HideEmptyStavesInFirstSystem));
        yield return Sheet("bar numbers display", sheet => sheet.BarNumberDisplay = Other(sheet.BarNumberDisplay), sheet => sheet.BarNumberDisplay.ToString());
    }

    private static List<Probe> AllProbes() =>
    [
        .. Voices(), .. Colours(), .. Notes(), .. Marks(), .. Rhythm(), .. BarsAndClefs(), .. RepeatsAndNumbers(), .. Staves(), .. PageAndScore(),
    ];

    // ---- the 182 rows: ID | short name | P (probed: prefixes of probe tags joined by +, optional limit) / N (not a file row: why) / F (no field: why) ----

    private static readonly string[] RowLines =
    [
        "FIL-014|Several formats from one export dialog|N|export dialog",
        "FIL-017|Keep or ignore imported page layout|N|import option in the app",
        "FIL-024|Split overlapping imported notes into voices|P|voices:",
        "FIL-028|PDF export of pages, range, selection|N|export dialog",
        "FIL-029|PNG or SVG export|N|export dialog",
        "FIL-030|Automatic export file names|N|export dialog",
        "FIL-031|Export options (quality, trim, style file)|N|export dialog",
        "FIL-032|Export or print parts together or apart|N|export dialog",
        "FIL-033|Distraction-free print view|N|app screen",
        "FIL-034|Print with printer options|N|print dialog",
        "FIL-040|Pictures in a song|F|",
        "SET-012|Title block at the top of the page|P|header:|text and align only, no frame",
        "TRK-009|Ready-made tab style|F|",
        "TRK-011|Single or double staff per track|P|double staff:|how notes split between staves is not stored",
        "TRK-012|Cue staff: line count, spacing, scale|P|line count:|spacing and scale are not stored",
        "TRK-013|Staff look change at a bar|F|",
        "TRK-014|Staff templates, custom staff|F|",
        "TRK-016|Printable parts|P|track: hidden|separate part files and part settings are not stored",
        "TRK-017|Open and close parts|N|app screen",
        "TRK-018|Settings in step between score and parts|F|",
        "TRK-023|Five-string banjo drone|P|banjo:|only the tuning is stored, no drone look",
        "TRK-028|Partial capo|F|the writer fixes the partial capo; the model has no field",
        "TRK-029|Capo shown as open position or sounding|P|capo:+transposition: guitar",
        "TRK-031|Tuning change at a bar|F|",
        "TRK-032|Standard staff in a different pitch than tab|P|transposition:",
        "TRK-033|Transposing instrument interval and offset|P|transposition:|key and octave offset are not separate fields",
        "TRK-036|Flip tab strings|F|",
        "TRK-037|Fret number look|F|",
        "TRK-038|Rhythm under tab|F|a render setting only, not part of the song",
        "TRK-039|Hide repeated fret marks|F|",
        "TRK-040|Notehead scheme (names, solfege, shapes)|P|notehead:|note names and solfege schemes are not stored",
        "NOT-025|Numbered notation|P|numbered:",
        "NOT-026|Slash bars, slash ranges|P|slash:|above or below the staff is not stored",
        "EDT-022|Duplicate items by dragging|N|editing gesture",
        "EDT-023|Merge tracks into one staff as voices|P|voices:",
        "EDT-024|Split voices or chords into staves|P|voices:+double staff:",
        "EDT-028|Notehead shape per note|P|notehead:",
        "EDT-030|Show a length different from the played one|P|display length:",
        "EDT-031|Flip, hide, shrink noteheads, move dots|P|hidden note:|only hiding a note is a field",
        "EDT-032|Respell a note|P|accidental:",
        "EDT-036|Clean up an imported song|N|editing action",
        "RHY-007|Custom tuplet ratio|P|tuplet:",
        "RHY-008|Nested tuplets|F|a beat holds one ratio only",
        "RHY-009|Tuplet in a series|P|tuplet: series",
        "RHY-010|Tuplet direction, number, bracket|F|",
        "RHY-011|Default beam groups of a time signature|P|beam rules:",
        "RHY-012|Break, join, reset beams|P|beam:",
        "RHY-013|Fine-tune beams|F|",
        "RHY-015|Stem direction|P|stem:",
        "RHY-016|Stem length, thickness|F|",
        "RHY-017|Hide stems|F|",
        "RHY-018|Straight flags|F|",
        "RHY-020|Multi-bar rests|P|sheet: multi-bar",
        "RHY-021|Courtesy accidentals|P|accidental:",
        "BAR-007|Symbols inside a tempo mark|P|tempo text:|symbols only as text characters",
        "BAR-008|Tempo marks on other staves|F|",
        "BAR-010|Custom time and key signatures|P|time:+key:",
        "BAR-011|Time signature per staff|F|",
        "BAR-012|Common or cut time|P|time: common+time: cut",
        "BAR-013|Courtesy signatures|F|",
        "BAR-014|Clef, key or time before or after a repeat|F|",
        "BAR-016|Show or hide key signatures|F|",
        "BAR-017|Local key signature on one staff|P|local key:",
        "BAR-018|Open or atonal key|F|",
        "BAR-019|Key at sounding pitch, concert pitch|P|transposition:+key:",
        "BAR-020|Key mode (major, minor, Dorian)|P|key: minor|only major and minor are stored",
        "BAR-021|Starting clef with octave shift|P|clef:",
        "BAR-022|Clef change at a bar|P|clef:|a change in the middle of a bar is not stored",
        "BAR-023|Repeat or hide clefs, courtesy clefs|F|",
        "BAR-025|Pickup bar|P|pickup:",
        "BAR-026|Free length bar, free time|P|free time:+short bar:",
        "BAR-028|Hide a bar on one staff|F|",
        "BAR-029|Bar numbers: show, hide, offset|P|bar number:|offset and excluded bars are not stored",
        "BAR-030|Barline type|P|barline:",
        "BAR-031|Visual barline inside a bar|F|",
        "BAR-032|Extend or partial barlines|P|sheet: extend|partial barlines and presets are not stored",
        "BAR-033|Hide barlines|P|barline: right None",
        "REP-002|Repeat count text, winged signs|P|repeat: start|winged signs are not stored",
        "REP-003|Nested repeats|P|repeat: nested",
        "REP-004|Split a joined repeat sign|P|repeat: joined",
        "REP-006|Ending text and line style|P|ending:|custom ending text and line style are not stored",
        "REP-009|Jump and marker text, size, alignment|F|only the jump kind is stored (stage 2)",
        "REP-010|Bar repeat symbols 1, 2, 4 bars|P|bar repeat:|the four-bar sign is not a field",
        "VOI-001|Up to four voices, opposing stems|P|voices:+stem:",
        "VOI-002|Voice colours, voice buttons|P|voice colour:|the buttons are app screen only",
        "VOI-003|Active voice during entry|N|app screen",
        "VOI-004|Move notes to another voice|P|voices:",
        "VOI-005|Copy or swap voices|P|voices:",
        "VOI-006|Edit one voice, others locked|N|app screen",
        "VOI-007|Hide or delete redundant rests|P|voice rests:",
        "VOI-008|Place rests of voices|F|",
        "VOI-009|Combine voices with the same stem|F|",
        "VOI-010|Share one notehead between voices|F|",
        "VOI-011|Dynamics per voice|P|voice dynamics:",
        "EXP-001|Courtesy accidentals with brackets|P|accidental:|brackets are not stored",
        "EXP-003|Hook marks to anchor points|F|",
        "EXP-004|Line start, end, diagonal|F|",
        "EXP-005|Lines over notes with arrows and text|F|",
        "EXP-007|Octave lines 8va, 8vb|P|octave line:",
        "EXP-008|Range symbol|F|",
        "EXP-010|Dynamics ppp to fff|P|dynamic:|custom text is not stored",
        "EXP-011|Hairpins|P|hairpin:|shape and chaining are not stored",
        "EXP-012|Dynamics placement|F|",
        "EXP-013|Slurs|P|slur:|flip, line style and handles are not stored",
        "EXP-014|Tie end position|F|",
        "EXP-015|Ties and slurs across a repeat|P|tie:|the drawing of partial ties is not stored",
        "EXP-016|Fermata short, medium, long|P|fermata:|above or below is not stored",
        "EXP-017|Breath mark, caesura|F|",
        "EXP-019|Turn, mordent|P|ornament:|interval, accidental and placement are not stored",
        "EXP-022|Tremolo between two notes|F|a tremolo belongs to one note only",
        "EXP-023|Music symbol library|F|",
        "EXP-024|Pedal lines|P|pedal:|style and wording are not stored",
        "TXT-003|Text font, size, frame, style|F|",
        "TXT-005|Text blocks between lines|F|",
        "TXT-028|Notes shown as slashes|P|slash:",
        "LAY-001|Page size and orientation|F|",
        "LAY-002|Page and music margins|F|",
        "LAY-003|First page number, unit|F|",
        "LAY-004|Scale the music|F|the writer fixes the zoom; the model has no field",
        "LAY-005|Staff line thickness, distances|F|",
        "LAY-006|Stretch staves to fill the page|F|",
        "LAY-007|Spacers|F|",
        "LAY-008|Denser or looser bars|P|bar width:|only the width of single bars",
        "LAY-009|Clef, key, time size and spacing|F|",
        "LAY-010|Barline thickness and spacing|F|",
        "LAY-011|Indent first system|F|",
        "LAY-012|Line and page breaks|P|layout: breaks|page breaks and keep-together are not stored",
        "LAY-013|Bars per system|P|layout: systems",
        "LAY-014|Widen or narrow single bars|P|bar width:",
        "LAY-015|Beat spacing|F|",
        "LAY-016|Frames between lines|F|",
        "LAY-017|Images on frames and bars|F|",
        "LAY-018|Header and footer content|P|header:",
        "LAY-019|Header and footer text format|P|header:|font, size, offset and margins are not stored",
        "LAY-020|First page header and footer|F|",
        "LAY-021|One style window|N|app screen",
        "LAY-022|Style files, copy style to parts|N|the app's own file",
        "LAY-023|Reset to song default|N|app screen",
        "LAY-024|Fonts of every text|F|",
        "LAY-025|Bar number display, lyrics placement|P|bar number:+sheet: bar numbers|lyrics placement is not stored",
        "LAY-026|Lyrics style|F|",
        "LAY-027|Tempo text style|F|",
        "LAY-028|Rehearsal mark look|F|",
        "LAY-029|Tab look, tab rhythm line|F|",
        "LAY-030|Horizontal beams, beam spacing|F|",
        "LAY-031|Hammer-on, pull-off, slide look|F|",
        "LAY-032|Notation details switches|F|",
        "LAY-033|Show or hide dynamics|P|sheet: hide dynamics",
        "LAY-034|Colour fret numbers, hide rests|P|colour: note|hiding rests and tuplet brackets are not stored",
        "LAY-035|Fingering label style|F|",
        "LAY-036|Classic or jazz symbol look|F|",
        "LAY-037|Chord diagram style and placement|P|sheet: chord diagrams|size, scale and spacing are not stored",
        "LAY-038|Chord diagram legend layout|F|",
        "LAY-039|Chord name spacing|F|",
        "LAY-040|Track names on systems|P|sheet: track name",
        "LAY-041|Show non-standard tunings|P|sheet: tuning|detail level and columns are not stored",
        "LAY-042|Brackets and braces|P|sheet: brackets|nesting, span and spacing are not stored",
        "LAY-043|Tempo and marks at system positions|F|",
        "LAY-044|Hide empty staves|P|sheet: empty staves|per-staff rules are not stored",
        "LAY-045|Hide bars on chosen staves|F|",
        "LAY-047|Ossia staff|F|",
        "LAY-048|Hide or recolour staff lines|P|colour: bar+colour: track|hiding lines, clefs and ledger lines is not stored",
        "LAY-049|Notehead scheme, stemless notes|P|notehead:|stemless notes are not stored",
        "LAY-050|Merge matching rests of voices|F|",
        "LAY-051|Collapse empty bars into a multi-bar rest|P|sheet: multi-bar|the break at a chosen bar is not stored",
        "LAY-052|Multi-bar rest style|F|",
        "LAY-053|Tuplet defaults|F|",
        "LAY-054|Slur and tie defaults|F|",
        "LAY-055|Dynamics, fermata, ornament defaults|F|",
        "LAY-056|Line defaults (arpeggio, volta, pedal)|F|",
        "LAY-057|Bend look defaults|F|",
        "LAY-058|Repeat sign and volta look|F|",
        "LAY-059|Hand offsets, snap grid|F|",
        "LAY-060|Collision avoidance settings|F|",
        "LAY-061|Hide from print, colour, stacking order|P|colour:|hiding from print and stacking order are not stored",
        "LAY-062|Cue-size notes|F|",
        "LAY-063|Music symbol font, text font|F|",
        "LAY-066|Divider marks at the line sides|P|sheet: system divider",
        "VIE-015|Show invisible items and margins|N|app screen",
        "VIE-023|Concert pitch and written pitch|P|transposition:",
        "VIE-027|Page thumbnail navigator|N|app screen",
        "CUS-016|Colours that mark each voice|P|voice colour:",
    ];

    // ---- judging a row from its probes ----

    private sealed record RowPlan(string Id, string Name, char Kind, string Detail, string Limit);

    private sealed record RowResult(RowPlan Plan, string Stored, string ReadsBack, string Dropped, string Proposal);

    private static RowPlan ParsePlan(string line)
    {
        string[] parts = line.Split('|');
        return new RowPlan(parts[0], parts[1], parts[2][0], parts[3], parts.Length > 4 ? parts[4] : string.Empty);
    }

    private static string Shown(Result result) => $"{result.Tag}: set {Text(result.Before)}, back {(result.Error ?? Text(result.After))}";

    private static RowResult Judge(RowPlan plan, IReadOnlyList<Result> results)
    {
        if (plan.Kind == 'N')
        {
            return new RowResult(plan, "not a file row", plan.Detail, string.Empty, string.Empty);
        }

        if (plan.Kind == 'F')
        {
            string reason = plan.Detail.Length > 0 ? $"{NoFieldReason}; {plan.Detail}" : NoFieldReason;
            string proposal = plan.Id.StartsWith("LAY-", StringComparison.Ordinal) ? PrintOnly : SkipOrAppOnly;
            return new RowResult(plan, "no", "nothing can be set or saved", reason, proposal);
        }

        string[] prefixes = plan.Detail.Split('+');
        var matched = results.Where(result => prefixes.Any(prefix => result.Tag.StartsWith(prefix, StringComparison.Ordinal))).ToList();
        Assert.NotEmpty(matched);

        var verdicts = matched.Select(VerdictOf).ToList();
        int kept = verdicts.Count(verdict => verdict == Verdict.Kept);
        int rounded = verdicts.Count(verdict => verdict == Verdict.Rounded);
        int lost = verdicts.Count - kept - rounded;
        var notKept = matched.Where(result => VerdictOf(result) != Verdict.Kept).Select(Shown).ToList();
        string reads = $"{kept} of {matched.Count} probes read back as written" + (notKept.Count > 0 ? "; " + string.Join("; ", notKept.Take(MostGapsShownPerRow)) + (notKept.Count > MostGapsShownPerRow ? $"; and {notKept.Count - MostGapsShownPerRow} more" : string.Empty) : string.Empty);
        string dropped = notKept.Count > 0 ? string.Join("; ", notKept.Take(MostGapsShownPerRow)) : string.Empty;
        if (plan.Limit.Length > 0)
        {
            dropped = (dropped.Length > 0 ? dropped + "; " : string.Empty) + plan.Limit;
        }

        if (lost == matched.Count)
        {
            return new RowResult(plan, "no", reads, dropped, SkipMark);
        }

        if (lost > 0)
        {
            return new RowResult(plan, "part", reads, dropped, WarnOnSave);
        }

        if (rounded > 0)
        {
            return new RowResult(plan, "rounded", reads, dropped, WarnOnSave);
        }

        return plan.Limit.Length > 0 ? new RowResult(plan, "part", reads, dropped, WarnOnSave) : new RowResult(plan, "yes", reads, string.Empty, string.Empty);
    }

    // ---- the report ----

    private static string Cell(string text) => text.Replace("|", "/", StringComparison.Ordinal);

    private static string Report(IReadOnlyList<RowResult> rows, IReadOnlyList<Result> results)
    {
        var report = new StringBuilder();
        report.AppendLine("# Stage 3 rows: alphaTab 1.8.4 Guitar Pro writer, save and reopen");
        report.AppendLine();
        report.AppendLine("Stored: yes = reads back as written; rounded = comes back changed; part = some of the row is stored, the rest is not; no = dropped or nothing to set; not a file row = app screen, export or print only.");
        report.AppendLine();
        report.AppendLine(CultureInfo.InvariantCulture, $"Rows: {rows.Count}; yes {rows.Count(row => row.Stored == "yes")}; rounded {rows.Count(row => row.Stored == "rounded")}; part {rows.Count(row => row.Stored == "part")}; no {rows.Count(row => row.Stored == "no")}; not a file row {rows.Count(row => row.Stored == "not a file row")}.");
        report.AppendLine();
        report.AppendLine("## Table of rows");
        report.AppendLine();
        report.AppendLine("| Row | What | Stored | Reads back as |");
        report.AppendLine("| --- | --- | --- | --- |");
        foreach (var row in rows)
        {
            report.AppendLine(CultureInfo.InvariantCulture, $"| {row.Plan.Id} | {Cell(row.Plan.Name)} | {row.Stored} | {Cell(row.ReadsBack)} |");
        }

        report.AppendLine();
        report.AppendLine("## Gap list");
        report.AppendLine();
        report.AppendLine("| Row | What the writer drops | Proposal |");
        report.AppendLine("| --- | --- | --- |");
        foreach (var row in rows.Where(row => row.Stored is "no" or "rounded" or "part"))
        {
            report.AppendLine(CultureInfo.InvariantCulture, $"| {row.Plan.Id} {Cell(row.Plan.Name)} ({row.Stored}) | {Cell(row.Dropped)} | {Cell(row.Proposal)} |");
        }

        report.AppendLine();
        report.AppendLine("## Every probe");
        report.AppendLine();
        report.AppendLine("| Probe | Result | Default | Set | After reopen |");
        report.AppendLine("| --- | --- | --- | --- | --- |");
        foreach (var result in results)
        {
            report.AppendLine(CultureInfo.InvariantCulture, $"| {Cell(result.Tag)} | {VerdictOf(result)} | {Cell(Text(result.Baseline))} | {Cell(Text(result.Before))} | {Cell(result.Error ?? Text(result.After))} |");
        }

        return report.ToString();
    }

    [Fact]
    public void WriterProbe_SavesAndReopensEveryStage3RowAndListsWhatSurvives()
    {
        var probes = AllProbes();
        Assert.Equal(probes.Count, probes.Select(probe => probe.Tag).Distinct().Count());

        var results = Run(probes);
        Assert.Equal(probes.Count, results.Count);

        var plans = RowLines.Select(ParsePlan).ToList();
        Assert.Equal(ExpectedRowCount, plans.Count);
        Assert.Equal(ExpectedRowCount, plans.Select(plan => plan.Id).Distinct().Count());

        var rows = plans.Select(plan => Judge(plan, results)).ToList();

        string reportFolder = Path.Combine(Path.GetTempPath(), "claude");
        Directory.CreateDirectory(reportFolder);
        File.WriteAllText(Path.Combine(reportFolder, ReportName), Report(rows, results), new UTF8Encoding(false));

        Assert.Equal(ExpectedRowCount, rows.Count);
        Assert.Equal(RowsStored, IdsStoredAs("yes"));
        Assert.Equal(RowsRounded, IdsStoredAs("rounded"));
        Assert.Equal(RowsStoredInPart, IdsStoredAs("part"));

        IEnumerable<string> IdsStoredAs(string stored) => rows.Where(row => row.Stored == stored).Select(row => row.Plan.Id);
    }
}
