using System.Collections.Concurrent;

namespace GuitarProWizard.Core.Playback;

/// <summary>
/// Many electronic kits send their own numbers for a hi-hat hit on its edge: 22 closed and 26 open. A drum track without a drum of such a number
/// takes the closed (42) or open (46) hi-hat for it (R7-U05-002). The default value moves nothing.
/// </summary>
public readonly record struct HiHatEdgeKeys(bool MovesClosed, bool MovesOpen)
{
    public const int ClosedEdge = 22;
    public const int OpenEdge = 26;
    private const int ClosedHiHat = 42;
    private const int OpenHiHat = 46;

    /// <summary>The drum number the track takes for the played key.</summary>
    public int DrumFor(int key) => key switch
    {
        ClosedEdge when MovesClosed => ClosedHiHat,
        OpenEdge when MovesOpen => OpenHiHat,
        _ => key,
    };
}

/// <summary>
/// Gives each played key the number the track takes for it, before anything hears or records it. A key let go gets the number it was struck with,
/// also when the track changed meanwhile. Safe to call from several driver threads.
/// </summary>
public sealed class HiHatEdgeKeyTranslator
{
    private readonly ConcurrentDictionary<(string Device, int Channel, int Key), int> movedKeys = new();

    public MidiInputEvent Translate(MidiInputEvent played, HiHatEdgeKeys edges)
    {
        var place = (played.DeviceName, played.Channel, played.Key);
        if (played.Kind == MidiInputKind.NoteOff)
        {
            return movedKeys.TryRemove(place, out int struckAs) ? played with { Key = struckAs } : played;
        }

        if (played.Kind != MidiInputKind.NoteOn)
        {
            return played;
        }

        int drum = edges.DrumFor(played.Key);
        if (drum == played.Key)
        {
            movedKeys.TryRemove(place, out _);
            return played;
        }

        movedKeys[place] = drum;
        return played with { Key = drum };
    }
}
