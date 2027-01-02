using System.Runtime.CompilerServices;
using System.Xml.Linq;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Maps;
using GuitarProWizard.Core.Pitch;
using static GuitarProWizard.Core.Loading.MusicXmlFile;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// alphaTab's MusicXML reader keeps one chord name until the next note and does not read its offset, so a second name over a held note is lost. When the file
/// has such a name, every name is put on the beat that starts at its place; a held note is split into tied ones where no beat starts there.
/// </summary>
internal static class MusicXmlChordPlaceFixer
{
    private const double TickTolerance = 2;

    private static readonly ConditionalWeakTable<Score, List<string>> Unplaced = new();

    /// <summary>One chord name of the file: the part and staff (from 1) it belongs to, its bar (from 0) and its place in the bar in ticks.</summary>
    private sealed record ChordName(int Part, int Staff, int Bar, double Ticks, string Name);

    public static IReadOnlyList<string> WarningsFor(Score score) => Unplaced.TryGetValue(score, out var warnings) ? warnings : [];

    /// <summary>Run it after the repair of the note lengths, which gives every beat its place.</summary>
    public static void Fix(Score score, byte[] fileBytes)
    {
        // The names as alphaTab read them: from the file with the chord endings written out.
        var document = TryRead(MusicXmlHarmonyFixer.Fix(fileBytes));
        if (document is null || !Named(document.Descendants(), "harmony").Any())
        {
            return;
        }

        bool isAllInPlace = true;
        var names = Parts(document).SelectMany((measures, part) => NamesOf(measures, part, ref isAllInPlace)).ToList();
        if (isAllInPlace)
        {
            return;
        }

        names.RemoveAll(name => name.Part >= score.Tracks.Count);
        if (IsWrittenByApp(document))
        {
            KeepAsTexts(score, names);
        }

        Place(score, names);
    }

    /// <summary>
    /// A file of the app names a chord where no note starts only when the song map has it there: it becomes a text of the map again, so no held note is split.
    /// </summary>
    private static void KeepAsTexts(Score score, List<ChordName> names)
    {
        var ruler = new MapRuler(score);
        foreach (var name in names.ToList())
        {
            var place = new MapPlace(name.Bar, (int)Math.Round(name.Ticks));
            if (!ruler.Holds(place) || BarChords.Parse(name.Name) is not { } chord || MapAnchor.Find(score, ruler, place) is not { BeatNumber: { } beat } anchor)
            {
                continue;
            }

            int shift = (int)score.Tracks[name.Part].Staves[0].DisplayTranspositionPitch;
            string sounding = shift % Music.MusicLimits.SemitonesPerOctave == 0
                ? name.Name
                : ChordLabel.Name(MusicXmlHarmony.Moved(chord, shift), KeySpelling.UsesFlats(anchor.Beat.Voice.Bar));
            anchor.Beat.Text = MapAnchor.Added(anchor.Beat.Text, MapChordNames.TextOf(sounding, beat));
            names.Remove(name);
        }
    }

    /// <summary>The names of one part. <paramref name="isAllInPlace"/> turns false when a name does not stand right before the note it belongs to.</summary>
    private static List<ChordName> NamesOf(List<XElement> measures, int part, ref bool isAllInPlace)
    {
        var names = new List<ChordName>();
        var waiting = new List<(ChordName Name, bool HasStaff)>();
        foreach (var item in Items(measures))
        {
            var element = item.Element;
            if (element.Name.LocalName == "harmony")
            {
                double offset = Value(element, "offset") * item.TicksPerDivision;
                bool hasStaff = Child(element, "staff") is not null;
                int staff = hasStaff ? (int)Value(element, "staff") : 1;
                isAllInPlace &= waiting.Count == 0 && offset == 0;
                waiting.Add((new ChordName(part, staff, item.Bar, item.Ticks + offset, NameOf(element)), hasStaff));
            }
            else if (element.Name.LocalName == "note" && TakesAName(element))
            {
                isAllInPlace &= waiting.TrueForAll(entry => entry.Name.Bar == item.Bar && Math.Abs(entry.Name.Ticks - item.Ticks) < TickTolerance);
                names.AddRange(waiting.Select(entry => entry.HasStaff ? entry.Name : entry.Name with { Staff = item.LastStaff }));
                waiting.Clear();
            }
        }

        isAllInPlace &= waiting.Count == 0;
        names.AddRange(waiting.Select(entry => entry.Name));
        return names;
    }

    /// <summary>False for the notes that make no beat of their own.</summary>
    private static bool TakesAName(XElement note) =>
        Child(note, "chord") is null && (Child(note, "cue") is null || Child(note, "grace") is null);

    private static string NameOf(XElement harmony)
    {
        var root = Named(harmony.Elements(), "root").LastOrDefault();
        var kind = Named(harmony.Elements(), "kind").LastOrDefault();
        string letter = root is null ? "" : Child(root, "root-step")?.Value ?? "";
        string sign = root is null ? "" : SignOf(Value(root, "root-alter"));
        string value = kind?.Value.Trim() ?? "";
        string? written = kind?.Attribute("text")?.Value;
        string ending = string.IsNullOrEmpty(written) ? (value == "major" ? "" : value) : written;
        return (letter + sign + ending).Replace("\u25CB", "dim").Replace("\u2349", "m7b5");
    }

    private static string SignOf(double alter) => alter switch
    {
        -2 => "bb",
        -1 => "b",
        1 => "#",
        2 => "##",
        _ => "",
    };

    private static void Place(Score score, List<ChordName> names)
    {
        var placed = new Dictionary<Beat, string>();
        var lost = new List<ChordName>();
        bool hasCut = false;
        foreach (var bar in names.GroupBy(name => (name.Part, Staff: Math.Clamp(name.Staff, 1, score.Tracks[name.Part].Staves.Count), name.Bar)))
        {
            var staff = score.Tracks[bar.Key.Part].Staves[bar.Key.Staff - 1];
            if (bar.Key.Bar >= staff.Bars.Count)
            {
                continue;
            }

            hasCut |= PlaceInBar(staff.Bars[bar.Key.Bar], bar.OrderBy(name => name.Ticks).ToList(), placed, lost);
        }

        GiveNames(score, placed);
        Warn(score, lost);
        if (hasCut)
        {
            score.Finish(ScoreReader.CreateAlphaTabSettings());
        }
    }

    /// <summary>Finds the beat of each name of one bar; true when a held beat was split for one.</summary>
    private static bool PlaceInBar(Bar bar, List<ChordName> names, Dictionary<Beat, string> placed, List<ChordName> lost)
    {
        var beats = bar.Voices.SelectMany(voice => voice.Beats).Where(beat => beat.GraceType == GraceType.None).ToList();
        var inside = new List<(Beat Beat, ChordName Name)>();
        foreach (var name in names)
        {
            var starting = beats.Find(beat => !beat.IsEmpty && Math.Abs(beat.DisplayStart - name.Ticks) < TickTolerance);
            var holding = beats.Find(beat => beat.DisplayStart < name.Ticks - TickTolerance && beat.DisplayStart + beat.DisplayDuration > name.Ticks + TickTolerance);
            if (starting is not null)
            {
                Take(starting, name, placed, lost);
            }
            else if (holding is not null)
            {
                inside.Add((holding, name));
            }
            else if (beats.FindLast(beat => !beat.IsEmpty && beat.DisplayStart < name.Ticks) is { } last)
            {
                // A name behind the last note of the bar stays in its bar.
                Take(last, name, placed, lost);
            }
            else
            {
                lost.Add(name);
            }
        }

        bool hasCut = false;
        foreach (var held in inside.GroupBy(entry => entry.Beat))
        {
            var places = held.Select(entry => entry.Name.Ticks - held.Key.DisplayStart).Distinct().ToList();
            var pieces = BeatLengthFixer.Cut(held.Key, places);
            if (pieces is null)
            {
                lost.AddRange(held.Select(entry => entry.Name));
                continue;
            }

            hasCut = true;
            foreach (var (_, name) in held)
            {
                Take(pieces[places.IndexOf(name.Ticks - held.Key.DisplayStart)], name, placed, lost);
            }
        }

        return hasCut;
    }

    private static void Take(Beat beat, ChordName name, Dictionary<Beat, string> placed, List<ChordName> lost)
    {
        if (!placed.TryAdd(beat, name.Name) && placed[beat] != name.Name)
        {
            lost.Add(name);
        }
    }

    /// <summary>Takes off the names alphaTab put elsewhere and gives each beat its own.</summary>
    private static void GiveNames(Score score, Dictionary<Beat, string> placed)
    {
        // Collected first: a chord of the file may have a diagram, which the same name keeps.
        var known = score.Tracks.SelectMany(track => track.Staves)
            .ToDictionary(staff => staff, staff => Building.ScoreFacts.AllBeats(score)
                .Where(beat => beat.Voice.Bar.Staff == staff && beat.Chord is not null)
                .GroupBy(beat => beat.Chord!.Name)
                .ToDictionary(group => group.Key, group => (Id: group.First().ChordId!, Chord: group.First().Chord!)));
        foreach (var beat in Building.ScoreFacts.AllBeats(score).Where(beat => beat.ChordId is not null && !placed.ContainsKey(beat)))
        {
            beat.ChordId = null;
        }

        foreach (var (beat, name) in placed)
        {
            var staff = beat.Voice.Bar.Staff;
            var chord = known[staff].TryGetValue(name, out var found) ? found : NewChord(name);
            if (!staff.HasChord(chord.Id))
            {
                staff.AddChord(chord.Id, chord.Chord);
            }

            beat.ChordId = chord.Id;
            beat.IsEmpty = false;
        }
    }

    private static (string Id, Chord Chord) NewChord(string name)
    {
        var chord = new Chord { Name = name, ShowDiagram = true };
        return (chord.UniqueId, chord);
    }

    private static void Warn(Score score, List<ChordName> lost)
    {
        if (lost.Count == 0)
        {
            return;
        }

        string list = string.Join(", ", lost.Select(name => $"{name.Name} (bar {name.Bar + 1})"));
        Unplaced.GetOrCreateValue(score).Add($"Chord names left out, because no note can start at their place: {list}.");
    }
}
