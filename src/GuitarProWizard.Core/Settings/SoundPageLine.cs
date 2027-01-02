using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Core.Settings;

/// <summary>The line under the choices of the Sound page. It remembers where its sentence came from, so a sentence goes when it is no longer true.</summary>
public sealed class SoundPageLine
{
    public const string CheckingSentence = "Checking the sound bank…";

    private enum Source
    {
        Nothing,
        Check,
        BankChoice,
        Sound,
    }

    private Source source;

    public string Text { get; private set; } = "";

    /// <summary>A chosen bank file is being read.</summary>
    public void BankIsChecked() => Say(CheckingSentence, Source.Check);

    /// <summary>What became of a bank choice: it is used from now on, or why it was refused.</summary>
    public void BankAnswered(string sentence) => Say(sentence, Source.BankChoice);

    /// <summary>A sentence of the sound itself (no speakers, the bank is missing, loading); an empty one says that the loading is done.</summary>
    public void SoundSaid(string sentence, string loadingSentence)
    {
        string text = BankLoads.MessageAfter(Text, sentence, loadingSentence);
        if (text != Text)
        {
            Say(text, Source.Sound);
        }
    }

    /// <summary>The switch above the line was moved: what stood there spoke of the other sound. A check goes on.</summary>
    public void SoundSwitched()
    {
        if (source != Source.Check)
        {
            Clear();
        }
    }

    /// <summary>The page came on screen: the answer to an earlier bank choice is old news; why the sound heard now is another one stays.</summary>
    public void PageShown()
    {
        if (source == Source.BankChoice)
        {
            Clear();
        }
    }

    public void Clear() => Say("", Source.Nothing);

    private void Say(string text, Source from)
    {
        Text = text;
        source = text.Length > 0 ? from : Source.Nothing;
    }
}
