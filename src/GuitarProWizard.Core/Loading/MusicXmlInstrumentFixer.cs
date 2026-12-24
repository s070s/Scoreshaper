using AlphaTab.Model;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// alphaTab's MusicXML reader makes a drum hit of every note that names an instrument, also the pitched notes of a part with two instruments (flute and piccolo),
/// which would then play and save as very low wrong notes. An instrument with no drum sound (midi-unpitched, read as sound 0) is no drum, so those notes are
/// pitched notes again; their octave and tone are still right. Drum parts keep their drums, with or without a percussion clef.
/// </summary>
public static class MusicXmlInstrumentFixer
{
    private const int NoDrum = -1;

    public static void Fix(Score score, byte[] fileBytes)
    {
        if (!FileSignatures.IsMusicXml(fileBytes))
        {
            return;
        }

        bool isChanged = false;
        foreach (var track in score.Tracks)
        {
            isChanged |= GiveBackPitches(track);
        }

        if (isChanged)
        {
            // The ties are found again by pitch.
            score.Finish(ScoreReader.CreateAlphaTabSettings());
        }
    }

    /// <summary>True when a note of the track is a pitched note again.</summary>
    private static bool GiveBackPitches(Track track)
    {
        var pitched = track.Staves.Where(staff => !staff.IsPercussion)
            .SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes)
            .Where(note => PlaysNoDrum(track, note))
            .ToList();
        foreach (var note in pitched)
        {
            note.PercussionArticulation = NoDrum;
            note.TieOrigin = null;
            note.TieDestination = null;
        }

        if (pitched.Count > 0 && !Building.ScoreFacts.AllBeats(track).SelectMany(beat => beat.Notes).Any(note => note.IsPercussion))
        {
            track.PercussionArticulations.Clear();
        }

        return pitched.Count > 0;
    }

    private static bool PlaysNoDrum(Track track, Note note)
    {
        int index = (int)note.PercussionArticulation;
        return index >= 0 && index < track.PercussionArticulations.Count && track.PercussionArticulations[index].OutputMidiNumber == 0;
    }
}
