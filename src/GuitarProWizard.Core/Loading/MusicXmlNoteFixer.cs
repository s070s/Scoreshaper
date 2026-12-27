using System.Xml.Linq;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;
using static GuitarProWizard.Core.Loading.MusicXmlFile;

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
    private sealed record FileNote(
        bool IsHeld, bool StartsTie, bool StartsHammerOrPull, int Written, int Sounding, int? Fret, HarmonicType Harmonic, string? Finger, List<string> Articulations);

    // The highest place above a held fret that has a harmonic.
    private const int HighestHarmonicPlace = 24;

    /// <summary><paramref name="content"/> is the file's XML, null when it cannot be read: then only the strings are repaired.</summary>
    /// <returns>The notes that the file gives a finger, with its text; <see cref="MusicXmlFingerFixer"/> takes them once the sound of each part is known.</returns>
    public static List<(Note Note, string Finger)> Fix(Score score, byte[] fileBytes, MusicXmlContent? content)
    {
        var fingers = new List<(Note Note, string Finger)>();
        if (!FileSignatures.IsMusicXml(fileBytes))
        {
            return fingers;
        }

        // alphaTab numbers the notes as it reads them, so in this order they stand as in the file.
        var notes = Building.ScoreFacts.AllNotes(score).OrderBy(note => note.Id).ToList();
        foreach (var note in notes)
        {
            EnterOnItsString(note);
        }

        var fileNotes = content is null ? [] : ReadFileNotes(content.Document);
        if (fileNotes.Count == notes.Count)
        {
            var facts = notes.Zip(fileNotes).ToDictionary(pair => pair.First, pair => pair.Second);
            MarkHammerOnsAndPullOffs(facts);
            LinkTies(notes, facts);
            // After the ties, which give a held note its fret.
            MarkHarmonics(facts);
            TakeOverArticulations(facts);
            fingers.AddRange(facts.Where(pair => pair.Value.Finger is not null).Select(pair => (pair.Key, pair.Value.Finger!)));
        }

        score.Finish(ScoreReader.CreateAlphaTabSettings());
        return fingers;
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

    /// <summary>The marks alphaTab passes over that a note of the song has a place for. A slide the note has already stays; a drum hit gets no slide.</summary>
    private static void TakeOverArticulations(Dictionary<Note, FileNote> facts)
    {
        foreach (var (note, fact) in facts)
        {
            foreach (string mark in fact.Articulations)
            {
                TakeOver(note, mark);
            }
        }
    }

    private static void TakeOver(Note note, string mark)
    {
        bool canSlideOut = !note.IsPercussion && note.SlideOutType == SlideOutType.None;
        bool canSlideIn = !note.IsPercussion && note.SlideInType == SlideInType.None;
        switch (mark)
        {
            case "falloff" when canSlideOut:
                note.SlideOutType = SlideOutType.OutDown;
                break;
            case "doit" when canSlideOut:
                note.SlideOutType = SlideOutType.OutUp;
                break;
            case "scoop" when canSlideIn:
                note.SlideInType = SlideInType.IntoFromBelow;
                break;
            case "plop" when canSlideIn:
                note.SlideInType = SlideInType.IntoFromAbove;
                break;
            case "staccatissimo" or "spiccato":
                note.IsStaccato = true;
                break;
            case "detached-legato":
                note.IsStaccato = true;
                note.Accentuated = note.Accentuated == AccentuationType.None ? AccentuationType.Tenuto : note.Accentuated;
                break;
        }
    }

    /// <summary>
    /// alphaTab passes over the harmonic mark and plays the fret, not the pitch the file gives. The value of the harmonic is the one that gives that pitch;
    /// without such a value the note stays as it is.
    /// </summary>
    private static void MarkHarmonics(Dictionary<Note, FileNote> facts)
    {
        foreach (var (note, fact) in facts)
        {
            if (fact.Harmonic == HarmonicType.None || fact.Fret is null || !note.IsStringed)
            {
                continue;
            }

            bool isNatural = fact.Harmonic == HarmonicType.Natural;
            double open = note.StringTuning - note.Beat.Voice.Bar.Staff.TranspositionPitch;
            double above = fact.Sounding - open - (isNatural ? 0 : note.Fret);
            var values = HarmonicValuesFor(above);
            if (values.Count == 0)
            {
                continue;
            }

            // A natural harmonic is named by the place nearest to its fret; an artificial one by the lowest place above it.
            note.HarmonicType = fact.Harmonic;
            note.HarmonicValue = isNatural ? values.MinBy(value => Math.Abs(value - note.Fret)) : values.Min();
        }
    }

    private static List<double> HarmonicValuesFor(double semitonesAbove)
    {
        var values = new List<double>();
        for (int place = 1; place <= HighestHarmonicPlace; place++)
        {
            if (HarmonicPitches.TryValueOfPlace(place, out double value) && HarmonicPitches.Above(value) == semitonesAbove)
            {
                values.Add(value);
            }
        }

        return values;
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

    /// <summary>The notes of the file that make a note of the song (no rests, no cue notes), in file order.</summary>
    private static List<FileNote> ReadFileNotes(XDocument document)
    {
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
        var harmonic = technical.Find(mark => mark.Name.LocalName == "harmonic");
        var kind = harmonic is null ? HarmonicType.None
            : Child(harmonic, "natural") is not null ? HarmonicType.Natural
            : Child(harmonic, "artificial") is not null ? HarmonicType.Artificial
            : HarmonicType.None;
        int sounding = written + (pitch is null ? 0 : transposition);
        string? finger = technical.Find(mark => mark.Name.LocalName == "fingering")?.Value.Trim();
        var articulations = notations.SelectMany(notation => Named(notation.Elements(), "articulations")).SelectMany(element => element.Elements())
            .Select(element => element.Name.LocalName).ToList();
        return new FileNote(ties.Contains("stop"), ties.Contains("start"), startsHammerOrPull, written, sounding, fret, kind, finger, articulations);
    }

    private static int PitchNumber(XElement pitch, string stepName, string octaveName)
    {
        int step = StepNames.IndexOf(Child(pitch, stepName)?.Value.Trim() ?? "C", StringComparison.Ordinal);
        return ((Number(pitch, octaveName) + 1) * SemitonesPerOctave) + Math.Max(step, 0) + Number(pitch, "alter");
    }
}
