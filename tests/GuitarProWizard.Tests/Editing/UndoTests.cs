using AlphaTab.Model;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Maps;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using Xunit.Abstractions;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

public class UndoTests(ITestOutputHelper output)
{
    private const string Header = "\\title \"T\" . ";
    private const string TrackA = "\\track \"A\" :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 | 0.6 2.6 3.6 0.6 | 2.6 2.6 2.6 2.6 | ";
    private const string TrackB = "\\track \"B\" :4 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 | 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 | ";
    private const string TrackC = "\\track \"C\" :4 7.6 7.6 7.6 7.6 | r r r r | r r r r | r r r r | ";
    private const string ThreeTracks = Header + TrackA + TrackB + TrackC;
    private const string CurveSong = Header + "\\track \"A\" :4 0.6{b (0 4)} 2.6 3.6{v} 0.6 | 5.6 5.6 5.6 5.6 | ";
    private const string DrumSong = Header + "\\track \"D\" \\instrument percussion :4 r 42 38 42 |";
    private const string KeysSong = Header + "\\track \"K\" \\instrument 0 :4 c4 d4 e4 f4 |";
    private const string GuitarAndEmptyTrack = Header + TrackA + "\\track \"E\" :4 r r r r | r r r r | r r r r | r r r r | ";
    private const string EmptyEnd = Header + "\\track \"A\" :4 0.6 2.6 3.6 0.6 | r.1 | r.1 |";
    private const int OverdrivenGuitar = 29;
    private const int LowE = 40;
    private const int RollQuarter = 960;

    /// <summary>The start of the empty second bar of <see cref="EmptyEnd"/>, where the roll sweep case adds its note.</summary>
    private const int RollNoteStart = 4 * RollQuarter;
    private const int MemoryLimitBytes = 100 * 1024 * 1024;
    private const int ProbeBars = 300;
    private const int ProbeEdits = 10_000;

    private static readonly int[] DropD = [38, 45, 50, 55, 59, 64];
    private static readonly int[] ReviewBeatIndexes = [0, 1];

    /// <summary>The drums of <see cref="DrumSong"/>'s kit that the second edit of the two-step sweep tries.</summary>
    private static readonly int[] SweepDrums = [38, 42];

    /// <summary>One command to sweep: the song, what must be done to the song first, and the command (made for the song).</summary>
    private sealed record Case(string Song, Func<Score, IEditCommand> Make, Action<Score>? Setup = null);

    private static List<BeatPosition> At(params int[] beats) => beats.Select(beat => Beat(0, beat)).ToList();

    private static Case On(string song, Func<IEditCommand> make, Action<Score>? setup = null) => new(song, _ => make(), setup);

    private static Case OnThreeTracks(Func<IEditCommand> make, Action<Score>? setup = null) => On(ThreeTracks, make, setup);

    private static readonly ScaleChoice MapScale = new(ScaleTable.Find("Natural Minor")!, 9);

    /// <summary>A change that the case starts from.</summary>
    private static void Done(Score score, IEditCommand command) => Assert.True(command.Apply(score).Success);

    /// <summary>A reset of a track whose volume and pan were moved (the mixer that moved them knows the song's own values).</summary>
    private static ResetTrackMixCommand ResetOfChangedTrack(Score score)
    {
        var mixer = new TrackMixer(score);
        mixer.SetVolume(1, 30);
        mixer.SetPan(1, 40);
        return new ResetTrackMixCommand(mixer, 1);
    }

    private static PitchRemap Remap(string rules) => PitchRemap.TryParse(rules, out var table, out _) ? table : throw new ArgumentException(rules);

    /// <summary>Gives the second note an exact curve (the first has a Guitar Pro bend and the third a vibrato mark in <see cref="CurveSong"/>).</summary>
    private static void SetUpCurves(Score score)
    {
        var notes = ScoreFacts.AllNotes(score).Take(3).ToList();
        notes[0].BendPoints = [new BendPoint(0, 0), new BendPoint(60, 4)];
        NotePerformances.Set(notes[1], new NotePerformance(PitchWheel: [new PitchWheelPoint(0, 0), new PitchWheelPoint(RollQuarter / 2, BendCurve.WheelPerSemitone)]));
        notes[2].Vibrato = VibratoType.Slight;
    }

    /// <summary>Gives the first notes a timing offset, for the commands that move it.</summary>
    private static void SetUpOffsets(Score score)
    {
        foreach (var note in ScoreFacts.AllNotes(score).Take(3))
        {
            NotePerformances.Set(note, new NotePerformance(OffsetTicks: 30));
        }
    }

    /// <summary>Gives the first note a sound that runs past the next note, and Let ring, for the commands that cut it.</summary>
    private static void SetUpLongSound(Score score)
    {
        var note = ScoreFacts.AllNotes(score).First();
        NotePerformances.Set(note, new NotePerformance(LengthTicks: 2880));
        note.IsLetRing = true;
    }

    /// <summary>Gives the first bar three beats, so its music is in the wrong bar.</summary>
    private static void SetUpThreeQuarters(Score score) => score.MasterBars[0].TimeSignatureNumerator = 3;

    private static void SetUpRepeat(Score score)
    {
        RepeatCommand.End(1, 2).Apply(score);
        RepeatCommand.Start(0, true).Apply(score);
    }

    /// <summary>Every command class of Core/Editing at least once. A new command class must be added here (the test below checks it).</summary>
    private static List<Case> AllCases() =>
    [
        OnThreeTracks(() => new SetFretCommand(Beat(0, 0), 1, 5)),
        OnThreeTracks(() => new NewTripletCommand(Beat(0, 0), Duration.Quarter)),
        OnThreeTracks(() => MoveNoteCommand.ToFret(Beat(0, 0), 1, 2)),
        OnThreeTracks(() => new RemoveNoteCommand(Beat(0, 0), 1)),
        OnThreeTracks(() => new SetPitchCommand(Beat(0, 0), LowE + 12, 1)),
        OnThreeTracks(() => new EnterPlayedKeysCommand(Beat(0, 0), [new PlayedKey(LowE + 12, 90), new PlayedKey(LowE + 16, 70)])),
        OnThreeTracks(() => new SpellingCommand(Beat(0, 1), 1, NoteAccidentalMode.ForceFlat)),
        OnThreeTracks(() => new SetNotePitchCommand([new SelectedItem(Beat(0, 0), null)], 0, 3)),
        OnThreeTracks(() => new RemapScaleCommand([new SelectedItem(Beat(0, 0), null)], new ScaleChoice(ScaleTable.Find("Major")!, 0), new ScaleChoice(ScaleTable.Find("Major")!, 2), OutOfScaleRule.Nearest)),
        OnThreeTracks(() => new TransposeDiatonicallyCommand([new SelectedItem(Beat(0, 0), null)], new ScaleChoice(ScaleTable.Find("Major")!, 0), 2, OutsideDirection.Up)),
        OnThreeTracks(() => new TransposeNotesCommand([new SelectedItem(Beat(0, 0), null)], 2)),
        OnThreeTracks(() => new InvertIntervalsCommand([new SelectedItem(Beat(0, 0), null)], LowE + 12, null, OutsideDirection.Up)),
        OnThreeTracks(() => new ReversePitchesCommand([new SelectedItem(Beat(0, 0), null), new SelectedItem(Beat(0, 1), null)])),
        OnThreeTracks(() => new RotatePitchesCommand([new SelectedItem(Beat(0, 0), null), new SelectedItem(Beat(0, 1), null)], 1)),
        OnThreeTracks(() => new RetrogradeCommand([new SelectedItem(Beat(0, 0), null), new SelectedItem(Beat(0, 3), null)])),
        OnThreeTracks(() => new RetrogradeInversionCommand([new SelectedItem(Beat(0, 0), null), new SelectedItem(Beat(0, 3), null)], LowE + 12, null, OutsideDirection.Up)),
        OnThreeTracks(() => new ChordBuilderCommand([new SelectedItem(Beat(0, 0), null), new SelectedItem(Beat(0, 1), null)], new ChordSpec(0, ChordQualities.Find("Major")!) { Voicing = ChordVoicing.GuitarShape }, "C")),
        OnThreeTracks(() => new HarmonizeCommand([new SelectedItem(Beat(0, 0), null), new SelectedItem(Beat(0, 1), null)], new ScaleChoice(ScaleTable.Find("Major")!, 0), HarmonyKind.Triad, true, OutsideDirection.Up, false)),
        OnThreeTracks(() => new ChangeVelocityCommand([new SelectedItem(Beat(0, 0), null)], 30, false)),
        OnThreeTracks(() => new SetVelocityCommand([new SelectedItem(Beat(0, 0), null)], 100)),
        OnThreeTracks(() => new CompressVelocityCommand(At(0, 1, 2).Select(position => new SelectedItem(position, null)).ToList(), 100, 300)),
        OnThreeTracks(() => new RampVelocityCommand(At(0, 1, 2).Select(position => new SelectedItem(position, null)).ToList(), 30, 120, RampCurve.Straight, 100)),
        OnThreeTracks(() => new RemapPitchesCommand([new SelectedItem(Beat(0, 0), null)], Remap("E2>F2"))),
        OnThreeTracks(() => new RemapMixedCommand([new SelectedItem(Beat(0, 0), null)], Remap("E2>F2"))),
        OnThreeTracks(() => new SetLengthCommand(At(0), Duration.Eighth)),
        On(NoteCommandTests.Song("0.6.4{d} 2.6.8 3.6.4 0.6.4 |"), () => new DotCommand(At(0), 0)),
        OnThreeTracks(() => new ScaleLengthsCommand(At(1), false)),
        OnThreeTracks(() => new LengthByCommand(At(1), false, LengthByUnit.Ticks, 480)),
        OnThreeTracks(() => RestCommand.ToRest(At(1), Duration.Eighth)),
        OnThreeTracks(() => new ClearBarsCommand(At(0))),
        OnThreeTracks(() => new SplitCommand(At(1))),
        OnThreeTracks(() => new JoinCommand(At(0, 1))),
        OnThreeTracks(() => DeleteBeatsCommand.LeaveRests(At(1))),
        On(NoteCommandTests.Song("0.6 r.4 3.6 0.6 |"), () => new UseEmptySpaceCommand(Beat(0, 1), Duration.Eighth),
            score => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].IsEmpty = true),
        OnThreeTracks(() => new TieCommand([Beat(1, 1)])),
        On(NoteCommandTests.Song("0.6 (2.6 4.5) 3.6 0.6 |"), () => new TieCommand(At(1), 1)),
        On(NoteCommandTests.Song("0.6 r.4 r.4 3.6 |"), () => new SetLengthCommand(At(0), Duration.Half)),
        On(NoteCommandTests.Song("0.6.4 r.8 r.4 3.6.4 3.6.8 |"), () => new DotCommand(At(0), 1)),
        On(NoteCommandTests.Song("0.6 2.6 r.4 r.4 | 5.6 5.6 5.6 5.6 |"), () => new TimeSignatureCommand(0, 3, 4)),
        OnThreeTracks(() => new UntieCommand([Beat(1, 1)]), score => new TieCommand([Beat(1, 1)]).Apply(score)),
        OnThreeTracks(() => new TupletCommand(At(0, 1, 2), 3, 2)),
        OnThreeTracks(() => new RemoveTupletCommand(At(1)), score => new TupletCommand(At(0, 1, 2), 3, 2).Apply(score)),
        On(NoteCommandTests.Song("3.6{tu 3} 5.6{tu 3} 7.6{tu 3} 3.5{tu 3} 5.5{tu 3} 7.5{tu 3} |"), () => new ReplaceTupletCommand(At(0, 1, 2, 3, 4, 5), 6, 4)),
        OnThreeTracks(() => new InsertBarsCommand(1, 1)),
        OnThreeTracks(() => new DeleteBarsCommand(1, 1)),
        OnThreeTracks(() => new EntryCommand([RestCommand.ToRest(At(0), Duration.Eighth), new SetFretCommand(Beat(0, 0), 1, 5)])),
        On(NoteCommandTests.Song("0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |"), () => new InsertBeatCommand(Beat(0, 1), Duration.Eighth)),
        On(NoteCommandTests.Song("0.6 2.6 |"), () => new FillBarCommand(Beat(0, 0), Duration.Quarter)),
        // The second track takes the edit made before the command: a fret on the whole-bar rest itself needs the command first.
        On(Header + "\\track \"A\" \\ts 3 4 r.1 | \\track \"B\" :4 0.6 2.6 3.6 |", () => new WriteFullBarRestCommand(Beat(0, 0))),
        new Case(EmptyEnd, score => TrimEmptyEndCommand.For(score)),
        On(NoteCommandTests.Song("0.6 2.6 3.6 5.6 | r r r r |"), () => new WriteOutRepeatsCommand(new BeatPosition(0, 0, 1, 0, 0)),
            score => score.Tracks[0].Staves[0].Bars[1].SimileMark = SimileMark.Simple),
        OnThreeTracks(() => new TimeSignatureCommand(1, 5, 4)),
        OnThreeTracks(() => new KeySignatureCommand(1, new MusicalKey(7, 1))),
        OnThreeTracks(() => new TempoCommand(1, 90)),
        OnThreeTracks(() => TempoCommand.Remove(1), score => new TempoCommand(1, 90).Apply(score)),
        OnThreeTracks(() => new TempoRampCommand(0, 1, 3, 140, 100, true)),
        new(Header + "\\track \"A\" :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 | 7.6 7.6 7.6 7.6 r |", score => new FixBarLengthsCommand(SongCheck.BarLengths(score))),
        OnThreeTracks(() => RepeatCommand.End(1, 2)),
        OnThreeTracks(() => new EndingCommand(1, 1, 1), SetUpRepeat),
        OnThreeTracks(() => new AddTrackCommand(InstrumentFamily.Guitars, OverdrivenGuitar, "Lead")),
        OnThreeTracks(() => new DeleteTrackCommand(2)),
        OnThreeTracks(() => new DuplicateTrackCommand(1)),
        OnThreeTracks(() => new MoveTrackCommand(2, -1)),
        OnThreeTracks(() => new SetTrackNameCommand(1, "Rhythm", "Rh")),
        new Case(ThreeTracks, score => new SetTrackVolumeCommand(new TrackMixer(score), 1, 50)),
        new Case(ThreeTracks, score => new SetTrackPanCommand(new TrackMixer(score), 1, -60)),
        new Case(ThreeTracks, score => ResetOfChangedTrack(score)),
        OnThreeTracks(() => new SetInstrumentCommand(1, OverdrivenGuitar)),
        OnThreeTracks(() => new ChangeSoundCommand(1, OverdrivenGuitar)),
        OnThreeTracks(() => new SetSoundChangeCommand(1, 1, OverdrivenGuitar)),
        OnThreeTracks(() => new RemoveSoundChangeCommand(1, 1), score => new SetSoundChangeCommand(1, 1, OverdrivenGuitar).Apply(score)),
        OnThreeTracks(() => new SetStaffViewCommand(0, false, true)),
        OnThreeTracks(() => new SetTuningCommand(0, DropD, 0, TuningKeep.Sound)),
        OnThreeTracks(() => new ChangeInstrumentCommand(0, InstrumentSetups.Find("Bass")!, false)),
        OnThreeTracks(() => new SetWrittenPitchCommand(1, 2)),
        OnThreeTracks(() => new SetCapoCommand(0, 2, TuningKeep.Frets)),
        OnThreeTracks(() => new DeleteSelectionCommand([new SelectedItem(Beat(0, 0), null)])),
        On(NoteCommandTests.Song("0.6 2.6 3.6 5.6 |"), () => new SlurStepCommand(DeleteBeatsCommand.LeaveRests([Beat(0, 3)])),
            score => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[2].IsLegatoOrigin = true),
        OnThreeTracks(() => new CutCommand([new SelectedItem(Beat(0, 0), null)])),
        new Case(ThreeTracks, score => new PasteCommand(ClipboardContent.Copy(score, [new SelectedItem(Beat(0, 0), null)], out _)!, Beat(3, 0))),
        OnThreeTracks(() => new HumanizeCommand(At(0, 1, 2).Select(position => new SelectedItem(position, null)).ToList(), 10, 20, 15, 7)),
        OnThreeTracks(() => new RandomizeCommand(At(0, 1, 2).Select(position => new SelectedItem(position, null)).ToList(), new RandomizeSettings(30, 30), 7)),
        OnThreeTracks(() => new RandomizePitchCommand(At(0, 1, 2).Select(position => new SelectedItem(position, null)).ToList(), new RandomPitchRange(3), 7)),
        On(NoteCommandTests.Song("(0.6 2.5 2.4).2 3.6.4 5.6.4 |"), () => new ArpeggioCommand([new SelectedItem(Beat(0, 0), null)], ArpeggioPattern.UpDown, ArpeggioSubdivision.Eighth, [], 1)),
        On(NoteCommandTests.Song("(0.6 2.5 2.4).4 3.6.4 r.2 |"), () => new StrumCommand([new SelectedItem(Beat(0, 0), null)], new StrumSettings(StrumDirection.Down, StrumSettings.MediumTicks, LetRingChoice.On))),
        On(NoteCommandTests.Song("(0.6 2.5 2.4).2 3.6.4 5.6.4 |"), () => new StrumCommand([new SelectedItem(Beat(0, 0), null)], new StrumSettings(StrumDirection.Keep, StrumSettings.FastTicks, LetRingChoice.Leave, "D-DU-UDU"))),
        On(NoteCommandTests.Song("5.6 7.6 r.2 |"), () => TrillCommandTests.Trill(TrillSecond.SemitoneUp, 0, Duration.Sixteenth, 0, 1)),
        On(NoteCommandTests.Song("5.6.2 5.6.4 5.6.4 |"), () => TremoloCommandTests.Tremolo(Duration.Sixteenth, 0, 1)),
        On(NoteCommandTests.Song("5.6 7.6 r.2 |"), () => SlideCommandTests.Slide(SlideKind.Legato)),
        OnThreeTracks(() => new QuantizeCommand(At(0, 1, 2).Select(position => new SelectedItem(position, null)).ToList(), new QuantizeSettings(240, 100)), SetUpOffsets),
        On(EmptyEnd, () => new RollChangeCommand(0, 0, 0, [], [new RollNoteChange(RollNoteStart, RollQuarter, RollQuarter, LowE + 12)], "Add note", RollQuarter / 4)),
        OnThreeTracks(() => new SetVelocitiesCommand([(new SelectedItem(Beat(0, 0), null), 100), (new SelectedItem(Beat(0, 1), null), 40)])),
        OnThreeTracks(() => new PasteLaneValuesCommand([new SelectedItem(Beat(0, 0), null), new SelectedItem(Beat(0, 1), null)], [100, 40])),
        OnThreeTracks(() => new RollGhostNoteCommand([new SelectedItem(Beat(0, 0), null)], isOn: true)),
        OnThreeTracks(() => new RollTechniqueCommand([new SelectedItem(Beat(0, 0), null)], RollTechnique.PalmMute, true)),
        On(NoteCommandTests.Song("0.6.8 2.6.8 3.6.8 5.6.8 0.6.8 2.6.8 3.6.8 5.6.8 |"), () => new SwingCommand(At(0, 1, 2, 3).Select(position => new SelectedItem(position, null)).ToList(), SwingUnit.Eighth, 66)),
        On(NoteCommandTests.Song("0.6.8 2.6.8 3.6.8 5.6.8 0.6.8 2.6.8 3.6.8 5.6.8 |"), () => new GrooveCommand(At(0, 1, 2, 3).Select(position => new SelectedItem(position, null)).ToList(), SwingUnit.Eighth, 60, 15, GrooveFeel.LaidBack)),
        On(NoteCommandTests.Song("r.4 3.5.4 r.4 r.4 |"), () => new GraceNoteCommand([new SelectedItem(Beat(0, 1), null)])),
        On(DrumSong, () => new FlamCommand([new SelectedItem(Beat(0, 1), null)], isOn: true)),
        On(DrumSong, () => new DrumRollCommand([new SelectedItem(Beat(0, 1), null)], Duration.Sixteenth, isOn: true)),
        On(DrumSong, () => new HiHatStateCommand([new SelectedItem(Beat(0, 1), null)])),
        On(DrumSong, () => new RimShotCommand([new SelectedItem(Beat(0, 2), null)], isOn: true)),
        On(NoteCommandTests.Song("5.6 7.6 r.2 |"), () => new PalmMuteCommand([new SelectedItem(Beat(0, 0), null)])),
        On(NoteCommandTests.Song("5.6 7.6 r.2 |"), () => new LetRingCommand([new SelectedItem(Beat(0, 0), null)])),
        On(NoteCommandTests.Song("5.6 7.6 r.2 |"), () => new DeadNoteCommand([new SelectedItem(Beat(0, 0), null)])),
        On(NoteCommandTests.Song("5.6 7.6 r.2 |"), () => new GhostNoteCommand([new SelectedItem(Beat(0, 0), null)])),
        On(NoteCommandTests.Song("r.4 3.5.4 r.4 r.4 |"), () => new GraceNoteCommand([new SelectedItem(Beat(0, 1), null)], new GraceSettings(GraceKind.Acciaccatura, [-2, -1]))),
        On(DrumSong, () => new GraceNoteCommand([new SelectedItem(Beat(0, 1), null)], new GraceSettings(GraceKind.Appoggiatura, [-1, 1, 2]))),
        On(NoteCommandTests.Song("5.6 7.6 r.2 |"), () => new FingeringCommand([new SelectedItem(Beat(0, 0), null), new SelectedItem(Beat(0, 1), null)], "1 p")),
        On(NoteCommandTests.Song("5.6 7.6 r.2 |"), () => new WhammyCommand([new SelectedItem(Beat(0, 0), null)], new WhammySettings(WhammyKind.Dip, -4))),
        On(NoteCommandTests.Song("5.6 7.6 r.2 |"), () => new GuitarBendCommand([new SelectedItem(Beat(0, 0), null)], GuitarBendSettings.Default)),
        On(NoteCommandTests.Song("5.6 {b (0 4)} -.6 r.2 |"), () => new NoBendCommand([new SelectedItem(Beat(0, 0), null)])),
        On(NoteCommandTests.Song("5.6 7.6 r.2 |"), () => new GolpeCommand([new SelectedItem(Beat(0, 0), null)], GolpeType.Thumb)),
        On(NoteCommandTests.Song("5.6 7.6 r.2 |"), () => new RasgueadoCommand([new SelectedItem(Beat(0, 0), null)], Rasgueado.Mi)),
        On(NoteCommandTests.Song("5.6 7.6 r.2 |"), () => new WahPedalCommand([new SelectedItem(Beat(0, 0), null)], WahPedal.Open)),
        On(NoteCommandTests.Song("5.6{f} 7.6 r.2 |"), () => new FadeOffCommand([new SelectedItem(Beat(0, 0), null)])),
        On(NoteCommandTests.Song("5.6 7.6 r.2 |"), () => new BarreCommand([new SelectedItem(Beat(0, 0), null)], BarreShape.Full, 5)),
        On(NoteCommandTests.Song("5.6 7.6 r.2 |"), () => new StringNumberCommand([new SelectedItem(Beat(0, 0), null)])),
        On(NoteCommandTests.Song("5.6 7.6 r.2 |"), () => new ArticulationCommand([new SelectedItem(Beat(0, 0), null)], NoteFlag.Accent)),
        On(NoteCommandTests.Song("5.6 7.6 r.2 |"), () => new VibratoMarkCommand([new SelectedItem(Beat(0, 0), null)], VibratoType.Wide)),
        On(NoteCommandTests.Song("12.6 7.6 r.2 |"), () => new HarmonicCommand([new SelectedItem(Beat(0, 0), null)], HarmonicType.Natural)),
        On(NoteCommandTests.Song("5.6{h} 7.6{pm} r.2 |"), () => new ClearTechniquesCommand([new SelectedItem(Beat(0, 0), null), new SelectedItem(Beat(0, 1), null)])),
        On(NoteCommandTests.Song("5.6 7.6 r.2 |"), () => new Stage3MarkCommand([new SelectedItem(Beat(0, 0), null)], new Stage3Mark("octave line", beat => beat.Ottava == Ottavia.Regular ? null : beat.Ottava.ToString(), (beat, value) => beat.Ottava = Enum.Parse<Ottavia>(value), beat => beat.Ottava = Ottavia.Regular), "_8va")),
        On(NoteCommandTests.Song("5.6 7.6 r.2 |"), () => new DynamicCommand([new SelectedItem(Beat(0, 0), null)], DynamicValue.PP)),
        On(NoteCommandTests.Song("5.6 7.6 r.2 |"), () => new HairpinCommand([new SelectedItem(Beat(0, 0), null), new SelectedItem(Beat(0, 1), null)], CrescendoType.Crescendo)),
        On(NoteCommandTests.Song("5.6 7.6 r.2 |"), () => new ShowDynamicsCommand(false)),
        On(NoteCommandTests.Song("5.6 7.6 r.2 |"), () => new SlurCommand([new SelectedItem(Beat(0, 0), null), new SelectedItem(Beat(0, 1), null)], false)),
        On(NoteCommandTests.Song("5.6 7.6 r.2 |"), () => new FermataCommand([new SelectedItem(Beat(0, 2), null)], FermataType.Medium)),
        On(NoteCommandTests.Song("5.6 7.6 r.2 |"), () => new OctaveLineCommand([new SelectedItem(Beat(0, 0), null), new SelectedItem(Beat(0, 1), null)], Ottavia._8va)),
        OnThreeTracks(() => new AccidentalCommand([new SelectedItem(Beat(0, 1), null)], AccidentalShow.None), score => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Notes[0].AccidentalMode = NoteAccidentalMode.ForceFlat),
        On(KeysSong, () => new SustainPedalCommand(0, 0, 0, 2 * RollQuarter, isOn: true)),
        On(EmptyEnd, () => new RollRecordTakeCommand(0, 0, 0, new RollTake(0, 3 * RollNoteStart, [new RecordedNote(LowE + 12, 90, RollNoteStart + 250, 500, RollNoteStart + 240, 480)], []), RollQuarter / 4)),
        On(EmptyEnd, () => new RollRunStep(new RollChangeCommand(0, 0, 0, [], [new RollNoteChange(RollNoteStart, RollQuarter, RollQuarter, LowE + 12)], "Add note", RollQuarter / 4))),
        // The two steps change no beat, so the sweep can put an edit of a beat between them.
        new Case(ThreeTracks, score =>
        {
            var before = new BarNumbersCommand(BarNumberDisplay.Hide);
            before.Apply(score);
            return new ReplaceLastStepCommand(before, new BarsPerLineCommand(2));
        }),
        new Case(GuitarAndEmptyTrack, score => RollOperations.MoveToTrack(score, RollModel.Build(score, 0, 0), [RollModel.Build(score, 0, 0).NotesInBar(0)[0].Item], 1).Command!),
        new Case(GuitarAndEmptyTrack, score => RollOperations.CopyToTracks(score, RollModel.Build(score, 0, 0), [RollModel.Build(score, 0, 0).NotesInBar(0)[0].Item], [1]).Command!),
        OnThreeTracks(() => new JoinBarsCommand(0, 1)),
        OnThreeTracks(() => new SplitBarCommand(Beat(0, 2))),
        On(NoteCommandTests.Song("0.3 2.3 r.2 |"), () => new RefretCommand([new SelectedItem(Beat(0, 0), null), new SelectedItem(Beat(0, 1), null)], 4, 6, 0, 24)),
        OnThreeTracks(() => new ClearPlaybackCommand(At(0, 1, 2).Select(position => new SelectedItem(position, null)).ToList()), SetUpOffsets),
        OnThreeTracks(() => new DisplaceCommand(At(0, 1, 2, 3).Select(position => new SelectedItem(position, null)).ToList(), 480, DisplaceEdge.Wrap)),
        OnThreeTracks(() => new BendCommand(At(0, 1, 2).Select(position => new SelectedItem(position, null)).ToList(), new BendSettings(BendDirection.Both, 2, 100, BendShape.Triangle, 480))),
        OnThreeTracks(() => new RollCurvePointCommand(new SelectedItem(Beat(0, 0), null), CurveEdit.Add, 0, RollQuarter / 2, BendCurve.WheelPerSemitone, RollCurveLimit.Guitar)),
        OnThreeTracks(() => new BendRampCommand(At(0, 1, 2).Select(position => new SelectedItem(position, null)).ToList(), 0, 300, RampCurve.SlowStart, 80)),
        OnThreeTracks(() => new RollCurvePasteCommand(At(0, 1, 2).Select(position => new SelectedItem(position, null)).ToList(), new RollCopiedCurve([new(0, 0), new(RollQuarter / 2, BendCurve.WheelPerSemitone)], RollQuarter), RollCurveLimit.Guitar)),
        OnThreeTracks(() => new RollCurveRampCommand(At(0, 1, 2).Select(position => new SelectedItem(position, null)).ToList(), RollRampEnd.End, RampCurve.FastStart, RollCurveLimit.Guitar)),
        OnThreeTracks(() => new RollBendPresetCommand(At(0, 1, 2).Select(position => new SelectedItem(position, null)).ToList(), new BendSettings(BendDirection.Up, 2, 100, BendShape.Triangle, 480), RollCurveLimit.Guitar)),
        OnThreeTracks(() => new RollVibratoCommand(At(0, 1, 2).Select(position => new SelectedItem(position, null)).ToList(), RollVibratoSettings.Default, RollCurveLimit.Guitar)),
        On(NoteCommandTests.Song("14.3 3.5 r.2 |"), () => new RollMarkCommand(At(0).Select(position => new SelectedItem(position, null)).ToList(), RollMark.ArtificialHarmonic, true)),
        On(NoteCommandTests.Song("19.6 3.5 r.2 |"), () => new RollMarkCommand(At(0).Select(position => new SelectedItem(position, null)).ToList(), RollMark.NaturalHarmonic, true)),
        On(NoteCommandTests.Song("0.6{tt} 3.5 r.2 |"), () => new RollMarkCommand(At(0).Select(position => new SelectedItem(position, null)).ToList(), RollMark.Slap, true)),
        On(NoteCommandTests.Song("0.6{hac} 3.5 r.2 |"), () => new RollMarkCommand(At(0).Select(position => new SelectedItem(position, null)).ToList(), RollMark.AnyAccent, false)),
        On(NoteCommandTests.Song("0.6{tr 7 16} 3.5 r.2 |"), () => new RollMarkCommand(At(0).Select(position => new SelectedItem(position, null)).ToList(), RollMark.Trill, false)),
        On(CurveSong, () => new RollCurveClearCommand(At(0, 1, 2).Select(position => new SelectedItem(position, null)).ToList(), RollCurveClear.All), SetUpCurves),
        On(CurveSong, () => new RollCurveClearCommand(At(0, 1, 2).Select(position => new SelectedItem(position, null)).ToList(), RollCurveClear.Vibrato), SetUpCurves),
        new Case(ThreeTracks, score =>
        {
            var model = RollModel.Build(score, 0, 0);
            return RollTension.Make(score, model, model.NotesInBar(0).Take(2).Select(note => note.Item).ToList(), RollCurveLimit.Guitar).Command!;
        }),
        OnThreeTracks(() => new InsertPatternCommand(PatternInsertTests.Arpeggio, At(0).Select(position => new SelectedItem(position, null)).ToList(), new ScaleChoice(ScaleTable.All[0], 2))),
        On(NoteCommandTests.Song("0.6.4 2.6.4 3.6.2 | r.1 |"), () => new HalfDoubleCommand([new SelectedItem(Beat(0, 2), null)], true)),
        On(NoteCommandTests.Song("0.6 2.6 3.6 5.6 |"), () => new MapSubdivisionCommand([Beat(0, 0), Beat(0, 2)], "1/16")),
        On(NoteCommandTests.Song("0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |"), () => new WritePatternCommand("Random pattern", PatternInsertTests.Arpeggio.Notes!, Beat(1, 0), false)),
        On(NoteCommandTests.Song("0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |"), () => new WritePatternCommand("Random pattern", PatternInsertTests.Arpeggio.Notes!, Beat(1, 0), true)),
        On(NoteCommandTests.Song("0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |"), () => new AddSecondVoiceCommand(Beat(0, 0), 1)),
        On(NoteCommandTests.Song("0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |"), () => new AddVoiceCommand(Beat(0, 0), 2)),
        On(NoteCommandTests.Song("0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |"), () => new RemoveVoiceCommand(Beat(0, 0), 2, 2), score => new AddVoiceCommand(Beat(0, 0), 2).Apply(score)),
        On(NoteCommandTests.Song("0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |"), () => new DeleteEmptyRestsCommand([new SelectedItem(Beat(0, 0), null), new SelectedItem(Beat(1, 0), null)]), score => new AddVoiceCommand(Beat(0, 0), 2).Apply(score)),
        On(NoteCommandTests.Song("0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |"), () => new CleanUpCommand([new SelectedItem(Beat(0, 0), null), new SelectedItem(Beat(1, 0), null)]), score => new Stage3MarkCommand([new SelectedItem(Beat(0, 1), null)], StemTool.Stem, "up").Apply(score)),
        On(NoteCommandTests.Song("0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |"), () => new MoveToVoiceCommand([new SelectedItem(Beat(0, 1), null)], 2)),
        On(NoteCommandTests.Song("0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |"), () => new CopyVoiceCommand(0, 0, 0, 1, 1, 2, false)),
        On(NoteCommandTests.Song("0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |"), () => new SplitIntoVoicesCommand([new SelectedItem(Beat(0, 0), null), new SelectedItem(Beat(0, 1), null), new SelectedItem(Beat(0, 2), null)]), SetUpLongSound),
        On(NoteCommandTests.Song("0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |"), () => new MergeVoicesCommand([new SelectedItem(Beat(0, 0), null)]), score => new MoveToVoiceCommand([new SelectedItem(Beat(0, 0), null), new SelectedItem(Beat(0, 1), null)], 2).Apply(score)),
        OnThreeTracks(() => new MergeTracksAsVoicesCommand([0, 1])),
        On(NoteCommandTests.Song("0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |"), () => new SplitVoicesIntoTracksCommand(0), score => new MoveToVoiceCommand([new SelectedItem(Beat(0, 1), null)], 2).Apply(score)),
        On(NoteCommandTests.Song("(0.6 0.1) 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |"), () => new SplitChordByPitchCommand(0, 52)),
        On("\\title \"P\" . \\track \"Piano\" \\instrument 0 :4 (c5 c3) e4 g2 b4 | :4 c4 b3 d5 c2 |", () => new SetStavesCommand(0, true)),
        On(NoteCommandTests.Song("0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |"), () => new ProgressionCommand(
            new PatternNotes(3840, false, 0, "Major", [new PatternStep(0, 3840, [48])]), Beat(0, 0), [new ProgressionSlot(new ChordSpec(0, ChordQualities.All[0]), "C", [0])])),
        OnThreeTracks(() => new SetPitchRangeCommand(0, new PitchRange(45, 76))),
        OnThreeTracks(() => new SetBeatTextCommand(Beat(0, 0), "rit. poco a poco")),
        OnThreeTracks(() => new SongInformationCommand(new SongInformation("T", "Sub", "Artist", "Album", "Words", "Music", "Copyright", "Transcriber", "Notice\nlines", "Instructions"))),
        OnThreeTracks(() => new SetSectionCommand(1, new SectionMarker("A", "Verse", Segno: true))),
        OnThreeTracks(() => new SetSectionCommand(1, null), score => new SetSectionCommand(1, new SectionMarker("B", "Chorus", Fine: true)).Apply(score)),
        OnThreeTracks(() => new SetSectionCommand(1, new SectionMarker("B", "Chorus"), 0), score => new SetSectionCommand(0, new SectionMarker("B", "Chorus")).Apply(score)),
        OnThreeTracks(() => new SetJumpCommand(1, Direction.JumpDalSegno, Direction.TargetFine)),
        OnThreeTracks(() => new SetJumpCommand(1, null, null), score => new SetJumpCommand(1, Direction.JumpDaCapo, Direction.TargetCoda).Apply(score)),
        OnThreeTracks(() => new SetClefCommand(0, 1, Clef.G2, Ottavia._8vb)),
        OnThreeTracks(() => SetClefCommand.Remove(0, 1), score => new SetClefCommand(0, 1, Clef.F4, Ottavia.Regular).Apply(score)),
        OnThreeTracks(() => new PickupBarCommand(4)),
        OnThreeTracks(() => new PickupBarCommand(0), score => new PickupBarCommand(4).Apply(score)),
        OnThreeTracks(() => new SetBarlineCommand(1, true)),
        OnThreeTracks(() => new BarNumbersCommand(BarNumberDisplay.Hide)),
        OnThreeTracks(() => new BarsPerLineCommand(2)),
        OnThreeTracks(() => new StaffNamesCommand(StaffNameChoice.Full, false)),
        OnThreeTracks(() => new SetBarlineCommand(1, false), score => new SetBarlineCommand(1, true).Apply(score)),
        OnThreeTracks(() => new DuplicateSectionCommand(0), score => new SetSectionCommand(0, new SectionMarker("A", "Verse")).Apply(score)),
        OnThreeTracks(() => new RenumberMarkersCommand(), score =>
        {
            new SetSectionCommand(0, new SectionMarker("C", "")).Apply(score);
            new SetSectionCommand(1, new SectionMarker("A", "")).Apply(score);
        }),
        OnThreeTracks(() => new SetChordBoxCommand([new SelectedItem(Beat(0, 0), null)], new ChordBox("Am", [-1, 0, 2, 2, 1, 0], 1, null))),
        OnThreeTracks(() => new SetMapScaleCommand(default, MapScale)),
        OnThreeTracks(() => new MoveMapScaleCommand(default, new MapPlace(1, 0)), score => Done(score, new SetMapScaleCommand(default, MapScale))),
        OnThreeTracks(() => new RemoveMapScaleCommand(default), score => Done(score, new SetMapScaleCommand(default, MapScale))),
        OnThreeTracks(() => new SetMapChordCommand(default, "Am7")),
        OnThreeTracks(() => new MoveMapChordCommand(default, new MapPlace(1, 0)), score => Done(score, new SetMapChordCommand(default, "Am7"))),
        OnThreeTracks(() => new RemoveMapChordCommand(default), score => Done(score, new SetMapChordCommand(default, "Am7"))),
        OnThreeTracks(() => new SetChordNameCommand([new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), null)], "Am7")),
        OnThreeTracks(() => new SetLyricsCommand(0, 0, 0, "la le li")),
        On(Header + "\\track \"A\" :4 (0.6 2.5 2.4 0.3 0.2 0.1) 2.6.4 3.6.4 5.6.4 | 7.6.4 7.6.4 7.6.4 7.6.4 |", () => new NameFromNotesCommand([new SelectedItem(Beat(0, 0), null)])),
        OnThreeTracks(() => new SetKeyswitchMapCommand(0, KeyswitchTests.Map("Palm mute=C1, Staccato=D1", 20))),
        On(KeyswitchTests.Techniques, () => new SetKeyswitchesCommand(0, At(0, 1, 2).Select(position => new SelectedItem(position, null)).ToList(), KeyswitchTests.Map("Palm mute=C1, Staccato=D1"))),
        On(NoteCommandTests.Song("0.6 2.6 3.6 5.6 |"), () => new ChangeDurationCommand(At(0, 1, 2).Select(position => new SelectedItem(position, null)).ToList(), false, 480, false)),
        On(NoteCommandTests.Song("0.6 2.6 3.6 5.6 |"), () => new ChangeDurationCommand(At(0, 1, 2).Select(position => new SelectedItem(position, null)).ToList(), true, 250, true)),
        On(NoteCommandTests.Song("0.6 r 3.6 5.6 |"), () => new RemoveOverlapCommand(At(0, 1, 2).Select(position => new SelectedItem(position, null)).ToList()), SetUpLongSound),
        On(NoteCommandTests.Song("0.6 r 3.6 5.6 |"), () => new LengthenIntoGapsCommand([new SelectedItem(Beat(0, 0), null)])),
        On(NoteCommandTests.Song("0.6 r 3.6 5.6 |"), () => new CloseGapsCommand(At(0, 1, 2).Select(position => new SelectedItem(position, null)).ToList())),
        On(NoteCommandTests.Song("(0.6 2.5 2.4).2 3.6.4 5.6.4 |"), () => new SoloizeCommand(At(0, 1).Select(position => new SelectedItem(position, null)).ToList(), SoloizeKeep.Highest)),
        On(NoteCommandTests.Song("(0.6 2.5).1 |"), () => new SplitNotesCommand(At(0).Select(position => new SelectedItem(position, null)).ToList(), SplitPlace.Beats, 0, 0)),
        On(NoteCommandTests.Song("0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |"), () => new ArrangeIntoBarsCommand(At(0).Select(position => new SelectedItem(position, null)).ToList()), SetUpThreeQuarters),
        On(NoteCommandTests.Song("0.6.8 | 2.6.4 3.6.4 |"), () => new FillRestsCommand(At(0).Select(position => new SelectedItem(position, null)).ToList())),
        On(NoteCommandTests.Song("0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |"), () => new RepeatSelectedCommand(At(1, 2).Select(position => new SelectedItem(position, null)).ToList(), 3)),
        On(NoteCommandTests.Song("0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |"), () => new NewTrackCommand(At(1, 2).Select(position => new SelectedItem(position, null)).ToList())),
        On(DrumSong, () => new NewTrackCommand(At(0, 1).Select(position => new SelectedItem(position, null)).ToList())),
        On(DrumSong, () => new AddDrumHitCommand(Beat(0, 0), 42)),
        On(DrumSong, () => new RemoveDrumHitCommand(Beat(0, 1), 42)),
        On(DrumSong, () => new SetDrumCommand([new SelectedItem(Beat(0, 1), null)], 38)),
        On(DrumSong, () => new RemapDrumsCommand(At(0, 1, 2).Select(position => new SelectedItem(position, null)).ToList(), Remap("F#2>D2"))),
        new Case(DrumSong, score => new SetKitMapCommand(0, [.. KitMap.Read(score.Tracks[0]).Select(piece => piece.Sound == 42 ? piece with { Name = "Hat", Head = KitHead.Diamond } : piece)])),
    ];

    /// <summary>The review commands of the audio check; each is made over a review of two unsure notes (bar 1, beats 1 and 2).</summary>
    private static List<Func<AudioReview, IEditCommand>> ReviewCases() =>
    [
        review => new KeepUnsureNoteCommand(review, review.UnsureNotes[0]),
        review => new DeleteUnsureNoteCommand(review, review.UnsureNotes[0]),
        review => new AcceptAllUnsureNotesCommand(review),
    ];

    private static AudioReview ReviewOver(Score score, EditHistory history)
    {
        var marks = ReviewBeatIndexes.Select(beatIndex =>
        {
            var beat = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[beatIndex];
            var note = beat.Notes[0];
            return new NoteMark(0, 0, (int)beat.PlaybackStart, (int)note.RealValue, (int)note.String, Sure: false, HeardAsPitch: 0, AfterBend: false);
        });
        return new AudioReview(score, history, marks);
    }

    private static (Score Score, EditHistory History, AudioReview Review) ReviewSession()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        var history = new EditHistory(score);
        return (score, history, ReviewOver(score, history));
    }

    /// <summary>The song as saved plus the notes still to check, so a review command that only changes the list shows as a change.</summary>
    private static string SongAndMarks(Score score, AudioReview review) =>
        string.Join("|", EditTestHelper.SavedContent(score).Select(pair => pair.Key + pair.Value)) + string.Join(";", review.UnsureNotes) + review.Current;

    [Fact]
    public void Sweep_ReviewCommandsApplyUndoRedoGiveTheSameSongAndMarksEveryTime()
    {
        foreach (var make in ReviewCases())
        {
            var (score, history, review) = ReviewSession();
            var command = make(review);
            string name = command.GetType().Name;
            string before = SongAndMarks(score, review);

            Assert.True(history.Do(command).Success, name);
            string after = SongAndMarks(score, review);
            Assert.NotEqual(before, after);

            history.Undo();
            Assert.Equal(before, SongAndMarks(score, review));

            Assert.True(history.Redo().Success, $"{name}: redo");
            Assert.Equal(after, SongAndMarks(score, review));

            history.Undo();
            Assert.Equal(before, SongAndMarks(score, review));
        }
    }

    [Fact]
    public void Sweep_ListsEveryCommandClass()
    {
        var swept = AllCases().Select(entry => entry.Make(TestSongs.FromAlphaTex(entry.Song)).GetType()).ToHashSet();
        var reviewSession = ReviewSession();
        swept.UnionWith(ReviewCases().Select(make => make(reviewSession.Review).GetType()));
        var all = typeof(IEditCommand).Assembly.GetTypes()
            .Where(type => typeof(IEditCommand).IsAssignableFrom(type) && !type.IsAbstract && !type.IsInterface);

        Assert.Empty(all.Where(type => !swept.Contains(type)).Select(type => type.Name));
    }

    [Fact]
    public void Sweep_ApplyUndoRedoGiveTheSameSavedContentEveryTime()
    {
        foreach (var entry in AllCases())
        {
            var score = TestSongs.FromAlphaTex(entry.Song);
            entry.Setup?.Invoke(score);
            var command = entry.Make(score);
            string name = command.GetType().Name;
            var history = new EditHistory(score);
            var before = EditTestHelper.SavedContent(score);

            var result = history.Do(command);
            Assert.True(result.Success, $"{name}: {result.Message}");
            var after = EditTestHelper.SavedContent(score);
            Assert.False(before.SequenceEqual(after), $"{name}: the command changed nothing");

            history.Undo();
            Assert.True(before.SequenceEqual(EditTestHelper.SavedContent(score)), $"{name}: undo");

            Assert.True(history.Redo().Success, $"{name}: redo");
            Assert.True(after.SequenceEqual(EditTestHelper.SavedContent(score)), $"{name}: redo");

            history.Undo();
            Assert.True(before.SequenceEqual(EditTestHelper.SavedContent(score)), $"{name}: undo after redo");
        }
    }

    /// <summary>One run of the two-step sweep: a case of <see cref="AllCases"/> and the beat the second edit changes.</summary>
    private sealed record Pair(Case Entry, BeatPosition Position);

    /// <summary>The song opened for one run, with the case's command not yet made.</summary>
    private static (Score Score, EditHistory History) Open(Case entry)
    {
        var score = TestSongs.FromAlphaTex(entry.Song);
        entry.Setup?.Invoke(score);
        return (score, new EditHistory(score));
    }

    /// <summary>Everything one Undo must give back: the saved bytes, the beats of every voice and the drum of every hit (the MIDI values are in the saved content).</summary>
    private static string Everything(Score score)
    {
        var voices = score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).ToList();
        string beatCounts = string.Join(",", voices.Select(voice => voice.Beats.Count));
        string drums = string.Join(",", ScoreFacts.AllNotes(score).Select(note => note.PercussionArticulation));
        string saved = string.Join("|", EditTestHelper.SavedContent(score).Select(pair => pair.Key + pair.Value));
        return $"{beatCounts};{drums};{saved}";
    }

    /// <summary>
    /// Every beat of the given bars, in every track, staff and voice: the beats the command may have touched. All bars when the song has
    /// none of them (no bar is named, or the command adds or removes them).
    /// </summary>
    private static List<BeatPosition> BeatsIn(Score score, IReadOnlyList<int> bars)
    {
        var allBars = score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars).ToList();
        var named = allBars.Where(bar => bars.Contains((int)bar.Index)).ToList();
        var beats = (named.Count > 0 ? named : allBars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats);
        return beats.Select(beat => new BeatPosition(
            (int)beat.Voice.Bar.Staff.Track.Index, (int)beat.Voice.Bar.Staff.Index, (int)beat.Voice.Bar.Index, (int)beat.Voice.Index, (int)beat.Index)).ToList();
    }

    /// <summary>A small edit of the beat that fits its staff (fret, drum hit or key); false when the beat takes none.</summary>
    private static bool DoSecondEdit(Score score, EditHistory history, BeatPosition position)
    {
        var beat = score.Tracks[position.Track].Staves[position.Staff].Bars[position.Bar].Voices[position.Voice].Beats[position.Beat];
        var staff = beat.Voice.Bar.Staff;
        if (staff.IsPercussion)
        {
            return SweepDrums.Any(drum => history.Do(new AddDrumHitCommand(position, drum)).Success)
                || SweepDrums.Any(drum => history.Do(new RemoveDrumHitCommand(position, drum)).Success);
        }

        if (!staff.IsStringed)
        {
            return history.Do(new SetPitchCommand(position, 61, 1)).Success || history.Do(new SetPitchCommand(position, 63, 1)).Success;
        }

        var note = beat.Notes.FirstOrDefault();
        int stringNumber = note is null ? 1 : (int)note.String;
        int fret = note is null || note.Fret != 9 ? 9 : 10;
        return history.Do(new SetFretCommand(position, stringNumber, fret)).Success;
    }

    /// <summary>
    /// Command, then the second edit: two undos, two redos, two undos, and once more with Withdraw in place of the second undo.
    /// "" when the song is right every time, else the first step that is not; null when the beat takes no second edit.
    /// </summary>
    private static string? CommandThenEdit(Pair pair)
    {
        var (score, history) = Open(pair.Entry);
        var command = pair.Entry.Make(score);
        string start = Everything(score);
        Assert.True(history.Do(command).Success);
        if (!DoSecondEdit(score, history, pair.Position))
        {
            return null;
        }

        string afterBoth = Everything(score);
        history.Undo();
        history.Undo();
        if (Everything(score) != start)
        {
            return "two undos";
        }

        if (!history.Redo().Success || !history.Redo().Success || Everything(score) != afterBoth)
        {
            return "two redos";
        }

        history.Undo();
        history.Withdraw(1);
        return Everything(score) == start ? "" : "undo and withdraw";
    }

    /// <summary>The same the other way round: the edit first, then the command.</summary>
    private static string? EditThenCommand(Pair pair)
    {
        var (score, history) = Open(pair.Entry);
        var command = pair.Entry.Make(score);
        string start = Everything(score);
        if (!DoSecondEdit(score, history, pair.Position) || !history.Do(command).Success)
        {
            return null;
        }

        string afterBoth = Everything(score);
        history.Undo();
        history.Undo();
        if (Everything(score) != start)
        {
            return "two undos";
        }

        if (!history.Redo().Success || !history.Redo().Success || Everything(score) != afterBoth)
        {
            return "two redos";
        }

        history.Undo();
        history.Withdraw(1);
        return Everything(score) == start ? "" : "undo and withdraw";
    }

    /// <summary>The first note has to leave its string to go down, so the selection loses it after the first run.</summary>
    [Fact]
    public void Redo_ATransposeThatMovedANoteToAnotherString_MovesTheSameNotesAgain()
    {
        var score = TestSongs.FromAlphaTex(NoteCommandTests.Song("0.5 2.5 r r |"));
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        screen.Selection.SelectNotes([beats[0].Notes[0], beats[1].Notes[0]]);
        Assert.True(screen.Apply(new TransposeNotesCommand(screen.Selection.Items, -2)).Success);
        var after = EditTestHelper.SavedContent(score);
        screen.Undo();

        var redo = screen.Redo();

        Assert.True(redo.Success, redo.Message);
        var notes = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes);
        Assert.Equal([(43, 1), (45, 2)], notes.Select(note => ((int)note.RealValue, (int)note.String)));
        Assert.True(after.SequenceEqual(EditTestHelper.SavedContent(score)));
    }

    /// <summary>Runs one order over one case and one beat; an exception other than a failed check counts as a failure.</summary>
    private static string? Attempt(Pair pair, Func<Pair, string?> run)
    {
        try
        {
            return run(pair);
        }
        catch (Exception exception) when (exception is not Xunit.Sdk.XunitException)
        {
            return exception.GetType().Name;
        }
    }

    /// <summary>
    /// Tries the case on the first, middle and last of one track's touched beats (all of them would take minutes), and on the others only until
    /// one takes the second edit. The failure is "" when none was found.
    /// </summary>
    private static (bool WasEdited, string Failure) SweepTrack(Case entry, List<BeatPosition> beats, Func<Pair, string?> run)
    {
        var sample = new[] { beats[0], beats[beats.Count / 2], beats[^1] }.Distinct().ToList();
        bool wasEdited = false;
        foreach (var position in sample.Concat(beats.Except(sample)))
        {
            if (wasEdited && !sample.Contains(position))
            {
                break;
            }

            string? problem = Attempt(new Pair(entry, position), run);
            wasEdited |= problem is not null;
            if (!string.IsNullOrEmpty(problem))
            {
                return (true, $"{problem} ({position})");
            }
        }

        return (wasEdited, "");
    }

    /// <summary>The first failure of one case, or "" when it is right on every track.</summary>
    private static string SweepCase(Case entry, Func<Pair, string?> run, bool commandFirst)
    {
        var (score, history) = Open(entry);
        var command = entry.Make(score);
        var result = history.Do(command);
        Assert.True(result.Success, result.Message);
        var positions = BeatsIn(commandFirst ? score : Open(entry).Score, result.ChangedBars);

        string name = command.GetType().Name;
        bool wasEdited = false;
        foreach (var trackBeats in positions.GroupBy(position => position.Track))
        {
            var (trackWasEdited, failure) = SweepTrack(entry, trackBeats.ToList(), run);
            wasEdited |= trackWasEdited;
            if (failure.Length > 0)
            {
                return $"{name}: {failure}";
            }
        }

        // A case in which no beat takes the second edit would pass without having been tried.
        return wasEdited ? "" : $"{name}: no beat took the second edit";
    }

    /// <summary>
    /// Runs one order over every case; the failures are listed with each case's number in <see cref="AllCases"/>. One case after the other:
    /// alphaTab counts the ids of beats and notes for all songs together, so two songs made at the same time can get the same id twice.
    /// </summary>
    private void SweepTwoSteps(Func<Pair, string?> run, bool commandFirst)
    {
        var failures = AllCases().Select(entry => SweepCase(entry, run, commandFirst)).ToList();
        var found = failures.Select((failure, number) => failure.Length == 0 ? "" : $"case {number} {failure}").Where(line => line.Length > 0).ToList();
        output.WriteLine(string.Join(Environment.NewLine, found));
        Assert.True(found.Count == 0, string.Join(Environment.NewLine, found));
    }

    [Fact]
    public void Sweep_CommandThenEditOfATouchedBeat_UndoneInTwoStepsGivesTheFirstSong() => SweepTwoSteps(CommandThenEdit, commandFirst: true);

    [Fact]
    public void Sweep_EditOfABeatThenCommand_UndoneInTwoStepsGivesTheFirstSong() => SweepTwoSteps(EditThenCommand, commandFirst: false);

    /// <summary>The frets of a bar of the first track's first voice, in playing order.</summary>
    private static List<int> FretsOfBar(Score score, int bar) =>
        score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats.SelectMany(beat => beat.Notes).Select(note => (int)note.Fret).ToList();

    [Fact]
    public void Undo_AVelocityAndThenAFretEditInTwoStepsTakesBothBack()
    {
        var score = TestSongs.FromAlphaTex(NoteCommandTests.Song("0.6 2.6 3.6 5.6 |"));
        var history = new EditHistory(score);

        Assert.True(history.Do(new SetVelocityCommand([new SelectedItem(Beat(0, 0), null)], 40)).Success);
        Assert.True(history.Do(new SetFretCommand(Beat(0, 0), 1, 9)).Success);
        history.Undo();
        history.Undo();

        Assert.Equal([0, 2, 3, 5], FretsOfBar(score, 0));
        Assert.Null(NotePerformances.Get(ScoreFacts.AllNotes(score).First()));
        Assert.False(history.IsModified);
    }

    [Fact]
    public void Undo_AFretEditAfterALongerNoteMovedTheMusicInTwoStepsGivesTheFirstFrets()
    {
        var score = TestSongs.FromAlphaTex(NoteCommandTests.Song("0.6 2.6 3.6 5.6 | r.1 |"));
        var history = new EditHistory(score);
        var before = EditTestHelper.SavedContent(score);

        Assert.True(history.Do(new SetLengthCommand(At(0), Duration.Half)).Success);
        Assert.True(history.Do(new SetFretCommand(Beat(0, 2), 1, 9)).Success);
        Assert.Equal([0, 2, 9], FretsOfBar(score, 0));
        history.Undo();
        history.Undo();

        Assert.Equal([0, 2, 3, 5], FretsOfBar(score, 0));
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Undo_AFretEditOnATremoloHalfNoteKeepsTheNumberOfStrokes()
    {
        var score = TestSongs.FromAlphaTex(NoteCommandTests.Song("5.6.2 7.6.2 |"));
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].TremoloPicking = new TremoloPickingEffect { Marks = 2 };
        var history = new EditHistory(score);
        var before = EditTestHelper.SavedContent(score);

        Assert.True(history.Do(new SetFretCommand(Beat(0, 0), 1, 9)).Success);
        history.Undo();

        Assert.Equal(2, score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].TremoloPicking!.Marks);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Undo_AFretEditOnABeatWithAFadeOutKeepsTheFadeOut()
    {
        var score = TestSongs.FromAlphaTex(NoteCommandTests.Song("5.6.2 7.6.2 |"));
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Fade = FadeType.FadeOut;
        var history = new EditHistory(score);
        var before = EditTestHelper.SavedContent(score);

        Assert.True(history.Do(new SetFretCommand(Beat(0, 0), 1, 9)).Success);
        history.Undo();

        Assert.Equal(FadeType.FadeOut, score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Fade);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Sweep_NoUndoDescriptionHasACodeWord()
    {
        var codeWords = Enum.GetNames<NoteAccidentalMode>().Concat(Enum.GetNames<Duration>()).Concat(["(s)"]).ToList();
        var descriptions = new List<string>();
        foreach (var entry in AllCases())
        {
            var score = TestSongs.FromAlphaTex(entry.Song);
            entry.Setup?.Invoke(score);
            var command = entry.Make(score);
            Assert.True(new EditHistory(score).Do(command).Success);
            descriptions.Add(command.Description);
        }

        // The description of a command that needs more than one value is also checked with other values.
        descriptions.AddRange(Enum.GetValues<NoteAccidentalMode>().Select(mode => new SpellingCommand(Beat(0, 0), 1, mode).Description));
        descriptions.AddRange([new InsertBarsCommand(1, 3).Description, new DotCommand(At(0), 2).Description]);
        descriptions.AddRange(new[] { (2, 3), (3, 2), (5, 4), (6, 4), (7, 4), (9, 8) }.Select(tuplet => new TupletCommand(At(0), tuplet.Item1, tuplet.Item2).Description));

        Assert.All(descriptions, description =>
        {
            // "Half/Double time" is the tool's own name, not the Duration word leaking out.
            string withoutToolNames = description.Replace("Half/Double time", "", StringComparison.Ordinal);
            Assert.DoesNotContain(codeWords, word => withoutToolNames.Contains(word, StringComparison.Ordinal));
            Assert.DoesNotMatch(@"\d+ in \d+", description);
        });
        Assert.Equal("Write as sharp", new SpellingCommand(Beat(0, 0), 1, NoteAccidentalMode.ForceSharp).Description);
        Assert.Equal("Insert 1 bar", new InsertBarsCommand(1, 1).Description);
        Assert.Equal("Make triplet", new TupletCommand(At(0), 3, 2).Description);
    }

    [Fact]
    public void ToolUndoDescriptions_AreTheToolsNameInSentenceCase()
    {
        Assert.Equal("Half/Double time", new HalfDoubleCommand([], true).Description);
        Assert.Equal("Half/Double time", new HalfDoubleCommand([], false).Description);
        Assert.Equal("Chord to strum", new StrumCommand([], new StrumSettings(StrumDirection.Down, 240, LetRingChoice.Leave)).Description);
        Assert.Equal("To trill", new TrillCommand([], new TrillSettings(TrillSecond.SemitoneUp, Duration.ThirtySecond)).Description);
        Assert.Equal("Convert to tremolo", new TremoloCommand([], Duration.Sixteenth).Description);
        Assert.Equal("Compress/expand velocity", new CompressVelocityCommand([], null, 50).Description);
        Assert.Equal("Slides", new SlideCommand([], SlideKind.Shift).Description);
        Assert.Equal("Slides", new SlideCommand([], SlideKind.None).Description);
        Assert.Equal("Bend and vibrato", new BendCommand([], new BendSettings()).Description);
        Assert.Equal("Map to subdivision", new MapSubdivisionCommand([], "1/16").Description);
    }

    [Fact]
    public void Undo_RestTieAndLengthEditsOnASongWithDynamicsLeaveTheSameFile()
    {
        const string withDynamics = "0.6.4{dy p} 2.6 3.6 0.6 | 5.6.4{dy ff} 5.6 5.6 5.6 |";
        var edits = new Func<IEditCommand>[]
        {
            () => RestCommand.ToRest(At(1), Duration.Eighth),
            () => new TieCommand(At(1)),
            () => new SetLengthCommand(At(1), Duration.Eighth),
        };

        foreach (var make in edits)
        {
            var score = TestSongs.FromAlphaTex(NoteCommandTests.Song(withDynamics));
            var history = new EditHistory(score);
            var before = EditTestHelper.SavedContent(score);

            Assert.True(history.Do(make()).Success);
            var firstBarDynamics = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Select(beat => beat.Dynamics).Distinct();
            Assert.Equal([DynamicValue.P], firstBarDynamics);
            history.Undo();

            Assert.True(before.SequenceEqual(EditTestHelper.SavedContent(score)), make().GetType().Name);
        }
    }

    [Fact]
    public void History_CountsStepsDescribesThemAndTellsWhenItChanged()
    {
        var history = new EditHistory(TestSongs.FromAlphaTex(TwoBars));
        int changes = 0;
        history.Changed += () => changes++;
        Assert.Equal("", history.UndoText);

        history.Do(new SetFretCommand(Beat(0, 0), 1, 5));
        history.Do(new SetFretCommand(Beat(0, 1), 1, 7));
        Assert.Equal(2, history.UndoSteps);
        Assert.Equal("Undo Set fret 7 on string 6", history.UndoText);

        history.Undo();
        Assert.Equal("Redo Set fret 7 on string 6", history.RedoText);
        Assert.Equal(1, history.RedoSteps);
        Assert.Equal(3, changes);
    }

    [Fact]
    public void History_ANewCommandClearsRedoAndARefusedOneIsNotRecorded()
    {
        var history = new EditHistory(TestSongs.FromAlphaTex(TwoBars));
        history.Do(new SetFretCommand(Beat(0, 0), 1, 5));
        history.Undo();
        Assert.Equal(1, history.RedoSteps);

        var refused = history.Do(new SetFretCommand(Beat(9, 0), 1, 5));
        Assert.False(refused.Success);
        Assert.Equal(1, history.RedoSteps);
        Assert.Equal(0, history.UndoSteps);

        history.Do(new SetFretCommand(Beat(0, 1), 1, 7));
        Assert.Equal(0, history.RedoSteps);
        Assert.Equal(1, history.UndoSteps);
        Assert.False(history.Redo().Success);
    }

    [Fact]
    public void History_UndoWalksBackAllTheWayAndNeedsNoLimit()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        var history = new EditHistory(score);
        var start = EditTestHelper.SavedContent(score);
        for (int fret = 1; fret <= 40; fret++)
        {
            history.Do(new SetFretCommand(Beat(0, fret % 4), 1, fret % 20));
        }

        while (history.UndoSteps > 0)
        {
            history.Undo();
        }

        Assert.True(start.SequenceEqual(EditTestHelper.SavedContent(score)));
        Assert.False(history.Undo().Success);
    }

    /// <summary>The probe for the memory target: 10,000 one-note edits on a 300-bar song. Reported in the test output.</summary>
    [Fact]
    public void History_TenThousandEditsOnALongSongStayUnderTheMemoryLimit()
    {
        var bars = Enumerable.Repeat("0.6 2.6 3.6 0.6", ProbeBars);
        var score = TestSongs.FromAlphaTex(NoteCommandTests.Song(string.Join(" | ", bars) + " |"));
        var history = new EditHistory(score);
        long before = GC.GetTotalMemory(true);

        for (int edit = 0; edit < ProbeEdits; edit++)
        {
            Assert.True(history.Do(new SetFretCommand(Beat(edit % ProbeBars, edit % 4), 1, edit % 20)).Success);
        }

        long used = GC.GetTotalMemory(true) - before;
        output.WriteLine($"{ProbeEdits} edits on {ProbeBars} bars: history holds {used / 1024 / 1024} MB");
        Assert.True(used < MemoryLimitBytes, $"history holds {used} bytes");
        GC.KeepAlive(history);
    }

    // The only hammer-on of the song stands in its last bar, so nothing behind it holds the mark when the second note goes.
    private const string HammerOnAtTheEnd = Header + "\\track \"G\" :4 5.3{h} 7.3 5.1 r |";
    private const string HammerOnLastOfTheSong = Header + "\\track \"G\" :4 r r 5.3{h} 7.3 |";
    private const int GString = 4;

    // Voice 2 holds a note in bar 1 that is tied into bar 2.
    private const string TieIntoBarTwo = Header + "\\track \"G\" :1 5.6 | 5.6 | \\voice :1 7.5 | -.5 |";

    // Voice 3 holds the tie and voice 2 only rests, so taking the empty rests of bar 1 moves voice 3 to another number there.
    private const string TieInVoiceThree = Header + "\\track \"G\" :1 5.6 | 5.6 | \\voice r.1 | r.1 | \\voice :1 7.5 | -.5 |";

    // The hammer-on crosses the bar line and no later note on the string can take its place.
    private const string HammerOnOverTheBarLine = Header + "\\track \"G\" :4 r r r 5.3{h} | 7.3 r r r |";

    [Theory]
    [InlineData("delete")]
    [InlineData("insert")]
    public void Undo_OfDeleteBarsOrInsertBars_KeepsAHammerOnThatCrossesTheBarLine(string edit)
    {
        var score = TestSongs.FromAlphaTex(HammerOnOverTheBarLine);
        var origin = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[3].Notes[0];
        Assert.True(origin.IsHammerPullOrigin);
        IEditCommand command = edit == "delete" ? new DeleteBarsCommand(1, 1) : new InsertBarsCommand(1, 3);

        EditTestHelper.AssertUndoRestoresBytes(score, command);

        Assert.True(origin.IsHammerPullOrigin);
    }

    public static TheoryData<string> SecondNoteEdits => ["remove", "other string", "transpose", "refret"];

    private static IEditCommand SecondNoteEdit(string edit)
    {
        var item = new SelectedItem(Beat(0, 1), null);
        // Refret keeps joined notes on one string, so it moves both or none.
        var both = new List<SelectedItem> { new(Beat(0, 0), null), item };
        return edit switch
        {
            "remove" => new RemoveNoteCommand(Beat(0, 1), GString),
            "other string" => MoveNoteCommand.ToOtherString(Beat(0, 1), GString, GString + 1, 3),
            "transpose" => new TransposeNotesCommand([item], 2),
            _ => new RefretCommand(both, 2, 2, 0, 24),
        };
    }

    [Theory]
    [MemberData(nameof(SecondNoteEdits))]
    public void Undo_OfAnEditOfTheSecondNoteOfAHammerOn_GivesTheHammerOnBack(string edit) =>
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(HammerOnAtTheEnd), SecondNoteEdit(edit));

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void Undo_OfMoveToVoiceOfOneNoteOfAHammerOn_GivesTheHammerOnBack(int beat) =>
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(HammerOnLastOfTheSong), new MoveToVoiceCommand([new SelectedItem(Beat(0, beat), null)], 2));

    [Fact]
    public void Undo_OfRemoveVoice_GivesTheTieIntoTheNextBarBack() =>
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(TieIntoBarTwo), new RemoveVoiceCommand(Beat(0, 0), 1, 2));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Undo_OfCopyOrSwapVoice_GivesTheTieIntoTheNextBarBack(bool swap) =>
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(TieIntoBarTwo), new CopyVoiceCommand(0, 0, 0, 0, 1, 2, swap));

    [Fact]
    public void Undo_OfDeleteEmptyRests_GivesTheTieOfTheRenumberedVoiceBack() =>
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(TieInVoiceThree), new DeleteEmptyRestsCommand([new SelectedItem(Beat(0, 0), null)]));
}
