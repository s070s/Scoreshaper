using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// alphaTab's MusicXML reader counts every finger number the piano way, where 1 is the thumb. On any other sound 1 is the index finger and the thumb is
/// written t, so there the finger is taken from the file's own text.
/// </summary>
internal static class MusicXmlFingerFixer
{
    public static void Fix(List<(Note Note, string Finger)> fingers)
    {
        foreach (var (note, finger) in fingers)
        {
            var track = note.Beat.Voice.Bar.Staff.Track;
            if (InstrumentFamilies.CountsThumbAsOne((int)track.PlaybackInfo.Program) || FingerOf(finger) is not { } read)
            {
                continue;
            }

            note.LeftHandFinger = read;
        }
    }

    // A fifth finger has no sign on such a sound, so it goes; null keeps what the reader made of any other text.
    private static Fingers? FingerOf(string text) => text switch
    {
        "1" => Fingers.IndexFinger,
        "2" => Fingers.MiddleFinger,
        "3" => Fingers.AnnularFinger,
        "4" => Fingers.LittleFinger,
        "5" => Fingers.Unknown,
        "t" or "T" => Fingers.Thumb,
        _ => null,
    };
}
