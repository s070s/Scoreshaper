using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>Guitar Pro 3 to 5 keep the words as one text; held notes and grace notes take no syllable.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class OldLyricsTests
{
    /// <summary>The verse on each beat of the first voice, "" for a beat without a word.</summary>
    private static List<string> Words(Score score, int verse = 0) =>
        [.. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).Select(beat => LyricsText.LineOf(beat, verse))];

    private static (byte Fret, bool IsTied) Plain(byte fret) => (fret, false);

    private static (byte Fret, bool IsTied) Held(byte fret) => (fret, true);

    [Fact]
    public void Version5_AHeldNoteTakesNoWord_AndTheWordsLeftOverAreCounted()
    {
        var warnings = new List<string>();
        byte[] bytes = OldGuitarPro5File.WithLyrics("a b c d", Plain(5), Plain(7), Held(7), Plain(8));

        var score = SongProcessor.ReadScore(bytes, warnings, out _);

        Assert.Equal(["a", "b", "", "c"], Words(score));
        Assert.Contains("1 syllable of the lyrics has no note to go on, so it was left out.", warnings);
    }

    [Fact]
    public void Version4_AGraceNoteTakesNoWord()
    {
        var score = ScoreReader.Load(Version4(1, ["a b c d"], [Note(5), GraceThenNote(7), Note(8), Note(9)]));

        Assert.Equal(["a", "", "b", "c", "d"], Words(score));
    }

    [Fact]
    public void Version4_ASecondVerseIsLaidOutToo()
    {
        var score = ScoreReader.Load(Version4(1, ["a b c", "x y z"], [Note(5), Tie(5), Note(8), Note(9)]));

        Assert.Equal(["a", "", "b", "c"], Words(score));
        Assert.Equal(["x", "", "y", "z"], Words(score, 1));
    }

    [Fact]
    public void Version4_ASkipStaysASkip()
    {
        var score = ScoreReader.Load(Version4(1, ["a  c d"], [Note(5), Note(6), Tie(6), Note(8)], [Note(9)]));

        Assert.Equal(["a", "", "", "c", "d"], Words(score));
    }

    [Fact]
    public void Version4_AVerseThatStartsAtBarThree()
    {
        var score = ScoreReader.Load(Version4(3, ["a b"], [Note(1)], [Note(2)], [Note(5), Tie(5), Note(8)]));

        Assert.Equal(["", "", "a", "", "b"], Words(score));
    }

    [Fact]
    public void Version7_AWordOnAHeldNoteStays()
    {
        var song = TestSongs.FromAlphaTex("\\title \"T\" . :4 5.6 -.6 7.6 r |");
        LyricsText.SetLine(song.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1], 0, "held");

        var score = ScoreReader.Load(TestSongs.ToGuitarProBytes(song));

        Assert.Equal(["", "held", "", ""], Words(score));
    }

    // The beats of a version 4 file, byte by byte: beat flags, a quarter, string 6, then the note.
    private static byte[] Note(byte fret) => [0, 0, 0x02, 0x20, 1, fret];

    private static byte[] Tie(byte fret) => [0, 0, 0x02, 0x20, 2, fret];

    // The note has effects: two effect bytes (grace), then its fret, loudness, transition and length.
    private static byte[] GraceThenNote(byte fret) => [0, 0, 0x02, 0x28, 1, fret, 0x10, 0, 3, 6, 0, 1];

    /// <summary>A Guitar Pro 4.00 file with one guitar track: its verses start at <paramref name="firstBar"/> (1-based).</summary>
    private static byte[] Version4(int firstBar, string[] verses, params byte[][][] bars)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.Latin1);
        WriteName(writer, "FICHIER GUITAR PRO v4.00", 30);
        foreach (string info in new[] { "Words", "", "", "", "", "", "", "" })
        {
            writer.Write(info.Length + 1);
            WriteName(writer, info, info.Length);
        }

        writer.Write(0); // no notice lines
        writer.Write((byte)0); // triplet feel
        writer.Write(1); // the track with lyrics
        for (int line = 0; line < 5; line++)
        {
            string words = verses.ElementAtOrDefault(line) ?? "";
            writer.Write(firstBar);
            writer.Write(words.Length);
            writer.Write(Encoding.Latin1.GetBytes(words));
        }

        writer.Write(120); // tempo
        writer.Write(0); // key signature
        writer.Write((byte)0); // octave
        for (int channel = 0; channel < 64; channel++)
        {
            writer.Write(25); // instrument
            writer.Write(new byte[] { 104, 64, 0, 0, 0, 0, 0, 0 });
        }

        writer.Write(bars.Length);
        writer.Write(1); // tracks
        writer.Write(new byte[] { 0x03, 4, 4 });
        writer.Write(new byte[bars.Length - 1]);
        WriteGuitar(writer);
        foreach (var bar in bars)
        {
            writer.Write(bar.Length);
            foreach (var beat in bar)
            {
                writer.Write(beat);
            }
        }

        writer.Flush();
        return stream.ToArray();
    }

    private static void WriteGuitar(BinaryWriter writer)
    {
        writer.Write((byte)0);
        WriteName(writer, "Guitar", 40);
        writer.Write(6); // strings
        foreach (int pitch in new[] { 64, 59, 55, 50, 45, 40, 0 })
        {
            writer.Write(pitch);
        }

        writer.Write(1); // port
        writer.Write(1); // channel
        writer.Write(2); // effect channel
        writer.Write(24); // frets
        writer.Write(0); // capo
        writer.Write(0); // colour
    }

    /// <summary>A length byte, then the letters filled up to a fixed number of bytes.</summary>
    private static void WriteName(BinaryWriter writer, string text, int space)
    {
        writer.Write((byte)text.Length);
        writer.Write(Encoding.Latin1.GetBytes(text.PadRight(space, '\0')));
    }
}
