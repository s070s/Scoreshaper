using System.Globalization;
using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>
/// SS-ED2-PROBE: which stage 2 marks alphaTab 1.8.4's Guitar Pro writer keeps, rounds or loses. One generated song holds every mark (one bar per
/// mark), is saved with the app's saver, reopened with the app's reader and compared mark by mark. The result is a Markdown list in the temporary
/// folder; a lost mark does not fail the test, only a mark missing from the list does.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class Stage2WriterProbeTests
{
    private const string Absent = "-";
    private const int BeatsPerBar = 4;
    private const int FirstFret = 5;
    private const int FretStep = 2;
    private const int ProbeString = 3;
    private const int DrumChannel = 9;
    private const int FretTwelve = 12;
    private const string ReportName = "ss-ed2-probe.md";
    private const string KeptText = "nothing";
    private const string KeptAdvice = "write it as it is";
    private const string RoundedAdvice = "write it, tell the owner it comes back changed";
    private const string LostAdvice = "skip it, tell the owner";

    private static readonly string[] Verdicts = ["kept", "rounded", "lost"];

    // Every mark that is not named here must be kept by the writer.
    private static readonly string[] ExpectedNotKept =
    [
        "bend: fast style: rounded",
        "bend: grace-note bend: lost",
        "drum: roll (buzz roll style, 3 marks): rounded",
        "chord: barre and first fret: rounded",
        "drum: sticking R and L: lost",
        "pick scrape (up or down): lost",
    ];
    private static readonly int[] HighToLowDropD = [64, 59, 55, 50, 45, 38];

    private enum Where
    {
        Guitar,
        Drums,
        Song,
    }

    /// <summary>One mark: how it is put into the song, and how it is read (as one short text, <see cref="Absent"/> when the mark is not there).</summary>
    private sealed record Probe(string Mark, Where Place, Action<Bar>? ApplyBar, Func<Bar, string>? ReadBar, Action<Score>? ApplyScore, Func<Score, string>? ReadScore)
    {
        public string? RoundedAdvice { get; init; }

        public string? LostAdvice { get; init; }
    }

    private static Probe OnBar(string mark, Where place, Action<Bar> apply, Func<Bar, string> read) => new(mark, place, apply, read, null, null);

    private static Probe OnSong(string mark, Action<Score> apply, Func<Score, string> read) => new(mark, Where.Song, null, null, apply, read);

    // ---- helpers to reach the beats and notes of a probe bar (grace beats are not counted) ----

    private static List<Beat> Beats(Bar bar) => [.. bar.Voices[0].Beats.Where(beat => beat.GraceType == GraceType.None)];

    private static Note NoteAt(Bar bar, int beat) => Beats(bar)[beat].Notes[0];

    private static Action<Bar> ChangeNote(int beat, Action<Note> change) => bar => change(NoteAt(bar, beat));

    private static Action<Bar> ChangeBeat(int beat, Action<Beat> change) => bar => change(Beats(bar)[beat]);

    private static Func<Bar, string> ReadNote(int beat, Func<Note, string> read) => bar => read(NoteAt(bar, beat));

    private static Func<Bar, string> ReadBeat(int beat, Func<Beat, string> read) => bar => read(Beats(bar)[beat]);

    private static string Named<T>(T value) where T : struct, Enum => value.ToString() == "None" ? Absent : value.ToString();

    private static string Flag(bool on) => on ? "on" : Absent;

    // Three decimals: alphaTab's reader leaves tiny float noise (19.999999999999996 for 20) that is no change for the musician.
    private const int Decimals = 3;

    private static string Number(double value) => Math.Round(value, Decimals).ToString(CultureInfo.InvariantCulture);

    private static string Points(IList<BendPoint>? points) =>
        points == null || points.Count == 0 ? Absent : string.Join(" ", points.Select(point => $"{Number(point.Offset)}:{Number(point.Value)}"));

    private static string Text(string? text) => string.IsNullOrEmpty(text) ? Absent : text;

    // ---- building the song ----

    private static Bar AddBar(Track track, bool withNotes)
    {
        var bar = new Bar();
        var voice = new Voice();
        track.Staves[0].AddBar(bar);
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

    private static Track NewTrack(string name, bool drums)
    {
        var track = new Track { Name = name, ShortName = name[..3].ToLowerInvariant() };
        var staff = new Staff { IsPercussion = drums, ShowTablature = !drums };
        if (!drums)
        {
            staff.StringTuning = new Tuning("Standard", [.. HighToLowDropD.Select(pitch => (double)pitch)], true);
        }
        else
        {
            track.PlaybackInfo.PrimaryChannel = DrumChannel;
            track.PlaybackInfo.SecondaryChannel = DrumChannel;
        }

        track.AddStaff(staff);
        return track;
    }

    private sealed record BuiltSong(Score Score, int[] MasterBarOfProbe);

    private static BuiltSong Build(IReadOnlyList<Probe> probes)
    {
        var score = new Score();
        var guitar = NewTrack("Guitar", drums: false);
        var drums = NewTrack("Drums", drums: true);
        score.AddTrack(guitar);
        score.AddTrack(drums);

        var masterOfProbe = new int[probes.Count];
        for (int index = 0; index < probes.Count; index++)
        {
            var probe = probes[index];
            masterOfProbe[index] = -1;
            if (probe.Place == Where.Song)
            {
                continue;
            }

            var master = new MasterBar();
            score.AddMasterBar(master);
            masterOfProbe[index] = (int)master.Index;
            var guitarBar = AddBar(guitar, withNotes: true);
            var drumBar = AddBar(drums, withNotes: false);
            probe.ApplyBar!(probe.Place == Where.Guitar ? guitarBar : drumBar);
        }

        score.MasterBars[0].TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = 120, IsLinear = false, RatioPosition = 0 });
        foreach (var probe in probes.Where(probe => probe.ApplyScore != null))
        {
            probe.ApplyScore!(score);
        }

        score.Finish(ScoreReader.CreateAlphaTabSettings());
        DrumKitFixer.Fix(score);
        BendSimplifier.Fix(score);
        return new BuiltSong(score, masterOfProbe);
    }

    private static string Read(Probe probe, Score score, int masterBar)
    {
        if (probe.Place == Where.Song)
        {
            return probe.ReadScore!(score);
        }

        var track = score.Tracks[probe.Place == Where.Guitar ? 0 : 1];
        return probe.ReadBar!(track.Staves[0].Bars[masterBar]);
    }

    // ---- the marks ----

    private static IEnumerable<Probe> Bends()
    {
        string Read(Note note) => $"{Named(note.BendType)} {Points(note.BendPoints)}";
        Action<Note, (int Offset, int Value)[]> setPoints = (note, points) =>
        {
            foreach (var (offset, value) in points)
            {
                note.AddBendPoint(new BendPoint(offset, value));
            }
        };

        (int, int)[] Rising = [(0, 0), (20, 4), (40, 4), (60, 4)];
        (int, int)[] UpAndBack = [(0, 0), (20, 4), (40, 4), (60, 0)];
        (int, int)[] RaisedStart = [(0, 4), (20, 4), (40, 4), (60, 4)];
        (int, int)[] RaisedThenDown = [(0, 4), (20, 4), (40, 4), (60, 0)];

        yield return OnBar("bend: bend", Where.Guitar, ChangeNote(0, note => setPoints(note, Rising)), ReadNote(0, Read));
        yield return OnBar("bend: bend and release", Where.Guitar, ChangeNote(0, note => setPoints(note, UpAndBack)), ReadNote(0, Read));
        yield return OnBar("bend: release (tied to a bent note)", Where.Guitar, bar =>
        {
            setPoints(NoteAt(bar, 0), Rising);
            NoteAt(bar, 1).Fret = NoteAt(bar, 0).Fret;
            NoteAt(bar, 1).IsTieDestination = true;
            setPoints(NoteAt(bar, 1), RaisedThenDown);
        }, ReadNote(1, Read));
        yield return OnBar("bend: pre-bend", Where.Guitar, ChangeNote(0, note => setPoints(note, RaisedStart)), ReadNote(0, Read));
        yield return OnBar("bend: pre-bend and release", Where.Guitar, ChangeNote(0, note => setPoints(note, RaisedThenDown)), ReadNote(0, Read));
        yield return OnBar("bend: hold (tied to a bent note)", Where.Guitar, bar =>
        {
            setPoints(NoteAt(bar, 0), Rising);
            NoteAt(bar, 1).Fret = NoteAt(bar, 0).Fret;
            NoteAt(bar, 1).IsTieDestination = true;
            setPoints(NoteAt(bar, 1), RaisedStart);
        }, ReadNote(1, Read));
        yield return OnBar("bend: fast style", Where.Guitar, ChangeNote(0, note =>
        {
            setPoints(note, Rising);
            note.BendStyle = BendStyle.Fast;
        }), ReadNote(0, note => $"{Named(note.BendStyle)} {Read(note)}"));
        yield return OnBar("bend: grace-note bend", Where.Guitar, bar =>
        {
            var grace = new Beat { Duration = Duration.ThirtySecond, GraceType = GraceType.BendGrace };
            var graceNote = new Note { String = ProbeString, Fret = FirstFret + 2 };
            grace.AddNote(graceNote);
            setPoints(graceNote, Rising);
            bar.Voices[0].AddGraceBeat(grace);
        }, bar => string.Join(" ; ", bar.Voices[0].Beats.Where(beat => beat.GraceType != GraceType.None && beat.Notes.Count > 0)
            .Select(beat => $"{beat.GraceType} {Read(beat.Notes[0])}")) is { Length: > 0 } text ? text : Absent);
    }

    private static IEnumerable<Probe> Vibratos()
    {
        foreach (var type in new[] { VibratoType.Slight, VibratoType.Wide })
        {
            yield return OnBar($"vibrato: {type} (note)", Where.Guitar, ChangeNote(0, note => note.Vibrato = type), ReadNote(0, note => Named(note.Vibrato)));
            yield return OnBar($"vibrato: {type} (beat)", Where.Guitar, ChangeBeat(0, beat => beat.Vibrato = type), ReadBeat(0, beat => Named(beat.Vibrato)));
        }
    }

    private static IEnumerable<Probe> Harmonics()
    {
        foreach (var type in Enum.GetValues<HarmonicType>().Where(type => type != HarmonicType.None))
        {
            yield return OnBar($"harmonic: {type}", Where.Guitar, ChangeNote(0, note =>
            {
                note.Fret = FretTwelve;
                note.HarmonicType = type;
                note.HarmonicValue = FretTwelve;
            }), ReadNote(0, note => note.HarmonicType == HarmonicType.None ? Absent : $"{note.HarmonicType} value {Number(note.HarmonicValue)}"));
        }
    }

    private static IEnumerable<Probe> Slides()
    {
        yield return OnBar("hammer-on", Where.Guitar, ChangeNote(0, note => note.IsHammerPullOrigin = true),
            bar => NoteAt(bar, 0).IsHammerPullOrigin && NoteAt(bar, 1).IsHammerPullDestination ? "origin and destination" : Absent);
        yield return OnBar("pull-off", Where.Guitar, bar =>
        {
            NoteAt(bar, 0).Fret = FirstFret + (2 * FretStep);
            NoteAt(bar, 0).IsHammerPullOrigin = true;
        }, bar => NoteAt(bar, 0).IsHammerPullOrigin && NoteAt(bar, 1).IsHammerPullDestination ? "origin and destination" : Absent);

        yield return OnBar("slide: shift", Where.Guitar, ChangeNote(0, note => note.SlideOutType = SlideOutType.Shift),
            ReadNote(0, note => note.SlideOutType == SlideOutType.None ? Absent : $"{note.SlideOutType} to the next note: {note.SlideTarget != null}"));
        yield return OnBar("slide: legato", Where.Guitar, ChangeNote(0, note => note.SlideOutType = SlideOutType.Legato),
            ReadNote(0, note => note.SlideOutType == SlideOutType.None ? Absent : $"{note.SlideOutType} to the next note: {note.SlideTarget != null}"));
        yield return OnBar("slide: in from below", Where.Guitar, ChangeNote(0, note => note.SlideInType = SlideInType.IntoFromBelow), ReadNote(0, note => Named(note.SlideInType)));
        yield return OnBar("slide: in from above", Where.Guitar, ChangeNote(0, note => note.SlideInType = SlideInType.IntoFromAbove), ReadNote(0, note => Named(note.SlideInType)));
        yield return OnBar("slide: out down", Where.Guitar, ChangeNote(0, note => note.SlideOutType = SlideOutType.OutDown), ReadNote(0, note => Named(note.SlideOutType)));
        yield return OnBar("slide: out up", Where.Guitar, ChangeNote(0, note => note.SlideOutType = SlideOutType.OutUp), ReadNote(0, note => Named(note.SlideOutType)));
        yield return OnBar("slide: pick slide down (fall)", Where.Guitar, ChangeNote(0, note => note.SlideOutType = SlideOutType.PickSlideDown), ReadNote(0, note => Named(note.SlideOutType)));
        yield return OnBar("slide: pick slide up (doit)", Where.Guitar, ChangeNote(0, note => note.SlideOutType = SlideOutType.PickSlideUp), ReadNote(0, note => Named(note.SlideOutType)));
    }

    private static IEnumerable<Probe> NoteFlags()
    {
        yield return OnBar("palm mute", Where.Guitar, bar =>
        {
            NoteAt(bar, 0).IsPalmMute = true;
            NoteAt(bar, 1).IsPalmMute = true;
        }, bar => Flag(NoteAt(bar, 0).IsPalmMute) + "," + Flag(NoteAt(bar, 1).IsPalmMute));
        yield return OnBar("let ring", Where.Guitar, bar =>
        {
            NoteAt(bar, 0).IsLetRing = true;
            NoteAt(bar, 1).IsLetRing = true;
        }, bar => Flag(NoteAt(bar, 0).IsLetRing) + "," + Flag(NoteAt(bar, 1).IsLetRing));
        yield return OnBar("dead note", Where.Guitar, ChangeNote(0, note => note.IsDead = true), ReadNote(0, note => Flag(note.IsDead)));
        yield return OnBar("ghost note", Where.Guitar, ChangeNote(0, note => note.IsGhost = true), ReadNote(0, note => Flag(note.IsGhost)));
        yield return OnBar("tapping", Where.Guitar, ChangeBeat(0, beat => beat.Tap = true), ReadBeat(0, beat => Flag(beat.Tap)));
        yield return OnBar("slap", Where.Guitar, ChangeBeat(0, beat => beat.Slap = true), ReadBeat(0, beat => Flag(beat.Slap)));
        yield return OnBar("pop", Where.Guitar, ChangeBeat(0, beat => beat.Pop = true), ReadBeat(0, beat => Flag(beat.Pop)));
        yield return OnBar("left-hand tapped note", Where.Guitar, ChangeNote(0, note => note.IsLeftHandTapped = true), ReadNote(0, note => Flag(note.IsLeftHandTapped)));
        yield return OnBar("pick stroke up", Where.Guitar, ChangeBeat(0, beat => beat.PickStroke = PickStroke.Up), ReadBeat(0, beat => Named(beat.PickStroke)));
        yield return OnBar("pick stroke down", Where.Guitar, ChangeBeat(0, beat => beat.PickStroke = PickStroke.Down), ReadBeat(0, beat => Named(beat.PickStroke)));
        yield return OnBar("accent", Where.Guitar, ChangeNote(0, note => note.Accentuated = AccentuationType.Normal), ReadNote(0, note => Named(note.Accentuated)));
        yield return OnBar("heavy accent", Where.Guitar, ChangeNote(0, note => note.Accentuated = AccentuationType.Heavy), ReadNote(0, note => Named(note.Accentuated)));
        yield return OnBar("tenuto", Where.Guitar, ChangeNote(0, note => note.Accentuated = AccentuationType.Tenuto), ReadNote(0, note => Named(note.Accentuated)));
        yield return OnBar("staccato", Where.Guitar, ChangeNote(0, note => note.IsStaccato = true), ReadNote(0, note => Flag(note.IsStaccato)));
    }

    private static IEnumerable<Probe> Strokes()
    {
        foreach (int marks in new[] { 1, 2, 3 })
        {
            yield return OnBar($"tremolo picking: {marks} mark(s)", Where.Guitar, ChangeBeat(0, beat => beat.TremoloPicking = new TremoloPickingEffect { Marks = marks }),
                ReadBeat(0, beat => beat.TremoloPicking == null ? Absent : $"marks {Number(beat.TremoloPicking.Marks)} {beat.TremoloPicking.Style}"));
        }

        foreach (var type in Enum.GetValues<BrushType>().Where(type => type != BrushType.None))
        {
            string name = type switch
            {
                BrushType.BrushUp => "brush up",
                BrushType.BrushDown => "brush down",
                BrushType.ArpeggioUp => "arpeggio up",
                _ => "arpeggio down",
            };
            yield return OnBar($"strum: {name}", Where.Guitar, bar =>
            {
                var beat = Beats(bar)[0];
                beat.AddNote(new Note { String = ProbeString + 1, Fret = FirstFret });
                beat.BrushType = type;
                beat.BrushDuration = 60;
            }, ReadBeat(0, beat => beat.BrushType == BrushType.None ? Absent : $"{beat.BrushType} duration {Number(beat.BrushDuration)}"));
        }
    }

    private static IEnumerable<Probe> Graces()
    {
        foreach (var type in new[] { GraceType.BeforeBeat, GraceType.OnBeat })
        {
            yield return OnBar($"grace note: {type}", Where.Guitar, bar =>
            {
                var grace = new Beat { Duration = Duration.ThirtySecond, GraceType = type };
                grace.AddNote(new Note { String = ProbeString, Fret = FirstFret + 1 });
                bar.Voices[0].AddGraceBeat(grace);
            }, bar => string.Join(" ; ", bar.Voices[0].Beats.Where(beat => beat.GraceType != GraceType.None && beat.Notes.Count > 0)
                .Select(beat => $"{beat.GraceType} {beat.Duration} fret {Number(beat.Notes[0].Fret)}")) is { Length: > 0 } text ? text : Absent);
        }
    }

    private static IEnumerable<Probe> Whammies()
    {
        (int, int)[] Dive = [(0, 0), (20, -4), (40, -4), (60, -8)];
        (int, int)[] Dip = [(0, 0), (20, -4), (40, -4), (60, 0)];
        (int, int)[] Predive = [(0, -4), (20, -4), (40, -4), (60, -4)];
        (int, int)[] PrediveDive = [(0, -4), (20, -8), (40, -8), (60, -12)];
        (int, int)[] HoldAtDiveEnd = [(0, -8), (20, -8), (40, -8), (60, -8)];
        string Read(Beat beat) => beat.WhammyBarType == WhammyType.None ? Absent : $"{beat.WhammyBarType} {Points(beat.WhammyBarPoints)}";
        Action<Beat, (int Offset, int Value)[]> setPoints = (beat, points) =>
        {
            foreach (var (offset, value) in points)
            {
                beat.AddWhammyBarPoint(new BendPoint(offset, value));
            }
        };

        yield return OnBar("whammy bar: dive", Where.Guitar, ChangeBeat(0, beat => setPoints(beat, Dive)), ReadBeat(0, Read));
        yield return OnBar("whammy bar: dip", Where.Guitar, ChangeBeat(0, beat => setPoints(beat, Dip)), ReadBeat(0, Read));
        yield return OnBar("whammy bar: hold (after a dive)", Where.Guitar, bar =>
        {
            setPoints(Beats(bar)[0], Dive);
            setPoints(Beats(bar)[1], HoldAtDiveEnd);
        }, ReadBeat(1, Read));
        yield return OnBar("whammy bar: pre-dive", Where.Guitar, ChangeBeat(0, beat => setPoints(beat, Predive)), ReadBeat(0, Read));
        yield return OnBar("whammy bar: pre-dive and dive", Where.Guitar, ChangeBeat(0, beat => setPoints(beat, PrediveDive)), ReadBeat(0, Read));
    }

    /// <summary>SS-ED2-PROBED-EXTRAS: the marks the owner builds only when the writer stores them (golpe, rasgueado, wah, barre line, circled string number).</summary>
    private static IEnumerable<Probe> Extras()
    {
        foreach (var type in Enum.GetValues<GolpeType>().Where(type => type != GolpeType.None))
        {
            yield return OnBar($"golpe: {type}", Where.Guitar, ChangeBeat(0, beat => beat.Golpe = type), ReadBeat(0, beat => Named(beat.Golpe)));
        }

        foreach (var type in Enum.GetValues<Rasgueado>().Where(type => type != Rasgueado.None))
        {
            yield return OnBar($"rasgueado: {type}", Where.Guitar, ChangeBeat(0, beat => beat.Rasgueado = type), ReadBeat(0, beat => Named(beat.Rasgueado)));
        }

        foreach (var type in Enum.GetValues<WahPedal>().Where(type => type != WahPedal.None))
        {
            yield return OnBar($"wah pedal: {type}", Where.Guitar, ChangeBeat(0, beat => beat.WahPedal = type), ReadBeat(0, beat => Named(beat.WahPedal)));
        }

        foreach (var shape in new[] { BarreShape.Full, BarreShape.Half })
        {
            yield return OnBar($"barre line: {shape}", Where.Guitar, ChangeBeat(0, beat =>
            {
                beat.BarreShape = shape;
                beat.BarreFret = FirstFret;
            }), ReadBeat(0, beat => beat.BarreShape == BarreShape.None ? Absent : $"{beat.BarreShape} fret {Number(beat.BarreFret)}"));
        }

        yield return OnBar("circled string number", Where.Guitar, ChangeNote(0, note => note.ShowStringNumber = true), ReadNote(0, note => Flag(note.ShowStringNumber)));
    }

    private static IEnumerable<Probe> Fingerings()
    {
        yield return OnBar("left-hand fingering", Where.Guitar, ChangeNote(0, note => note.LeftHandFinger = Fingers.LittleFinger),
            ReadNote(0, note => note.LeftHandFinger == Fingers.Unknown ? Absent : note.LeftHandFinger.ToString()));
        yield return OnBar("right-hand fingering", Where.Guitar, ChangeNote(0, note => note.RightHandFinger = Fingers.MiddleFinger),
            ReadNote(0, note => note.RightHandFinger == Fingers.Unknown ? Absent : note.RightHandFinger.ToString()));
    }

    private static string DrumSound(Bar bar)
    {
        var note = NoteAt(bar, 0);
        var articulations = bar.Staff.Track.PercussionArticulations;
        int index = (int)note.PercussionArticulation;
        if (index < 0 || index >= articulations.Count)
        {
            return Absent;
        }

        var sound = articulations[index];
        return $"{sound.ElementType} id {Number(sound.Id)} plays {Number(sound.OutputMidiNumber)}";
    }

    private static Probe Drum(string mark, int soundId) =>
        OnBar($"drum: {mark}", Where.Drums, ChangeBeat(0, beat => beat.AddNote(new Note { PercussionArticulation = soundId })), DrumSound);

    private static IEnumerable<Probe> Drums()
    {
        yield return Drum("kick (36)", 36);
        yield return Drum("kick, acoustic (35)", 35);
        yield return Drum("snare (38)", 38);
        yield return Drum("snare rim shot (91)", 91);
        yield return Drum("snare side stick (37)", 37);
        yield return Drum("hi-hat closed (42)", 42);
        yield return Drum("hi-hat half open (92)", 92);
        yield return Drum("hi-hat open (46)", 46);
        yield return Drum("hi-hat pedal (44)", 44);
        yield return Drum("tom high (48)", 48);
        yield return Drum("tom medium (47)", 47);
        yield return Drum("tom low (45)", 45);
        yield return Drum("tom very low / floor (43)", 43);
        yield return Drum("tom very high (50)", 50);
        yield return Drum("crash high (49)", 49);
        yield return Drum("crash medium (57)", 57);
        yield return Drum("ride middle (51)", 51);
        yield return Drum("ride bell (53)", 53);
        yield return Drum("ride edge (93)", 93);
        yield return Drum("china (52)", 52);
        yield return Drum("splash (55)", 55);
        yield return OnBar("drum: roll (tremolo on a snare note, 3 marks)", Where.Drums, ChangeBeat(0, beat =>
        {
            beat.AddNote(new Note { PercussionArticulation = 38 });
            beat.TremoloPicking = new TremoloPickingEffect { Marks = 3 };
        }), ReadBeat(0, beat => beat.TremoloPicking == null ? Absent : $"marks {Number(beat.TremoloPicking.Marks)} {beat.TremoloPicking.Style}"));
        yield return OnBar("drum: roll (buzz roll style, 3 marks)", Where.Drums, ChangeBeat(0, beat =>
        {
            beat.AddNote(new Note { PercussionArticulation = 38 });
            beat.TremoloPicking = new TremoloPickingEffect { Marks = 3, Style = TremoloPickingStyle.BuzzRoll };
        }), ReadBeat(0, beat => beat.TremoloPicking == null ? Absent : $"marks {Number(beat.TremoloPicking.Marks)} {beat.TremoloPicking.Style}"));
    }

    private static IEnumerable<Probe> SongTexts()
    {
        yield return OnSong("song: title", score => score.Title = "Probe title", score => Text(score.Title));
        yield return OnSong("song: subtitle", score => score.SubTitle = "Probe subtitle", score => Text(score.SubTitle));
        yield return OnSong("song: artist", score => score.Artist = "Probe artist", score => Text(score.Artist));
        yield return OnSong("song: album", score => score.Album = "Probe album", score => Text(score.Album));
        yield return OnSong("song: words", score => score.Words = "Probe words", score => Text(score.Words));
        yield return OnSong("song: music", score => score.Music = "Probe music", score => Text(score.Music));
        yield return OnSong("song: copyright", score => score.Copyright = "Probe copyright", score => Text(score.Copyright));
        yield return OnSong("song: tab author", score => score.Tab = "Probe tab author", score => Text(score.Tab));
        yield return OnSong("song: instructions", score => score.Instructions = "Probe instructions", score => Text(score.Instructions));
        yield return OnSong("song: notices", score => score.Notices = "Probe notices", score => Text(score.Notices));
        yield return OnSong("tuning name on the guitar staff (Drop D)",
            score => score.Tracks[0].Staves[0].StringTuning = new Tuning("Drop D", [.. HighToLowDropD.Select(pitch => (double)pitch)], false),
            score => $"{Text(score.Tracks[0].Staves[0].StringTuning.Name)} [{string.Join(" ", score.Tracks[0].Staves[0].Tuning.Select(Number))}]");
    }

    private static IEnumerable<Probe> BarMarks()
    {
        yield return OnBar("section marker (letter and text)", Where.Guitar, bar => bar.MasterBar.Section = new Section { Marker = "A", Text = "Verse one" },
            bar => bar.MasterBar.Section == null ? Absent : $"{Text(bar.MasterBar.Section.Marker)} / {Text(bar.MasterBar.Section.Text)}");
        foreach (var direction in Enum.GetValues<Direction>())
        {
            yield return OnBar($"direction: {direction}", Where.Guitar, bar => bar.MasterBar.AddDirection(direction),
                bar => bar.MasterBar.Directions != null && bar.MasterBar.Directions.Has(direction) ? direction.ToString() : Absent);
        }
    }

    private static string ChordText(Beat beat)
    {
        var chord = beat.Chord;
        return chord == null
            ? Absent
            : $"{Text(chord.Name)} frets [{string.Join(" ", chord.Strings.Select(Number))}] first fret {Number(chord.FirstFret)} barre [{string.Join(" ", chord.BarreFrets.Select(Number))}] " +
              $"name {Flag(chord.ShowName)} diagram {Flag(chord.ShowDiagram)} fingering {Flag(chord.ShowFingering)}";
    }

    private static Probe ChordProbe(string mark, string id, Action<Chord> shape) =>
        OnBar(mark, Where.Guitar, bar =>
        {
            var chord = new Chord { Name = "Am", Staff = bar.Staff };
            shape(chord);
            bar.Staff.AddChord(id, chord);
            Beats(bar)[0].ChordId = id;
        }, ReadBeat(0, ChordText));

    private static IEnumerable<Probe> TextAndChords()
    {
        yield return OnBar("free text on a beat", Where.Guitar, ChangeBeat(0, beat => beat.Text = "rit. poco a poco"), ReadBeat(0, beat => Text(beat.Text)));
        yield return ChordProbe("chord: name and open diagram", "chord-am", chord => chord.Strings = [0, 1, 2, 2, 0, -1]);
        yield return ChordProbe("chord: barre and first fret", "chord-f", chord =>
        {
            chord.Name = "F";
            chord.FirstFret = 5;
            chord.Strings = [5, 5, 6, 7, 7, 5];
            chord.BarreFrets = [5];
        });
        yield return ChordProbe("chord: name hidden", "chord-hide-name", chord =>
        {
            chord.Strings = [0, 1, 2, 2, 0, -1];
            chord.ShowName = false;
        });
        yield return ChordProbe("chord: diagram hidden", "chord-hide-diagram", chord =>
        {
            chord.Strings = [0, 1, 2, 2, 0, -1];
            chord.ShowDiagram = false;
        });
        yield return ChordProbe("chord: fingering hidden", "chord-hide-fingering", chord =>
        {
            chord.Strings = [0, 1, 2, 2, 0, -1];
            chord.ShowFingering = false;
        });
        yield return OnBar("lyrics: two verses", Where.Guitar, bar =>
        {
            Beats(bar)[0].Lyrics = ["la", "lo"];
            Beats(bar)[1].Lyrics = ["le", "li"];
        }, bar => string.Join(" / ", Beats(bar).Take(2).Select(beat => beat.Lyrics == null ? Absent : string.Join("|", beat.Lyrics.Select(Text)))) is var text && text.Contains("la", StringComparison.Ordinal) ? text : Absent);
    }

    private static List<Probe> AllProbes() =>
    [
        .. SongTexts(), .. BarMarks(), .. Bends(), .. Vibratos(), .. Harmonics(), .. Slides(), .. NoteFlags(), .. Strokes(), .. Graces(), .. Whammies(),
        .. Fingerings(), .. Drums(), .. TextAndChords(), .. Extras(),
    ];

    /// <summary>Marks the alphaTab model has no field for; they cannot be put in the song, so the list names them.</summary>
    private static readonly (string Mark, string Detail)[] MarksWithoutField =
    [
        ("drum: sticking R and L", "alphaTab 1.8.4 has no sticking field (no property on Note or Beat; checked in the package)"),
        ("pick scrape (up or down)", "alphaTab 1.8.4 has no pick scrape field (PickStroke is only Up or Down; checked in the package)"),
    ];

    /// <summary>The kinds of marks the brief asks for; each must appear in the list.</summary>
    private static readonly string[] RequiredGroups =
    [
        "bend:", "vibrato:", "harmonic:", "hammer-on", "pull-off", "slide:", "palm mute", "let ring", "dead note", "ghost note", "tapping", "slap", "pop",
        "tremolo picking:", "pick stroke", "strum:", "accent", "heavy accent", "staccato", "tenuto", "grace note:", "whammy bar:", "left-hand fingering",
        "right-hand fingering", "drum: kick", "drum: snare", "drum: hi-hat", "drum: tom", "drum: crash", "drum: ride", "drum: roll", "drum: sticking",
        "song: title", "song: subtitle", "song: artist", "song: album", "song: words", "song: music", "song: copyright", "song: tab author",
        "song: instructions", "song: notices", "section marker", "direction:", "tuning name", "free text", "chord:", "lyrics:",
    ];

    /// <summary>Advice for the marks where the default wording does not fit (the mark name, then what to do if it is rounded or lost).</summary>
    private static readonly Dictionary<string, string> SpecialAdvice = new()
    {
        ["bend: fast style"] = "write a normal bend, tell the owner the fast style is dropped",
        ["bend: grace-note bend"] = "write the bend on the next normal note instead, tell the owner",
        ["drum: roll (buzz roll style, 3 marks)"] = "write a normal roll, tell the owner the buzz style is dropped",
        ["chord: barre and first fret"] = "write one barre fret; the reopened chord lists it twice, so read it as one",
    };

    private sealed record Row(string Mark, string Verdict, string Lost, string Instead);

    private static Row Compare(Probe probe, string before, string after)
    {
        SpecialAdvice.TryGetValue(probe.Mark, out string? special);
        if (before == after)
        {
            return new Row(probe.Mark, "kept", KeptText, KeptAdvice);
        }

        if (after == Absent)
        {
            return new Row(probe.Mark, "lost", $"all of it (was: {before})", special ?? probe.LostAdvice ?? LostAdvice);
        }

        return new Row(probe.Mark, "rounded", $"was: {before}; now: {after}", special ?? probe.RoundedAdvice ?? RoundedAdvice);
    }

    private static string Cell(string text) => text.Replace("|", "/", StringComparison.Ordinal);

    private static string Report(IEnumerable<Row> rows)
    {
        var report = new StringBuilder();
        report.AppendLine("# Stage 2 marks: alphaTab 1.8.4 Guitar Pro writer, save and reopen");
        report.AppendLine();
        report.AppendLine("One generated song, saved with the app's saver as .gp, reopened with the app's reader. A dash means the mark is not there.");
        report.AppendLine();
        report.AppendLine("| Mark | Result | What is lost | What we would do instead |");
        report.AppendLine("| --- | --- | --- | --- |");
        foreach (var row in rows)
        {
            report.Append(CultureInfo.InvariantCulture, $"| {Cell(row.Mark)} | {row.Verdict} | {Cell(row.Lost)} | {Cell(row.Instead)} |").AppendLine();
        }

        return report.ToString();
    }

    [Fact]
    public void WriterProbe_SavesAndReopensOneSongWithEveryStage2MarkAndListsWhatSurvives()
    {
        var probes = AllProbes();
        var built = Build(probes);
        var before = probes.Select((probe, index) => Read(probe, built.Score, built.MasterBarOfProbe[index])).ToList();

        // The writer's bytes directly: the app's saver now refuses a song whose marks would be lost (the grace-note bend is), and this probe lists exactly those.
        var reopened = ScoreReader.Load(GuitarProWriter.ToBytes(built.Score));

        var rows = new List<Row>();
        for (int index = 0; index < probes.Count; index++)
        {
            string after = Read(probes[index], reopened, built.MasterBarOfProbe[index]);
            rows.Add(Compare(probes[index], before[index], after));
        }

        rows.AddRange(MarksWithoutField.Select(field => new Row(field.Mark, "lost", field.Detail, "skip it, tell the owner")));

        string reportFolder = Path.Combine(Path.GetTempPath(), "claude");
        Directory.CreateDirectory(reportFolder);
        File.WriteAllText(Path.Combine(reportFolder, ReportName), Report(rows), new UTF8Encoding(false));

        Assert.Equal(probes.Count + MarksWithoutField.Length, rows.Count);
        Assert.Equal(ExpectedNotKept, rows.Where(row => row.Verdict != "kept").Select(row => $"{row.Mark}: {row.Verdict}"));
        Assert.All(rows, row => Assert.Contains(row.Verdict, Verdicts));
        Assert.All(before, text => Assert.NotEqual(Absent, text));
        foreach (string group in RequiredGroups)
        {
            Assert.Contains(rows, row => row.Mark.StartsWith(group, StringComparison.Ordinal));
        }
    }
}
