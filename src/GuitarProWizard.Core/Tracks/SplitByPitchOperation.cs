using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Tracks;

/// <summary>
/// Split by pitch: each matching track becomes one track per pitch range. Each note goes to the range holding
/// its sounding pitch (drums: drum sound number); strings and frets are kept; beats left without notes become rests,
/// or get the held part of a note that still rings over them (<see cref="RingingNotes"/>).
/// A range without notes gets no track (a warning says so); tracks that share a name are numbered ("Guitar 1 (Low)").
/// </summary>
internal sealed class SplitByPitchOperation : ITrackOperation
{
    public string Validate(TrackOperationSettings settings)
    {
        if (!TryGetRanges(settings, out _, out string error))
        {
            return error;
        }

        return TrackListEditor.RuleProblem(settings.Rule);
    }

    public void Apply(Score score, TrackOperationSettings settings, List<string> warnings)
    {
        var selected = TrackListEditor.SelectTracks(score, settings, warnings);
        if (selected.Count == 0)
        {
            return;
        }

        TryGetRanges(settings, out var ranges, out _);
        var baseNames = TrackListEditor.BaseNames(score, selected, settings.Kind, warnings);

        // One full-score copy per range gives each range its own independent track copies.
        var copiedScores = ranges.Select(_ => ScoreCopier.DeepCopy(score)).ToList();
        var tracks = new List<Track>();
        var made = new List<Track>();
        for (int trackIndex = 0; trackIndex < score.Tracks.Count; trackIndex++)
        {
            if (!selected.Contains(trackIndex))
            {
                tracks.Add(score.Tracks[trackIndex]);
                continue;
            }

            if (!HasNotes(score.Tracks[trackIndex]))
            {
                // A track without any notes has nothing to split: keep it as it was.
                warnings.Add($"{TrackOperationNames.Of(settings.Kind)}: \"{score.Tracks[trackIndex].Name}\" has no notes, so it was not split.");
                tracks.Add(score.Tracks[trackIndex]);
                continue;
            }

            var rangeTracks = new List<Track>();
            int droppedJoins = 0;
            for (int rangeIndex = 0; rangeIndex < ranges.Count; rangeIndex++)
            {
                var rangeTrack = copiedScores[rangeIndex].Tracks[trackIndex];
                droppedJoins += BuildRangeTrack(rangeTrack, ranges, rangeIndex, baseNames[trackIndex]);
                if (HasNotes(rangeTrack))
                {
                    rangeTracks.Add(rangeTrack);
                    continue;
                }

                warnings.Add($"{TrackOperationNames.Of(settings.Kind)}: no notes in the {ranges[rangeIndex].Label} range of \"{baseNames[trackIndex]}\", so there is no \"{rangeTrack.Name}\" track.");
            }

            tracks.AddRange(rangeTracks);
            made.AddRange(rangeTracks);
            if (droppedJoins > 0)
            {
                warnings.Add($"{TrackOperationNames.Of(settings.Kind)}: \"{baseNames[trackIndex]}\": {LooseJoins.Sentence(droppedJoins)}");
            }
        }

        TrackLayout.TellShortNamesApart(made, tracks);
        TrackListEditor.SetTracks(score, tracks, settings.Kind);
    }

    /// <summary>Ranges win over the split note when both are set.</summary>
    private static bool TryGetRanges(TrackOperationSettings settings, out List<PitchRange> ranges, out string error)
    {
        if (!string.IsNullOrWhiteSpace(settings.PitchRanges))
        {
            return PitchRanges.TryParse(settings.PitchRanges, out ranges, out error);
        }

        if (!NoteNames.TryParse(settings.SplitNote, out int splitPitch))
        {
            ranges = [];
            error = $"\"{settings.SplitNote}\" is not a note name. Use names like C4, F#2 or Bb3.";
            return false;
        }

        ranges = PitchRanges.FromSplitNote(splitPitch);
        error = "";
        return true;
    }

    private static bool HasNotes(Track track) => Building.ScoreFacts.AllBeats(track).Any(beat => beat.Notes.Count > 0);

    /// <summary>Leaves the notes of one range on the track and gives back how many hammer-ons and slides lost their next note.</summary>
    private static int BuildRangeTrack(Track track, List<PitchRange> ranges, int rangeIndex, string baseName)
    {
        string name = track.Name ?? "";
        var ringing = RingingNotes.Take(track.Staves);
        // Read before any note goes: a hammer-on or slide may lead to a note of another range.
        var joins = Building.ScoreFacts.AllBeats(track)
            .SelectMany(beat => beat.Notes)
            .Where(note => LooseJoins.TargetOf(note) is not null)
            .Select(note => (From: note, To: LooseJoins.TargetOf(note)!))
            .ToList();
        foreach (var beat in Building.ScoreFacts.AllBeats(track))
        {
            KeepNotesInRange(beat, ranges, rangeIndex, name);
        }

        // Before the song is finished again: alphaTab would join a mark without its link to the next note on the string.
        int droppedJoins = LooseJoins.TakeOff(joins);
        // A grace note whose notes all went to another range is only an empty place.
        foreach (var staff in track.Staves)
        {
            EmptyGraceBeats.Drop(staff);
        }

        ringing.HoldOn(track.Score);
        TrackLayout.SetName(track, $"{baseName} ({ranges[rangeIndex].Label})");
        return droppedJoins;
    }

    private static void KeepNotesInRange(Beat beat, List<PitchRange> ranges, int rangeIndex, string trackName)
    {
        bool hadNotes = beat.Notes.Count > 0;
        // Copy the list first because removing notes changes beat.Notes.
        foreach (var note in beat.Notes.ToList())
        {
            // A held note goes where the first note of its tie goes, whatever kind of harmonic it has itself.
            int pitch = DrumSounds.SoundingPitch(MusicReader.TieStart(note));
            int noteRange = PitchRanges.FindRange(ranges, pitch);
            if (noteRange < 0)
            {
                int barNumber = (int)beat.Voice.Bar.Index + 1;
                throw new TrackOperationException(
                    $"{TrackOperationNames.Of(TrackOperationKind.SplitByPitch)}: note {NoteNames.ToName(pitch)} in bar {barNumber} of \"{trackName}\" is outside every note range.", barNumber: barNumber);
            }

            if (noteRange != rangeIndex)
            {
                beat.RemoveNote(note);
            }
        }

        if (hadNotes && beat.Notes.Count == 0)
        {
            BeatEffects.ClearNoteMarks(beat);
        }
    }
}

/// <summary>
/// Let ring over beats that a split empties: alphaTab ends the ring at a beat without notes, so the ringing note is written again there as a held
/// note. <see cref="Take"/> reads the song before any note goes; <see cref="HoldOn"/> writes after the notes and the empty grace places are gone.
/// Never over the bar line: the ring ends after one bar length, and a part cut out there would strike the held note again.
/// </summary>
internal sealed class RingingNotes
{
    private readonly List<(Note Note, List<Beat> RingsOver)> ringing = [];

    public static RingingNotes Take(IEnumerable<Staff> staves)
    {
        var found = new RingingNotes();
        var beats = staves.Where(staff => !staff.IsPercussion).SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats);
        // A note with held parts ends with the last of them, so only a note without any rings on.
        foreach (var note in beats.SelectMany(beat => beat.Notes).Where(note => CanRing(note) && note.TieDestination is null))
        {
            var ringsOver = note.Beat.Voice.Beats.Skip((int)note.Beat.Index + 1)
                .TakeWhile(beat => beat.Notes.Count > 0 && !beat.Notes.Any(other => IsSamePlace(other, note)));
            found.ringing.Add((note, [.. ringsOver]));
        }

        return found;
    }

    /// <summary>A struck note with let ring that really goes on sounding: muted, short, bent, slid and hammered notes do not.</summary>
    public static bool CanRing(Note note) =>
        note.IsLetRing && !note.IsTieDestination && note.Beat.GraceType == GraceType.None && !note.IsDead && !note.IsPalmMute && !note.IsStaccato
        && !note.HasBend && note.SlideInType == SlideInType.None && note.SlideOutType == SlideOutType.None && !note.IsHammerPullOrigin;

    /// <summary>The same string, or the same pitch in a staff without strings: such a note ends the ring of the other.</summary>
    public static bool IsSamePlace(Note first, Note second) =>
        second.Beat.Voice.Bar.Staff.IsStringed ? first.String == second.String : first.RealValue == second.RealValue;

    public void HoldOn(Score score)
    {
        // All are judged before any is written: a beat that one held note fills must still count as emptied for the next.
        var wanted = ringing.Where(entry => entry.Note.Beat.Notes.Contains(entry.Note))
            .Select(entry => (entry.Note, Beats: StillRingsOver(entry.RingsOver)))
            .Where(entry => entry.Beats.Any(beat => beat.Notes.Count == 0))
            .ToList();
        var ids = new IdSource(score).ScanNow();
        foreach (var (note, beats) in wanted)
        {
            foreach (var beat in beats)
            {
                beat.AddNote(HeldPart(note, ids.TakeNoteId()));
                NoteCommand.NumberNotes(beat);
            }
        }
    }

    /// <summary>Without the grace places that are gone, and only up to a grace place that still has a note.</summary>
    private static List<Beat> StillRingsOver(List<Beat> beats) =>
        [.. beats.Where(beat => beat.Voice.Beats.Contains(beat)).TakeWhile(beat => beat.GraceType == GraceType.None)];

    private static Note HeldPart(Note note, double id)
    {
        var held = new Note
        {
            Id = id,
            IsTieDestination = true,
            IsLetRing = true,
            HarmonicType = note.HarmonicType,
            HarmonicValue = note.HarmonicValue,
        };
        if (note.Beat.Voice.Bar.Staff.IsStringed)
        {
            held.String = note.String;
            held.Fret = note.Fret;
            return held;
        }

        held.Octave = note.Octave;
        held.Tone = note.Tone;
        held.AccidentalMode = note.AccidentalMode;
        return held;
    }
}
