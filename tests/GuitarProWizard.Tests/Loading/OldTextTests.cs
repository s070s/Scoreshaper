using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>Old Guitar Pro files store their texts in a Windows alphabet. The code page of the PC is passed in, so no test depends on the PC.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class OldTextTests
{
    private const int Western = 1252;
    private const int Cyrillic = 1251;
    private const int Greek = 1253;
    private const int Utf8 = 65001;

    private static Encoding CodePage(int number) => CodePagesEncodingProvider.Instance.GetEncoding(number)!;

    private static Score Read(Encoding fileEncoding, int pcCodePage, string title, params string[] trackNames) =>
        ScoreReader.Load(OldGuitarPro5File.Make(fileEncoding, title, trackNames), pcCodePage);

    private static List<string> Texts(Score score) => [score.Title, .. score.Tracks.Select(track => track.Name)];

    [Fact]
    public void AnAccentedLetter_IsReadWithTheWesternCodePage()
    {
        var score = Read(CodePage(Western), Western, "Été", "Percusión");

        Assert.Equal(["Été", "Percusión"], Texts(score));
    }

    [Fact]
    public void GreekLetters_AreReadWithTheGreekCodePage_AlsoBesideAnEnglishName()
    {
        var score = Read(CodePage(Greek), Greek, "Ελληνικά", "Κιθάρα", "Μπάσο", "Bass");

        Assert.Equal(["Ελληνικά", "Κιθάρα", "Μπάσο", "Bass"], Texts(score));
    }

    [Theory]
    [InlineData(Greek)]
    [InlineData(Cyrillic)]
    public void WesternTexts_OnAPcWithAnotherAlphabet_AreReadAsWestern(int pcCodePage)
    {
        var score = Read(CodePage(Western), pcCodePage, "Rítmica", "Percusión");

        Assert.Equal(["Rítmica", "Percusión"], Texts(score));
    }

    [Fact]
    public void OneGreekTitle_BesideThreeSpanishNames_FollowsTheLargerNumber()
    {
        // The title's bytes are those of a Greek word; the three track names are Spanish.
        string greekBytesAsWestern = CodePage(Western).GetString(CodePage(Greek).GetBytes("Κιθάρα"));

        var score = Read(CodePage(Western), Greek, greekBytesAsWestern, "Rítmica", "Percusión", "Acústica");

        Assert.Equal([greekBytesAsWestern, "Rítmica", "Percusión", "Acústica"], Texts(score));
    }

    [Fact]
    public void OnAPcThatUsesUtf8_AnAccentedName_IsReadAsWestern()
    {
        var score = Read(CodePage(Western), Utf8, "Café", "Guitar");

        Assert.Equal(["Café", "Guitar"], Texts(score));
    }

    [Fact]
    public void ModernText_InAnOldFile_StaysAsItIs()
    {
        var score = Read(Encoding.UTF8, Greek, "Café", "Guitar");

        Assert.Equal(["Café", "Guitar"], Texts(score));
    }
}

/// <summary>A small Guitar Pro 5.00 file written by the test: its title, and one bar with a rest for each named track.</summary>
internal static class OldGuitarPro5File
{
    private const int VersionBytes = 30;
    private const int NameBytes = 40;
    private const int PageSetupBytes = 28;
    private const int PageTextCount = 10;
    private const int ChannelCount = 64;
    private const int DirectionCount = 19;
    private const int TrackSoundBytes = 16;
    private static readonly int[] Tuning = [64, 59, 55, 50, 45, 40, 0];

    public static byte[] Make(Encoding encoding, string title, params string[] trackNames) => Build(encoding, title, trackNames, WriteRestBar);

    /// <summary>One track with these words from bar 1 on, and one bar of quarter notes: the fret and whether it is tied to the note before.</summary>
    public static byte[] WithLyrics(string words, params (byte Fret, bool IsTied)[] notes) =>
        Build(Encoding.ASCII, "Words", ["Guitar"], writer => WriteQuarterNotes(writer, notes), words);

    /// <summary>One track whose bar has one whole note with these bits in its first byte (0x02 is a heavy accent in version 5).</summary>
    public static byte[] WithNote(byte noteBits) => Build(Encoding.ASCII, "Note", ["Guitar"], writer => WriteNoteBar(writer, noteBits));

    /// <summary>One track whose bar has a quarter rest with a tempo change for each tempo given.</summary>
    public static byte[] WithTempoChanges(params int[] tempos) => Build(Encoding.ASCII, "Tempo", ["Guitar"], writer => WriteTempoBar(writer, tempos));

    /// <summary>A drum track whose bars hold quarter beats: for each hit of a beat the drum number and whether it is tied to the hit before.</summary>
    public static byte[] WithDrumBars(params (byte Drum, bool IsTied)[][][] bars)
    {
        int next = 0;
        return Build(Encoding.ASCII, "Drums", ["Drums"], writer => WriteDrumBar(writer, bars[next++]), barCount: bars.Length, isDrums: true);
    }

    private static void WriteDrumBar(BinaryWriter writer, (byte Drum, bool IsTied)[][] beats)
    {
        writer.Write((byte)0);
        writer.Write(beats.Length);
        foreach (var beat in beats)
        {
            writer.Write((byte)0); // no beat extras
            writer.Write((sbyte)0); // a quarter
            writer.Write((byte)(beat.Length == 1 ? 0x02 : 0x06)); // the bit of string 6, or of strings 5 and 6
            foreach (var (drum, isTied) in beat)
            {
                writer.Write((byte)0x20); // the note has a type and a fret
                writer.Write((byte)(isTied ? 2 : 1));
                writer.Write(drum);
                writer.Write((byte)0); // no more note marks
            }

            writer.Write((short)0);
        }

        writer.Write(0); // the second voice is empty
    }

    private static void WriteQuarterNotes(BinaryWriter writer, (byte Fret, bool IsTied)[] notes)
    {
        writer.Write((byte)0);
        writer.Write(notes.Length);
        foreach (var (fret, isTied) in notes)
        {
            writer.Write((byte)0); // no beat extras
            writer.Write((sbyte)0); // a quarter
            writer.Write((byte)0x02); // the bit of string 6
            writer.Write((byte)0x20); // the note has a type and a fret
            writer.Write((byte)(isTied ? 2 : 1));
            writer.Write(fret);
            writer.Write((byte)0); // no more note marks
            writer.Write((short)0);
        }

        writer.Write(0); // the second voice is empty
    }

    private static byte[] Build(Encoding encoding, string title, string[] trackNames, Action<BinaryWriter> writeBar, string words = "", int barCount = 1,
        bool isDrums = false)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        WriteName(writer, Encoding.ASCII, "FICHIER GUITAR PRO v5.00", VersionBytes);
        WriteText(writer, encoding, title);
        for (int text = 0; text < 8; text++)
        {
            WriteText(writer, encoding, "");
        }

        writer.Write(0); // no notice lines
        WriteLyrics(writer, words);
        WritePageSetup(writer, encoding);
        WriteText(writer, encoding, ""); // tempo words
        writer.Write(120); // tempo
        writer.Write(0); // key signature
        writer.Write((byte)0); // octave
        WriteChannels(writer);
        for (int direction = 0; direction < DirectionCount; direction++)
        {
            writer.Write((short)-1);
        }

        writer.Write(0); // unused
        writer.Write(barCount);
        writer.Write(trackNames.Length);
        writer.Write(new byte[] { 0x03, 4, 4, 0, 0, 0, 0, 0, 0 }); // 4/4, no endings, no triplet feel
        writer.Write(new byte[4 * (barCount - 1)]); // each later bar: a blank, no changes, no endings, no triplet feel
        writer.Write((byte)0); // a blank before the first track
        for (int track = 0; track < trackNames.Length; track++)
        {
            WriteTrack(writer, encoding, trackNames[track], channel: isDrums ? 10 : track + 1, isDrums);
        }

        for (int bar = 0; bar < barCount * trackNames.Length; bar++)
        {
            writeBar(writer);
        }

        writer.Flush();
        return stream.ToArray();
    }

    private static void WriteLyrics(BinaryWriter writer, string words)
    {
        writer.Write(1); // the track with lyrics
        for (int line = 0; line < 5; line++)
        {
            writer.Write(1); // first bar
            byte[] letters = Encoding.ASCII.GetBytes(line == 0 ? words : "");
            writer.Write(letters.Length);
            writer.Write(letters);
        }
    }

    private static void WritePageSetup(BinaryWriter writer, Encoding encoding)
    {
        writer.Write(new byte[PageSetupBytes]);
        writer.Write((short)0);
        for (int text = 0; text < PageTextCount; text++)
        {
            WriteText(writer, encoding, "");
        }
    }

    private static void WriteChannels(BinaryWriter writer)
    {
        for (int channel = 0; channel < ChannelCount; channel++)
        {
            writer.Write(25); // instrument
            writer.Write(new byte[] { 104, 64, 0, 0, 0, 0, 0, 0 });
        }
    }

    private static void WriteTrack(BinaryWriter writer, Encoding encoding, string name, int channel, bool isDrums)
    {
        writer.Write((byte)(isDrums ? 0x01 : 0)); // flags
        WriteName(writer, encoding, name, NameBytes);
        writer.Write(6); // strings
        foreach (int pitch in Tuning)
        {
            writer.Write(pitch);
        }

        writer.Write(1); // port
        writer.Write(channel);
        writer.Write(channel);
        writer.Write(24); // frets
        writer.Write(0); // capo
        writer.Write(0); // colour
        writer.Write((byte)0x03); // tab and notes
        writer.Write(new byte[4]);
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);
        writer.Write(new byte[12]);
        writer.Write(new byte[TrackSoundBytes]);
    }

    private static void WriteRestBar(BinaryWriter writer)
    {
        writer.Write((byte)0);
        writer.Write(1); // one beat in the first voice
        writer.Write((byte)0x40); // it has a status
        writer.Write((byte)0x02); // a rest
        writer.Write((sbyte)-2); // a whole
        writer.Write((byte)0); // no strings
        writer.Write((short)0);
        writer.Write(0); // the second voice is empty
    }

    private static void WriteNoteBar(BinaryWriter writer, byte noteBits)
    {
        writer.Write((byte)0);
        writer.Write(1); // one beat in the first voice
        writer.Write((byte)0); // no beat extras
        writer.Write((sbyte)-2); // a whole
        writer.Write((byte)0x02); // the bit of string 6
        writer.Write((byte)(0x20 | noteBits)); // the note has a type and a fret
        writer.Write((byte)1); // a normal note
        writer.Write((byte)5); // the fret
        writer.Write((byte)0); // no more note marks
        writer.Write((short)0);
        writer.Write(0); // the second voice is empty
    }

    private static void WriteTempoBar(BinaryWriter writer, int[] tempos)
    {
        const byte statusAndMixTable = 0x50;
        writer.Write((byte)0);
        writer.Write(tempos.Length);
        foreach (int tempo in tempos)
        {
            writer.Write(statusAndMixTable);
            writer.Write((byte)0x02); // a rest
            writer.Write((sbyte)0); // a quarter
            writer.Write((sbyte)-1); // no new instrument
            writer.Write(new byte[TrackSoundBytes]);
            writer.Write(new byte[] { 255, 255, 255, 255, 255, 255 }); // volume, balance, chorus, reverb, phaser and tremolo stay
            WriteText(writer, Encoding.ASCII, ""); // tempo words
            writer.Write(tempo);
            writer.Write((sbyte)0); // the change takes no bars
            writer.Write((byte)0); // for this track only
            writer.Write((sbyte)-1); // no wah pedal
            writer.Write((byte)0); // no strings
            writer.Write((short)0);
        }

        writer.Write(0); // the second voice is empty
    }

    /// <summary>A length byte, then the letters filled up to a fixed number of bytes.</summary>
    private static void WriteName(BinaryWriter writer, Encoding encoding, string text, int space)
    {
        byte[] letters = encoding.GetBytes(text);
        writer.Write((byte)letters.Length);
        writer.Write(letters);
        writer.Write(new byte[space - letters.Length]);
    }

    private static void WriteText(BinaryWriter writer, Encoding encoding, string text)
    {
        byte[] letters = encoding.GetBytes(text);
        writer.Write(letters.Length + 1);
        writer.Write((byte)letters.Length);
        writer.Write(letters);
    }
}
