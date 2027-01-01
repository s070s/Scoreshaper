using AlphaTab.Model;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// A .gp3, .gp4 or .gp5 file can give a struck note a sounding length of its own, longer or shorter than written, which alphaTab drops. The note
/// gets it as its exact length. Marks that give the length already (palm mute, staccato, let ring, dead, trill) are left to speak.
/// </summary>
internal static class OldOwnLengthFixer
{
    private const int SameAsWrittenTicks = 30;
    private const int QuarterTicks = 960;

    // The note values of versions 3 and 4: -2 whole, 0 quarter, 4 a 64th.
    private const int LongestValue = -2;
    private const int ShortestValue = 4;

    // No real note sounds this many times its written length.
    private const double LargestShare = 1000;

    public static void Fix(OldFileSong song)
    {
        var owned = song.Beats.SelectMany(beat => beat.Notes).Where(entry => entry.OwnLength is not null || entry.OwnShare is not null).ToList();
        if (owned.Count == 0)
        {
            return;
        }

        var starts = StartsOnStrings(owned.Select(entry => entry.Note.Beat.Voice.Bar.Staff).Distinct());
        foreach (var fileNote in owned.Where(entry => TakesItsOwnLength(entry.Note)))
        {
            Give(fileNote, starts);
        }
    }

    private static bool TakesItsOwnLength(Note note)
    {
        var staff = note.Beat.Voice.Bar.Staff;
        bool isOnDrums = staff.IsPercussion || DrumKitFixer.IsUnmarkedDrumTrack(staff.Track);
        // The number of a held note is about its first part, LengthTicks about the whole tie.
        bool isHeld = note.IsTieDestination || note.TieDestination is not null;
        bool hasLengthMark = note.IsPalmMute || note.IsStaccato || note.IsLetRing || note.IsDead || note.IsTrill;
        return !isOnDrums && !isHeld && !hasLengthMark && note.Beat.GraceType == GraceType.None;
    }

    private static Dictionary<(Staff Staff, double String), List<double>> StartsOnStrings(IEnumerable<Staff> staves) =>
        staves.SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes)
            .GroupBy(note => (note.Beat.Voice.Bar.Staff, note.String))
            .ToDictionary(group => group.Key, group => group.Select(note => note.Beat.AbsolutePlaybackStart).Order().ToList());

    private static void Give(OldFileNote fileNote, Dictionary<(Staff Staff, double String), List<double>> starts)
    {
        var note = fileNote.Note;
        double written = note.Beat.DisplayDuration;
        if (OwnTicks(fileNote, written) is not { } own)
        {
            return;
        }

        if (own > written)
        {
            double start = note.Beat.AbsolutePlaybackStart;
            var later = starts[(note.Beat.Voice.Bar.Staff, note.String)].Where(other => other > start);
            own = Math.Min(own, later.Select(other => other - start).DefaultIfEmpty(own).First());
        }

        if (Math.Abs(own - written) > SameAsWrittenTicks)
        {
            OldLoudnessFixer.AddLength(note, (int)Math.Round(own));
        }
    }

    /// <summary>The length the file names, or null when it names none that can be used.</summary>
    private static double? OwnTicks(OldFileNote fileNote, double written)
    {
        if (fileNote.OwnShare is { } share)
        {
            return share is > 0 and < LargestShare ? written * share : null;
        }

        var (value, tuplet) = fileNote.OwnLength!.Value;
        if (value is < LongestValue or > ShortestValue)
        {
            return null;
        }

        double plain = value < 0 ? QuarterTicks << -value : QuarterTicks >> value;
        var beat = fileNote.Note.Beat;
        int beatTuplet = Math.Max(1, (int)beat.TupletNumerator);
        // The two bytes hold no dot: the beat's own value means "as written" for a dotted beat.
        bool isDottedBeatItself = beat.Dots > 0 && plain == 4 * QuarterTicks / (int)beat.Duration && Math.Max(1, tuplet) == beatTuplet;
        return isDottedBeatItself ? null : plain * TupletFactor(tuplet);
    }

    // Three notes in the time of two, five to seven in the time of four, nine and more in the time of eight.
    private static double TupletFactor(int tuplet)
    {
        if (tuplet <= 1)
        {
            return 1;
        }

        int inTheTimeOf = 1;
        while (inTheTimeOf * 2 < tuplet)
        {
            inTheTimeOf *= 2;
        }

        return (double)inTheTimeOf / tuplet;
    }
}
