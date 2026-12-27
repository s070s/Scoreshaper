using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Duplicates;

/// <summary>
/// The music of a part written as one exact text, so the same part can be found in other songs. Every note's start,
/// length, pitch and (with Compare = Exact) techniques count, and so does each bar's time signature. With "Match
/// transposed" pitches are counted from the part's lowest note, with only "Match octave copies" from the octave of that
/// note, so the same riff in another key or octave gives the same text; drum notes keep their sound. The text is
/// stored as a SHA-256 hash, which keeps the report small and is never equal for different texts in practice.
/// </summary>
public static class PartFingerprint
{
    /// <summary>The instrument families of the tracks, for example "Guitars" or "Bass+Drums".</summary>
    public static string InstrumentKey(Score score, IReadOnlyList<int> trackIndexes) =>
        InstrumentKey(trackIndexes.Select(index => InstrumentFamilies.Of(score.Tracks[index])));

    /// <summary>The same words for families that are known already.</summary>
    public static string InstrumentKey(IEnumerable<InstrumentFamily> families) => string.Join("+", families.Distinct().Order());

    /// <param name="music">The part's tracks, read with the run's Compare setting.</param>
    /// <param name="bars">The part's source bars, in order.</param>
    public static string MusicKey(SongMusic music, IReadOnlyList<int> bars, Score score, MatchSettings match)
    {
        int pitchBase = PitchBase(music, bars, match);
        string meters = string.Join(" ", bars.Select(bar => Meter(score.MasterBars[bar])));
        // Tracks are sorted, so two guitars that swap parts between songs still give the same text.
        var trackTexts = music.TracksWithNotes(bars).Select(track => TrackText(track, bars, track.IsDrums ? 0 : pitchBase)).Order(StringComparer.Ordinal);
        string text = meters + "\n" + string.Join("\n", trackTexts);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    /// <summary>The pitch counted as 0: the lowest pitched note (transposed), its octave (octave copies), or none.</summary>
    private static int PitchBase(SongMusic music, IReadOnlyList<int> bars, MatchSettings match)
    {
        var pitches = music.Tracks.Where(track => !track.IsDrums)
            .SelectMany(track => bars.SelectMany(bar => track.Bars[bar].Notes))
            .Where(note => !note.IsMuted)
            .Select(note => note.Pitch).ToList();
        if (pitches.Count == 0 || !(match.TransposedCopiesMatch || match.OctaveCopiesMatch))
        {
            return 0;
        }

        int lowest = pitches.Min();
        if (match.TransposedCopiesMatch)
        {
            return lowest;
        }

        return lowest - lowest % MusicLimits.SemitonesPerOctave;
    }

    private static string Meter(MasterBar masterBar) => $"{masterBar.TimeSignatureNumerator}/{masterBar.TimeSignatureDenominator}";

    private static string TrackText(TrackMusic track, IReadOnlyList<int> bars, int pitchBase)
    {
        var text = new StringBuilder(track.IsDrums ? "drums" : "notes");
        for (int position = 0; position < bars.Count; position++)
        {
            // Where the part is cut, a note held over from the bar before is struck, so it is like a struck note.
            bool isCutHere = PartFixer.StartsAfterGap(bars, position);
            text.Append('|');
            foreach (var note in track.Bars[bars[position]].Notes)
            {
                string technique = isCutHere ? note.Technique.Replace(MusicReader.HeldOverMark, "", StringComparison.Ordinal) : note.Technique;
                text.Append(CultureInfo.InvariantCulture, $"{note.Start},{note.Duration},{PitchText(note, pitchBase)},{technique};");
            }
        }

        return text.ToString();
    }

    /// <summary>"x" for a muted hit, which has no pitch to count from the base.</summary>
    private static string PitchText(NoteEvent note, int pitchBase) =>
        note.IsMuted ? "x" : (note.Pitch - pitchBase).ToString(CultureInfo.InvariantCulture);
}
