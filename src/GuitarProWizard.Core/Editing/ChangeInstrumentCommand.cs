using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// A fretted instrument the Change instrument window offers: its name, its General MIDI sound, its usual open strings (lowest string first; a short drone string comes
/// first, as in the tuning list) and its written shift (-12: written an octave above it sounds; the sound does not tell, as two instruments borrow a guitar sound).
/// </summary>
public sealed record InstrumentSetup(string Name, int Program, int[] LowToHigh, int WrittenShift)
{
    public override string ToString() => Name;
}

/// <summary>The instruments of the Change instrument window: guitar, bass, ukulele, banjo and mandolin, each with its usual strings and tuning.</summary>
public static class InstrumentSetups
{
    public static IReadOnlyList<InstrumentSetup> All { get; } =
    [
        new("Guitar", 25, [40, 45, 50, 55, 59, 64], -MusicLimits.SemitonesPerOctave),
        new("Bass", 33, [28, 33, 38, 43], -MusicLimits.SemitonesPerOctave),
        new("Ukulele", 24, [67, 60, 64, 69], 0),
        new("Banjo", 105, [67, 50, 55, 59, 62], -MusicLimits.SemitonesPerOctave),
        new("Mandolin", 25, [55, 62, 69, 76], 0),
    ];

    /// <summary>The instrument of a name of the list; null for a name that is not in it.</summary>
    public static InstrumentSetup? Find(string name) => All.FirstOrDefault(setup => setup.Name == name);
}

/// <summary>
/// Changes a stringed track to another instrument (<see cref="InstrumentSetups"/>): the sound, the number of strings and the tuning follow, and every note keeps its
/// pitch (frets and strings move, as Tuning with Keep the sound does). The capo stays, or is taken off when <c>resetCapo</c> is set (the instrument's defaults).
/// The staff takes the written octave of the instrument, and bars with the usual clef of the old one take the usual clef of the new one (bass: F, the others: G).
/// A note that cannot be played on the new strings, or lies outside the instrument's range, refuses the change with a plain sentence and nothing is changed.
/// One undo step.
/// </summary>
public sealed class ChangeInstrumentCommand(int trackIndex, InstrumentSetup setup, bool resetCapo) : IEditCommand, ICarriesMarks
{
    private const string GuitarName = "Guitar";
    private const string BassName = "Bass";

    private SetTuningCommand? tuning;
    private double oldProgram;
    private double oldShift;
    private List<(Automation Automation, double Value)> oldOwnSounds = [];
    private List<(Staff Staff, Tuning Tuning)> renamed = [];
    private List<(Bar Bar, Clef Clef, Ottavia Ottava)> oldClefs = [];

    public string Description => $"Change instrument to {setup.Name.ToLowerInvariant()}";

    public EditResult Apply(Score score)
    {
        tuning = null;
        oldClefs = [];
        string problem = ProblemOf(score);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var track = score.Tracks[trackIndex];
        var staff = track.Staves[0];
        int capo = resetCapo ? 0 : (int)staff.Capo;
        bool sameStrings = setup.LowToHigh.SequenceEqual(Tunings.LowToHigh(staff)) && capo == (int)staff.Capo;
        if (sameStrings && (int)track.PlaybackInfo.Program == setup.Program)
        {
            return EditResult.Refused($"This track is already a {setup.Name.ToLowerInvariant()}.");
        }

        (oldProgram, oldShift) = (track.PlaybackInfo.Program, staff.DisplayTranspositionPitch);
        bool writtenAtCapo = TrackLayout.ShowsShapes(staff);
        int startingSound = SetInstrumentCommand.StartingSound(track); // before the track's number changes
        bool wasBass = Tunings.IsBass(track);
        track.PlaybackInfo.Program = setup.Program; // before the strings move, so the tuning is named for the new instrument

        var changedBars = new List<int>();
        if (!sameStrings)
        {
            var command = new SetTuningCommand(trackIndex, setup.LowToHigh, capo, TuningKeep.Sound);
            var result = command.Apply(score);
            if (!result.Success)
            {
                track.PlaybackInfo.Program = oldProgram;
                return EditResult.Refused($"{SetTuningCommand.WithoutQuestion(result.Message)} Nothing was changed.");
            }

            tuning = command;
            changedBars.AddRange(result.ChangedBars);
        }

        // A staff written as played at the capo keeps showing the hand's shapes at the new instrument's written pitch.
        double shift = setup.WrittenShift + (writtenAtCapo ? capo : 0);
        SetInstrumentCommand.Set(track, setup.Program, shift);
        // Strings that moved were named by the tuning change above; strings that stay are named here.
        renamed = sameStrings ? TrackLayout.RenameTunings(track, wasBass) : [];
        // The marks of the track's own sound follow. This comes after the strings moved: the tuning can write bars out.
        oldOwnSounds = SetInstrumentCommand.OwnSoundMarks(track, startingSound).Select(sound => (sound, sound.Value)).ToList();
        oldOwnSounds.ForEach(old => old.Automation.Value = setup.Program);
        ChangeClefs(staff, UsualClef(wasBass), UsualClef(setup.Name == BassName));
        changedBars.AddRange(oldClefs.Select(old => (int)old.Bar.Index));
        return EditResult.Done([.. changedBars.Distinct()]);
    }

    private static Clef UsualClef(bool isBass) => isBass ? Clef.F4 : Clef.G2;

    /// <summary>Bars with the old usual clef take the new one, without an octave sign; a bar with any other clef was set on purpose and keeps it.</summary>
    private void ChangeClefs(Staff staff, Clef oldClef, Clef newClef)
    {
        oldClefs = oldClef == newClef ? [] : [.. staff.Bars.Where(bar => bar.Clef == oldClef).Select(bar => (bar, bar.Clef, bar.ClefOttava))];
        oldClefs.ForEach(old => (old.Bar.Clef, old.Bar.ClefOttava) = (newClef, Ottavia.Regular));
    }

    public void Undo(Score score)
    {
        oldClefs.ForEach(old => (old.Bar.Clef, old.Bar.ClefOttava) = (old.Clef, old.Ottava));
        oldOwnSounds.ForEach(old => old.Automation.Value = old.Value);
        tuning?.Undo(score);
        renamed.ForEach(old => old.Staff.StringTuning = old.Tuning);
        SetInstrumentCommand.Set(score.Tracks[trackIndex], oldProgram, oldShift);
    }

    /// <summary>Why the track cannot become the instrument, or "" when it can be tried.</summary>
    public string ProblemOf(Score score)
    {
        string problem = TrackLayout.CheckPitched(score, trackIndex);
        if (problem.Length > 0)
        {
            return problem;
        }

        var track = score.Tracks[trackIndex];
        if (!track.Staves[0].IsStringed)
        {
            return "This track has no strings, so it cannot become a guitar, bass, ukulele, banjo or mandolin.";
        }

        var family = InstrumentFamilies.OfProgram(setup.Program);
        problem = TrackLayout.CheckSound(family, setup.Program);
        if (problem.Length > 0)
        {
            return problem;
        }

        // The range of the new strings: a mandolin, say, reaches higher than a guitar does.
        int capo = resetCapo ? 0 : (int)track.Staves[0].Capo;
        var range = TrackRanges.Reaching(TrackRanges.OfFamily(family), setup.LowToHigh.Min() + capo, setup.LowToHigh.Max());
        var outside = TrackLayout.FirstOutside(track, range);
        return outside is null ? "" : RangeSentence(track, outside, range);
    }

    /// <summary>
    /// Why the range refuses the part. Guitar and bass lie an octave apart, so a part that changes between them also gets the way that works: the strings
    /// an octave away with the same frets, then the new sound, and the clef when the part still has the usual one of its old kind.
    /// </summary>
    private string RangeSentence(Track track, Note outside, PitchRange range)
    {
        int pitch = (int)outside.RealValue;
        bool isTooLow = pitch < range.Low;
        string kind = setup.Name.ToLowerInvariant();
        string refusal = $"This part lies too {(isTooLow ? "low" : "high")} for a {kind} (bar {outside.Beat.Voice.Bar.Index + 1} has {NoteNames.ToName(pitch)}, "
            + $"a {kind} goes from {NoteNames.ToName(range.Low)} to {NoteNames.ToName(range.High)}). Nothing was changed.";

        bool wasBass = Tunings.IsBass(track);
        bool becomesBass = setup.Name == BassName;
        if ((!becomesBass && setup.Name != GuitarName) || wasBass == becomesBass)
        {
            return refusal;
        }

        int shift = isTooLow ? MusicLimits.SemitonesPerOctave : -MusicLimits.SemitonesPerOctave;
        int[] strings = [.. Tunings.LowToHigh(track.Staves[0]).Select(open => open + shift)];
        if (strings.Any(open => open < MusicLimits.LowestMidiNumber || open > MusicLimits.HighestMidiNumber))
        {
            return refusal;
        }

        string way = $"{refusal} To play it an octave {(isTooLow ? "higher" : "lower")} on the same frets: open Tuning…, type the strings "
            + $"{string.Join(" ", strings.Select(NoteNames.ToName))}, choose Keep the frets and Apply, then choose a {kind} with Sound….";
        var usualClef = UsualClef(wasBass);
        return track.Staves[0].Bars[0].Clef == usualClef ? $"{way} Last, set Track clef… in the Bar menu to {(becomesBass ? "Bass" : "Treble")}." : way;
    }
}
