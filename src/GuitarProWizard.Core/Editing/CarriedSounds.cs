using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The instrument, volume and pan in force where deleted bars ended, written on the first heard beat of the bar that follows them. A bar that becomes the
/// first one takes the instrument as the track's own sound; a later one also gets the sound's name above it. Kept for undo.
/// </summary>
internal sealed class CarriedSounds
{
    private readonly List<Action<Score>> undoSteps = [];

    /// <summary>Per track, the sound changes in force when the bar starts.</summary>
    public static List<Dictionary<AutomationType, double>> Read(Score score, int barIndex) =>
        [.. score.Tracks.Select(track => SoundCarrier.ReadSoundsAtBarStarts(track)[barIndex])];

    /// <summary>
    /// Per track, the sounds a copy of the bar at <paramref name="barIndex"/> starts with when it stands at <paramref name="copyIndex"/>. A sound that is
    /// first changed between the two bars is the track's own sound at the first one.
    /// </summary>
    public static List<Dictionary<AutomationType, double>> ReadForCopy(Score score, int barIndex, int copyIndex)
    {
        var sounds = Read(score, barIndex);
        var atCopy = Read(score, copyIndex);
        for (int trackIndex = 0; trackIndex < score.Tracks.Count; trackIndex++)
        {
            foreach (var type in atCopy[trackIndex].Keys)
            {
                sounds[trackIndex].TryAdd(type, OwnSoundOf(score.Tracks[trackIndex], type));
            }
        }

        return sounds;
    }

    private static double OwnSoundOf(Track track, AutomationType type) => type switch
    {
        AutomationType.Instrument => track.PlaybackInfo.Program,
        AutomationType.Volume => track.PlaybackInfo.Volume,
        _ => track.PlaybackInfo.Balance,
    };

    /// <summary>Call after the cut, with the sounds <see cref="Read"/> gave before it for the bar that is now at <paramref name="barIndex"/>.</summary>
    public static CarriedSounds Carry(Score score, int barIndex, List<Dictionary<AutomationType, double>> before)
    {
        var carried = new CarriedSounds();
        // Before the first bar nothing is in force: the track plays its own sound.
        var after = barIndex == 0 ? [.. score.Tracks.Select(_ => new Dictionary<AutomationType, double>())] : Read(score, barIndex);
        for (int trackIndex = 0; trackIndex < score.Tracks.Count; trackIndex++)
        {
            var changed = before[trackIndex].Where(sound => !after[trackIndex].TryGetValue(sound.Key, out double value) || value != sound.Value);
            foreach (var (type, value) in changed.ToList())
            {
                carried.Put(score.Tracks[trackIndex], barIndex, type, value);
            }
        }

        return carried;
    }

    public void Undo(Score score) => undoSteps.ForEach(step => step(score));

    private void Put(Track track, int barIndex, AutomationType type, double value)
    {
        bool isInstrument = type == AutomationType.Instrument;
        var beat = HeardBeat(track.Staves[0].Bars[barIndex]);
        if (beat is null || (isInstrument && track.Staves[0].IsPercussion))
        {
            return;
        }

        var own = beat.Automations.FirstOrDefault(automation => automation.Type == type && !SoundCarrier.IsEmptyInstrumentChange(automation));
        if (isInstrument && barIndex == 0)
        {
            SetTrackSound(track, (int)(own?.Value ?? value));
        }

        if (own is not null)
        {
            return;
        }

        var added = new Automation { Type = type, Value = value, RatioPosition = 0, IsLinear = false };
        beat.Automations.Add(added);
        undoSteps.Add(_ => beat.Automations.Remove(added));
        if (isInstrument && barIndex > 0 && string.IsNullOrEmpty(beat.Text))
        {
            string? oldText = beat.Text;
            beat.Text = InstrumentFamilies.SoundName((int)value);
            undoSteps.Add(_ => beat.Text = oldText);
        }
    }

    /// <summary>The first beat of the first voice of the bar that is not empty: a change on an unused voice is never played.</summary>
    private static Beat? HeardBeat(Bar bar) => bar.Voices.FirstOrDefault(voice => !voice.IsEmpty)?.Beats.FirstOrDefault();

    private void SetTrackSound(Track track, int program)
    {
        int oldProgram = (int)track.PlaybackInfo.Program;
        if (program == oldProgram)
        {
            return;
        }

        double oldShift = track.Staves[0].DisplayTranspositionPitch;
        // Guitar and bass are written an octave above they sound, so the staff moves by that octave (as ChangeSoundCommand does).
        SetInstrumentCommand.Set(track, program, oldShift + TrackLayout.DisplayShift(program) - TrackLayout.DisplayShift(oldProgram));
        undoSteps.Add(_ => SetInstrumentCommand.Set(track, oldProgram, oldShift));
    }
}
