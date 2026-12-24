using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// What alphaTab's MusicXML reader gets wrong about single notes. It puts a note into its beat before it has read the string, so the beat's list of notes by string
/// stays empty: finishing the song again then drops ties and hammer-ons, and the Editor does not find the note on its string. It also gives a note of a staff without
/// strings the string 0, marks the last note of a hammer-on as the start of one, and joins ties by pitch alone. The file says what is meant.
/// </summary>
public static class MusicXmlNoteFixer
{
    private const int SemitonesPerOctave = 12;
    private const string StepNames = "C.D.EF.G.A.B";

    /// <summary>What the file says about one note. Pitches are MIDI numbers: as written in the file, and as they sound after the part's transposition.</summary>
    private sealed record FileNote(bool IsHeld, bool StartsTie, bool StartsHammerOrPull, int Written, int Sounding, int? Fret);

    public static void Fix(Score score, byte[] fileBytes)
    {
        if (!FileSignatures.IsMusicXml(fileBytes))
        {
            return;
        }

        // alphaTab numbers the notes as it reads them, so in this order they stand as in the file.
        var notes = Building.ScoreFacts.AllNotes(score).OrderBy(note => note.Id).ToList();
        foreach (var note in notes)
        {
            EnterOnItsString(note);
        }

        var fileNotes = ReadFileNotes(fileBytes);
        if (fileNotes.Count == notes.Count)
        {
            var facts = notes.Zip(fileNotes).ToDictionary(pair => pair.First, pair => pair.Second);
            MarkHammerOnsAndPullOffs(facts);
            LinkTies(notes, facts);
        }

        score.Finish(ScoreReader.CreateAlphaTabSettings());
    }

    private static void EnterOnItsString(Note note)
    {
        if (!note.Beat.Voice.Bar.Staff.IsStringed)
        {
            // Without strings the pitch is that of the file; a string number there (a circled number) would replace it.
            note.String = -1;
            note.Fret = -1;
            return;
        }

        if (note.IsStringed)
        {
            note.Beat.NoteStringLookup.Set(note.String, note);
        }
    }

    private static void MarkHammerOnsAndPullOffs(Dictionary<Note, FileNote> facts)
    {
        foreach (var (note, fact) in facts)
        {
            note.IsHammerPullOrigin = fact.StartsHammerOrPull && note.IsStringed;
        }
    }

    /// <summary>Takes off the reader's ties and links each note the file holds, in the order of the music, so a start is right before the note after it is looked at.</summary>
    private static void LinkTies(List<Note> notes, Dictionary<Note, FileNote> facts)
    {
        foreach (var note in notes)
        {
            note.IsTieDestination = false;
            note.TieOrigin = null;
            note.TieDestination = null;
        }

        var held = notes.Where(note => facts[note].IsHeld).OrderBy(note => note.Beat.Voice.Bar.Index).ThenBy(note => note.Beat.DisplayStart);
        foreach (var note in held)
        {
            var fact = facts[note];
            if (!note.IsPercussion)
            {
                // The reader may have copied the pitch of a wrong start.
                note.Octave = fact.Sounding / SemitonesPerOctave;
                note.Tone = fact.Sounding % SemitonesPerOctave;
            }

            if (fact.Fret is { } fret && note.IsStringed)
            {
                note.Fret = fret;
            }

            var origin = StartInTheBeatBefore(note, facts) ?? StartInAnotherVoice(note, facts);
            if (origin is null)
            {
                continue;
            }

            note.IsTieDestination = true;
            note.TieOrigin = origin;
            origin.TieDestination = note;
            if (note.IsStringed)
            {
                note.Fret = origin.Fret;
            }
        }
    }

    private static bool IsSameLineAndPitch(Note note, Note candidate, Dictionary<Note, FileNote> facts) =>
        candidate.String == note.String && candidate.PercussionArticulation == note.PercussionArticulation && facts[candidate].Written == facts[note].Written;

    private static Note? StartInTheBeatBefore(Note note, Dictionary<Note, FileNote> facts)
    {
        var before = BarRules.BeatBefore(note.Beat);
        // The reader writes what is left over when it rounds as a tiny pause; it is no beat of the music.
        while (before is not null && before.Notes.Count == 0 && before.OverrideDisplayDuration < BarRules.TickTolerance)
        {
            before = BarRules.BeatBefore(before);
        }

        return before?.Notes.FirstOrDefault(candidate => IsSameLineAndPitch(note, candidate, facts));
    }

    /// <summary>A tie can go from one voice to another: a tie start of the same pitch that ends where this note begins.</summary>
    private static Note? StartInAnotherVoice(Note note, Dictionary<Note, FileNote> facts)
    {
        var beat = note.Beat;
        bool isFirstInBar = beat.DisplayStart < BarRules.TickTolerance;
        var bar = isFirstInBar ? beat.Voice.Bar.PreviousBar : beat.Voice.Bar;
        if (bar is null)
        {
            return null;
        }

        var ending = bar.Voices.Where(voice => voice.Index != beat.Voice.Index)
            .SelectMany(voice => isFirstInBar ? voice.Beats.TakeLast(1) : voice.Beats.Where(other => EndsWhereStarts(other, beat)));
        return ending.SelectMany(other => other.Notes)
            .FirstOrDefault(candidate => facts[candidate].StartsTie && IsSameLineAndPitch(note, candidate, facts));
    }

    private static bool EndsWhereStarts(Beat first, Beat second) =>
        Math.Abs(first.DisplayStart + first.DisplayDuration - second.DisplayStart) <= BarRules.TickTolerance;

    /// <summary>The notes of the file that make a note of the song (no rests, no cue notes), in file order; empty when the XML cannot be read here.</summary>
    private static List<FileNote> ReadFileNotes(byte[] fileBytes)
    {
        XDocument document;
        try
        {
            document = ReadDocument(fileBytes);
        }
        catch (Exception problem) when (problem is XmlException or InvalidDataException or ArgumentException)
        {
            // alphaTab read the file, so it is a song; only the repair of ties and hammer-ons is skipped.
            return [];
        }

        var parts = Named(document.Descendants(), "score-part").Select(part => part.Attribute("id")?.Value).ToHashSet();
        // The transposition in force, by part and staff number (0 = every staff of the part).
        var transpositions = new Dictionary<(string Part, int Staff), int>();
        var notes = new List<FileNote>();
        foreach (var element in document.Descendants().Where(element => element.Name.LocalName is "note" or "transpose"))
        {
            string part = element.Ancestors().FirstOrDefault(ancestor => ancestor.Name.LocalName == "part")?.Attribute("id")?.Value ?? "";
            if (!parts.Contains(part))
            {
                continue;
            }

            if (element.Name.LocalName == "transpose")
            {
                ReadTransposition(element, part, transpositions);
            }
            else if (ReadNote(element, part, transpositions) is { } note)
            {
                notes.Add(note);
            }
        }

        return notes;
    }

    private static XDocument ReadDocument(byte[] fileBytes)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
        if (!FileSignatures.IsZip(fileBytes))
        {
            using var reader = XmlReader.Create(new MemoryStream(fileBytes), settings);
            return XDocument.Load(reader);
        }

        using var zip = new ZipArchive(new MemoryStream(fileBytes), ZipArchiveMode.Read);
        using var container = zip.GetEntry("META-INF/container.xml")!.Open();
        string? songPath = Named(XDocument.Load(container).Descendants(), "rootfile").FirstOrDefault()?.Attribute("full-path")?.Value;
        var entry = zip.GetEntry(songPath ?? "") ?? throw new InvalidDataException("The compressed MusicXML file names no song.");
        using var song = XmlReader.Create(entry.Open(), settings);
        return XDocument.Load(song);
    }

    private static IEnumerable<XElement> Named(IEnumerable<XElement> elements, string name) => elements.Where(element => element.Name.LocalName == name);

    private static XElement? Child(XElement element, string name) => Named(element.Elements(), name).FirstOrDefault();

    private static int Number(XElement element, string name) =>
        int.TryParse(Child(element, name)?.Value, System.Globalization.CultureInfo.InvariantCulture, out int number) ? number : 0;

    private static void ReadTransposition(XElement transpose, string part, Dictionary<(string Part, int Staff), int> transpositions)
    {
        int semitones = Number(transpose, "chromatic") + (Number(transpose, "octave-change") * SemitonesPerOctave);
        if (int.TryParse(transpose.Attribute("number")?.Value, out int staff))
        {
            transpositions[(part, staff)] = semitones;
            return;
        }

        foreach (var key in transpositions.Keys.Where(key => key.Part == part).ToList())
        {
            transpositions.Remove(key);
        }

        transpositions[(part, 0)] = semitones;
    }

    private static FileNote? ReadNote(XElement note, string part, Dictionary<(string Part, int Staff), int> transpositions)
    {
        var pitch = Child(note, "pitch");
        var unpitched = Child(note, "unpitched");
        if (Child(note, "cue") is not null || (pitch ?? unpitched) is null)
        {
            return null;
        }

        int written = pitch is not null ? PitchNumber(pitch, "step", "octave") : PitchNumber(unpitched!, "display-step", "display-octave");
        int staff = Child(note, "staff") is null ? 1 : Number(note, "staff");
        int transposition = transpositions.TryGetValue((part, staff), out int own) ? own : transpositions.GetValueOrDefault((part, 0));
        var notations = Named(note.Elements(), "notations").ToList();
        var technical = notations.SelectMany(notation => Named(notation.Elements(), "technical")).SelectMany(element => element.Elements()).ToList();
        var ties = notations.SelectMany(notation => Named(notation.Elements(), "tied")).Select(tie => tie.Attribute("type")?.Value).ToList();
        bool startsHammerOrPull = technical.Exists(mark => mark.Name.LocalName is "hammer-on" or "pull-off" && mark.Attribute("type")?.Value == "start");
        int? fret = int.TryParse(Named(technical, "fret").FirstOrDefault()?.Value, out int number) ? number : null;
        return new FileNote(ties.Contains("stop"), ties.Contains("start"), startsHammerOrPull, written, written + (pitch is null ? 0 : transposition), fret);
    }

    private static int PitchNumber(XElement pitch, string stepName, string octaveName)
    {
        int step = StepNames.IndexOf(Child(pitch, stepName)?.Value.Trim() ?? "C", StringComparison.Ordinal);
        return ((Number(pitch, octaveName) + 1) * SemitonesPerOctave) + Math.Max(step, 0) + Number(pitch, "alter");
    }
}
