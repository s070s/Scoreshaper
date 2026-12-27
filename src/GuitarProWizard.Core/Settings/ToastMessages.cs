namespace GuitarProWizard.Core.Settings;

/// <summary>
/// What the message at the bottom of the window shows: one sentence at a time. A note without Undo covers an Undo offer only until the
/// note is closed or what it told about is over; then the offer comes back.
/// </summary>
public sealed class ToastMessages
{
    private string offer = "";

    public string Sentence { get; private set; } = "";

    public bool CanUndo { get; private set; }

    public bool IsShowing => Sentence.Length > 0;

    public void Show(string sentence, bool canUndo)
    {
        if (canUndo)
        {
            offer = sentence;
        }

        Sentence = sentence;
        CanUndo = canUndo;
    }

    /// <summary>The close button or Esc: a closed offer is gone for good, a closed note gives way to the offer it covered.</summary>
    public void Close()
    {
        if (CanUndo || offer.Length == 0)
        {
            Clear();
            return;
        }

        Show(offer, canUndo: true);
    }

    /// <summary>What a note told about is over (the sounds are loaded): the note goes, an offer stays.</summary>
    public void EndNote()
    {
        if (!CanUndo)
        {
            Close();
        }
    }

    /// <summary>Undo was taken, or a run starts: no message and no offer is left.</summary>
    public void Clear()
    {
        offer = "";
        Sentence = "";
        CanUndo = false;
    }
}
