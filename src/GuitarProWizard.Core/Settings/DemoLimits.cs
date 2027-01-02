namespace GuitarProWizard.Core.Settings;

/// <summary>What works only in the full version; the Demo shows it and says so.</summary>
public enum FullVersionFeature
{
    Catalogue,
    RiffLibrary,
    WatchFolder,
}

/// <summary>Every number and sentence of the Demo's limits (owner, 2027-01-01). The count of the saved songs is in <see cref="DemoSongCount"/>.</summary>
public static class DemoLimits
{
    /// <summary>Songs the Demo saves on a PC, over all runs, from Process and from audio together.</summary>
    public const int SongsInTotal = 5;

    /// <summary>Songs a Preview of the Demo reads and plans.</summary>
    public const int SongsInPreview = 10;

    private static string FullVersion => $"the full version ({ProductInfo.PriceText})";

    /// <summary>"The catalogue is part of the full version (...): https://..."</summary>
    public static string FeatureSentence(FullVersionFeature feature) => $"{NameOf(feature)} is part of {FullVersion}: {ProductInfo.StoreLink}";

    /// <summary>"The full version (...) processes every song: https://..."</summary>
    public static string FullVersionSentence(string whatItDoes) => $"The full version ({ProductInfo.PriceText}) {whatItDoes}: {ProductInfo.StoreLink}";

    /// <summary>What is still possible when every place is used.</summary>
    public const string AgainSentence = "You can process the songs you used again as often as you like.";

    /// <summary>"3 of 5 songs used".</summary>
    public static string UsedText(int used, int places) => $"{Math.Min(used, places)} of {places} songs used";

    /// <summary>"Demo: 3 of 5 songs used".</summary>
    public static string CountLine(int used, int places) => $"Demo: {UsedText(used, places)}";

    /// <summary>The small line on every page of a printed sheet of the Demo.</summary>
    public static string SheetLine { get; } = $"{ProductInfo.Name} Demo · {ProductInfo.StoreLink}";

    /// <summary>The line of the Start page: the count, and what is still possible when every place is used.</summary>
    public static string StartPageLine(DemoCount count)
    {
        if (count.Problem.Length > 0)
        {
            return count.Problem;
        }

        string line = $"{CountLine(count.Used, count.Places)}.";
        return count.Left > 0 ? line : $"{line} {AgainSentence} The full version has no such limit.";
    }

    /// <summary>What the Demo says when its list of saved songs cannot be read or written: without the count it saves nothing.</summary>
    public static string CountProblem(string path) =>
        $"ScoreShaper cannot read or write the list of the songs the Demo saved, and without it the Demo saves nothing: \"{path}\". Close the program that has it open, then try again.";

    private static string NameOf(FullVersionFeature feature) => feature switch
    {
        FullVersionFeature.Catalogue => "The catalogue",
        FullVersionFeature.RiffLibrary => "Each riff once in all songs",
        _ => "The watch folder",
    };
}
