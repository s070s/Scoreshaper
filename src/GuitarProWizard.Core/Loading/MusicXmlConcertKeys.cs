using System.Xml.Linq;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// A MusicXML part states its written key, and the song keeps the concert key: the bars of a part that is written higher or lower than it sounds get the key moved back by
/// its own transposition. The keys are read from the file, because alphaTab's reader can give a part the key of the part before it. ScoreShaper up to 2.10 wrote the concert
/// key into every part; it named itself without a version, and those keys are taken as they stand.
/// </summary>
public static class MusicXmlConcertKeys
{
    /// <summary>What the file says about one staff in one bar: its key (null when none is named) and the semitones from the written to the sounding pitch.</summary>
    private sealed record StaffKey(int? Fifths, bool IsMinor, int Transposition)
    {
        public bool IsWrittenAsItSounds => Transposition % MusicLimits.SemitonesPerOctave == 0;
    }

    /// <summary>Returns the semitones from the written to the sounding pitch for each bar of a staff whose instrument changes inside the song.</summary>
    public static Dictionary<Bar, int> Fix(Score score, XDocument document)
    {
        var programs = MusicXmlFile.Named(document.Descendants(), "software").Select(software => software.Value.Trim()).ToList();
        bool isOldAppFile = programs.Contains(MusicXmlWriter.SoftwareName);
        bool isAppFile = MusicXmlFile.IsWrittenByApp(document);
        var staves = StavesOf(score, MusicXmlFile.Parts(document), isOldAppFile);
        // A file of another program without a transposing part is left as alphaTab read it.
        if (!isAppFile && staves.TrueForAll(staff => staff.Keys.TrueForAll(key => key.IsWrittenAsItSounds)))
        {
            return [];
        }

        for (int barIndex = 0; barIndex < score.MasterBars.Count; barIndex++)
        {
            GiveConcertKeys(score, staves, barIndex);
        }

        return staves.Where(staff => staff.Keys.Select(key => key.Transposition).Distinct().Count() > 1)
            .SelectMany(staff => staff.Staff.Bars.Zip(staff.Keys))
            .ToDictionary(pair => pair.First, pair => pair.Second.Transposition);
    }

    private static List<(Staff Staff, List<StaffKey> Keys)> StavesOf(Score score, List<List<XElement>> parts, bool isOldAppFile)
    {
        var staves = new List<(Staff, List<StaffKey>)>();
        foreach (var (track, measures) in score.Tracks.Zip(parts))
        {
            foreach (var staff in track.Staves.Where(staff => !staff.IsPercussion))
            {
                staves.Add((staff, KeysOfStaff(measures, (int)staff.Index + 1, isOldAppFile)));
            }
        }

        return staves;
    }

    /// <summary>The key and transposition in force in each bar. alphaTab reads only what stands before the first note of a bar.</summary>
    private static List<StaffKey> KeysOfStaff(List<XElement> measures, int staffNumber, bool isOldAppFile)
    {
        var keys = new List<StaffKey>();
        var current = new StaffKey(null, false, 0);
        foreach (var measure in measures)
        {
            var attributes = MusicXmlFile.Named(measure.Elements().TakeWhile(element => element.Name.LocalName != "note"), "attributes");
            foreach (var element in attributes.Elements().Where(element => AppliesTo(element, staffNumber)))
            {
                current = Read(current, element, isOldAppFile);
            }

            keys.Add(current);
            current = AfterAChangeInTheBar(current, measure, staffNumber, isOldAppFile);
        }

        return keys;
    }

    /// <summary>
    /// A change of instrument or of key between two notes holds for the bars behind it. Without a key of its own the written key of the old instrument
    /// says nothing about the new one.
    /// </summary>
    private static StaffKey AfterAChangeInTheBar(StaffKey current, XElement measure, int staffNumber, bool isOldAppFile)
    {
        var later = MusicXmlFile.Named(measure.Elements().SkipWhile(element => element.Name.LocalName != "note"), "attributes");
        foreach (var attributes in later)
        {
            var elements = attributes.Elements().Where(element => AppliesTo(element, staffNumber)).ToList();
            if (elements.Exists(element => element.Name.LocalName == "transpose"))
            {
                current = current with { Fifths = null };
            }

            foreach (var element in elements)
            {
                current = Read(current, element, isOldAppFile);
            }
        }

        return current;
    }

    private static bool AppliesTo(XElement element, int staffNumber) =>
        element.Attribute("number") is not { } number || number.Value == staffNumber.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static StaffKey Read(StaffKey current, XElement element, bool isOldAppFile)
    {
        if (element.Name.LocalName == "key")
        {
            int fifths = (int)MusicXmlFile.Value(element, "fifths");
            return current with { Fifths = fifths, IsMinor = MusicXmlFile.Child(element, "mode")?.Value == "minor" };
        }

        if (element.Name.LocalName == "transpose" && !isOldAppFile)
        {
            double semitones = MusicXmlFile.Value(element, "chromatic") + (MusicXmlFile.Value(element, "octave-change") * MusicLimits.SemitonesPerOctave);
            return current with { Transposition = (int)semitones };
        }

        return current;
    }

    private static void GiveConcertKeys(Score score, List<(Staff Staff, List<StaffKey> Keys)> staves, int barIndex)
    {
        var here = staves.Where(staff => barIndex < staff.Keys.Count && barIndex < staff.Staff.Bars.Count)
            .Select(staff => (Bar: staff.Staff.Bars[barIndex], Key: staff.Keys[barIndex]))
            .ToList();
        var plainKeys = here.Where(item => item.Key.IsWrittenAsItSounds && item.Key.Fifths is not null).Select(item => item.Key.Fifths!.Value).ToList();
        foreach (var (bar, key) in here.Where(item => item.Key.Fifths is not null))
        {
            bar.KeySignature = ConcertKey(key, plainKeys);
            bar.KeySignatureType = key.IsMinor ? KeySignatureType.Minor : KeySignatureType.Major;
        }

        // A transposing part that names no key has the song's key, which the first staff now holds.
        foreach (var (bar, key) in here.Where(item => item.Key.Fifths is null && !item.Key.IsWrittenAsItSounds))
        {
            bar.KeySignature = score.MasterBars[barIndex].KeySignature;
        }
    }

    /// <summary>
    /// The concert key of a staff. Keys of five to seven signs have two spellings (F sharp and G flat major); a part that sounds as written says which one the song uses.
    /// </summary>
    private static KeySignature ConcertKey(StaffKey key, List<int> plainKeys)
    {
        var written = key.Fifths is >= (int)KeySignature.Cb and <= (int)KeySignature.CSharp ? (KeySignature)key.Fifths.Value : KeySignature.C;
        if (key.IsWrittenAsItSounds)
        {
            return written;
        }

        var concert = WrittenKeySignature.Moved(written, key.Transposition);
        int samePitches = plainKeys.FindIndex(plain => (plain - (int)concert) % MusicLimits.SemitonesPerOctave == 0);
        return samePitches >= 0 ? (KeySignature)plainKeys[samePitches] : concert;
    }
}
