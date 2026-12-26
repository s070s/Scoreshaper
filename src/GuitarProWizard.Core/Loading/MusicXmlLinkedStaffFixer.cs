using AlphaTab.Model;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// Score programs write a notes staff with a linked tab staff as two staves of one part, which alphaTab takes for two hands: every note is in the song twice.
/// When both staves hold the same music, the tab staff is kept, shows notes too and takes over what stands only on the notes staff.
/// </summary>
internal static class MusicXmlLinkedStaffFixer
{
    private const double TickTolerance = 2;

    private readonly record struct Sounded(int Start, int Length, int Pitch);

    public static void Fix(Score score)
    {
        bool hasChanged = false;
        foreach (var track in score.Tracks.Where(IsLinkedPair))
        {
            Join(track);
            hasChanged = true;
        }

        if (hasChanged)
        {
            score.Finish(ScoreReader.CreateAlphaTabSettings());
        }
    }

    private static bool IsLinkedPair(Track track)
    {
        if (track.Staves.Count != 2 || track.Staves.Any(staff => staff.IsPercussion) || track.Staves.Count(staff => staff.IsStringed) != 1)
        {
            return false;
        }

        var first = track.Staves[0];
        var second = track.Staves[1];
        return first.Bars.Count == second.Bars.Count && first.Bars.Any(bar => NotesOf(bar).Count > 0)
            && first.Bars.Zip(second.Bars).All(pair => NotesOf(pair.First).SequenceEqual(NotesOf(pair.Second)));
    }

    private static List<Sounded> NotesOf(Bar bar) => bar.Voices.SelectMany(voice => voice.Beats)
        .SelectMany(beat => beat.Notes.Select(note => new Sounded((int)Math.Round(beat.DisplayStart), (int)Math.Round(beat.DisplayDuration), (int)note.RealValue)))
        .OrderBy(note => note.Start).ThenBy(note => note.Pitch).ThenBy(note => note.Length)
        .ToList();

    private static void Join(Track track)
    {
        var tab = track.Staves[0].IsStringed ? track.Staves[0] : track.Staves[1];
        var other = track.Staves[0].IsStringed ? track.Staves[1] : track.Staves[0];
        foreach (var (kept, removed) in tab.Bars.Zip(other.Bars))
        {
            TakeOver(kept, removed);
        }

        tab.ShowStandardNotation = true;
        tab.DisplayTranspositionPitch = other.DisplayTranspositionPitch;
        track.Staves.Remove(other);
        tab.Index = 0;
    }

    private static void TakeOver(Bar kept, Bar removed)
    {
        kept.Clef = removed.Clef;
        kept.ClefOttava = removed.ClefOttava;
        kept.KeySignature = removed.KeySignature;
        kept.KeySignatureType = removed.KeySignatureType;
        if (kept.SustainPedals.Count == 0)
        {
            foreach (var pedal in removed.SustainPedals)
            {
                kept.SustainPedals.Add(pedal);
            }
        }

        var keptBeats = kept.Voices.SelectMany(voice => voice.Beats).Where(beat => !beat.IsEmpty).OrderBy(beat => beat.DisplayStart).ToList();
        foreach (var beat in removed.Voices.SelectMany(voice => voice.Beats).Where(beat => !beat.IsEmpty))
        {
            // The beat at the same place; a rest of the removed staff may have none, then the beat that sounds there.
            var target = keptBeats.Find(other => Math.Abs(other.DisplayStart - beat.DisplayStart) < TickTolerance)
                ?? keptBeats.LastOrDefault(other => other.DisplayStart < beat.DisplayStart);
            if (target is not null)
            {
                TakeOver(target, beat);
            }
        }
    }

    private static void TakeOver(Beat kept, Beat removed)
    {
        kept.Text ??= removed.Text;
        kept.Lyrics ??= removed.Lyrics;
        if (kept.ChordId is null && removed.Chord is { } chord)
        {
            var staff = kept.Voice.Bar.Staff;
            if (!staff.HasChord(removed.ChordId!))
            {
                staff.AddChord(removed.ChordId!, chord);
            }

            kept.ChordId = removed.ChordId;
        }

        // alphaTab keeps one loudness for the whole text of the file, so the beat read later has the newer one.
        if (removed.Id > kept.Id)
        {
            kept.Dynamics = removed.Dynamics;
        }

        if (kept.Crescendo == CrescendoType.None)
        {
            kept.Crescendo = removed.Crescendo;
        }
    }
}
