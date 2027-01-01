using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// A track with a written pitch (Tools, Written pitch) is read higher or lower than it sounds, so its staff shows the song's key moved the same way (concert C is written D for a
/// B flat clarinet): alphaTab only moves the notes. The song keeps its concert key (it is what a save writes); for the drawing only the bars of such staves get the written key,
/// and the caller puts every bar back.
/// </summary>
public static class WrittenKeySignature
{
    private const int FifthsPerSemitone = 7;
    private const int MostFifthsSharp = 6;

    /// <summary>
    /// The written shift a staff has at concert pitch. Whole octaves stay. A ukulele, banjo or mandolin (known by its strings) takes the octave that instrument is
    /// written in; any other stringed staff the octave of its sound (guitar and bass are written an octave up), and everything else none.
    /// </summary>
    public static double ConcertShift(Staff staff)
    {
        if (staff.DisplayTranspositionPitch % MusicLimits.SemitonesPerOctave == 0)
        {
            return staff.DisplayTranspositionPitch;
        }

        if (!staff.IsStringed)
        {
            return 0;
        }

        // Guitar and bass strings are left out: saxophones and keyboards of Guitar Pro files carry them too, so there the sound decides.
        var lowToHigh = Tunings.LowToHigh(staff);
        var borrowed = InstrumentSetups.All
            .Where(setup => setup.Name is "Ukulele" or "Banjo" or "Mandolin")
            .FirstOrDefault(setup => setup.LowToHigh.SequenceEqual(lowToHigh));
        return borrowed?.WrittenShift ?? TrackLayout.DisplayShift((int)staff.Track.PlaybackInfo.Program);
    }

    /// <summary>The key the bar's staff shows: the song's key moved by the staff's written pitch (an octave or none leaves it); the sounding key when <paramref name="concertPitch"/>.</summary>
    public static KeySignature Shown(Bar bar, bool concertPitch = false)
    {
        int semitonesAbove = -(int)bar.Staff.DisplayTranspositionPitch;
        if (concertPitch || bar.Staff.IsPercussion || semitonesAbove % MusicLimits.SemitonesPerOctave == 0)
        {
            return bar.KeySignature;
        }

        return Moved(bar.KeySignature, semitonesAbove);
    }

    /// <summary>
    /// The note the bar's staff shows for a sounding pitch: its name spelled for the written key, and its octave. Null when the staff shows the
    /// sounding note: no written pitch or a whole number of octaves, a drum track, Concert pitch, or no notation staff.
    /// </summary>
    public static (string Name, int Octave)? NoteShown(Bar bar, int soundingPitch, bool concertPitch = false)
    {
        int semitonesAbove = -(int)bar.Staff.DisplayTranspositionPitch;
        bool isSoundingNote = concertPitch || bar.Staff.IsPercussion || !bar.Staff.ShowStandardNotation || semitonesAbove % MusicLimits.SemitonesPerOctave == 0;
        if (isSoundingNote)
        {
            return null;
        }

        int written = soundingPitch + semitonesAbove;
        return (KeyNames.PitchClassName(written, (int)Shown(bar) < 0), KeySpelling.OctaveOf(written));
    }

    /// <summary>The key signature of music in <paramref name="key"/> moved up by <paramref name="semitonesAbove"/> (down when negative), with at most six signs.</summary>
    public static KeySignature Moved(KeySignature key, int semitonesAbove)
    {
        int fifths = (int)key + (semitonesAbove * FifthsPerSemitone);
        int wrapped = ((fifths % MusicLimits.SemitonesPerOctave) + MusicLimits.SemitonesPerOctave) % MusicLimits.SemitonesPerOctave;
        // Six sharps and six flats are the same key: the one on the side of the key it comes from is taken.
        if (wrapped > MostFifthsSharp || (wrapped == MostFifthsSharp && key < KeySignature.C))
        {
            wrapped -= MusicLimits.SemitonesPerOctave;
        }

        return (KeySignature)wrapped;
    }

    /// <summary>Gives the bars their written key; returns what to give back to <see cref="Restore"/>.</summary>
    public static List<(Bar Bar, KeySignature Key)> Show(IEnumerable<Bar> bars)
    {
        var changed = bars.Select(bar => (bar, key: bar.KeySignature, shown: Shown(bar))).Where(item => item.shown != item.key).ToList();
        changed.ForEach(item => item.bar.KeySignature = item.shown);
        return changed.Select(item => (item.bar, item.key)).ToList();
    }

    /// <summary>Gives every bar the key it had before <see cref="Show"/>.</summary>
    public static void Restore(List<(Bar Bar, KeySignature Key)> shown) => shown.ForEach(item => item.Bar.KeySignature = item.Key);
}
