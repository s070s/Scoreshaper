using System.Xml.Linq;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using static GuitarProWizard.Core.Loading.MusicXmlFile;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// The sound changes and the swing of a MusicXML song. alphaTab reads of a sound element inside a direction only the tempo, and gives a part the sound of its
/// first instrument even where its notes name another one. Run it after every repair that finishes the song again.
/// </summary>
public static class MusicXmlSoundFixer
{
    // alphaTab counts volume and pan from 0 to 16; the file gives a volume in percent and a pan in degrees (-90 left, 90 right).
    private const double HighestLevel = 16;
    private const double HighestVolumePercent = 100;
    private const double FarthestPanDegrees = 90;

    // A file's divisions and the song's ticks may differ by a little rounding.
    private const double Tolerance = 5;

    /// <summary>A pitched note of a part with the instrument it names; its start and end are ticks in its bar.</summary>
    private sealed record PartNote(int Bar, double Start, double End, int Staff, string Instrument);

    /// <summary>One sound, volume or pan the file asks for, at a place in a bar.</summary>
    private sealed record SoundChange(int Bar, double Ticks, int Staff, AutomationType Type, double Value);

    /// <summary>The sound, volume and pan of one track as they are in force at the place the file is read at.</summary>
    private sealed record TrackSound(Track Track, bool IsDrums, Dictionary<AutomationType, double> InForce, Dictionary<string, int> ProgramOfInstrument);

    public static void Fix(Score score, MusicXmlContent content)
    {
        var scoreParts = Named(content.Document.Root!.Descendants(), "score-part").ToList();
        var parts = content.Parts;
        for (int index = 0; index < Math.Min(score.Tracks.Count, parts.Count); index++)
        {
            FixTrack(SoundOf(score.Tracks[index], scoreParts[index]), scoreParts[index], parts[index]);
        }

        SpreadSwing(score, parts);
    }

    private static TrackSound SoundOf(Track track, XElement scorePart)
    {
        var instruments = Named(scorePart.Elements(), "midi-instrument").ToList();
        var inForce = new Dictionary<AutomationType, double>
        {
            [AutomationType.Instrument] = track.PlaybackInfo.Program,
            [AutomationType.Volume] = track.PlaybackInfo.Volume,
            [AutomationType.Balance] = track.PlaybackInfo.Balance,
        };
        // The file's own start values, turned into levels as the changes are, so that a change back to them is seen as none.
        foreach (var (type, value) in instruments.Take(1).SelectMany(LevelsOf))
        {
            inForce[type] = value;
        }

        var programs = new Dictionary<string, int>();
        foreach (var instrument in instruments.Where(instrument => Child(instrument, "midi-unpitched") is null && Child(instrument, "midi-program") is not null))
        {
            programs[instrument.Attribute("id")?.Value ?? ""] = (int)Value(instrument, "midi-program") - 1;
        }

        // A drum track that only its channel marks is made one later, by the drum repair.
        bool isDrums = track.Staves.Any(staff => staff.IsPercussion) || DrumKitFixer.IsUnmarkedDrumTrack(track)
            || ScoreFacts.AllBeats(track).Any(beat => beat.Notes.Any(note => note.IsPercussion));
        return new TrackSound(track, isDrums, inForce, programs);
    }

    private static void FixTrack(TrackSound sound, XElement scorePart, MusicXmlSourcePart part)
    {
        // The changes of the directions first, so that at one place a note's instrument counts last.
        var changes = part.Items.Where(item => item.Element.Name.LocalName == "direction").SelectMany(item => ChangesOfDirection(sound, item)).ToList();
        if (!sound.IsDrums)
        {
            string firstInstrument = Named(scorePart.Elements(), "score-instrument").FirstOrDefault()?.Attribute("id")?.Value ?? "";
            changes.AddRange(ChangesOfNotes(sound, firstInstrument, NotesWithInstrument(part.Items)));
        }

        foreach (var change in changes.OrderBy(change => change.Bar).ThenBy(change => change.Ticks))
        {
            Apply(sound, change);
        }
    }

    /// <summary>The pitched notes that name their instrument, in time order.</summary>
    private static List<PartNote> NotesWithInstrument(List<MusicXmlDirection> items)
    {
        var notes = new List<PartNote>();
        foreach (var item in items)
        {
            if (InstrumentOfNote(item.Element) is { } instrument)
            {
                double end = item.Ticks + (Value(item.Element, "duration") * item.TicksPerDivision);
                notes.Add(new PartNote(item.Bar, item.Ticks, end, item.LastStaff - 1, instrument));
            }
        }

        return [.. notes.OrderBy(note => note.Bar).ThenBy(note => note.Start)];
    }

    /// <summary>
    /// A track has one sound, so it changes only where the whole part changes to another instrument. Where two instruments play together (two hands, two
    /// voices), the track keeps the sound it has.
    /// </summary>
    private static List<SoundChange> ChangesOfNotes(TrackSound sound, string firstInstrument, List<PartNote> notes)
    {
        var changes = new List<SoundChange>();
        var notesOfBar = notes.ToLookup(note => note.Bar);
        string current = firstInstrument;
        foreach (var note in notes)
        {
            if (note.Instrument == current || notesOfBar[note.Bar].Any(other => other.Instrument != note.Instrument && SoundsAt(other, note.Start)))
            {
                continue;
            }

            current = note.Instrument;
            if (sound.ProgramOfInstrument.TryGetValue(current, out int program))
            {
                changes.Add(new SoundChange(note.Bar, note.Start, note.Staff, AutomationType.Instrument, program));
            }
        }

        return changes;
    }

    private static bool SoundsAt(PartNote note, double ticks) =>
        Math.Abs(note.Start - ticks) <= Tolerance || (note.Start < ticks && note.End - Tolerance > ticks);

    private static string? InstrumentOfNote(XElement element)
    {
        if (element.Name.LocalName != "note" || Child(element, "pitch") is null || Child(element, "cue") is not null)
        {
            return null;
        }

        return Child(element, "instrument")?.Attribute("id")?.Value;
    }

    private static IEnumerable<SoundChange> ChangesOfDirection(TrackSound sound, MusicXmlDirection direction)
    {
        var element = Child(direction.Element, "sound");
        if (element is null)
        {
            yield break;
        }

        double ticks = direction.Ticks;
        if (Child(direction.Element, "offset") is { } offset && offset.Attribute("sound")?.Value == "yes")
        {
            ticks += Value(direction.Element, "offset") * direction.TicksPerDivision;
        }

        foreach (var instrument in Named(element.Elements(), "midi-instrument"))
        {
            if (Child(instrument, "midi-program") is not null && !sound.IsDrums)
            {
                yield return new SoundChange(direction.Bar, ticks, 0, AutomationType.Instrument, (int)Value(instrument, "midi-program") - 1);
            }

            foreach (var (type, value) in LevelsOf(instrument))
            {
                yield return new SoundChange(direction.Bar, ticks, 0, type, value);
            }
        }
    }

    private static IEnumerable<(AutomationType Type, double Value)> LevelsOf(XElement instrument)
    {
        if (Child(instrument, "volume") is not null)
        {
            yield return (AutomationType.Volume, Level(Value(instrument, "volume") / HighestVolumePercent));
        }

        if (Child(instrument, "pan") is not null)
        {
            yield return (AutomationType.Balance, Level((Value(instrument, "pan") + FarthestPanDegrees) / (2 * FarthestPanDegrees)));
        }
    }

    private static double Level(double share) => Math.Round(Math.Clamp(share, 0, 1) * HighestLevel, MidpointRounding.AwayFromZero);

    /// <summary>Puts the change on the first beat at or after the place; nothing when the value is the one in force already.</summary>
    private static void Apply(TrackSound sound, SoundChange change)
    {
        var staves = sound.Track.Staves;
        if (sound.InForce[change.Type] == change.Value || change.Staff < 0 || change.Staff >= staves.Count || change.Bar >= staves[change.Staff].Bars.Count)
        {
            return;
        }

        sound.InForce[change.Type] = change.Value;
        var beat = SoundChangePlaces.BeatFor(staves[change.Staff], change.Bar, change.Ticks);
        var replaced = beat.Automations.Where(mark => mark.Type == change.Type).ToList();
        replaced.ForEach(mark => beat.Automations.Remove(mark));
        beat.Automations.Add(new Automation { Type = change.Type, Value = change.Value, RatioPosition = 0, IsLinear = false });
    }

    /// <summary>A swing sign holds up to the next one, for every track.</summary>
    private static void SpreadSwing(Score score, List<MusicXmlSourcePart> parts)
    {
        var signs = parts.SelectMany(part => part.Items)
            .Select(item => (item.Bar, Feel: SwingOf(item.Element)))
            .Where(sign => sign.Feel is not null)
            .OrderBy(sign => sign.Bar)
            .ToList();
        foreach (var (firstBar, feel) in signs)
        {
            for (int bar = firstBar; bar < score.MasterBars.Count; bar++)
            {
                score.MasterBars[bar].TripletFeel = feel!.Value;
            }
        }
    }

    private static TripletFeel? SwingOf(XElement element)
    {
        var sound = element.Name.LocalName == "direction" ? Child(element, "sound") : element;
        var swing = sound is null || sound.Name.LocalName != "sound" ? null : Child(sound, "swing");
        if (swing is null)
        {
            return null;
        }

        if (Child(swing, "straight") is not null)
        {
            return TripletFeel.NoTripletFeel;
        }

        bool isSixteenth = Child(swing, "swing-type")?.Value.Trim() == "16th";
        return (Value(swing, "first"), Value(swing, "second")) switch
        {
            (2, 1) => isSixteenth ? TripletFeel.Triplet16th : TripletFeel.Triplet8th,
            (3, 1) => isSixteenth ? TripletFeel.Dotted16th : TripletFeel.Dotted8th,
            (1, 3) => isSixteenth ? TripletFeel.Scottish16th : TripletFeel.Scottish8th,
            _ => null,
        };
    }
}
