using System.Globalization;
using System.Text;
using System.IO.Compression;
using System.Xml;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Export;

/// <summary>The MusicXML file's bytes, and the sentences that name what the file does not hold (empty when nothing was left out).</summary>
public sealed record MusicXmlResult(byte[] Bytes, IReadOnlyList<string> Notices);

/// <summary>
/// A song as MusicXML 4.0 (File menu, Export as MusicXML…; alphaTab 1.8.4 has a MusicXML reader but no writer, so this is our own). One part for each track, all in the
/// partwise form. Written: bars with their time signature, key, clef, repeat signs and endings; the tempo; each track's name and tuning (a track with strings is a tab staff with
/// its tuning and capo, each note with its string and fret); notes with pitch, length, dots, tuplets, chords, ties and voices; rests; empty space (as a forward); drums as unpitched
/// notes with the General MIDI key as the instrument id; the song map (sections as rehearsal marks, chords as harmony, scales as words); and the marks hammer-on, pull-off, slide (between two notes), bend and harmonic. What else a note or beat carries (vibrato, palm mute,
/// a grace note …) and what a bar, a beat or the song carries (lyrics, chord boxes, texts, dynamics, jumps, the song information other than the title …) is left
/// out and named in <see cref="MusicXmlResult.Notices"/>. Manual line and page breaks are not written either. A note below C0 or above B9 cannot be written (<see cref="InvalidDataException"/>).
/// </summary>
public static class MusicXmlWriter
{
    public const string Extension = ".musicxml";
    public const string CompressedExtension = ".mxl";
    public const string Version = "4.0";

    /// <summary>The name of the song's file inside a compressed (.mxl) file.</summary>
    public const string InnerFileName = "score" + Extension;

    private const string RootName = "score-partwise";
    private const string PublicId = "-//Recordare//DTD MusicXML 4.0 Partwise//EN";
    private const string SystemId = "http://www.musicxml.org/dtds/partwise.dtd";
    /// <summary>The program's name in the file; followed by the version, it says that the file holds written keys (<see cref="Loading.MusicXmlConcertKeys"/>).</summary>
    internal const string SoftwareName = "ScoreShaper";
    private const string MediaType = "application/vnd.recordare.musicxml+xml";
    private const string ContainerPath = "META-INF/container.xml";
    private const int LowestChannelNumber = 1;
    private const int HighestChannelNumber = 16;
    private const int HighestProgramNumber = 128;
    // A level of the mixer (0 to 16) as MusicXML counts it.
    private const double VolumePerLevel = 6.25;
    private const double PanPerLevel = 11.25;
    private const double FarthestPan = 90;

    private static readonly XmlWriterSettings WriterSettings = new()
    {
        Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
        Indent = true,
        IndentChars = "  ",
    };

    /// <summary>The song as MusicXML. Throws <see cref="ArgumentException"/> for a song without tracks and <see cref="InvalidDataException"/> for a note MusicXML cannot hold.</summary>
    public static MusicXmlResult Write(Score score)
    {
        if (score.Tracks.Count == 0)
        {
            throw new ArgumentException("The song has no tracks.", nameof(score));
        }

        var dropped = new MusicXmlDropped();
        MusicXmlSongLosses.Count(score, dropped);
        using var stream = new MemoryStream();
        using (var writer = XmlWriter.Create(stream, WriterSettings))
        {
            writer.WriteStartDocument(standalone: false);
            writer.WriteDocType(RootName, PublicId, SystemId, null);
            writer.WriteStartElement(RootName);
            writer.WriteAttributeString("version", Version);
            WriteHeader(writer, score);
            WritePartList(writer, score);
            // A tempo that only repeats the one in force is written, but not to be printed; the song gets its marks back.
            var repeatedMarks = TempoMarkRoom.HideForSheet(score, hidesCrowded: false);
            try
            {
                for (int index = 0; index < score.Tracks.Count; index++)
                {
                    new MusicXmlPart(writer, score, score.Tracks[index], index + 1, dropped).Write();
                }
            }
            finally
            {
                TempoMarkRoom.Restore(repeatedMarks);
            }

            writer.WriteEndElement();
            writer.WriteEndDocument();
        }

        return new MusicXmlResult(stream.ToArray(), dropped.Notices());
    }

    /// <summary>The compressed (.mxl) file: a zip with the container description and the song's file.</summary>
    public static byte[] ToCompressedBytes(byte[] musicXml)
    {
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            AddEntry(archive, ContainerPath, ContainerBytes());
            AddEntry(archive, InnerFileName, musicXml);
        }

        return output.ToArray();
    }

    private static void AddEntry(ZipArchive archive, string name, byte[] bytes)
    {
        var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
        using var stream = entry.Open();
        stream.Write(bytes);
    }

    private static byte[] ContainerBytes()
    {
        using var stream = new MemoryStream();
        using (var writer = XmlWriter.Create(stream, WriterSettings))
        {
            writer.WriteStartDocument(standalone: false);
            writer.WriteStartElement("container");
            writer.WriteStartElement("rootfiles");
            writer.WriteStartElement("rootfile");
            writer.WriteAttributeString("full-path", InnerFileName);
            writer.WriteAttributeString("media-type", MediaType);
            writer.WriteEndElement();
            writer.WriteEndElement();
            writer.WriteEndElement();
            writer.WriteEndDocument();
        }

        return stream.ToArray();
    }

    private static void WriteHeader(XmlWriter writer, Score score)
    {
        if (!string.IsNullOrWhiteSpace(score.Title))
        {
            writer.WriteStartElement("work");
            writer.WriteElementString("work-title", Text(score.Title.Trim()));
            writer.WriteEndElement();
        }

        writer.WriteStartElement("identification");
        writer.WriteStartElement("encoding");
        writer.WriteElementString("software", $"{SoftwareName} {typeof(MusicXmlWriter).Assembly.GetName().Version!.ToString(3)}");
        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    private static void WritePartList(XmlWriter writer, Score score)
    {
        writer.WriteStartElement("part-list");
        for (int index = 0; index < score.Tracks.Count; index++)
        {
            WriteScorePart(writer, score.Tracks[index], index + 1);
        }

        writer.WriteEndElement();
    }

    private static void WriteScorePart(XmlWriter writer, Track track, int partNumber)
    {
        writer.WriteStartElement("score-part");
        writer.WriteAttributeString("id", MusicXmlPart.PartId(partNumber));
        writer.WriteElementString("part-name", Text(track.Name ?? ""));
        if (!string.IsNullOrWhiteSpace(track.ShortName))
        {
            writer.WriteElementString("part-abbreviation", Text(track.ShortName));
        }

        var drumSounds = DrumSoundsOf(track);
        if (drumSounds.Count == 0)
        {
            WriteScoreInstrument(writer, MusicXmlPart.InstrumentId(partNumber, 1), Text(track.Name ?? ""));
        }

        foreach (int sound in drumSounds)
        {
            WriteScoreInstrument(writer, MusicXmlPart.InstrumentId(partNumber, sound), DrumKit.NameOf(sound));
        }

        // The format wants every name of a part before the first MIDI sound.
        if (drumSounds.Count == 0)
        {
            WriteMidiInstrument(writer, track, MusicXmlPart.InstrumentId(partNumber, 1), null);
        }

        foreach (int sound in drumSounds)
        {
            WriteMidiInstrument(writer, track, MusicXmlPart.InstrumentId(partNumber, sound), sound);
        }

        writer.WriteEndElement();
    }

    private static void WriteScoreInstrument(XmlWriter writer, string id, string name)
    {
        writer.WriteStartElement("score-instrument");
        writer.WriteAttributeString("id", id);
        writer.WriteElementString("instrument-name", name);
        writer.WriteEndElement();
    }

    /// <summary>The MIDI sound of an instrument of a part; a drum sound names its General MIDI key (MusicXML counts keys from 1).</summary>
    private static void WriteMidiInstrument(XmlWriter writer, Track track, string id, int? drumSound)
    {
        writer.WriteStartElement("midi-instrument");
        writer.WriteAttributeString("id", id);
        int channel = Math.Clamp((int)track.PlaybackInfo.PrimaryChannel + 1, LowestChannelNumber, HighestChannelNumber);
        writer.WriteElementString("midi-channel", channel.ToString(CultureInfo.InvariantCulture));
        if (drumSound is { } sound)
        {
            writer.WriteElementString("midi-unpitched", (sound + 1).ToString(CultureInfo.InvariantCulture));
        }
        else
        {
            int program = Math.Clamp(SetInstrumentCommand.StartingSound(track) + 1, 1, HighestProgramNumber);
            writer.WriteElementString("midi-program", program.ToString(CultureInfo.InvariantCulture));
        }

        // The volume is a percentage and the pan an angle from left (-90) to right (90); both steps of a level are exact.
        double volume = (int)track.PlaybackInfo.Volume * VolumePerLevel;
        double pan = (int)track.PlaybackInfo.Balance * PanPerLevel - FarthestPan;
        writer.WriteElementString("volume", volume.ToString(CultureInfo.InvariantCulture));
        writer.WriteElementString("pan", pan.ToString(CultureInfo.InvariantCulture));
        writer.WriteEndElement();
    }

    /// <summary>The General MIDI keys of the drum notes in the track, lowest first; empty for a track that has no drum notes.</summary>
    internal static List<int> DrumSoundsOf(Track track) =>
    [
        .. track.Staves.SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats)
            .SelectMany(beat => beat.Notes).Where(note => note.IsPercussion).Select(MusicReader.SoundingPitch).Distinct().Order(),
    ];

    /// <summary>The text with every letter XML cannot hold taken out.</summary>
    internal static string Text(string text) => XmlLetters.Clean(text);
}

/// <summary>What the file leaves out, counted by name, for the one sentence that tells the musician.</summary>
internal sealed class MusicXmlDropped
{
    public const string Jump = "jump";

    private readonly Dictionary<string, int> counts = [];
    private readonly SortedSet<int> longBars = [];

    /// <summary>A bar (counted from 1) whose notes, or rests before a note, go past its end; the file keeps them all.</summary>
    public void AddLongBar(int barNumber) => longBars.Add(barNumber);

    public void Add(string what) => Add(what, 1);

    public void Add(string what, int count)
    {
        if (count > 0)
        {
            counts[what] = counts.GetValueOrDefault(what) + count;
        }
    }

    public IReadOnlyList<string> Notices()
    {
        var notices = new List<string>();
        if (counts.Count > 0)
        {
            notices.Add(LeftOutNotice());
        }

        if (longBars.Count > 0)
        {
            notices.Add(LongBarsNotice());
        }

        return notices;
    }

    private string LongBarsNotice()
    {
        var numbers = longBars.Select(number => number.ToString(CultureInfo.InvariantCulture)).ToList();
        if (numbers.Count == 1)
        {
            return $"Bar {numbers[0]} holds more music than its time signature, so other programs may show it longer.";
        }

        string list = $"{string.Join(", ", numbers.SkipLast(1))} and {numbers[^1]}";
        return $"Bars {list} hold more music than their time signature, so other programs may show them longer.";
    }

    private string LeftOutNotice()
    {
        // Jumps come first: without them the song plays in another order.
        string list = string.Join(", ", counts.OrderByDescending(pair => pair.Key == Jump).Select(pair => $"{pair.Key} ({pair.Value})"));
        string playsStraight = counts.ContainsKey(Jump) ? " Without the jumps the song plays straight through." : "";
        return $"The MusicXML file does not hold: {list}.{playsStraight} It keeps hammer-ons, pull-offs, slides between two notes, bends and harmonics.";
    }
}
