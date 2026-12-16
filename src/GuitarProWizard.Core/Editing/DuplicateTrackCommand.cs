using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Duplicate track: a copy of the whole track goes right after it, named "… copy". It has the same sound, strings, capo, drum kit,
/// volume and pan, and every bar, voice and beat of the music (ties, tuplets, chord diagrams too), with new ids and its own MIDI
/// channels (a drum track stays on the drum channel). Refused when no MIDI channel is free. Undo takes the copy out again.
/// </summary>
public sealed class DuplicateTrackCommand(int trackIndex) : IEditCommand
{
    private const string CopyWord = " copy";

    private AddTrackCommand? add;

    public string Description => "Duplicate track";

    public EditResult Apply(Score score)
    {
        string problem = TrackLayout.CheckTrack(score, trackIndex);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var source = score.Tracks[trackIndex];
        int program = (int)source.PlaybackInfo.Program;
        var family = source.IsPercussion ? InstrumentFamily.Drums : InstrumentFamilies.OfProgram(program);
        add = new AddTrackCommand(family, program, source.Name + CopyWord);
        var adding = add.Apply(score);
        if (!adding.Success)
        {
            add = null;
            return adding;
        }

        var copy = score.Tracks[^1];
        CopyTrackSettings(source, copy);
        var copies = CopyMusic(score, source.Staves[0], copy.Staves[0]);
        NoteCommand.RenumberCopiedNotes(copies);
        var bars = copy.Staves[0].Bars.ToList();
        BarRules.Finish(bars);
        NoteCommand.RefreshBars(bars);

        // The copy goes right after the track it copies.
        var order = score.Tracks.Where(track => track != copy).ToList();
        order.Insert(trackIndex + 1, copy);
        TrackLayout.SetOrder(score, order);
        return EditResult.Done(bars.Select(bar => (int)bar.Index).ToList());
    }

    public void Undo(Score score)
    {
        add?.Undo(score);
        add = null;
    }

    /// <summary>The copy plays and reads like the source: strings, capo, written pitch, staves shown, drum kit, volume and pan.</summary>
    private static void CopyTrackSettings(Track source, Track copy)
    {
        var from = source.Staves[0];
        var to = copy.Staves[0];
        if (from.IsStringed)
        {
            to.StringTuning = new Tuning(from.StringTuning.Name, [.. from.StringTuning.Tunings], from.StringTuning.IsStandard);
            to.Capo = from.Capo;
        }

        to.DisplayTranspositionPitch = from.DisplayTranspositionPitch;
        to.ShowTablature = from.ShowTablature;
        to.ShowStandardNotation = from.ShowStandardNotation;
        copy.PlaybackInfo.Volume = source.PlaybackInfo.Volume;
        copy.PlaybackInfo.Balance = source.PlaybackInfo.Balance;
        if (source.IsPercussion)
        {
            // Drum notes name a place in the track's drum list, so the copy needs the same list.
            copy.PercussionArticulations.Clear();
            foreach (var articulation in source.PercussionArticulations)
            {
                copy.PercussionArticulations.Add(articulation);
            }
        }

        if (from.Chords is not null)
        {
            foreach (var (chordId, chord) in from.Chords)
            {
                to.AddChord(chordId, CopyChord(chord));
            }
        }
    }

    private static Chord CopyChord(Chord chord)
    {
        var copy = new Chord { Name = chord.Name, FirstFret = chord.FirstFret, ShowName = chord.ShowName, ShowDiagram = chord.ShowDiagram, ShowFingering = chord.ShowFingering };
        foreach (double fret in chord.Strings)
        {
            copy.Strings.Add(fret);
        }

        foreach (double fret in chord.BarreFrets)
        {
            copy.BarreFrets.Add(fret);
        }

        return copy;
    }

    /// <summary>Every voice of every bar gets copies of the source beats with new ids. Ties stay marked and are linked again when the bars are finished.</summary>
    internal static List<Beat> CopyMusic(Score score, Staff source, Staff target)
    {
        var copies = new List<Beat>();
        double nextVoiceId = Building.ScoreFacts.AllBars(score).SelectMany(bar => bar.Voices).Select(voice => voice.Id).DefaultIfEmpty(-1).Max() + 1;
        double nextBeatId = RhythmCommand.NextBeatId(target.Bars[0].Voices[0]);
        for (int barIndex = 0; barIndex < source.Bars.Count; barIndex++)
        {
            var from = source.Bars[barIndex];
            var to = target.Bars[barIndex];
            to.Clef = from.Clef;
            to.ClefOttava = from.ClefOttava;
            while (to.Voices.Count < from.Voices.Count)
            {
                to.AddVoice(new Voice { Id = nextVoiceId++ });
            }

            for (int voiceIndex = 0; voiceIndex < from.Voices.Count; voiceIndex++)
            {
                var voice = to.Voices[voiceIndex];
                voice.Beats.Clear();
                foreach (var beat in from.Voices[voiceIndex].Beats)
                {
                    var copy = BeatSnapshot.Copy(beat);
                    foreach (var note in copy.Notes)
                    {
                        note.TieOrigin = null;
                        note.TieDestination = null;
                    }

                    copy.Voice = voice;
                    copy.Id = nextBeatId++;
                    voice.Beats.Add(copy);
                    copy.Index = voice.Beats.Count - 1;
                    NoteCommand.NumberNotes(copy);
                    copies.Add(copy);
                }
            }
        }

        return copies;
    }
}
