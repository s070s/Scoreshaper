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
    [InlineData(AudioKind.Voice, "Vocals (from audio)", 54)]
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

        Assert.Equal("No notes were found in this sound file, so no song was made.", error.Message);
    }

    [Fact]
    public void Tempo_SteadyBeatsWithSmallJitterGiveOneTempo()
    {
        var jittered = Beats(16).Select((seconds, index) => seconds + (index % 2 == 0 ? 0.004 : -0.004)).ToList();
        var result = Result([Note(52, 0), Note(55, 3.0)], jittered);

        var tempos = ReadMidi(result, AudioKind.Guitar).Tempos;

        var only = Assert.Single(tempos);
        Assert.Equal(120, only.BeatsPerMinute, 3);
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
}
