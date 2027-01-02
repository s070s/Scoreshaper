using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Duplicate track: a copy of the whole track goes right after it, named "… copy" ("… copy 2" when that name is taken). It has the same sound, strings, capo, drum kit,
/// volume and pan, and every staff, bar, voice and beat of the music (ties, tuplets, chord diagrams, pedal marks too), with new ids and its own MIDI
/// channels (a drum track stays on the drum channel). Refused when no MIDI channel is free. Undo takes the copy out again.
/// </summary>
public sealed class DuplicateTrackCommand(int trackIndex) : IEditCommand, ICarriesMarks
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
        add = new AddTrackCommand(family, program, AddTrackChoices.FreeName(score, source.Name + CopyWord));
        var adding = add.Apply(score);
        if (!adding.Success)
        {
            add = null;
            return adding;
        }

        var copy = score.Tracks[^1];
        AddMissingStaves(score, source, copy, family);
        CopyTrackSettings(source, copy);
        var copies = new List<Beat>();
        foreach (var (from, to) in source.Staves.Zip(copy.Staves))
        {
            copies.AddRange(CopyMusic(score, from, to));
            foreach (var (fromBar, toBar) in from.Bars.Zip(to.Bars))
            {
                BarContent.Copy(fromBar, toBar);
            }
        }

        NoteCommand.RenumberCopiedNotes(copies, new IdSource(score));
        var bars = copy.Staves.SelectMany(staff => staff.Bars).ToList();
        BarRules.Finish(bars);
        NoteCommand.RefreshBars(bars);

        // The copy goes right after the track it copies.
        var order = score.Tracks.Where(track => track != copy).ToList();
        order.Insert(trackIndex + 1, copy);
        TrackLayout.SetOrder(score, order);
        return EditResult.Done(bars.Select(bar => (int)bar.Index).Distinct().ToList());
    }

    public void Undo(Score score)
    {
        add?.Undo(score);
        add = null;
    }

    /// <summary>A new track has one staff; a piano track may have two.</summary>
    private static void AddMissingStaves(Score score, Track source, Track copy, InstrumentFamily family)
    {
        while (copy.Staves.Count < source.Staves.Count)
        {
            var staff = new Staff();
            copy.AddStaff(staff);
            TrackLayout.AddBars(score, staff, family);
        }
    }

    /// <summary>The copy plays and reads like the source: colour, drum kit, volume, pan and what each staff is set to.</summary>
    private static void CopyTrackSettings(Track source, Track copy)
    {
        foreach (var (from, to) in source.Staves.Zip(copy.Staves))
        {
            CopyStaffSettings(from, to);
        }

        copy.Color = source.Color;
        copy.PlaybackInfo.Volume = source.PlaybackInfo.Volume;
        copy.PlaybackInfo.Balance = source.PlaybackInfo.Balance;
        TrackOwnLevels.HandOver(source, copy);
        KeyswitchMaps.Set(copy, KeyswitchMaps.Of(source));
        TrackRanges.Set(copy, TrackRanges.Custom(source));
        if (source.IsPercussion)
        {
            // Drum notes name a place in the track's drum list, so the copy needs the same list.
            copy.PercussionArticulations.Clear();
            foreach (var articulation in source.PercussionArticulations)
            {
                copy.PercussionArticulations.Add(articulation);
            }
        }
    }

    /// <summary>Strings, capo, written pitch, staves shown and chord diagrams.</summary>
    private static void CopyStaffSettings(Staff from, Staff to)
    {
        to.IsPercussion = from.IsPercussion;
        to.TranspositionPitch = from.TranspositionPitch;
        to.DisplayTranspositionPitch = from.DisplayTranspositionPitch;
        CopyShownStaves(from, to);
        CopyStrings(from, to);
        if (from.Chords is not null)
        {
            foreach (var (chordId, chord) in from.Chords)
            {
                to.AddChord(chordId, CopyChord(chord));
            }
        }
    }

    /// <summary>Which of tab and standard notation the staff shows.</summary>
    internal static void CopyShownStaves(Staff from, Staff to)
    {
        to.ShowTablature = from.ShowTablature;
        to.ShowStandardNotation = from.ShowStandardNotation;
    }

    /// <summary>The clef of a bar and the octave sign on it.</summary>
    internal static void CopyClef(Bar from, Bar to)
    {
        to.Clef = from.Clef;
        to.ClefOttava = from.ClefOttava;
    }

    /// <summary>
    /// The new staff gets the strings and capo of the source. A source without strings stays without strings and tab: its notes name no string, so a copy
    /// with strings could not be edited.
    /// </summary>
    internal static void CopyStrings(Staff from, Staff to)
    {
        if (!from.IsStringed)
        {
            to.StringTuning = new Tuning(string.Empty, [], false);
            to.Capo = 0;
            to.ShowTablature = false;
            return;
        }

        to.StringTuning = new Tuning(from.StringTuning.Name, [.. from.StringTuning.Tunings], from.StringTuning.IsStandard);
        to.Capo = from.Capo;
    }

    internal static Chord CopyChord(Chord chord)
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

    /// <summary>
    /// Takes off what is written once for a moment of a track: chord name, text and lyrics. For a copied beat that stands beside its source in another staff.
    /// </summary>
    internal static void RemoveBeatWords(Beat beat)
    {
        beat.ChordId = null;
        beat.Text = null;
        beat.Lyrics = null;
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
            // A bar with the percent sign has no notes of its own: without the sign the copy would be silent there.
            to.SimileMark = from.SimileMark;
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
