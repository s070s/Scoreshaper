namespace GuitarProWizard.Core.Loading;

/// <summary>
/// The slides, hammer-ons and pull-offs of a Guitar Pro file whose next note on the string comes after the first beat of the next
/// bar. alphaTab links a song bar by bar, so it cannot reach that note and leaves the mark out while reading.
/// </summary>
internal sealed class LaterNoteMarks
{
    /// <summary>For each bar of the song, the bar id of every staff.</summary>
    private readonly List<string[]> masterBars = [];
    private readonly Dictionary<string, string[]> voicesOfBar = [];
    private readonly Dictionary<string, string[]> beatsOfVoice = [];
    private readonly Dictionary<string, string[]> notesOfBeat = [];
    private readonly Dictionary<string, int> stringOfNote = [];
    private readonly HashSet<string> markedNotes = [];

    public void AddMasterBar() => masterBars.Add([]);

    public void SetBars(string[] barIds)
    {
        if (masterBars.Count > 0)
        {
            masterBars[^1] = barIds;
        }
    }

    public void SetVoices(string barId, string[] voiceIds) => voicesOfBar[barId] = voiceIds;

    public void SetBeats(string voiceId, string[] beatIds) => beatsOfVoice[voiceId] = beatIds;

    public void SetNotes(string beatId, string[] noteIds) => notesOfBeat[beatId] = noteIds;

    public void SetString(string noteId, int stringNumber) => stringOfNote[noteId] = stringNumber;

    public void Mark(string noteId) => markedNotes.Add(noteId);

    /// <summary>The numbers (from 1) of the bars that hold a mark which is lost.</summary>
    public IReadOnlyList<int> BarNumbersOfLostMarks()
    {
        if (markedNotes.Count == 0)
        {
            return [];
        }

        return [.. Enumerable.Range(0, masterBars.Count).Where(HasLostMark).Select(bar => bar + 1)];
    }

    private bool HasLostMark(int bar)
    {
        for (int staff = 0; staff < masterBars[bar].Length; staff++)
        {
            int voiceCount = voicesOfBar.GetValueOrDefault(masterBars[bar][staff])?.Length ?? 0;
            for (int voice = 0; voice < voiceCount; voice++)
            {
                if (HasLostMark(bar, staff, voice))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private bool HasLostMark(int bar, int staff, int voice)
    {
        string[] beats = BeatsAt(bar, staff, voice);
        for (int position = 0; position < beats.Length; position++)
        {
            var strings = notesOfBeat.GetValueOrDefault(beats[position], [])
                .Where(markedNotes.Contains)
                .Where(stringOfNote.ContainsKey)
                .Select(note => stringOfNote[note]);
            var reachable = beats.Skip(position + 1).Concat(BeatsAt(bar + 1, staff, voice).Take(1)).ToList();
            if (strings.Any(number => !IsOnString(reachable, number) && ComesLater(bar + 1, staff, voice, number)))
            {
                return true;
            }
        }

        return false;
    }

    private string[] BeatsAt(int bar, int staff, int voice)
    {
        if (bar >= masterBars.Count || staff >= masterBars[bar].Length)
        {
            return [];
        }

        string[] voices = voicesOfBar.GetValueOrDefault(masterBars[bar][staff], []);
        return voice < voices.Length ? beatsOfVoice.GetValueOrDefault(voices[voice], []) : [];
    }

    private bool IsOnString(IEnumerable<string> beats, int stringNumber) =>
        beats.Any(beat => notesOfBeat.GetValueOrDefault(beat, []).Any(note => stringOfNote.TryGetValue(note, out int number) && number == stringNumber));

    private bool ComesLater(int fromBar, int staff, int voice, int stringNumber) =>
        Enumerable.Range(fromBar, Math.Max(0, masterBars.Count - fromBar)).Any(bar => IsOnString(BeatsAt(bar, staff, voice), stringNumber));
}
