using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Core.Editing.PianoRoll;

public enum MidiNoticeKind
{
    Found,
    Unplugged,
    SwitchedOff,
}

/// <summary>News about the MIDI keyboards: the sentence, what happened and which keyboards it names.</summary>
public sealed record MidiNotice(string Text, MidiNoticeKind Kind, IReadOnlyList<string> Keyboards)
{
    /// <summary>A keyboard that is gone is a problem; a found one is good news.</summary>
    public bool IsProblem => Kind != MidiNoticeKind.Found;

    /// <summary>One sentence for all the keyboards one look found; only those that are off are to be switched on.</summary>
    public static MidiNotice Found(IReadOnlyList<string> keyboards, IReadOnlyList<string> off)
    {
        string text = FoundWords(keyboards);
        if (off.Count > 0)
        {
            string which = off.Count == keyboards.Count ? ItOrThem(off) : Listed(off);
            text = $"{text} Turn {(off.Count == keyboards.Count ? $"{which} on" : $"on {which}")} in All settings, MIDI input.";
        }

        return new MidiNotice(text, MidiNoticeKind.Found, keyboards);
    }

    public static MidiNotice Unplugged(string keyboard) => new(MidiInputDeviceList.LostSentence(keyboard), MidiNoticeKind.Unplugged, [keyboard]);

    public static MidiNotice SwitchedOff(string keyboard) => new(MidiInputDeviceList.SwitchedOffSentence(keyboard), MidiNoticeKind.SwitchedOff, [keyboard]);

    /// <summary>
    /// Whether the Editor writes this notice on its line: a problem always; good news only on an empty line or over the line that says one of
    /// these keyboards was unplugged, which is no longer true.
    /// </summary>
    public bool IsWrittenOver(string shownLine) =>
        IsProblem || shownLine.Length == 0 || Keyboards.Any(keyboard => shownLine == MidiInputDeviceList.LostSentence(keyboard));

    internal static string FoundWords(IReadOnlyList<string> keyboards) =>
        $"MIDI {(keyboards.Count == 1 ? "keyboard" : "keyboards")} found: {Listed(keyboards)}.";

    internal static string ItOrThem(IReadOnlyList<string> keyboards) => keyboards.Count == 1 ? "it" : "them";

    internal static string Listed(IReadOnlyList<string> names) =>
        names.Count == 1 ? names[0] : $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}";
}

/// <summary>A loss that Windows' close message told already is not told again by the looks that follow.</summary>
public sealed class MidiLossReports
{
    // Windows may list a closed keyboard for one more look: the one made at once and the one of the timer.
    private const int LooksThatMayStillList = 2;

    private readonly Dictionary<string, int> looksLeft = new(StringComparer.OrdinalIgnoreCase);

    public void ToldByClosing(string keyboard) => looksLeft[keyboard] = LooksThatMayStillList;

    /// <summary>Asked when a look misses the keyboard: false when this loss was told already.</summary>
    public bool IsNews(string keyboard) => !looksLeft.Remove(keyboard);

    /// <summary>After a look: a keyboard that stays listed is back, so its next loss is news again.</summary>
    public void Listed(IReadOnlyList<string> keyboards)
    {
        foreach (string keyboard in keyboards.Where(looksLeft.ContainsKey))
        {
            looksLeft[keyboard]--;
            if (looksLeft[keyboard] == 0)
            {
                looksLeft.Remove(keyboard);
            }
        }
    }
}

/// <summary>The line of the MIDI input page under the keyboards: worked out again at each change, so it never says what is not so any more.</summary>
public sealed class MidiPageLine
{
    private MidiNotice? notice;
    private bool wasGone;

    public void Tell(MidiNotice news)
    {
        notice = news;
        wasGone = false;
    }

    /// <summary>The line for the keyboards as they are now; "" when there is nothing left to say.</summary>
    public string For(IReadOnlyList<MidiInputDevice> devices)
    {
        if (notice is null)
        {
            return "";
        }

        var named = devices.Where(device => notice.Keyboards.Contains(device.Name, StringComparer.OrdinalIgnoreCase)).ToList();
        switch (notice.Kind)
        {
            case MidiNoticeKind.Unplugged:
                // Windows may still list it just after the loss, so it counts as back only once it was missing.
                wasGone |= named.Count == 0;
                return wasGone && named.Count > 0 ? "" : notice.Text;
            case MidiNoticeKind.SwitchedOff:
                return named.Any(device => device.IsOn) ? "" : notice.Text;
            default:
                return FoundLine(notice.Keyboards, [.. named.Where(device => !device.IsOn).Select(device => device.Name)]);
        }
    }

    // The page has the switches, so it names no other place.
    private static string FoundLine(IReadOnlyList<string> found, List<string> off)
    {
        if (off.Count == 0)
        {
            return "";
        }

        string which = off.Count == found.Count ? $"{MidiNotice.ItOrThem(off)} on" : $"on {MidiNotice.Listed(off)}";
        return $"{MidiNotice.FoundWords(found)} Switch {which} above.";
    }
}
