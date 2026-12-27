using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Midi;

namespace GuitarProWizard.Tests.Audio;

/// <summary>SS-AU-MIDI: found notes become a song: track names and sounds, frets, marks, tempo, key; on hand-made job results.</summary>
public sealed class AudioSongBuilderTests
{
    private const double SteadyBeat = 0.5; // 120 bpm
    private const double NoteSeconds = 0.4;
    private static readonly int[] CMajorScale = [48, 50, 52, 53, 55, 57, 59, 60];

    private static FoundNote Note(int pitch, double start, bool sure = true, int? heardAs = null) =>
        new(pitch, start, start + NoteSeconds, sure, heardAs ?? pitch, AfterBend: false);

    private static List<double> Beats(int count, double seconds = SteadyBeat) =>
        Enumerable.Range(0, count).Select(index => index * seconds).ToList();

    private static AudioJobResult Result(IReadOnlyList<FoundNote> notes, IReadOnlyList<double>? beats = null)
    {
        var tempo = new TempoChoice(120, Beats(4));
        return new AudioJobResult(notes, beats ?? Beats(16), 120, tempo, tempo);
    }

    private static List<int> SongPitches(AudioSong song) =>
        ScoreFacts.AllNotes(song.Score).Where(note => !note.IsTieDestination).Select(note => (int)note.RealValue).Order().ToList();

    private static MidiSong ReadMidi(AudioJobResult result, AudioKind kind) =>
        MidiFileReader.Read(AudioMidiWriter.ToBytes(result, kind, AudioTimeline.Build(result, result.Notes.Max(note => note.EndSeconds))));

    [Theory]
    [InlineData(AudioKind.Guitar, "Guitar (from audio)", 27)]
    [InlineData(AudioKind.Bass, "Bass (from audio)", 33)]
    [InlineData(AudioKind.Voice, "Voice (from audio)", 54)]
    public void Build_NamesTheTrackAndGivesItsSound(AudioKind kind, string name, int program)
    {
        var result = Result([Note(52, 0), Note(55, 0.5), Note(59, 1.0)]);

        var song = AudioSongBuilder.Build(result, kind);

        var track = Assert.Single(song.Score.Tracks);
        Assert.Equal(name, track.Name);
        Assert.Equal(program, (int)track.PlaybackInfo.Program);
        var part = Assert.Single(ReadMidi(result, kind).Parts);
        Assert.Equal((name, program, false), (part.Name, part.Program, part.IsDrums));
    }

    [Fact]
    public void Build_DrumsAreOnTheDrumChannelAndBecomeDrumPieces()
    {
        var result = Result([Note(36, 0), Note(42, 0.5), Note(38, 1.0), Note(42, 1.5)]);

        var song = AudioSongBuilder.Build(result, AudioKind.Drums);

        var track = Assert.Single(song.Score.Tracks);
        Assert.Equal("Drums (from audio)", track.Name);
        Assert.True(track.Staves[0].IsPercussion);
        var pieces = ScoreFacts.AllNotes(song.Score).Select(note => (int)track.PercussionArticulations[(int)note.PercussionArticulation].OutputMidiNumber);
        Assert.Equal([36, 42, 38, 42], pieces);
        var part = Assert.Single(ReadMidi(result, AudioKind.Drums).Parts);
        Assert.True(part.IsDrums);
    }

    [Theory]
    [InlineData(AudioKind.Guitar, new[] { 40, 45, 52, 64, 76, 88 })]
    [InlineData(AudioKind.Guitar, new[] { 34, 41, 53 })] // below the lowest string: a lower tuning
    [InlineData(AudioKind.Bass, new[] { 28, 33, 43, 55 })]
    [InlineData(AudioKind.Bass, new[] { 24, 31 })] // below the four strings: a fifth string
    public void Build_FretsArePlayableAndPitchesEqualTheFoundPitches(AudioKind kind, int[] pitches)
    {
        var notes = pitches.Select((pitch, index) => Note(pitch, index * SteadyBeat)).ToList();

        var song = AudioSongBuilder.Build(Result(notes), kind);

        Assert.Equal(pitches.Order(), SongPitches(song));
        foreach (var note in ScoreFacts.AllNotes(song.Score))
        {
            Assert.InRange((int)note.Fret, 0, 24);
            Assert.InRange((int)note.String, 1, song.Score.Tracks[0].Staves[0].Tuning.Count);
        }
    }

    [Fact]
    public void Build_UnsureMarkGoesToTheRightNoteWithWhatWasHeard()
    {
        var notes = new[] { Note(52, 0), Note(55, 0.5, sure: false, heardAs: 67), Note(59, 1.0) };

        var song = AudioSongBuilder.Build(Result(notes), AudioKind.Guitar);

        Assert.Equal(3, song.Marks.Count);
        var unsure = Assert.Single(song.UnsureMarks);
        Assert.Equal((0, 0, 960, 55, 67), (unsure.Track, unsure.Bar, unsure.TickInBar, unsure.Pitch, unsure.HeardAsPitch));
        Assert.Equal(2.0, unsure.Beat);
        Assert.All(song.Marks.Where(mark => mark.Pitch != 55), mark => Assert.True(mark.Sure));
    }

    [Fact]
    public void Build_FoundNotesThatRoundToOneSongNoteMergeAndStayUnsureIfAnyPartWas()
    {
        // 5 ms apart is far inside one 32nd note (62 ms at 120 bpm): one song note, one mark.
        var notes = new[] { Note(60, 0.5), Note(60, 0.505, sure: false, heardAs: 61), Note(64, 1.0) };

        var song = AudioSongBuilder.Build(Result(notes), AudioKind.Guitar);

        Assert.Equal([60, 64], SongPitches(song));
        var merged = Assert.Single(song.Marks, mark => mark.Pitch == 60);
        Assert.False(merged.Sure);
        Assert.Equal(61, merged.HeardAsPitch);
    }

    [Theory]
    [InlineData(AudioKind.Guitar, "1 note outside the guitar's range was left out.")]
    [InlineData(AudioKind.Bass, "1 note outside the bass's range was left out.")]
    public void Build_NoteBeyondTheStringsIsLeftOutAndToldNotRefused(AudioKind kind, string sentence)
    {
        var song = AudioSongBuilder.Build(Result([Note(52, 0), Note(110, 0.5), Note(55, 1.0)]), kind);

        Assert.Equal([52, 55], SongPitches(song));
        Assert.Equal(2, song.Marks.Count);
        Assert.Equal(sentence, song.LeftOutNotice);
    }

    [Fact]
    public void Build_SeveralNotesBeyondTheStringsAreCounted()
    {
        var song = AudioSongBuilder.Build(Result([Note(52, 0), Note(110, 0.5), Note(112, 1.0), Note(115, 1.5)]), AudioKind.Guitar);

        Assert.Equal("3 notes outside the guitar's range were left out.", song.LeftOutNotice);
    }

    [Fact]
    public void Build_UnknownDrumSoundIsLeftOutAndToldNotRefused()
    {
        var song = AudioSongBuilder.Build(Result([Note(36, 0), Note(100, 0.5), Note(38, 1.0)]), AudioKind.Drums);

        Assert.Equal("1 note is not a drum sound ScoreShaper can write and was left out.", song.LeftOutNotice);
        Assert.Equal(2, ScoreFacts.AllNotes(song.Score).Count());
    }

    [Fact]
    public void Build_EveryNoteInRangeLeavesNoNotice()
    {
        var song = AudioSongBuilder.Build(Result([Note(52, 0), Note(55, 0.5)]), AudioKind.Guitar);

        Assert.Equal("", song.LeftOutNotice);
    }

    [Fact]
    public void Build_EmptyResultGivesAPlainSentence()
    {
        var error = Assert.Throws<InvalidDataException>(() => AudioSongBuilder.Build(Result([]), AudioKind.Guitar));

        Assert.Equal(AudioFailures.NoNotes, error.Message);
    }

    [Fact]
    public void Build_EmptyDrumResultSpeaksOfDrumHits()
    {
        var error = Assert.Throws<InvalidDataException>(() => AudioSongBuilder.Build(Result([]), AudioKind.Drums));

        Assert.Equal("No drum hits were found in this sound file. Try another file.", error.Message);
    }

    [Fact]
    public void Tempo_SteadyBeatsWithSmallJitterGiveOneTempo()
    {
        var jittered = Beats(16).Select((seconds, index) => seconds + (index % 2 == 0 ? 0.004 : -0.004)).ToList();
        var result = Result([Note(52, 0), Note(55, 3.0)], jittered);

        var tempos = ReadMidi(result, AudioKind.Guitar).Tempos;

        var only = Assert.Single(tempos);
        // The average over the whole stretch: its two ends jitter by 4 ms each.
        Assert.Equal(120, only.BeatsPerMinute, 0);
    }

    // Beats over four minutes as the beat finder gives them: on 20 ms steps.
    private static List<double> BeatsOfTempo(Func<double, double> beatsPerMinuteAt)
    {
        var beats = new List<double>();
        for (double seconds = 0; seconds < 240; seconds += 60 / beatsPerMinuteAt(seconds))
        {
            beats.Add(Math.Round(seconds / 0.02) * 0.02);
        }

        return beats;
    }

    // The largest distance in seconds between a found beat and the same beat at the written tempos (two decimals).
    private static double LargestDrift(List<double> beats, IReadOnlyList<BeatTempo> tempos)
    {
        double written = beats[0];
        double largest = 0;
        for (int beat = 1; beat < beats.Count; beat++)
        {
            written += 60 / Math.Round(tempos.Last(tempo => tempo.Beat < beat).BeatsPerMinute, 2);
            largest = Math.Max(largest, Math.Abs(written - beats[beat]));
        }

        return largest;
    }

    private static List<BeatTempo> TemposOf(List<double> beats) => AudioTimeline.Build(Result([Note(52, 0)], beats), 1).Tempos();

    [Theory]
    [InlineData(120)]
    [InlineData(128)]
    [InlineData(140)]
    [InlineData(172.5)]
    public void Tempo_SteadyBeatsOnFrameSteps_GiveOneTempoThatStaysWithTheRecording(double beatsPerMinute)
    {
        var beats = BeatsOfTempo(_ => beatsPerMinute);

        var tempos = TemposOf(beats);

        Assert.Single(tempos);
        Assert.InRange(LargestDrift(beats, tempos), 0, 0.1);
    }

    [Theory]
    [InlineData("to 123.6")]
    [InlineData("then 124")]
    [InlineData("in turn")]
    [InlineData("to 132")]
    public void Tempo_ChangingBeats_GetAFewMarksThatStayWithTheRecording(string change)
    {
        var beats = BeatsOfTempo(seconds => change switch
        {
            "to 123.6" => 120 + (3.6 * seconds / 240),
            "then 124" => seconds < 60 ? 120 : 124,
            "in turn" => (int)(seconds / 30) % 2 == 0 ? 120 : 123.6,
            _ => 120 + (12 * seconds / 240),
        });

        var tempos = TemposOf(beats);

        Assert.InRange(tempos.Count, 2, 9);
        Assert.InRange(LargestDrift(beats, tempos), 0, 0.1);
    }

    [Fact]
    public void Tempo_DriftingBeatsGiveATempoChange()
    {
        // 8 beats at 120 bpm, then 8 beats at 90 bpm (a 25 % slow-down).
        var beats = Beats(8).Concat(Enumerable.Range(0, 8).Select(index => 4.0 + index * 60.0 / 90)).ToList();
        var result = Result([Note(52, 0), Note(55, 6.0)], beats);

        var tempos = ReadMidi(result, AudioKind.Guitar).Tempos;

        Assert.True(tempos.Count >= 2);
        Assert.Equal(120, tempos[0].BeatsPerMinute, 0);
        Assert.Equal(90, tempos[^1].BeatsPerMinute, 0);
    }

    // Beats every half second up to 9.5 s and again from the given time on: the stretch between has no beat.
    private static List<double> BeatsWithAHole(double secondStart) =>
        [.. Beats(20), .. Enumerable.Range(0, 20).Select(index => secondStart + index * SteadyBeat)];

    [Theory]
    [InlineData(17.5, 4)]
    [InlineData(17.5, 8)]
    [InlineData(79.5, 4)]
    [InlineData(79.5, 8)]
    public void Holes_AreFilledSoTheTempoStaysAndTheNotesStandOnTheirBeats(double secondStart, int unit)
    {
        var notes = new[] { Note(52, 9.0), Note(55, 12.0), Note(59, secondStart + 0.5) };
        var result = Result(notes, BeatsWithAHole(secondStart)) with { TimeSignatureBeats = unit == 8 ? 6 : 4, TimeSignatureUnit = unit };

        var song = AudioSongBuilder.Build(result, AudioKind.Guitar);

        var timeline = AudioTimeline.Build(result, notes[^1].EndSeconds);
        Assert.All(notes, note => Assert.Equal((long)(note.StartSeconds / SteadyBeat) * timeline.TicksPerBeat, timeline.ToTick(note.StartSeconds)));
        var only = Assert.Single(ReadMidi(result, AudioKind.Guitar).Tempos);
        Assert.Equal(unit == 8 ? 60 : 120, only.BeatsPerMinute, 3);
        Assert.Equal([52, 55, 59], SongPitches(song));
    }

    [Fact]
    public void Holes_OneMissedBeatIsPutBack()
    {
        var beats = Beats(16).Where(seconds => seconds != 4.0).ToList();

        Assert.Equal(Beats(16), BeatHoles.Fill(beats));
    }

    [Fact]
    public void Holes_ASlowDownOfAQuarterIsLeftAsItIs()
    {
        var beats = Beats(8).Concat(Enumerable.Range(0, 8).Select(index => 4.0 + index * 60.0 / 90)).ToList();

        Assert.Equal(beats, BeatHoles.Fill(beats));
    }

    // A recording that starts on its first beat: the finder's small delay makes no bar of its own.
    [Theory]
    [InlineData(0.02, 0.5, 0.0, true, 0)]
    [InlineData(0.06, 0.5, 0.06, true, 0)]
    [InlineData(0.02, 0.5, 0.0, false, 0)]
    [InlineData(0.06, 0.5, 0.06, false, 0)]
    [InlineData(0.52, 0.5, 0.52, true, 1)]
    [InlineData(0.56, 0.28, 0.56, true, 2)]
    [InlineData(0.3, 0.5, 0.05, true, 1)]
    [InlineData(0.0, 0.5, 0.0, true, 0)]
    public void Start_BeatsAreAddedInFrontOnlyWhereThereIsMusic(double firstBeat, double gap, double firstNote, bool hasStrongBeat, int beatsInFront)
    {
        // Counted in the finder's 20 ms frames, as it gives them: a whole number of gaps after 0 can end a hair above 0.
        var beats = Enumerable.Range(0, 16).Select(index => (Math.Round(firstBeat / 0.02) + (index * Math.Round(gap / 0.02))) * 0.02).ToList();
        var result = Result([Note(52, firstNote), Note(55, 2.0)], beats) with { FirstBarStartSeconds = hasStrongBeat ? beats[0] : null };

        var timeline = AudioTimeline.Build(result, 3);

        Assert.Equal((long)beatsInFront * timeline.TicksPerBeat, timeline.ToTick(beats[0]));
        Assert.Equal(hasStrongBeat ? beatsInFront : 0, timeline.PickupBeats);
        Assert.True(timeline.ToTick(0) >= 0);
    }

    [Fact]
    public void Start_AFirstBeatJustAfterZero_GivesAWholeFirstBarWithTheFirstNoteAtItsStart()
    {
        var beats = Beats(16).Select(seconds => seconds + 0.02).ToList();
        var result = Result([Note(52, 0), Note(55, 2.0)], beats) with { FirstBarStartSeconds = 0.02 };

        var song = AudioSongBuilder.Build(result, AudioKind.Guitar);

        Assert.Equal((4, 4), BarSignatures(song)[0]);
        Assert.Equal((0, 0), (song.Marks[0].Bar, song.Marks[0].TickInBar));
    }

    [Theory]
    [InlineData(0.10, 0.372, 0.325)]
    [InlineData(0.0, 0.36, 0.3125)] // here the beat is written in 32nd notes, so an overlap would show
    public void Voices_ASureNoteMovedEarlier_LeavesASingleLineInOneVoice(double firstStart, double secondStart, double movedStart)
    {
        var first = new FoundNote(55, firstStart, secondStart, Sure: true, HeardAsPitch: 55, AfterBend: false);
        var second = new FoundNote(57, secondStart, 0.70, Sure: true, HeardAsPitch: 57, AfterBend: false);
        var marked = GuitarProWizard.AudioAddon.CrossCheck.Mark([first, second], [first, second], [first, second with { StartSeconds = movedStart }]);

        var song = AudioSongBuilder.Build(Result(marked), AudioKind.Guitar);

        var voices = ScoreFacts.AllNotes(song.Score).Select(note => (int)note.Beat.Voice.Index).Distinct();
        Assert.Equal([0], voices);
    }

    [Fact]
    public void Key_CMajorNotesSuggestCAndRelativeMinorAndWriteNothingIntoTheSong()
    {
        var notes = CMajorScale.Select((pitch, index) => Note(pitch, index * SteadyBeat)).ToList();

        var song = AudioSongBuilder.Build(Result(notes), AudioKind.Guitar);

        Assert.Equal("C/Am", song.KeySuggestion.Text);
        Assert.Equal(0, (int)song.Score.MasterBars[0].KeySignature);
    }

    [Fact]
    public void Key_OneNoteFitsSeveralKeysSoTheyAreListedNotGuessed()
    {
        var song = AudioSongBuilder.Build(Result([Note(60, 0), Note(60, 1.0)]), AudioKind.Guitar);

        Assert.True(song.KeySuggestion.IsUnclear);
        Assert.Null(song.KeySuggestion.Key);
        Assert.Contains(" | ", song.KeySuggestion.Text);
    }

    // SS-AU2-CHORD-BUILD: chords and piano.
    private static readonly int[] SixStringChord = [40, 47, 52, 55, 59, 64];
    private static readonly int[] TenNoteChord = [36, 43, 48, 52, 55, 60, 64, 67, 72, 76];

    private static List<FoundNote> ChordAt(double start, int[] pitches) => pitches.Select(pitch => Note(pitch, start)).ToList();

    [Fact]
    public void Build_ChordsAreOneGuitarTrackWithOneChordPerBeat_NoChordNamesAndNoSymbolTrack()
    {
        var notes = ChordAt(0, SixStringChord).Concat(ChordAt(1.0, [45, 52, 57, 60, 64])).ToList();

        var song = AudioSongBuilder.Build(Result(notes), AudioKind.Chords);

        var track = Assert.Single(song.Score.Tracks);
        Assert.Equal(("Guitar (from audio)", 27), (track.Name, (int)track.PlaybackInfo.Program));
        Assert.True(track.Staves[0].IsStringed);
        var beats = ScoreFacts.AllBeats(track).Where(beat => beat.Notes.Count > 0).ToList();
        Assert.Equal([6, 5], beats.Select(beat => beat.Notes.Count));
        Assert.Equal(6, beats[0].Notes.Select(note => (int)note.String).Distinct().Count());
        Assert.Equal(SixStringChord.Concat([45, 52, 57, 60, 64]).Order(), SongPitches(song));
        Assert.True(track.Staves[0].Chords is null || !track.Staves[0].Chords!.Keys().Any());
        Assert.Equal("", song.LeftOutNotice);
    }

    [Fact]
    public void Build_ChordOfSevenNotes_LeavesOneNoteOutAndCountsItInASentence()
    {
        var song = AudioSongBuilder.Build(Result(ChordAt(0, [40, 45, 50, 55, 59, 64, 67]).Concat([Note(52, 1.0)]).ToList()), AudioKind.Chords);

        Assert.Equal(7, SongPitches(song).Count);
        Assert.Equal("1 note the guitar has no place for was left out.", song.LeftOutNotice);
    }

    [Fact]
    public void Build_ChordUnsureNoteIsMarkedAndTheOthersStaySure()
    {
        var notes = ChordAt(0, [40, 47, 52]).Select(note => note.Pitch == 47 ? note with { Sure = false, HeardAsPitch = 59 } : note).ToList();

        var song = AudioSongBuilder.Build(Result(notes), AudioKind.Chords);

        var unsure = Assert.Single(song.UnsureMarks);
        Assert.Equal((47, 59), (unsure.Pitch, unsure.HeardAsPitch));
        Assert.Equal(3, song.Marks.Count);
    }

    [Fact]
    public void Build_PianoIsOneStandardNotationTrackWithAPianoSound_AndSkipsThePlanner()
    {
        var notes = ChordAt(0, TenNoteChord).Concat(ChordAt(1.0, [33, 40, 45, 52])).ToList();

        var song = AudioSongBuilder.Build(Result(notes), AudioKind.Piano);

        var track = Assert.Single(song.Score.Tracks);
        Assert.Equal(("Piano (from audio)", 0), (track.Name, (int)track.PlaybackInfo.Program));
        Assert.False(track.Staves[0].IsStringed);
        Assert.False(track.Staves[0].ShowTablature);
        Assert.True(track.Staves[0].ShowStandardNotation);
        Assert.Equal(TenNoteChord.Concat([33, 40, 45, 52]).Order(), SongPitches(song));
        Assert.All(song.Marks, mark => Assert.Equal(0, mark.String));
        Assert.Equal("", song.LeftOutNotice);
        var part = Assert.Single(ReadMidi(Result(notes), AudioKind.Piano).Parts);
        Assert.Equal(("Piano (from audio)", 0, false), (part.Name, part.Program, part.IsDrums));
    }

    [Fact]
    public void Build_SongWithTooManyBars_GivesOnePlainSentenceAndNoSong()
    {
        // 25 000 s at 120 bpm is 50 000 beats, more than the 10 000 bars a song can hold.
        var error = Assert.Throws<InvalidDataException>(() => AudioSongBuilder.Build(Result([Note(52, 0), Note(55, 25000)]), AudioKind.Chords));

        Assert.EndsWith("so no song was made.", error.Message);
        Assert.DoesNotContain("MIDI", error.Message);
    }

    // --- SS-AU2-TIMESIG: the time signature, the 6/8 beat and the pickup bar in the song ---

    private static AudioJobResult ResultIn(int beatsInBar, int unit, double? firstBarStart = null)
    {
        var tempo = new TempoChoice(120, Beats(4));
        IReadOnlyList<FoundNote> notes = [.. Enumerable.Range(0, 12).Select(index => Note(52 + (index % 5), index * SteadyBeat))];
        return new AudioJobResult(notes, Beats(16), 120, tempo, tempo, beatsInBar, unit, TempoUnsure: false, FirstBarStartSeconds: firstBarStart);
    }

    private static List<(int Numerator, int Denominator)> BarSignatures(AudioSong song) =>
        [.. song.Score.MasterBars.Select(bar => ((int)bar.TimeSignatureNumerator, (int)bar.TimeSignatureDenominator))];

    [Theory]
    [InlineData(3, 4)]
    [InlineData(6, 8)]
    [InlineData(4, 4)]
    public void Build_WritesTheJobsTimeSignatureInEveryBar(int beatsInBar, int unit)
    {
        var song = AudioSongBuilder.Build(ResultIn(beatsInBar, unit), AudioKind.Guitar);

        Assert.All(BarSignatures(song), bar => Assert.Equal((beatsInBar, unit), bar));
        Assert.Equal(12, song.Marks.Count);
    }

    [Fact]
    public void Build_ThreeFour_PutsFourBeatsIntoTheNextBar_NotTheSameBar()
    {
        var song = AudioSongBuilder.Build(ResultIn(3, 4), AudioKind.Guitar);

        // The notes are a beat apart: the first bar holds three, the second the next three.
        Assert.Equal([0, 0, 0, 1, 1, 1], song.Marks.Take(6).Select(mark => mark.Bar));
    }

    [Fact]
    public void Build_SixEight_AbeatIsAnEighthNote_SoABarHoldsSixBeats()
    {
        var song = AudioSongBuilder.Build(ResultIn(6, 8), AudioKind.Guitar);

        Assert.Equal([0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 1], song.Marks.Select(mark => mark.Bar));
        // 120 beats a minute of eighth notes is 60 quarter notes a minute.
        Assert.Equal(60, ReadMidi(ResultIn(6, 8), AudioKind.Guitar).Tempos.Single().BeatsPerMinute, 3);
    }

    [Fact]
    public void Midi_SixEight_HasTheTimeSignatureAndEighthNoteTicks()
    {
        MidiSong midi = ReadMidi(ResultIn(6, 8), AudioKind.Guitar);

        Assert.Equal((0L, 6, 8), (midi.TimeSignatures[0].Tick, midi.TimeSignatures[0].Numerator, midi.TimeSignatures[0].Denominator));
        Assert.Single(midi.TimeSignatures);
    }

    [Fact]
    public void Pickup_TheFirstDownbeatOnTheThirdBeat_MakesATwoBeatFirstBarAndThenWholeBars()
    {
        var song = AudioSongBuilder.Build(ResultIn(4, 4, firstBarStart: 2 * SteadyBeat), AudioKind.Guitar);

        Assert.Equal((2, 4), BarSignatures(song)[0]);
        Assert.All(BarSignatures(song).Skip(1), bar => Assert.Equal((4, 4), bar));
        Assert.Equal([0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3], song.Marks.Select(mark => mark.Bar)); // the downbeat note starts bar 2
    }

    [Fact]
    public void Pickup_ThreeFour_FirstDownbeatOnTheFourthBeat_NeedsNoPickup_AndOnTheFifthMakesOneBeat()
    {
        var whole = AudioSongBuilder.Build(ResultIn(3, 4, firstBarStart: 3 * SteadyBeat), AudioKind.Guitar);
        var oneBeat = AudioSongBuilder.Build(ResultIn(3, 4, firstBarStart: 4 * SteadyBeat), AudioKind.Guitar);

        Assert.Equal((3, 4), BarSignatures(whole)[0]);
        Assert.Equal([(1, 4), (3, 4)], BarSignatures(oneBeat).Take(2));
    }

    [Fact]
    public void Midi_Pickup_WritesTheShortBarThenTheWholeBarSignature()
    {
        MidiSong midi = ReadMidi(ResultIn(4, 4, firstBarStart: 2 * SteadyBeat), AudioKind.Guitar);

        Assert.Equal([(0L, 2, 4), (2L * 480, 4, 4)], midi.TimeSignatures.Select(signature => (signature.Tick, signature.Numerator, signature.Denominator)));
    }

    [Fact]
    public void Timeline_NoBarStartGiven_HasNoPickup_AndTicksPerBeatFollowTheUnit()
    {
        AudioJobResult quarters = ResultIn(4, 4);
        AudioJobResult eighths = ResultIn(6, 8);

        Assert.Equal((0, 480), (AudioTimeline.Build(quarters, 6).PickupBeats, AudioTimeline.Build(quarters, 6).TicksPerBeat));
        Assert.Equal(240, AudioTimeline.Build(eighths, 6).TicksPerBeat);
    }

    // The beats of the song as it reads back from the saved file.
    private static List<AlphaTab.Model.Beat> SavedBeats(AudioJobResult result, AudioKind kind)
    {
        using var temp = new TempFolder("audio-loudness");
        var saved = new AudioSongSaver().Save(AudioSongBuilder.Build(result, kind), "riff.wav", temp.Path);
        return ScoreFacts.AllBeats(GuitarProWizard.Core.Loading.ScoreReader.LoadFile(saved.Path).Tracks[0]).ToList();
    }

    private static readonly int[] ChordPitches = [60, 64, 67];

    private static FoundNote[] Chord(double start, double seconds, int velocity) =>
        [.. ChordPitches.Select(pitch => new FoundNote(pitch, start, start + seconds, Sure: true, pitch, AfterBend: false, velocity))];

    [Theory]
    [InlineData(AudioKind.Piano)]
    [InlineData(AudioKind.Chords)]
    public void ALoudChordThenASoftOne_AreSavedAsForteThenPiano(AudioKind kind)
    {
        // The soft chord is held over the bar line, so it is tied, and rests stand between and after the chords.
        var beats = SavedBeats(Result([.. Chord(0, 0.5, 102), .. Chord(1.0, 2.0, 51)]), kind);

        var soft = beats.SkipWhile(beat => beat.Notes.Count > 0).SkipWhile(beat => beat.Notes.Count == 0).ToList();
        Assert.Contains(soft, beat => beat.Notes.Any(note => note.IsTieDestination));
        Assert.All(soft, beat => Assert.Equal(AlphaTab.Model.DynamicValue.P, beat.Dynamics));
        Assert.All(beats.Take(beats.Count - soft.Count), beat => Assert.Equal(AlphaTab.Model.DynamicValue.F, beat.Dynamics));
    }

    [Fact]
    public void SingleNotes_GetNoLoudnessOfTheirOwn()
    {
        var beats = SavedBeats(Result([Note(52, 0) with { Velocity = 51 }, Note(55, 0.5) with { Velocity = 51 }]), AudioKind.Guitar);

        Assert.All(beats, beat => Assert.Equal(AlphaTab.Model.DynamicValue.F, beat.Dynamics));
    }

    [Fact]
    public void PianoChordsWithEndsAHairApart_GiveASongWithOneVoice()
    {
        var found = new List<FoundNote>();
        foreach (double start in new[] { 0.0, 1.0 })
        {
            found.AddRange([
                new FoundNote(60, start, start + 0.95, Sure: true, 60, AfterBend: false),
                new FoundNote(64, start, start + 1.05, Sure: true, 64, AfterBend: false),
                new FoundNote(67, start, start + 1.15, Sure: true, 67, AfterBend: false),
            ]);
        }

        var chords = GuitarProWizard.AudioAddon.ChordGrouper.Group(found, AudioKind.Piano, 120);
        var song = AudioSongBuilder.Build(Result(chords), AudioKind.Piano);

        var voices = ScoreFacts.AllNotes(song.Score).Select(note => (int)note.Beat.Voice.Index).Distinct();
        Assert.Equal([0], voices);
    }

    private const double SlowBeat = 0.75; // 80 bpm: a 32nd note is 0.094 s

    private static AudioJobResult SlowResult(params FoundNote[] notes)
    {
        var tempo = new TempoChoice(80, Beats(16, SlowBeat));
        return new AudioJobResult(notes, Beats(16, SlowBeat), 80, tempo, tempo);
    }

    private static FoundNote Found(int pitch, double start, double end) => new(pitch, start, end, Sure: true, pitch, AfterBend: false);

    private static List<(int Pitch, double Tick, int Voice)> Places(AlphaTab.Model.Score score) =>
        ScoreFacts.AllNotes(score).Where(note => !note.IsTieDestination)
            .Select(note => (Pitch: (int)note.RealValue, Tick: note.Beat.AbsolutePlaybackStart, Voice: (int)note.Beat.Voice.Index))
            .OrderBy(place => place.Tick).ThenBy(place => place.Pitch)
            .ToList();

    [Theory]
    [InlineData(76, 74, 3.0, 3720)] // on the first beat of bar 2: the ornament goes before the bar line
    [InlineData(72, 74, 3.0, 3720)] // the ornament from below
    [InlineData(76, 74, 1.5, 1800)] // inside a bar
    [InlineData(76, 74, 0.0, 0)] // on the first beat of the song: the main note goes a place on
    public void Build_OrnamentAndMainNoteThatRoundToOnePlace_StandOneAfterTheOtherInOneVoice(int ornament, int main, double beat, double ornamentTick)
    {
        var result = SlowResult(Found(ornament, Math.Max(0, beat - 0.03), beat + 0.04), Found(main, beat + 0.04, beat + 0.74));

        var song = AudioSongBuilder.Build(result, AudioKind.Voice);

        Assert.Equal([(ornament, ornamentTick, 0), (main, ornamentTick + 120, 0)], Places(song.Score));
        Assert.Equal(2, song.Marks.Count);
        Assert.Contains(song.Marks, mark => mark.Pitch == ornament);
        Assert.Contains(song.Marks, mark => mark.Pitch == main);
        Assert.Equal("", song.LeftOutNotice);
    }

    [Fact]
    public void Build_QuickNotesWithNoRoomBesideTheirNeighbours_AreLeftOutAndCountedApartFromTheRange()
    {
        var result = SlowResult(Found(67, 1.406, 1.46), Found(76, 1.47, 1.49), Found(77, 1.49, 1.52), Found(74, 1.52, 1.59), Found(72, 1.594, 2.2), Found(110, 3.0, 3.5));

        var song = AudioSongBuilder.Build(result, AudioKind.Guitar);

        Assert.Equal([(67, 1800.0, 0), (74, 1920.0, 0), (72, 2040.0, 0)], Places(song.Score));
        Assert.Equal(3, song.Marks.Count);
        Assert.Equal("1 note outside the guitar's range was left out. 2 very short notes had no room beside their neighbour and were left out.", song.LeftOutNotice);
    }

    [Fact]
    public void Build_OrnamentAsChords_StaysOnOnePlace_AndAMidiFileWritesItsNotesOneAfterTheOther()
    {
        var result = SlowResult(Found(76, 2.97, 3.04), Found(74, 3.04, 3.70));
        byte[] midi = AudioMidiWriter.ToBytes(result, AudioKind.Guitar, AudioTimeline.Build(result, 3.70));

        var chords = Places(AudioSongBuilder.Build(result, AudioKind.Chords).Score);
        var imported = Places(MidiImporter.ToScore(midi, []));

        Assert.Equal([3840.0, 3840.0], chords.Select(place => place.Tick));
        Assert.Equal([0, 1], chords.Select(place => place.Voice).Order());
        // The two start 70 ms apart, so the file's second note gets a 64th place of its own.
        Assert.Equal([(76, 3840.0, 0), (74, 3900.0, 0)], imported);
    }

    [Theory]
    [InlineData(AudioKind.Piano, "0 0 120 240")]
    [InlineData(AudioKind.Guitar, "0 120 240")]
    public void Build_NotesThatStartCloseTogether_GetNoFinerPlacesThanBefore(AudioKind kind, string songStarts)
    {
        // Four notes a 64th apart at 120 bpm.
        const double SixtyFourth = 0.03125;
        int[] pitches = [52, 55, 59, 64];
        var result = Result([.. pitches.Select((pitch, index) => Found(pitch, index * SixtyFourth, (index + 1) * SixtyFourth))]);
        byte[] midi = AudioMidiWriter.ToBytes(result, kind, AudioTimeline.Build(result, pitches.Length * SixtyFourth));

        var song = AudioSongBuilder.Build(result, kind);
        var imported = MidiImporter.ToScore(midi, []);

        Assert.Equal(songStarts, string.Join(" ", Places(song.Score).Select(place => place.Tick)));
        Assert.Equal("0 60 120 180", string.Join(" ", Places(imported).Select(place => place.Tick)));
    }

    [Theory]
    [InlineData(0.65, 0.35)] // the found tempo: bar 1 starts one beat before the first found one
    [InlineData(1.3, -0.3)] // half: the first found beat starts bar 1
    [InlineData(0.325, 0.025)] // double
    public void TheRecordingStart_PutsTheFirstFoundBeatAtItsTimeInTheSong(double interval, double start)
    {
        const double FirstBeat = 0.3;
        var beats = Enumerable.Range(0, 16).Select(index => FirstBeat + index * interval).ToList();
        var job = Result([Note(52, FirstBeat)], beats);

        AudioSong song = AudioSongBuilder.Build(job, AudioKind.Guitar);

        var timeline = AudioTimeline.Build(job, FirstBeat + NoteSeconds);
        double timeInSong = (double)timeline.ToTick(FirstBeat) / timeline.TicksPerBeat * interval;
        Assert.Equal(start, song.RecordingStartSeconds, 6);
        Assert.Equal(timeInSong, FirstBeat + song.RecordingStartSeconds, 6);
    }

    private static readonly int[] StandardGuitarStrings = [64, 59, 55, 50, 45, 40];

    private static List<int> TuningOf(AudioSong song) => [.. song.Score.Tracks[0].Staves[0].Tuning.Select(pitch => (int)pitch)];

    // Twenty sure notes from the given pitch up, and one more note after them.
    private static List<FoundNote> WithOneLowNote(int from, int lowNote, bool sure) =>
        [.. Enumerable.Range(0, 20).Select(index => Note(from + index, index * SteadyBeat)), Note(lowNote, 20 * SteadyBeat, sure)];

    [Theory]
    [InlineData(28)]
    [InlineData(38)]
    public void Build_OneUnsureLowNote_DoesNotChangeTheTuning_AndIsLeftOut(int lowNote)
    {
        var song = AudioSongBuilder.Build(Result(WithOneLowNote(40, lowNote, sure: false)), AudioKind.Guitar);

        Assert.Equal(StandardGuitarStrings, TuningOf(song));
        Assert.Equal("1 note outside the guitar's range was left out.", song.LeftOutNotice);
    }

    [Fact]
    public void Build_OneUnsureLowNoteOfABass_KeepsFourStrings()
    {
        var song = AudioSongBuilder.Build(Result(WithOneLowNote(28, 24, sure: false)), AudioKind.Bass);

        Assert.Equal([43, 38, 33, 28], TuningOf(song));
        Assert.Equal("1 note outside the bass's range was left out.", song.LeftOutNotice);
    }

    [Fact]
    public void Build_OneSureLowNote_DecidesTheTuning()
    {
        var song = AudioSongBuilder.Build(Result(WithOneLowNote(40, 33, sure: true)), AudioKind.Guitar);

        Assert.Equal(8, TuningOf(song).Count);
        Assert.Equal("", song.LeftOutNotice);
    }

    [Fact]
    public void Build_ManyUnsureLowNotes_KeepTheLowTuning()
    {
        int[] pitches = [34, 35, 36, 41, 46, 53];
        var notes = pitches.Select((pitch, index) => Note(pitch, index * SteadyBeat, sure: false)).ToList();

        var song = AudioSongBuilder.Build(Result(notes), AudioKind.Guitar);

        Assert.Equal(8, TuningOf(song).Count);
        Assert.Equal(pitches, SongPitches(song));
    }

    [Fact]
    public void Build_ARiffDownToLowD_HasSixStringsAndLeavesNothingOut()
    {
        int[] riff = [38, 45, 50, 38, 41, 43, 38, 50];
        var notes = riff.Select((pitch, index) => Note(pitch, index * SteadyBeat)).ToList();

        var song = AudioSongBuilder.Build(Result(notes), AudioKind.Guitar);

        Assert.Equal([62, 57, 53, 48, 43, 38], TuningOf(song));
        Assert.Equal("", song.LeftOutNotice);
    }

    // --- SS-QB13-C12-B02: a found note ends early, and its start is only nearly known ---

    // Notes of alternating pitch, each found so much later than it was played and ending so much earlier than the next one starts.
    private static List<FoundNote> Line(int count, double spacing, double late = 0, double early = 0, double from = 0) =>
        [.. Enumerable.Range(0, count).Select(index =>
            Found(52 + (index % 2 * 3), from + (index * spacing) + late, from + ((index + 1) * spacing) - early))];

    // A job with a steady beat of this many seconds.
    private static AudioJobResult Heard(List<FoundNote> notes, double seconds, double? firstBarStart = null)
    {
        var tempo = new TempoChoice(60 / seconds, Beats(16, seconds));
        return new AudioJobResult(notes, Beats(16, seconds), 60 / seconds, tempo, tempo, FirstBarStartSeconds: firstBarStart);
    }

    // The written beats of one bar: the note value, a dot, "t3" for a triplet, "r" for a rest, "~" for a tied note.
    private static List<string> Written(AlphaTab.Model.Score score, int bar) =>
        [.. score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats.Select(beat =>
            string.Concat(
                ((int)beat.Duration).ToString(System.Globalization.CultureInfo.InvariantCulture),
                beat.Dots > 0 ? "." : "",
                beat.HasTuplet ? "t3" : "",
                beat.Notes.Count == 0 ? "r" : "",
                beat.Notes.Any(note => note.IsTieDestination) ? "~" : ""))];

    private static string[] EightEighths => [.. Enumerable.Repeat("8", 8)];

    [Theory]
    [InlineData(AudioKind.Guitar)]
    [InlineData(AudioKind.Bass)]
    [InlineData(AudioKind.Voice)]
    public void Line_EighthsFoundShort_AreEightPlainEighths(AudioKind kind)
    {
        var song = AudioSongBuilder.Build(Heard(Line(8, 0.25, early: 0.04), 0.5), kind);

        Assert.Single(song.Score.MasterBars);
        Assert.Equal(EightEighths, Written(song.Score, 0));
        Assert.Equal(8, song.Marks.Count);
    }

    [Fact]
    public void Line_EighthsAt160WithLateStarts_AreEightPlainEighths()
    {
        var song = AudioSongBuilder.Build(Heard(Line(8, 0.1875, late: 0.04), 0.375), AudioKind.Guitar);

        Assert.Equal(EightEighths, Written(song.Score, 0));
    }

    [Fact]
    public void Line_UnsureMarkOfALateNote_IsOnItsNote()
    {
        var notes = Line(8, 0.1875, late: 0.04);
        notes[1] = notes[1] with { Sure = false, HeardAsPitch = 67 };

        var song = AudioSongBuilder.Build(Heard(notes, 0.375), AudioKind.Guitar);

        var unsure = Assert.Single(song.UnsureMarks);
        Assert.Equal((0, 480, 55, 67), (unsure.Bar, unsure.TickInBar, unsure.Pitch, unsure.HeardAsPitch));
        Assert.Equal(8, song.Marks.Count);
    }

    [Fact]
    public void Line_TheFirstBarAfterATempoChange_HasPlainEighths()
    {
        // A bar at 120 beats a minute, then bars at 90.
        List<double> beats = [.. Beats(4), .. Enumerable.Range(0, 12).Select(index => 2.0 + (index * 2.0 / 3))];
        List<FoundNote> notes = [.. Line(8, 0.25, early: 0.04), .. Line(8, 1.0 / 3, early: 0.04, from: 2.0)];

        var song = AudioSongBuilder.Build(Result(notes, beats), AudioKind.Guitar);

        Assert.Equal(90, song.Score.MasterBars[1].TempoAutomations[0].Value, 1);
        Assert.Equal(EightEighths, Written(song.Score, 0));
        Assert.Equal(EightEighths, Written(song.Score, 1));
    }

    [Fact]
    public void Line_TheFirstBarAfterAPickupBar_HasPlainEighths()
    {
        var song = AudioSongBuilder.Build(Heard(Line(12, 0.25, early: 0.04), 0.5, firstBarStart: 1.0), AudioKind.Guitar);

        Assert.Equal((2, 4), BarSignatures(song)[0]);
        Assert.Equal(["8", "8", "8", "8"], Written(song.Score, 0));
        Assert.Equal(EightEighths, Written(song.Score, 1));
    }

    [Fact]
    public void Line_ARealPause_StaysARest()
    {
        var song = AudioSongBuilder.Build(Heard([Found(52, 0, 0.25), Found(55, 0.375, 0.5)], 0.5), AudioKind.Guitar);

        Assert.Equal(["8", "16r", "16"], Written(song.Score, 0).Take(3));
    }

    [Fact]
    public void Line_A32ndBeforeTheNextBeatAtASlowTempo_StaysAsPlayed()
    {
        var song = AudioSongBuilder.Build(Heard([Found(52, 0, 0.5), Found(55, 0.5, 0.875), Found(52, 0.875, 1.0), Found(55, 1.0, 1.5)], 1.0), AudioKind.Guitar);

        Assert.Equal(["8", "16.", "32", "8"], Written(song.Score, 0).Take(4));
    }

    [Fact]
    public void Line_ARunOf32nds_Stays32nds()
    {
        var song = AudioSongBuilder.Build(Heard(Line(8, 0.0625), 0.5), AudioKind.Guitar);

        Assert.Equal(Enumerable.Repeat("32", 8), Written(song.Score, 0).Take(8));
    }

    [Fact]
    public void Line_ATripletBeat_StaysATriplet()
    {
        var song = AudioSongBuilder.Build(Heard([.. Line(3, 0.5 / 3, early: 0.04), Found(59, 0.5, 1.0)], 0.5), AudioKind.Guitar);

        Assert.Equal(["8t3", "8t3", "8t3", "4"], Written(song.Score, 0).Take(4));
    }

    [Fact]
    public void Line_UnevenTimes_NeverPutTwoNotesOnOnePlaceOrGiveOneNoLength()
    {
        // A quick pair over a beat line, a pair inside a beat and late and early starts.
        List<FoundNote> notes =
        [
            Found(52, 0, 0.22), Found(55, 0.29, 0.46), Found(57, 0.47, 0.51), Found(59, 0.51, 0.74), Found(60, 0.77, 0.80),
            Found(62, 0.81, 1.02), Found(64, 1.04, 1.21), Found(65, 1.27, 2.0),
        ];

        var song = AudioSongBuilder.Build(Heard(notes, 0.5), AudioKind.Guitar);

        var places = Places(song.Score);
        Assert.Equal(places.Count, places.Select(place => place.Tick).Distinct().Count());
        Assert.All(ScoreFacts.AllBeats(song.Score.Tracks[0]), beat => Assert.True(beat.PlaybackDuration > 0));
        Assert.Equal(notes.Count, places.Count);
        Assert.Equal("", song.LeftOutNotice);
    }

    [Theory]
    [InlineData(AudioKind.Chords)]
    [InlineData(AudioKind.Piano)]
    public void Line_ChordsAndPiano_KeepTheShortRests(AudioKind kind)
    {
        var song = AudioSongBuilder.Build(Heard(Line(8, 0.25, early: 0.04), 0.5), kind);

        Assert.Equal(Enumerable.Range(0, 16).Select(index => index % 2 == 0 ? "16." : "32r"), Written(song.Score, 0));
    }

    [Fact]
    public void Line_AMidiFileOfTheSameNotes_KeepsIts32ndPlaces()
    {
        var result = Heard(Line(8, 0.1875, late: 0.04), 0.375);
        byte[] midi = AudioMidiWriter.ToBytes(result, AudioKind.Guitar, AudioTimeline.Build(result, 1.5));

        var places = Places(MidiImporter.ToScore(midi, []));

        Assert.Equal([120.0, 600.0, 1080.0], places.Take(3).Select(place => place.Tick));
    }
}
