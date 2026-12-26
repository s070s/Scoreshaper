namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>Where the roll stands when a sentence of its status line is looked at: what has to stay the same for the sentence to stay.</summary>
public sealed record RollNoticeState(int Track, CursorPlace Cursor, IReadOnlyCollection<SelectedItem> Selected, string Scale, int Changes)
{
    /// <summary>The same track, cursor place, selected notes, scale and number of changes of the song.</summary>
    public bool IsSameAs(RollNoticeState other) =>
        Track == other.Track && Cursor == other.Cursor && Scale == other.Scale && Changes == other.Changes
            && Selected.Count == other.Selected.Count && !Selected.Except(other.Selected).Any();
}

/// <summary>A sentence of the roll's status line (a guessed key, a tip, what an edit left out). It stands only as long as the state it was said in.</summary>
public sealed class RollNotice
{
    private string sentence = "";
    private RollNoticeState? saidIn;

    /// <summary>True while a sentence stands, so the state is read only then.</summary>
    public bool HasSentence => sentence.Length > 0;

    public void Say(string words)
    {
        sentence = words;
        saidIn = null;
    }

    /// <summary>
    /// The sentence to show now, "" when there is none. The first look after <see cref="Say"/> remembers the state; another state later, or playing,
    /// takes the sentence away for good.
    /// </summary>
    public string SentenceIn(RollNoticeState now, bool isPlaying)
    {
        if (sentence.Length == 0)
        {
            return "";
        }

        saidIn ??= now;
        if (isPlaying || !saidIn.IsSameAs(now))
        {
            sentence = "";
        }

        return sentence;
    }
}
