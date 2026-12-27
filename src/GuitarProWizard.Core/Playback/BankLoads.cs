namespace GuitarProWizard.Core.Playback;

/// <summary>A bank that was loaded: <paramref name="Use"/> puts it in use and returns the sentence to show ("" when all is well), <paramref name="Close"/> lets it go unused.</summary>
public sealed record OpenedBank(Func<string> Use, Action Close);

/// <summary>
/// The loading of the sampled sound's bank: one load at a time, on a pool thread, and only the bank that is still wanted when its load ends is put
/// in use. The owner gives its own lock, under which a bank is used, and the function that opens one.
/// </summary>
public sealed class BankLoads(object gate, Func<string, OpenedBank> open, Action<string> notice, string loadingSentence)
{
    private string? wantedKey; // null: Windows' sound
    private string? askedKey; // the bank the last Load asked for
    private Task? running;

    public bool IsLoading
    {
        get
        {
            lock (gate)
            {
                return running is not null;
            }
        }
    }

    /// <summary>The choice as it is now, without loading it; null for Windows' sound.</summary>
    public void Want(string? key)
    {
        lock (gate)
        {
            wantedKey = key;
        }
    }

    /// <summary>Loads the bank. While a load runs, its task is returned: it goes on to this bank and ends when this one is done.</summary>
    public Task Load(string key)
    {
        lock (gate)
        {
            wantedKey = key;
            askedKey = key;
            if (running is null)
            {
                notice(loadingSentence);
                running = Task.Run(() => Run(key));
            }

            return running;
        }
    }

    private void Run(string key)
    {
        string? next = key;
        while (next is not null)
        {
            next = LoadOne(next);
        }
    }

    /// <summary>
    /// The line a page shows after a sentence from the loading: an empty one says the loading is done, so the loading sentence goes; any other line stays.
    /// </summary>
    public static string MessageAfter(string message, string sentence, string loadingSentence)
    {
        if (sentence.Length > 0)
        {
            return sentence;
        }

        return message == loadingSentence ? "" : message;
    }

    // Returns the bank to load after this one, or null when the loading is over.
    private string? LoadOne(string key)
    {
        OpenedBank bank = open(key);
        string sentence = "";
        lock (gate)
        {
            bool isWanted = key == wantedKey;
            if (!isWanted && askedKey is not null && askedKey == wantedKey)
            {
                bank.Close();
                return askedKey;
            }

            running = null;
            if (isWanted)
            {
                sentence = bank.Use();
            }
            else
            {
                bank.Close();
            }
        }

        // The sentence replaces "Loading sounds…"; an empty one takes that note away.
        notice(sentence);
        return null;
    }
}
