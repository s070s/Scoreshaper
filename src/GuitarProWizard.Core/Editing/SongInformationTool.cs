using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The text fields of a song that the sheet header and the Guitar Pro file hold (alphaTab 1.8.4 stores no Arranger, so the window has none).
/// Transcriber is Guitar Pro's "tab" author. An empty field is written as an empty value.
/// </summary>
public sealed record SongInformation(string Title, string Subtitle, string Artist, string Album, string Words, string Music, string Copyright, string Transcriber)
{
    /// <summary>The longest a field may be.</summary>
    public const int MostCharacters = 200;

    /// <summary>What the song holds now (a field alphaTab leaves unset reads as empty).</summary>
    public static SongInformation Of(Score score) => new(score.Title ?? "", score.SubTitle ?? "", score.Artist ?? "", score.Album ?? "", score.Words ?? "", score.Music ?? "",
        score.Copyright ?? "", score.Tab ?? "");
}

/// <summary>
/// Sets the song information (<see cref="SongInformation"/>) as one undo step. A field longer than <see cref="SongInformation.MostCharacters"/> refuses the
/// whole change with a plain sentence; nothing is written then. Undo puts every field back exactly as it was.
/// </summary>
public sealed class SongInformationCommand(SongInformation information) : IEditCommand
{
    private SongInformation before = new("", "", "", "", "", "", "", "");

    public string Description => "Song information";

    public EditResult Apply(Score score)
    {
        string problem = SongInformationTool.TooLong(information);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        if (information == SongInformation.Of(score))
        {
            return EditResult.Refused("The song information is already like this.");
        }

        before = SongInformation.Of(score);
        Write(score, information);
        return EditResult.Done([]);
    }

    public void Undo(Score score) => Write(score, before);

    private static void Write(Score score, SongInformation text)
    {
        score.Title = text.Title;
        score.SubTitle = text.Subtitle;
        score.Artist = text.Artist;
        score.Album = text.Album;
        score.Words = text.Words;
        score.Music = text.Music;
        score.Copyright = text.Copyright;
        score.Tab = text.Transcriber;
    }
}

/// <summary>The settings and the run of the Song information window (File menu): the text fields of the song, read from the song when the window opens.</summary>
public static class SongInformationTool
{
    /// <summary>The group of the song-wide tools in the Tools menus.</summary>
    public const string Group = "Song";

    internal const string TitleKey = "title";
    internal const string SubtitleKey = "subtitle";
    internal const string ArtistKey = "artist";
    internal const string AlbumKey = "album";
    internal const string WordsKey = "words";
    internal const string MusicKey = "music";
    internal const string CopyrightKey = "copyright";
    internal const string TranscriberKey = "transcriber";

    private static ToolField TextField(string key, string label) => ToolField.Text(key, label, "", text => TooLong(label, text));

    /// <summary>The settings of the window: one single-line box per field.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        TextField(TitleKey, "Title"),
        TextField(SubtitleKey, "Subtitle"),
        TextField(ArtistKey, "Artist"),
        TextField(AlbumKey, "Album"),
        TextField(WordsKey, "Words"),
        TextField(MusicKey, "Music"),
        TextField(CopyrightKey, "Copyright"),
        TextField(TranscriberKey, "Transcriber"),
    ];

    /// <summary>The window never remembers what was typed: it always opens with the song's own text.</summary>
    public static IReadOnlyList<string> ForgottenKeys { get; } = [.. Fields.Select(field => field.Key)];

    /// <summary>The window opens with what the song holds now.</summary>
    public static IReadOnlyList<(string Key, string Text)> StartWith(EditorScreen screen)
    {
        var now = SongInformation.Of(screen.Score);
        return
        [
            (TitleKey, now.Title), (SubtitleKey, now.Subtitle), (ArtistKey, now.Artist), (AlbumKey, now.Album),
            (WordsKey, now.Words), (MusicKey, now.Music), (CopyrightKey, now.Copyright), (TranscriberKey, now.Transcriber),
        ];
    }

    public static EditResult Run(EditorScreen screen, ToolValues values) => screen.Apply(new SongInformationCommand(Read(values)));

    private static SongInformation Read(ToolValues values) => new(values.Text(TitleKey), values.Text(SubtitleKey), values.Text(ArtistKey), values.Text(AlbumKey),
        values.Text(WordsKey), values.Text(MusicKey), values.Text(CopyrightKey), values.Text(TranscriberKey));

    /// <summary>"" when the text fits, else the plain sentence for the field.</summary>
    internal static string TooLong(string label, string text) =>
        text.Length > SongInformation.MostCharacters ? $"{label} can have at most {SongInformation.MostCharacters} characters; this one has {text.Length}." : "";

    /// <summary>"" when every field fits, else the sentence for the first one that does not.</summary>
    internal static string TooLong(SongInformation information)
    {
        var fields = new[]
        {
            ("Title", information.Title), ("Subtitle", information.Subtitle), ("Artist", information.Artist), ("Album", information.Album),
            ("Words", information.Words), ("Music", information.Music), ("Copyright", information.Copyright), ("Transcriber", information.Transcriber),
        };
        return fields.Select(field => TooLong(field.Item1, field.Item2)).FirstOrDefault(sentence => sentence.Length > 0) ?? "";
    }
}
