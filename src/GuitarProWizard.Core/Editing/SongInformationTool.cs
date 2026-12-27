using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The text fields of a song that the sheet header and the Guitar Pro file hold (Notice and Instructions may have several lines) (alphaTab 1.8.4 stores no Arranger, so the window has none).
/// Transcriber is Guitar Pro's "tab" author. An empty field is written as an empty value.
/// </summary>
public sealed record SongInformation(string Title, string Subtitle, string Artist, string Album, string Words, string Music, string Copyright, string Transcriber,
    string Notice = "", string Instructions = "")
{
    /// <summary>The longest a one-line field may be.</summary>
    public const int MostCharacters = 200;

    /// <summary>The longest the Notice and Instructions boxes (several lines) may be.</summary>
    public const int MostLongCharacters = 2000;

    /// <summary>What the song holds now (a field alphaTab leaves unset reads as empty).</summary>
    public static SongInformation Of(Score score) => new(score.Title ?? "", score.SubTitle ?? "", score.Artist ?? "", score.Album ?? "", score.Words ?? "", score.Music ?? "",
        score.Copyright ?? "", score.Tab ?? "", score.Notices ?? "", score.Instructions ?? "");
}

/// <summary>
/// Sets the song information (<see cref="SongInformation"/>) as one undo step. A field made longer than <see cref="SongInformation.MostCharacters"/> refuses the
/// whole change with a plain sentence; nothing is written then. A longer text that came with the song may stay or get shorter. Undo puts every field back
/// exactly as it was.
/// </summary>
public sealed class SongInformationCommand(SongInformation information) : IEditCommand
{
    private SongInformation before = new("", "", "", "", "", "", "", "");

    public string Description => "Song information";

    public EditResult Apply(Score score)
    {
        var now = SongInformation.Of(score);
        var wanted = OnlyChanged(now, information);
        string problem = SongInformationTool.TooLong(now, wanted);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        if (wanted == now)
        {
            return EditResult.Refused("The song information is already like this.");
        }

        before = now;
        Write(score, wanted);
        return EditResult.Done([]);
    }

    public void Undo(Score score) => Write(score, before);

    /// <summary>The song's own text for every field that reads the same, so an untouched notice keeps its line breaks.</summary>
    private static SongInformation OnlyChanged(SongInformation now, SongInformation typed) => new(
        Kept(now.Title, typed.Title), Kept(now.Subtitle, typed.Subtitle), Kept(now.Artist, typed.Artist), Kept(now.Album, typed.Album),
        Kept(now.Words, typed.Words), Kept(now.Music, typed.Music), Kept(now.Copyright, typed.Copyright), Kept(now.Transcriber, typed.Transcriber),
        Kept(now.Notice, typed.Notice), Kept(now.Instructions, typed.Instructions));

    private static string Kept(string now, string typed) => Tidied(now) == Tidied(typed) ? now : typed;

    // As the window gives a text back: line breaks as \n, no blanks at the ends.
    private static string Tidied(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();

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
        score.Notices = text.Notice;
        score.Instructions = text.Instructions;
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
    internal const string NoticeKey = "notice";
    internal const string InstructionsKey = "instructions";

    private static ToolField TextField(string key, string label) => ToolField.Text(key, label, "", text => TooLong(label, text)).MayKeepSongText();

    private static ToolField LongTextField(string key, string label) =>
        ToolField.MultilineText(key, label, "", text => TooLong(label, text, SongInformation.MostLongCharacters)).MayKeepSongText();

    /// <summary>The settings of the window: one single-line box per field, then the two boxes that take line breaks (Enter).</summary>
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
        LongTextField(NoticeKey, "Notice"),
        LongTextField(InstructionsKey, "Instructions"),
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
            (NoticeKey, now.Notice), (InstructionsKey, now.Instructions),
        ];
    }

    public static EditResult Run(EditorScreen screen, ToolValues values) => screen.Apply(new SongInformationCommand(Read(values)));

    private static SongInformation Read(ToolValues values) => new(values.Text(TitleKey), values.Text(SubtitleKey), values.Text(ArtistKey), values.Text(AlbumKey),
        values.Text(WordsKey), values.Text(MusicKey), values.Text(CopyrightKey), values.Text(TranscriberKey), values.Text(NoticeKey), values.Text(InstructionsKey));

    /// <summary>"" when the text fits, else the plain sentence for the field.</summary>
    internal static string TooLong(string label, string text, int most = SongInformation.MostCharacters) =>
        text.Length > most ? $"{label} can have at most {most} characters; this one has {text.Length}." : "";

    /// <summary>"" when every changed field fits, else the sentence for the first one that does not (<see cref="BeatText.ProblemOfChange"/>).</summary>
    internal static string TooLong(SongInformation before, SongInformation after)
    {
        var fields = new[]
        {
            ("Title", before.Title, after.Title), ("Subtitle", before.Subtitle, after.Subtitle), ("Artist", before.Artist, after.Artist),
            ("Album", before.Album, after.Album), ("Words", before.Words, after.Words), ("Music", before.Music, after.Music),
            ("Copyright", before.Copyright, after.Copyright), ("Transcriber", before.Transcriber, after.Transcriber),
        };
        var longFields = new[] { ("Notice", before.Notice, after.Notice), ("Instructions", before.Instructions, after.Instructions) };
        return fields.Select(field => BeatText.ProblemOfChange(field.Item2, field.Item3, text => TooLong(field.Item1, text)))
            .Concat(longFields.Select(field => BeatText.ProblemOfChange(field.Item2, field.Item3, text => TooLong(field.Item1, text, SongInformation.MostLongCharacters))))
            .FirstOrDefault(sentence => sentence.Length > 0) ?? "";
    }
}
