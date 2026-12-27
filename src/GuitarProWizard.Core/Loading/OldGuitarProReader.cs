using System.Globalization;
using System.Text;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// Reads the bytes of a .gp3, .gp4 or .gp5 file a second time, beside the song alphaTab made of them, for the values alphaTab does not hand over.
/// The layout is the one alphaTab reads. When the numbers of tracks, bars, beats or notes are not those of its song, nothing is handed over.
/// </summary>
internal sealed class OldGuitarProReader
{
    private const int VersionRoom = 30;
    private const int TrackNameRoom = 40;
    private const int MostNoticeLines = 1000;
    private const int MostBars = 1000;
    private const int MostTracks = 100;
    private const int MostBeats = 100;
    private const int TuningPlaces = 7;
    private const int ChannelTableBytes = 64 * 12;
    private const int DirectionBytes = (19 * 2) + 4;
    private const int PageSetupBytes = 28 + 2;
    private const int PageTexts = 10;
    private const int TrackSoundBytes = 45;

    private readonly Score score;
    private readonly OldGuitarProCursor cursor;
    private readonly OldGuitarProBeatReader beatReader;
    private readonly int version;
    private readonly List<OldFileTrack> tracks = [];
    private readonly List<int> stringCounts = [];
    private readonly List<OldFileBeat> beats = [];
    private readonly List<int> highestEndings = [];
    private readonly List<byte[]> beamGroups = [];

    private OldGuitarProReader(Score score, byte[] fileBytes, int version)
    {
        this.score = score;
        this.version = version;
        cursor = new OldGuitarProCursor(fileBytes);
        beatReader = new OldGuitarProBeatReader(cursor, version);
    }

    /// <summary>
    /// The values of the file for <paramref name="score"/>, which alphaTab just read from these bytes and no repair has changed yet. Null for
    /// every other kind of file, and for a file that cannot be followed.
    /// </summary>
    public static OldFileSong? Read(Score score, byte[] fileBytes)
    {
        int version = VersionOf(fileBytes);
        if (version == 0)
        {
            return null;
        }

        try
        {
            return new OldGuitarProReader(score, fileBytes, version).ReadSong();
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>100 times the first number of "FICHIER GUITAR PRO v5.10" plus the second, else 0.</summary>
    private static int VersionOf(byte[] fileBytes)
    {
        // The 19 letters of the name and a 'v' or 'L'.
        const int numberPlace = 20;
        if (FileSignatures.OldGuitarProVersion(fileBytes) is < 3 or > 5)
        {
            return 0;
        }

        string text = Encoding.ASCII.GetString(fileBytes, 1, Math.Min(VersionRoom, fileBytes.Length - 1));
        string[] numbers = text[..Math.Min(fileBytes[0], text.Length)].Split('.');
        if (numbers.Length != 2 || numbers[0].Length <= numberPlace
            || !int.TryParse(numbers[0][numberPlace..], NumberStyles.None, CultureInfo.InvariantCulture, out int major)
            || !int.TryParse(numbers[1], NumberStyles.None, CultureInfo.InvariantCulture, out int minor))
        {
            return 0;
        }

        return (100 * major) + minor;
    }

    private OldFileSong ReadSong()
    {
        SkipInformation();
        int startTempo = cursor.Int32();
        bool isStartTempoHidden = version >= 510 && cursor.Byte() != 0;
        int keyNumber = cursor.Int32();
        // The octave of the key, the sounds of the channels and the places of the jumps.
        cursor.Skip(version >= 400 ? 1 : 0);
        cursor.Skip(ChannelTableBytes + (version >= 500 ? DirectionBytes : 0));
        int barCount = cursor.Count(MostBars);
        int trackCount = cursor.Count(MostTracks);
        OldGuitarProCursor.Require(barCount == score.MasterBars.Count && trackCount == score.Tracks.Count);
        int firstKeyBar = barCount;
        for (int bar = 0; bar < barCount; bar++)
        {
            if (SkipMasterBar())
            {
                firstKeyBar = Math.Min(firstKeyBar, bar);
            }
        }

        for (int track = 0; track < trackCount; track++)
        {
            ReadTrack(score.Tracks[track]);
            OldGuitarProCursor.Require(score.Tracks[track].Staves[0].Bars.Count == barCount);
        }

        for (int bar = 0; bar < barCount; bar++)
        {
            ReadBarsOfAllTracks(bar);
        }

        return new OldFileSong(version, keyNumber, startTempo, isStartTempoHidden, tracks, beats)
        {
            FirstKeyBar = firstKeyBar,
            HighestEndings = highestEndings,
            BeamGroups = beamGroups,
        };
    }

    /// <summary>The version, the texts of the song, its lyrics and the page setup: everything in front of the start tempo.</summary>
    private void SkipInformation()
    {
        cursor.SkipName(VersionRoom);
        // Version 5 has the writer of the music as its own text.
        int textCount = version >= 500 ? 9 : 8;
        for (int text = 0; text < textCount; text++)
        {
            cursor.SkipText();
        }

        int noticeLines = cursor.Count(MostNoticeLines);
        for (int line = 0; line < noticeLines; line++)
        {
            cursor.SkipText();
        }

        // The triplet feel of versions 3 and 4.
        cursor.Skip(version < 500 ? 1 : 0);
        if (version >= 400)
        {
            SkipLyrics();
        }

        cursor.Skip(version >= 510 ? 19 : 0);
        if (version >= 500)
        {
            SkipPageSetup();
        }
    }

    private void SkipLyrics()
    {
        cursor.Skip(4); // the track
        for (int line = 0; line < 5; line++)
        {
            cursor.Skip(4); // the first bar
            cursor.SkipSizedText();
        }
    }

    private void SkipPageSetup()
    {
        cursor.Skip(PageSetupBytes);
        // The texts of the page, then the words of the start tempo.
        for (int text = 0; text <= PageTexts; text++)
        {
            cursor.SkipSizedText();
        }
    }

    /// <returns>True when the bar names a key.</returns>
    private bool SkipMasterBar()
    {
        int flags = cursor.Byte();
        cursor.Skip((flags & 0x01) != 0 ? 1 : 0); // beats of the bar
        cursor.Skip((flags & 0x02) != 0 ? 1 : 0); // their length
        cursor.Skip((flags & 0x08) != 0 ? 1 : 0); // repeats
        highestEndings.Add((flags & 0x10) != 0 && version < 500 ? cursor.Byte() : 0);
        if ((flags & 0x20) != 0)
        {
            cursor.SkipSizedText(); // section name
            cursor.Skip(4); // its colour
        }

        bool namesKey = (flags & 0x40) != 0;
        cursor.Skip(namesKey ? 2 : 0); // key
        beamGroups.Add(version >= 500 ? ReadBeamsAndRest(flags) : []);
        return namesKey;
    }

    /// <summary>Version 5: the beams of a new time signature, then the ending, the triplet feel and a blank.</summary>
    private byte[] ReadBeamsAndRest(int flags)
    {
        byte[] groups = (flags & 0x03) != 0 ? [cursor.Byte(), cursor.Byte(), cursor.Byte(), cursor.Byte()] : [];
        cursor.Skip(3);
        return groups;
    }

    private void ReadTrack(Track track)
    {
        int flags = cursor.Byte();
        cursor.SkipName(TrackNameRoom);
        stringCounts.Add(Math.Clamp(cursor.Int32(), 0, TuningPlaces));
        // The tunings, port, two channels, frets, capo and colour.
        cursor.Skip((TuningPlaces * 4) + (6 * 4));
        if (version >= 500)
        {
            cursor.Skip(TrackSoundBytes);
        }

        if (version >= 510)
        {
            cursor.Skip(4);
            cursor.SkipSizedText();
            cursor.SkipSizedText();
        }

        tracks.Add(new OldFileTrack(track, IsMute: (flags & 0x20) != 0, IsSolo: (flags & 0x10) != 0));
    }

    private void ReadBarsOfAllTracks(int barIndex)
    {
        for (int track = 0; track < tracks.Count; track++)
        {
            ReadBar(score.Tracks[track].Staves[0].Bars[barIndex], stringCounts[track]);
        }
    }

    private void ReadBar(Bar bar, int stringCount)
    {
        cursor.Skip(version >= 500 ? 1 : 0);
        int voiceCount = version >= 500 ? 2 : 1;
        // alphaTab makes no voice for a voice of the file that has no beats.
        int used = 0;
        for (int voice = 0; voice < voiceCount; voice++)
        {
            int beatCount = cursor.Count(MostBeats);
            if (beatCount == 0)
            {
                continue;
            }

            OldGuitarProCursor.Require(used < bar.Voices.Count);
            ReadVoice(bar.Voices[used], beatCount, stringCount);
            used++;
        }

        OldGuitarProCursor.Require(used == bar.Voices.Count);
    }

    private void ReadVoice(Voice voice, int beatCount, int stringCount)
    {
        // alphaTab puts each grace note on a beat of its own, in front of the beat that holds it in the file.
        var graceBeats = new Queue<Beat>();
        int read = 0;
        foreach (var beat in voice.Beats)
        {
            if (beat.GraceType != GraceType.None)
            {
                graceBeats.Enqueue(beat);
                continue;
            }

            OldGuitarProCursor.Require(read < beatCount);
            beats.Add(beatReader.Read(beat, graceBeats, stringCount));
            read++;
        }

        OldGuitarProCursor.Require(read == beatCount && graceBeats.Count == 0);
    }
}
