using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// What an old Guitar Pro 7/8 file holds that a save over it cannot keep: alphaTab passes over it while reading, so the song in
/// memory never had it and the check after a save cannot miss it. Only what is really in the file is named. A file that is
/// damaged or locked gives what was found up to there, so this look never blocks a save.
/// </summary>
public static class GuitarProFileLosses
{
    private const string ScoreEntryName = "Content/score.gpif";
    private const string StylesheetEntryName = "Content/BinaryStylesheet";
    private const string AssetFolder = "Content/Assets/";
    private const string StoredInTheFile = "Local";
    private const int VolumeParameter = 12; // its place in the channel strip's list of numbers
    private const double StandardVolume = 0.8; // what a save writes for the audio track
    private const double VolumeTolerance = 0.001;
    private const string MasterVolumeAutomation = "DSPParam_00";
    private const string PanAutomation = "DSPParam_11";
    private const string VolumeAutomation = "DSPParam_12";
    private const int TargetSlideFlags = 1 | 2; // shift and legato slides go to a next note
    private const int MostBarsNamed = 5;

    /// <summary>The kinds of loss, in the order the sentence names them.</summary>
    private enum Loss
    {
        Sounds,
        Effects,
        VolumeChanges,
        PanChanges,
        AudioTrack,
        AudioTrackNotStored,
        AudioTrackSound,
        PageSettings,
        PartialCapo,
        PartlyTappedChords,
    }

    /// <summary>The style settings alphaTab reads (and writes back); any other one is lost.</summary>
    private static readonly HashSet<string> KeptSettings =
    [
        "StandardNotation/hideDynamics", "System/bracketExtendMode", "Global/useSystemSignSeparator", "Global/DisplayTuning",
        "Global/DrawChords", "System/drawChordInScore", "System/showTrackNameSingle", "System/showTrackNameMulti",
        "System/trackNameModeSingle", "System/trackNameModeMulti", "System/shortTrackNameOnFirstSystem",
        "System/shortTrackNameOnOtherSystems", "System/horizontalTrackNameOnFirstSystem", "System/horizontalTrackNameOnOtherSystems",
        "System/ExtendedBarLines", "System/barIndexDrawType",
        "Header/Title", "Header/TitleAlignment", "Header/drawTitle", "Header/Subtitle", "Header/SubtitleAlignment", "Header/drawSubtitle",
        "Header/Artist", "Header/ArtistAlignment", "Header/drawArtist", "Header/Album", "Header/AlbumAlignment", "Header/drawAlbum",
        "Header/Words", "Header/WordsAlignment", "Header/drawWords", "Header/Music", "Header/MusicAlignment", "Header/drawMusic",
        "Header/WordsAndMusic", "Header/WordsAndMusicAlignment", "Header/drawWordsAndMusic", "Header/Tabber", "Header/TabberAlignment",
        "Header/drawTabber", "Footer/Copyright", "Footer/CopyrightAlignment", "Footer/drawCopyright", "Footer/Copyright2",
        "Footer/Copyright2Alignment", "Footer/drawCopyright2",
    ];

    /// <summary>One sentence naming what a save over this file cannot keep, or "" when there is nothing to name.</summary>
    public static string Sentence(string path)
    {
        var losses = new SortedSet<Loss>();
        var laterNotes = new LaterNoteMarks();
        ReadAsFarAsPossible(() =>
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var content = new MemoryStream();
            file.CopyTo(content);
            using var zip = SongZip.OpenRead(content.ToArray());
            ReadAsFarAsPossible(() => ReadStylesheet(zip, losses));
            ReadScore(zip, losses, laterNotes);
        });
        return SentenceOf(losses, laterNotes.BarNumbersOfLostMarks());
    }

    /// <summary>
    /// One sentence for each track with a partial capo: alphaTab has no place for it, so the song sounds without it from the moment it is opened.
    /// </summary>
    public static List<string> PartialCapoWarnings(byte[] bytes)
    {
        var warnings = new List<string>();
        if (!FileSignatures.IsZip(bytes))
        {
            return warnings;
        }

        ReadAsFarAsPossible(() =>
        {
            using var zip = SongZip.OpenRead(bytes);
            var names = TracksWithPartialCapo(zip);
            warnings.AddRange(names.Select(name => $"{name}: the partial capo is not supported, so some strings sound lower than in Guitar Pro."));
        });
        return warnings;
    }

    /// <summary>The tracks stand in front of the bars, so the look ends before the large part of the text.</summary>
    private static List<string> TracksWithPartialCapo(ZipArchive zip)
    {
        var names = new List<string>();
        var entry = zip.GetEntry(ScoreEntryName);
        if (entry is null)
        {
            return names;
        }

        using var reader = XmlReader.Create(entry.Open(), new XmlReaderSettings { CloseInput = true });
        int number = 0;
        reader.MoveToContent();
        while (!reader.EOF && reader.LocalName != "MasterBars")
        {
            if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "Track")
            {
                reader.Read();
                continue;
            }

            // Reading the whole track moves the reader behind it.
            var track = (XElement)XNode.ReadFrom(reader);
            number++;
            if (track.Descendants("Staff").Any(HasPartialCapo))
            {
                string name = track.Element("Name")?.Value.Trim() ?? "";
                names.Add(name.Length > 0 ? name : string.Create(CultureInfo.InvariantCulture, $"Track {number}"));
            }
        }

        return names;
    }

    /// <summary>A full capo is read by alphaTab; a partial one on fret 0 or on no string does nothing.</summary>
    private static bool HasPartialCapo(XElement staff)
    {
        var properties = staff.Descendants("Property").ToList();
        string fret = ValueOfProperty(properties, "PartialCapoFret", "Fret");
        string strings = ValueOfProperty(properties, "PartialCapoStringFlags", "Bitset");
        return IsAboveZero(fret) && HasAString(strings);
    }

    private static string ValueOfProperty(List<XElement> properties, string name, string element) =>
        properties.FirstOrDefault(property => (string?)property.Attribute("name") == name)?.Element(element)?.Value ?? "";

    private static bool IsAboveZero(string fret) => double.TryParse(fret, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && number > 0;

    private static bool HasAString(string flags) => flags.Contains('1', StringComparison.Ordinal);

    private static void ReadAsFarAsPossible(Action read)
    {
        try
        {
            read();
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or InvalidDataException or XmlException or NotSupportedException)
        {
            // What was found before the problem stays; the save question is asked with it.
        }
    }

    /// <summary>The style sheet is a count and then, for each setting, its name, the type of its value and the value (big-endian).</summary>
    private static void ReadStylesheet(ZipArchive zip, SortedSet<Loss> losses)
    {
        var entry = zip.GetEntry(StylesheetEntryName);
        if (entry is null)
        {
            return;
        }

        using var reader = new BinaryReader(entry.Open());
        int count = BinaryPrimitives.ReverseEndianness(reader.ReadInt32());
        for (int index = 0; index < count; index++)
        {
            string name = Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadByte()));
            if (!KeptSettings.Contains(name))
            {
                losses.Add(Loss.PageSettings);
                return;
            }

            SkipValue(reader);
        }
    }

    private static void SkipValue(BinaryReader reader)
    {
        byte type = reader.ReadByte();
        int length = type switch
        {
            0 => 1, // yes or no
            3 => BinaryPrimitives.ReverseEndianness(reader.ReadUInt16()), // text
            4 or 5 => 8, // point, size
            6 => 16, // rectangle
            _ => 4, // number, color
        };
        reader.ReadBytes(length);
    }

    /// <summary>Reads the score text node by node (real files unpack to 20 MB and more) and stops after the notes, the last part that matters.</summary>
    private static void ReadScore(ZipArchive zip, SortedSet<Loss> losses, LaterNoteMarks laterNotes)
    {
        var entry = zip.GetEntry(ScoreEntryName);
        if (entry is null)
        {
            return;
        }

        bool hasStoredAudio = zip.Entries.Any(asset => asset.FullName.StartsWith(AssetFolder, StringComparison.OrdinalIgnoreCase));
        var score = new ScoreText(losses, laterNotes, hasStoredAudio);
        using var reader = XmlReader.Create(entry.Open(), new XmlReaderSettings { CloseInput = true });
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                score.Start(reader);
            }
            else if (reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA)
            {
                score.Text(reader.Value);
            }
            else if (reader.NodeType == XmlNodeType.EndElement)
            {
                score.End(reader.LocalName);
                if (reader.Depth == 1 && reader.LocalName == "Notes")
                {
                    score.EndOfNotes();
                    return;
                }
            }
        }
    }

    private static string SentenceOf(SortedSet<Loss> losses, IReadOnlyList<int> laterNoteBars)
    {
        var names = losses.Select(NameOf).ToList();
        if (laterNoteBars.Count > 0)
        {
            names.Add($"slides, hammer-ons or pull-offs to a later note ({BarsText(laterNoteBars)})");
        }

        if (names.Count == 0)
        {
            return "";
        }

        string list = names.Count == 1 ? names[0] : $"{string.Join(", ", names.SkipLast(1))} and {names[^1]}";
        return $"{char.ToUpperInvariant(list[0])}{list[1..]} in this file cannot be kept.";
    }

    private static string NameOf(Loss loss) => loss switch
    {
        Loss.Sounds => "Guitar Pro's own sounds",
        Loss.Effects => "effects",
        Loss.VolumeChanges => "volume changes",
        Loss.PanChanges => "pan changes",
        Loss.AudioTrack => "the switched-off audio track",
        Loss.AudioTrackNotStored => "the song's audio track",
        Loss.AudioTrackSound => "the audio track's pitch change and volume",
        Loss.PageSettings => "page settings",
        Loss.PartialCapo => "the partial capo",
        _ => "tapping on only some notes of a chord (the whole chord becomes tapped)",
    };

    /// <summary>"bar 3" or "bars 3, 7"; a long list ends with "and more".</summary>
    private static string BarsText(IReadOnlyList<int> bars)
    {
        string numbers = string.Join(", ", bars.Take(MostBarsNamed).Select(bar => bar.ToString(CultureInfo.InvariantCulture)));
        string more = bars.Count > MostBarsNamed ? " and more" : "";
        return $"{(bars.Count == 1 ? "bar" : "bars")} {numbers}{more}";
    }

    /// <summary>What the elements of score.gpif say, taken one at a time.</summary>
    private sealed class ScoreText(SortedSet<Loss> losses, LaterNoteMarks laterNotes, bool hasStoredAudio)
    {
        private string element = "";
        private string property = "";
        private string barId = "";
        private string voiceId = "";
        private string beatId = "";
        private string noteId = "";
        private string automationType = "";
        private bool isAfterTheStart;
        private bool isInAutomation;
        private bool isInBackingTrack;
        private string audioSource = "";
        private bool hasOwnAudioSound;
        private bool hasPartialCapoFret;
        private readonly List<string[]> chords = [];
        private readonly HashSet<string> tappedNotes = [];

        /// <summary>alphaTab marks tapping on the whole beat, so a save taps every note of a chord that had only some of them tapped.</summary>
        public void EndOfNotes()
        {
            if (chords.Exists(chord => chord.Any(tappedNotes.Contains) && !chord.All(tappedNotes.Contains)))
            {
                losses.Add(Loss.PartlyTappedChords);
            }
        }

        public void Start(XmlReader reader)
        {
            element = reader.LocalName;
            string id = reader.GetAttribute("id") ?? "";
            switch (element)
            {
                case "EffectChain" when !reader.IsEmptyElement:
                    losses.Add(Loss.Effects);
                    break;
                case "Automation":
                    (isInAutomation, automationType, isAfterTheStart) = (true, "", false);
                    break;
                case "BackingTrack":
                    isInBackingTrack = !reader.IsEmptyElement;
                    break;
                case "MasterBar":
                    laterNotes.AddMasterBar();
                    break;
                case "Bar" when !isInAutomation:
                    barId = id;
                    break;
                case "Voice":
                    voiceId = id;
                    break;
                case "Beat":
                    beatId = id;
                    break;
                case "Note":
                    noteId = id;
                    break;
                case "Property":
                    property = reader.GetAttribute("name") ?? "";
                    if (property == "Tapped")
                    {
                        tappedNotes.Add(noteId);
                    }

                    break;
                case "Enable" when property == "HopoOrigin":
                    laterNotes.Mark(noteId);
                    break;
            }
        }

        public void End(string name)
        {
            element = "";
            if (name == "Property")
            {
                property = "";
            }
            else if (name == "BackingTrack")
            {
                EndBackingTrack();
            }
            else if (name == "Automation")
            {
                EndAutomation();
            }
        }

        public void Text(string value)
        {
            switch (element)
            {
                case "AudioEngineState" when value == "RSE":
                    losses.Add(Loss.Sounds);
                    break;
                case "Enabled" when isInBackingTrack && value == "false":
                    losses.Add(Loss.AudioTrack);
                    break;
                case "Source" when isInBackingTrack:
                    audioSource = value;
                    break;
                case "Semitones" or "Cents" when isInBackingTrack:
                    hasOwnAudioSound = hasOwnAudioSound || NumberOf(value) != 0;
                    break;
                case "Parameters" when isInBackingTrack:
                    hasOwnAudioSound = hasOwnAudioSound || HasOwnVolume(value);
                    break;
                case "Type" when isInAutomation:
                    automationType = value;
                    break;
                case "Bar" or "Position" when isInAutomation:
                    isAfterTheStart = isAfterTheStart || NumberOf(value) > 0;
                    break;
                case "Fret" when property == "PartialCapoFret":
                    hasPartialCapoFret = IsAboveZero(value);
                    break;
                case "Bitset" when property == "PartialCapoStringFlags" && hasPartialCapoFret && HasAString(value):
                    losses.Add(Loss.PartialCapo);
                    break;
                case "String" when property == "String":
                    laterNotes.SetString(noteId, (int)NumberOf(value));
                    break;
                case "Flags" when property == "Slide" && ((int)NumberOf(value) & TargetSlideFlags) != 0:
                    laterNotes.Mark(noteId);
                    break;
                case "Bars" or "Voices" or "Beats" or "Notes":
                    SetIds(value.Split(' ', StringSplitOptions.RemoveEmptyEntries));
                    break;
            }
        }

        /// <summary>A switched-off track is named already. A save keeps only a recording that is in the file, and only its sound.</summary>
        private void EndBackingTrack()
        {
            isInBackingTrack = false;
            if (audioSource.Length == 0 || losses.Contains(Loss.AudioTrack))
            {
                return;
            }

            if (audioSource != StoredInTheFile || !hasStoredAudio)
            {
                losses.Add(Loss.AudioTrackNotStored);
            }
            else if (hasOwnAudioSound)
            {
                losses.Add(Loss.AudioTrackSound);
            }
        }

        private static bool HasOwnVolume(string parameters)
        {
            string[] numbers = parameters.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return numbers.Length > VolumeParameter && Math.Abs(NumberOf(numbers[VolumeParameter]) - StandardVolume) > VolumeTolerance;
        }

        private void SetIds(string[] ids)
        {
            if (element == "Bars")
            {
                laterNotes.SetBars(ids);
            }
            else if (element == "Voices")
            {
                laterNotes.SetVoices(barId, ids);
            }
            else if (element == "Beats")
            {
                laterNotes.SetBeats(voiceId, ids);
            }
            else
            {
                laterNotes.SetNotes(beatId, ids);
                chords.Add(ids);
            }
        }

        private void EndAutomation()
        {
            isInAutomation = false;
            if (isAfterTheStart && automationType is VolumeAutomation or MasterVolumeAutomation)
            {
                losses.Add(Loss.VolumeChanges);
            }
            else if (isAfterTheStart && automationType == PanAutomation)
            {
                losses.Add(Loss.PanChanges);
            }
        }

        private static double NumberOf(string text) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) ? number : 0;
    }
}
