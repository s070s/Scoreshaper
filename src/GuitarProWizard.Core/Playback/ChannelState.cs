namespace GuitarProWizard.Core.Playback;

/// <summary>
/// What the channels are set to at a place in the song: instrument, controllers, bend and pressure. Playing from the middle
/// of a song first sends these (the "chase"), so the notes sound as they would after playing from the start: the right
/// instrument, volume, pan, sustain and bend. Notes are never chased; a note that started before the place stays silent.
/// </summary>
public static class ChannelState
{
    /// <summary>
    /// Controllers whose order matters, not only their last value: registered and non-registered parameter numbers
    /// (101/100, 99/98) choose what the data entry controllers (6, 38, 96, 97) change, such as the bend range.
    /// </summary>
    private static readonly HashSet<int> ParameterControllers = [6, 38, 96, 97, 98, 99, 100, 101];

    /// <summary>
    /// The settings messages before the message at <paramref name="index"/> (from <see cref="SoundTimeline.IndexAt"/>), in
    /// song order: the last value of each controller (every parameter-number message, in order), the last instrument, bend
    /// and pressure of each channel. Their times are those of the song; the engine sends them all at once before it starts.
    /// Messages that <paramref name="isLeftOut"/> names count as not there.
    /// </summary>
    public static IReadOnlyList<SoundEvent> ChaseBefore(SoundTimeline timeline, int index, Func<SoundEvent, bool>? isLeftOut = null)
    {
        var lastOf = new Dictionary<(int Status, int Controller), int>();
        int end = Math.Clamp(index, 0, timeline.Events.Count);
        for (int position = 0; position < end; position++)
        {
            var message = timeline.Events[position];
            if (KeyOf(message) is { } key && isLeftOut?.Invoke(message) != true)
            {
                lastOf[key] = position;
            }
        }

        var kept = new List<SoundEvent>();
        for (int position = 0; position < end; position++)
        {
            var message = timeline.Events[position];
            bool isKept = KeyOf(message) is { } key && isLeftOut?.Invoke(message) != true && (lastOf[key] == position || IsParameterMessage(message));
            if (isKept)
            {
                kept.Add(message);
            }
        }

        return kept;
    }

    private static bool IsParameterMessage(SoundEvent message) => message.Kind == SoundEvent.ControllerKind && ParameterControllers.Contains(message.Data1);

    /// <summary>The setting a message changes (one per channel for instrument, bend and pressure; one per controller); null for notes.</summary>
    private static (int Status, int Controller)? KeyOf(SoundEvent message) => message.Kind switch
    {
        SoundEvent.ControllerKind => (message.Status, message.Data1),
        SoundEvent.ProgramKind or SoundEvent.PitchBendKind or SoundEvent.ChannelPressureKind => (message.Status, -1),
        _ => null,
    };
}
