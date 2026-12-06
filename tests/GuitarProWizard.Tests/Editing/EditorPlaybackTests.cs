using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace GuitarProWizard.Tests.Editing;

public class EditorPlaybackTests
{
    private const double OneMillisecond = 1;

    // Every bar holds four quarter notes, each bar on its own fret, so every beat is one note in the MIDI.
    private const string Tempos = "\\tempo 120 . :4 1.6 1.6 1.6 1.6 | \\tempo 60 2.6 2.6 2.6 2.6 | \\tempo 200 3.6 3.6 3.6 3.6 |";
    private const string Repeats = "\\tempo 100 . :4 1.6 1.6 1.6 1.6 | \\ro 2.6 2.6 2.6 2.6 | \\rc 3 3.6 3.6 3.6 3.6 | 4.6 4.6 4.6 4.6 |";
    private const string Endings = "\\tempo 90 . :4 1.6 1.6 1.6 1.6 | \\ro 2.6 2.6 2.6 2.6 | \\ae 1 \\rc 2 3.6 3.6 3.6 3.6 | \\ae 2 4.6 4.6 4.6 4.6 | 5.6 5.6 5.6 5.6 |";

    // The note starts of the MIDI file in milliseconds, read with DryWetMIDI's own tempo map (not ScoreShaper's clock).
    private static List<double> NoteStarts(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        var file = MidiFile.Read(stream);
        var tempoMap = file.GetTempoMap();
        return file.GetNotes().OrderBy(note => note.Time).Select(note => note.TimeAs<MetricTimeSpan>(tempoMap).TotalMilliseconds).ToList();
    }

    private static List<double> Prepared(EditorPlayback playback, out byte[] bytes)
    {
        Assert.True(playback.TryPrepare(out var midi, out string problem), problem);
        bytes = File.ReadAllBytes(midi!.Path);
        return NoteStarts(bytes);
    }

    [Theory]
    [InlineData(Tempos, 12)]
    [InlineData(Repeats, 32)]
    [InlineData(Endings, 24)]
    public void CursorTimeMatchesMidiTimeWithinOneMillisecond(string alphaTex, int playedBeats)
    {
        var score = TestSongs.FromAlphaTex(alphaTex);
        using var playback = new EditorPlayback(score);
        var midiStarts = Prepared(playback, out _);

        var cursorStarts = score.Tracks[0].Staves[0].Bars
            .SelectMany((bar, barIndex) => Enumerable.Range(0, bar.Voices[0].Beats.Count).Select(beat => new PlayPosition(barIndex, beat)))
            .SelectMany(position => playback.StartsInMilliseconds(0, position))
            .OrderBy(start => start)
            .ToList();

        Assert.Equal(playedBeats, midiStarts.Count);
        Assert.Equal(midiStarts.Count, cursorStarts.Count);
        for (int index = 0; index < midiStarts.Count; index++)
        {
            Assert.InRange(Math.Abs(midiStarts[index] - cursorStarts[index]), 0, OneMillisecond);
        }
    }

    [Theory]
    [InlineData(Tempos)]
    [InlineData(Repeats)]
    [InlineData(Endings)]
    public void PositionAtFindsTheBeatOfEveryStart(string alphaTex)
    {
        var score = TestSongs.FromAlphaTex(alphaTex);
        using var playback = new EditorPlayback(score);
        Prepared(playback, out _);

        for (int bar = 0; bar < score.MasterBars.Count; bar++)
        {
            for (int beat = 0; beat < 4; beat++)
            {
                var position = new PlayPosition(bar, beat);
                foreach (double start in playback.StartsInMilliseconds(0, position))
                {
                    Assert.Equal(position, playback.PositionAt(0, start + OneMillisecond));
                }
            }
        }
    }

    [Fact]
    public void RepeatedBarHasOneStartPerTimePlayedAndTheFirstStartComesFirst()
    {
        using var playback = new EditorPlayback(TestSongs.FromAlphaTex(Repeats));
        Prepared(playback, out _);

        var starts = playback.StartsInMilliseconds(0, new PlayPosition(1, 0));
        Assert.Equal(3, starts.Count);
        Assert.Equal(starts.OrderBy(start => start), starts);
        Assert.Single(playback.StartsInMilliseconds(0, new PlayPosition(3, 0)));
    }

    [Fact]
    public void UnknownPositionHasNoTimeAndNoTimeBeforeStartOrAfterEnd()
    {
        using var playback = new EditorPlayback(TestSongs.FromAlphaTex(Tempos));
        Prepared(playback, out _);

        Assert.Empty(playback.StartsInMilliseconds(0, new PlayPosition(9, 0)));
        Assert.Empty(playback.StartsInMilliseconds(5, new PlayPosition(0, 0)));
        Assert.Null(playback.PositionAt(0, -1));
        Assert.Null(playback.PositionAt(0, 1_000_000));
    }

    [Fact]
    public void MidiIsMadeAgainOnlyAfterAChange()
    {
        var score = TestSongs.FromAlphaTex(Tempos);
        using var playback = new EditorPlayback(score);
        Assert.True(playback.TryPrepare(out var first, out _));
        Assert.True(playback.TryPrepare(out var second, out _));
        Assert.Same(first, second);

        string firstPath = first!.Path;
        playback.MarkChanged();
        Assert.False(File.Exists(firstPath));
        Assert.True(playback.TryPrepare(out var third, out _));
        Assert.True(File.Exists(third!.Path));
    }

    [Fact]
    public void PreviewHoldsExactlyThePitchesOfTheBeatOnTheTracksInstrument()
    {
        var score = TestSongs.FromAlphaTex("\\tempo 120 \\track \"G\" \\instrument 29 . :4 (0.6 2.5) 3.4 r 5.3 |");
        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;

        byte[]? chord = EditorPlayback.PreviewMidi(beats[0]);
        byte[]? single = EditorPlayback.PreviewMidi(beats[1]);

        Assert.Null(EditorPlayback.PreviewMidi(beats[2]));
        Assert.Equal(beats[0].Notes.Select(note => (int)note.RealValue).Order(), PreviewKeys(chord!).Order());
        Assert.Equal([(int)beats[1].Notes[0].RealValue], PreviewKeys(single!));
        using var stream = new MemoryStream(single!);
        Assert.Equal(29, MidiFile.Read(stream).GetTrackChunks().Single().Events.OfType<ProgramChangeEvent>().Single().ProgramNumber);
    }

    [Fact]
    public void PreviewPitchEqualsThePitchTheMidiOfTheSongPlays()
    {
        var score = TestSongs.FromAlphaTex(Tempos);
        using var playback = new EditorPlayback(score);
        Prepared(playback, out byte[] bytes);
        using var stream = new MemoryStream(bytes);
        var playedKeys = MidiFile.Read(stream).GetNotes().OrderBy(note => note.Time).Select(note => (int)note.NoteNumber).Take(4).ToList();

        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal(playedKeys, beats.SelectMany(beat => PreviewKeys(EditorPlayback.PreviewMidi(beat)!)).ToList());
    }

    private static List<int> PreviewKeys(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        return MidiFile.Read(stream).GetNotes().Select(note => (int)note.NoteNumber).ToList();
    }
}
