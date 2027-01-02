using AlphaTab;
using AlphaTab.Model;
using AlphaTab.Rendering;
using AlphaTab.Rendering.Utils;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using SkiaSharp;
using AlphaTabColor = AlphaTab.Model.Color;

namespace GuitarProWizard.Core.Sheets;

/// <summary>One drawn piece of a sheet: a line of music (or the tuning and chord box above the first line).</summary>
public sealed record SheetPiece(SKPicture Picture, double Width, double Height, int FirstBar)
{
    /// <summary>Section names that start in this line, with their distance from the line's left edge.</summary>
    public IReadOnlyList<SectionLabel> Labels { get; init; } = [];

    /// <summary>The song's numbers of the line's later bars, when every bar is numbered (the first one is <see cref="SongBar"/>).</summary>
    public IReadOnlyList<BarNumberMark> BarNumbers { get; init; } = [];

    /// <summary>The piece's size as a share of the chosen note size (below 1 when drawn smaller to fit more bars on a line).</summary>
    public double Size { get; init; } = 1;

    /// <summary>The song's own number (1-based) of the line's first bar, or 0 when the line carries no number of its own.</summary>
    public int SongBar { get; init; }
}

/// <summary>A section name (Intro, Verse …) drawn above the bar where the section starts, or another mark of the song written above a line (<see cref="LineMarks"/>).</summary>
public sealed record SectionLabel(double X, string Text)
{
    /// <summary>A section name stands in a thin box, the other marks without one.</summary>
    public bool IsBoxed { get; init; } = true;
}

/// <summary>A bar's number drawn above it, with its distance from the line's left edge.</summary>
public sealed record BarNumberMark(double X, int Number);

/// <summary>The drawn pieces of one part, top to bottom, and the music symbols the font could not draw.</summary>
public sealed record SheetDrawing(IReadOnlyList<SheetPiece> Pieces, IReadOnlyCollection<int> MissingSymbols)
{
    /// <summary>The size of the lines of music as a share of the chosen note size (the tuning and chord boxes may differ).</summary>
    public double MusicSize => Pieces.FirstOrDefault(piece => piece.FirstBar != SheetRenderer.NoBar)?.Size ?? 1;

    /// <summary>Letters of the music's texts that could not be printed as written (<see cref="SheetFonts.LetterNotice"/>).</summary>
    public IReadOnlyCollection<int> UnprintedLetters { get; init; } = [];
}

/// <summary>Lays out and draws a score with alphaTab's page layout onto vector pictures (SheetCanvas).</summary>
public static class SheetRenderer
{
    private const string EngineName = "scoreshaper-sheet";
    /// <summary>alphaTab's number for "no bar" on pieces that are not a line of music.</summary>
    public const int NoBar = -1;
    /// <summary>The narrowest a long beat text is broken to.</summary>
    private const double NarrowestTextMillimetres = 25;
    private const double PointsPerMillimetre = 72.0 / 25.4;
    /// <summary>The General MIDI sound of a banjo: a banjo player reads tab as a guitar player does.</summary>
    private const int BanjoSound = 105;
    /// <summary>"Let alphaTab choose" for bars per line.</summary>
    private const int AutomaticBarsPerRow = -1;

    private static readonly AlphaTabColor PrintBlack = new(0, 0, 0, 255);

    private static readonly NotationElement[] ElementsOnOurHeader =
    [
        NotationElement.ScoreTitle, NotationElement.ScoreSubTitle, NotationElement.ScoreArtist, NotationElement.ScoreAlbum,
        NotationElement.ScoreWords, NotationElement.ScoreMusic, NotationElement.ScoreWordsAndMusic, NotationElement.ScoreCopyright,
        // Section names are drawn by the sheet itself (SectionLabel): alphaTab puts them on the same line as chord names.
        NotationElement.EffectMarker,
    ];

    /// <summary>
    /// Registers the drawing surface once and draws a small song, so alphaTab's shared tables are filled on one thread
    /// before parts are drawn in parallel (like ScoreReader's warm-up).
    /// </summary>
    static SheetRenderer()
    {
        AlphaTab.Environment.RenderEngines.Set(EngineName, new RenderEngineFactory(true, () => new SheetCanvas()));
        var warmUp = ScoreReader.ImportAlphaTex("\\title \"Warm-up\" . :4 0.6 2.6 r r | \\track \"Drums\" \\instrument percussion :4 36 38 r r |");
        Draw(warmUp, new SheetSettings(), 800);
    }

    /// <summary>The height of one five-line staff in alphaTab's drawing units (four staff spaces).</summary>
    public static double StaffHeight => ScoreReader.CreateAlphaTabSettings().Display.Resources.EngravingSettings.OneStaffSpace * 4;

    /// <summary>Draws the score at the given width; the score is changed (staves and display rules for print).</summary>
    /// <param name="families">Each track's instrument family as decided on the whole song, or null to decide here.</param>
    /// <param name="songBars">The song's own bar number (1-based) of each bar of the score, or null to number the lines by the
    /// score's own bars. Written out rounds (practice speeds) repeat the list.</param>
    /// <param name="stretchForce">How wide the notes are spread, or null for the usual spread; 0 takes the least width at which numbers do not touch.</param>
    /// <param name="chosenNumbers">The bar numbers chosen for the song, or null to read them from the score (a copy read from
    /// bytes no longer knows that Every bar was chosen).</param>
    public static SheetDrawing Draw(Score score, SheetSettings sheet, double width, IReadOnlyList<Music.InstrumentFamily>? families = null,
        IReadOnlyList<int>? songBars = null, BarNumberDisplay? chosenNumbers = null, double? stretchForce = null, IReadOnlyList<string>? shortNames = null)
    {
        var numbers = new SongNumbers(SongBarsFit(score, songBars) ? songBars : null, chosenNumbers ?? Editing.BarNumberChoice.PrintDisplay(score));
        var stored = score.Stylesheet.BarNumberDisplay; // the score must come back unchanged: the print may draw another look
        var storedNames = Editing.StaffNameStyle.Of(score); // the print's own name look must not be read back as a choice of the song
        var writtenKeys = PrepareForPrint(score, sheet, FamiliesOf(score, families), numbers, shortNames);
        var writtenNames = new List<(Chord Chord, string Name)>();
        if (!sheet.ConcertPitch)
        {
            writtenNames = Editing.WrittenKeySignature.ShowChordNames(score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars));
        }

        var settings = PrintSettings(sheet);
        settings.Display.StretchForce = stretchForce ?? settings.Display.StretchForce;
        Editing.ShowDynamicsCommand.ApplyToDrawing(score, settings);
        var hiddenSigns = new List<Action>();
        var hiddenMarks = new List<Automation>();
        var apartBars = new List<MasterBar>();
        var wrappedTexts = new List<(Beat Beat, string Text)>();
        var barsDrawn = score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars).ToList();
        var keepsChords = new HashSet<Staff>();
        ChordNameTexts? chordTexts = null;
        var showTranscriber = HideTranscriber(score);
        Action countRepeatsAsRests = () => { };
        RenderedScore? rendered = null;
        try
        {
            // A slashed beat keeps its notes, and alphaTab would draw their signs over the slash: hidden for the drawing only.
            hiddenSigns = Editing.SlashDrawing.Hide(score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars));
            hiddenMarks = Editing.TempoMarkRoom.HideForSheet(score);
            // Before the rests are set apart: a bar that repeats notes is no rest.
            countRepeatsAsRests = Editing.SimileRests.CountAsMusic(score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars));
            if (sheet.MultiBarRests)
            {
                apartBars = Editing.MultiBarRestRuns.SetApart(score, score.Tracks.ToList(), 0, score.MasterBars.Count - 1);
            }

            int lastDrawnBar = -1;
            Editing.MultiBarRestRuns.DrawApart(score, score.Tracks.ToList(), apartBars, 0, score.MasterBars.Count - 1, sheet.MultiBarRests, () => lastDrawnBar + 1, () =>
            {
                rendered?.Discard();
                rendered = null;
                BeatTextWrap.Restore(wrappedTexts);
                wrappedTexts = [];
                chordTexts?.Restore();
                chordTexts = ChordNameTexts.Show(score, barsDrawn, keepsChords);
                lastDrawnBar = -1;
                rendered = Render(score, settings, width, numbers, bar => lastDrawnBar = Math.Max(lastDrawnBar, bar));
                if (chordTexts.IsOn && StavesWithoutRoom(chordTexts, rendered, settings, sheet, width) is { Count: > 0 } cramped)
                {
                    keepsChords.UnionWith(cramped);
                    chordTexts.Restore();
                    chordTexts = ChordNameTexts.Show(score, barsDrawn, keepsChords);
                    rendered.Discard();
                    rendered = null;
                    lastDrawnBar = -1;
                    rendered = Render(score, settings, width, numbers, bar => lastDrawnBar = Math.Max(lastDrawnBar, bar));
                }

                wrappedTexts = WrapLongTexts(rendered, settings, sheet, width);
                if (wrappedTexts.Count > 0)
                {
                    rendered.Discard();
                    rendered = null;
                    lastDrawnBar = -1;
                    rendered = Render(score, settings, width, numbers, bar => lastDrawnBar = Math.Max(lastDrawnBar, bar));
                }
            });

            // DrawApart returns only after a draw that worked.
            var drawn = rendered!;
            var canvas = drawn.Renderer.Canvas as SheetCanvas;
            var ordered = drawn.Pieces.OrderBy(piece => piece.Top).Select(piece => WithBandTexts(piece.Piece, piece.Left, score, drawn.Renderer, numbers)).ToList();
            return new SheetDrawing(KeepMusicPieces(ordered), canvas?.MissingSymbols ?? []) { UnprintedLetters = canvas?.UnprintedLetters.ToList() ?? [] };
        }
        finally
        {
            // The same score is drawn again at smaller sizes: it must still hold the song's choice.
            score.Stylesheet.BarNumberDisplay = stored;
            storedNames.ApplyTo(score);
            Editing.SlashDrawing.Restore(hiddenSigns);
            Editing.TempoMarkRoom.Restore(hiddenMarks);
            Editing.MultiBarRestRuns.Rejoin(apartBars);
            Editing.WrittenKeySignature.Restore(writtenKeys);
            Editing.WrittenKeySignature.RestoreChordNames(writtenNames);
            BeatTextWrap.Restore(wrappedTexts);
            chordTexts?.Restore();
            showTranscriber();
            countRepeatsAsRests();
            rendered?.Renderer.Destroy();
        }
    }

    /// <summary>The song's bar numbers of the score's bars (null: the score numbers them itself) and the chosen look.</summary>
    private sealed record SongNumbers(IReadOnlyList<int>? Bars, BarNumberDisplay Display)
    {
        public int Of(int bar) => Bars![bar % Bars.Count];
    }

    private sealed record RenderedScore(ScoreRenderer Renderer, List<(double Top, double Left, SheetPiece Piece)> Pieces)
    {
        /// <summary>Drops a drawing that is made again.</summary>
        public void Discard()
        {
            Pieces.ForEach(piece => piece.Piece.Picture.Dispose());
            Renderer.Destroy();
        }
    }

    private static RenderedScore Render(Score score, AlphaTab.Settings settings, double width, SongNumbers numbers, Action<int> lineDrawn)
    {
        var renderer = new ScoreRenderer(settings) { Width = width };
        var pieces = new List<(double Top, double Left, SheetPiece Piece)>();
        Exception? failure = null;
        renderer.PartialRenderFinished.On(piece =>
        {
            if (piece.RenderResult is SKPicture picture)
            {
                int firstBar = (int)piece.FirstMasterBarIndex;
                lineDrawn((int)piece.LastMasterBarIndex);
                int songBar = numbers.Bars != null && numbers.Display != BarNumberDisplay.Hide && firstBar >= 0 ? numbers.Of(firstBar) : 0;
                pieces.Add((piece.Y, piece.X, new SheetPiece(picture, piece.Width, piece.Height, firstBar) { SongBar = songBar }));
            }
        });
        renderer.Error.On(error => failure = error);
        bool isDrawn = false;
        try
        {
            renderer.RenderScore(score, score.Tracks.Select(track => track.Index).ToList(), null!);
            if (failure != null)
            {
                throw new InvalidDataException($"This part could not be drawn. {ErrorText.TryAgainOrSupport}", failure);
            }

            isDrawn = true;
            return new RenderedScore(renderer, pieces);
        }
        finally
        {
            if (!isDrawn)
            {
                renderer.Destroy();
            }
        }
    }

    private static List<(Beat Beat, string Text)> WrapLongTexts(RenderedScore rendered, AlphaTab.Settings settings, SheetSettings sheet, double width)
    {
        if (rendered.Renderer.BoundsLookup is not { } lookup)
        {
            return [];
        }

        double rightEdge = width - settings.Display.Padding[0];
        using var font = TextFont(settings);
        return BeatTextWrap.Wrap(lookup, rightEdge, NarrowestText(sheet, width), text => SheetFonts.MeasureText(text, font));
    }

    private static List<Staff> StavesWithoutRoom(ChordNameTexts chordTexts, RenderedScore rendered, AlphaTab.Settings settings, SheetSettings sheet, double width)
    {
        using var font = TextFont(settings);
        return rendered.Renderer.BoundsLookup is { } lookup
            ? chordTexts.StavesWithoutRoom(lookup, NarrowestText(sheet, width), text => SheetFonts.MeasureText(text, font))
            : [];
    }

    /// <summary>The letters of the beats' texts; the editor's page measures with them too.</summary>
    internal static SKFont TextFont(AlphaTab.Settings settings)
    {
        var style = settings.Display.Resources.ElementFonts.Get(NotationElement.EffectText)!;
        return new SKFont(SheetFonts.TextTypeface(style), (float)style.Size);
    }

    /// <summary>The narrowest a long text is broken to, in drawing units.</summary>
    private static double NarrowestText(SheetSettings sheet, double width)
    {
        double paperMillimetres = SheetPdfWriter.MusicWidth(sheet.Paper) / PointsPerMillimetre;
        return NarrowestTextMillimetres * width / paperMillimetres;
    }

    /// <summary>
    /// A file can switch on the line "Tabbed by" below the title, which has no switch in alphaTab's settings: it is hidden in the
    /// song's style for the drawing. Returns what shows it again.
    /// </summary>
    private static Action HideTranscriber(Score score)
    {
        if (score.Style is not { } style || !style.HeaderAndFooter.Has(ScoreSubElement.Transcriber))
        {
            return () => { };
        }

        var line = style.HeaderAndFooter.Get(ScoreSubElement.Transcriber)!;
        var wasVisible = line.IsVisible;
        line.IsVisible = false;
        return () => line.IsVisible = wasVisible;
    }

    /// <summary>True when the song's bar numbers cover the score's bars (once, or once per written out round).</summary>
    private static bool SongBarsFit(Score score, IReadOnlyList<int>? songBars) =>
        songBars is { Count: > 0 } && score.MasterBars.Count % songBars.Count == 0;

    /// <summary>
    /// The lines of music plus anything drawn above the first line (tuning, chord boxes). alphaTab's own credit line
    /// after the last line is left out; alphaTab is credited in the program's third-party notices.
    /// </summary>
    private static List<SheetPiece> KeepMusicPieces(List<SheetPiece> pieces)
    {
        int lastLine = pieces.FindLastIndex(piece => piece.FirstBar != NoBar);
        if (lastLine < 0)
        {
            return [];
        }

        return pieces.Take(lastLine + 1).Where(piece => piece.Height > 0).ToList();
    }

    /// <summary>alphaTab's settings for the sheet's drawing surface; the editor's page starts from the same ones.</summary>
    internal static AlphaTab.Settings PrintSettings(SheetSettings sheet)
    {
        var settings = ScoreReader.CreateAlphaTabSettings();
        settings.Core.Engine = EngineName;
        settings.Core.EnableLazyLoading = false;
        settings.Display.LayoutMode = LayoutMode.Page;
        settings.Display.BarsPerRow = sheet.BarsPerLine > 0 ? sheet.BarsPerLine : AutomaticBarsPerRow;
        settings.Display.JustifyLastSystem = false;
        settings.Notation.NotationMode = NotationMode.GuitarPro;
        settings.Notation.RhythmMode = TabRhythmMode.Automatic;
        foreach (var element in ElementsOnOurHeader)
        {
            settings.Notation.Elements.Set(element, false);
        }

        // Screens use grey lines and coloured bar numbers; print is black.
        var resources = settings.Display.Resources;
        resources.StaffLineColor = PrintBlack;
        resources.BarSeparatorColor = PrintBlack;
        resources.BarNumberColor = PrintBlack;
        resources.MainGlyphColor = PrintBlack;
        resources.SecondaryGlyphColor = PrintBlack;
        resources.ScoreInfoColor = PrintBlack;
        return settings;
    }

    /// <summary>
    /// The families decided on the whole song when given (a singer is partly found by lyrics, which a part may no
    /// longer carry), otherwise decided on the part itself.
    /// </summary>
    private static IReadOnlyList<Music.InstrumentFamily> FamiliesOf(Score score, IReadOnlyList<Music.InstrumentFamily>? families)
    {
        bool fitsThisScore = families != null && families.Count == score.Tracks.Count;
        return fitsThisScore ? families! : score.Tracks.Select(Music.InstrumentFamilies.Of).ToList();
    }

    /// <summary>Staves per track (stringed tracks follow the setting) and the score's display rules for print.</summary>
    private static List<(Bar Bar, KeySignature Key)> PrepareForPrint(Score score, SheetSettings sheet, IReadOnlyList<Music.InstrumentFamily> families, SongNumbers numbers,
        IReadOnlyList<string>? shortNames)
    {
        ChooseStaves(score, sheet, families);

        var style = score.Stylesheet;
        // The song's own numbers are drawn by the sheet (SheetPiece.SongBar, on the first bar of each line), so alphaTab's count of the part's bars is off; a whole song
        // is numbered by alphaTab with the choice of the song (Bar numbers in the View menu).
        style.BarNumberDisplay = numbers.Bars != null ? BarNumberDisplay.Hide : numbers.Display;
        // Without the way to keep bars that repeat notes out of the rests, neither space saver is used.
        style.HideEmptyStaves = sheet.HideEmptyStaves && Editing.SimileRests.CanCountAsMusic;
        style.HideEmptyStavesInFirstSystem = false;
        bool joinsRests = sheet.MultiBarRests && Editing.SimileRests.CanCountAsMusic;
        style.MultiTrackMultiBarRest = joinsRests;
        style.PerTrackMultiBarRest = joinsRests ? new AlphaTab.Core.EcmaScript.Set<double>(score.Tracks.Select(track => track.Index)) : null;
        RemoveUnusedChordBoxes(score);
        UseBassClefForBass(score, families);
        UseNeutralClefForDrums(score);
        GiveGraceGroupsOwnNames(score);
        var writtenKeys = new List<(Bar Bar, KeySignature Key)>();
        if (sheet.ConcertPitch)
        {
            // Every staff at the sounding pitch (the drawing only: this is a copy of the part).
            score.Tracks.SelectMany(track => track.Staves).Where(staff => !staff.IsPercussion).ToList().ForEach(staff => staff.DisplayTranspositionPitch = Editing.WrittenKeySignature.ConcertShift(staff));
        }
        else
        {
            // A written pitch also moves the key, for the drawing only.
            writtenKeys = Editing.WrittenKeySignature.Show(score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars));
        }

        // A song whose track names were chosen in the Editor keeps its choice.
        if (Editing.StaffNames.Of(score) is not null)
        {
            return writtenKeys;
        }

        GiveShortNames(score, families, shortNames);
        // Long track names written sideways overlap each other; short names across the page read like a printed score.
        style.SingleTrackTrackNamePolicy = TrackNamePolicy.Hidden;
        style.MultiTrackTrackNamePolicy = TrackNamePolicy.AllSystems;
        style.FirstSystemTrackNameMode = TrackNameMode.ShortName;
        style.OtherSystemsTrackNameMode = TrackNameMode.ShortName;
        style.FirstSystemTrackNameOrientation = TrackNameOrientation.Horizontal;
        style.OtherSystemsTrackNameOrientation = TrackNameOrientation.Horizontal;
        return writtenKeys;
    }

    /// <summary>What each staff prints: as the Editor shows it when that is given, else by the instrument and the sheet setting.</summary>
    private static void ChooseStaves(Score score, SheetSettings sheet, IReadOnlyList<Music.InstrumentFamily> families)
    {
        var staves = score.Tracks.SelectMany(track => track.Staves).ToList();
        if (sheet.StaffViews is { } views && views.Count == staves.Count)
        {
            for (int index = 0; index < staves.Count; index++)
            {
                ShowAsChosen(staves[index], views[index]);
            }

            return;
        }

        staves.ForEach(staff => ShowByInstrument(staff, sheet, families[(int)staff.Track.Index]));
    }

    private static void ShowAsChosen(Staff staff, StaffView view)
    {
        bool showsTab = view.Tab && staff.IsStringed && !staff.IsPercussion;
        staff.ShowTablature = showsTab;
        staff.ShowSlash = view.Slash;
        staff.ShowNumbered = view.Numbers;
        // A staff that would show nothing prints normal notes.
        staff.ShowStandardNotation = view.Notes || !(showsTab || view.Slash || view.Numbers);
    }

    private static void ShowByInstrument(Staff staff, SheetSettings sheet, Music.InstrumentFamily family)
    {
        // Guitar Pro stores strings for every track (even vocals), so the instrument decides who gets tab.
        bool playsTab = family is Music.InstrumentFamily.Guitars or Music.InstrumentFamily.Bass || staff.Track.PlaybackInfo.Program == BanjoSound;
        bool showsTab = playsTab && staff.IsStringed && !staff.IsPercussion && sheet.Staves != SheetStaves.NotesOnly;
        staff.ShowTablature = showsTab;
        staff.ShowStandardNotation = !showsTab || sheet.Staves == SheetStaves.NotesAndTab;
        staff.ShowSlash = false;
        staff.ShowNumbered = false;
    }

    /// <summary>
    /// The section names that start in this line of music and, when every bar has the song's number, the numbers of its later
    /// bars, placed at their bars (alphaTab's bar positions count from the whole drawing, so the line's own left edge is taken off).
    /// </summary>
    private static SheetPiece WithBandTexts(SheetPiece piece, double pieceLeft, Score score, ScoreRenderer renderer, SongNumbers numbers)
    {
        var system = renderer.BoundsLookup?.StaffSystems
            .FirstOrDefault(candidate => candidate.Bars.Any(bar => (int)bar.Index == piece.FirstBar));
        if (piece.FirstBar < 0 || system == null)
        {
            return piece;
        }

        var sectionNames = SectionNames(score, system.Bars, pieceLeft);
        var lostMarks = LostMarks(piece.FirstBar, system, score, renderer, pieceLeft);
        // The lost marks hold the section names too.
        var labels = lostMarks.Count > 0 ? lostMarks : sectionNames;
        bool numbersEveryBar = numbers.Bars != null && numbers.Display == BarNumberDisplay.AllBars;
        var barNumbers = system.Bars
            .Where(bar => numbersEveryBar && (int)bar.Index != piece.FirstBar)
            .Select(bar => new BarNumberMark(bar.VisualBounds.X - pieceLeft, numbers.Of((int)bar.Index)))
            .ToList();
        return piece with { Labels = labels, BarNumbers = barNumbers };
    }

    /// <summary>The section names that start in these bars, each at its bar's place from the line's left edge; the Editor's page uses them too.</summary>
    internal static List<SectionLabel> SectionNames(Score score, IEnumerable<MasterBarBounds> bars, double left) => bars
        .Where(bar => score.MasterBars[(int)bar.Index].Section != null)
        .Select(bar => new SectionLabel(bar.VisualBounds.X - left, Editing.SectionMarker.TitleOf(score.MasterBars[(int)bar.Index].Section)))
        .Where(label => label.Text.Length > 0)
        .ToList();

    /// <summary>The marks alphaTab leaves out with the first track; the first line of a sheet keeps every staff.</summary>
    private static List<SectionLabel> LostMarks(int firstBar, StaffSystemBounds system, Score score, ScoreRenderer renderer, double pieceLeft)
    {
        if (!score.Stylesheet.HideEmptyStaves || firstBar == 0)
        {
            return [];
        }

        int lastBar = LineMarks.LastBarOfLine(renderer.BoundsLookup!, firstBar, score.MasterBars.Count - 1);
        return LineMarks.Of(score, score.Tracks.ToList(), system.Bars, lastBar, pieceLeft);
    }

    /// <summary>
    /// The usual score abbreviations at the left of each line (Voc., Gtr. 1, Gtr. 2, Bass, Dr.): Guitar Pro gives most
    /// tracks the same short name ("s.guit."), which tells nothing. One word cannot tell winds, strings or keys apart,
    /// so those are called by their track names.
    /// </summary>
    private static void GiveShortNames(Score score, IReadOnlyList<Music.InstrumentFamily> families, IReadOnlyList<string>? givenNames)
    {
        bool fitsThisScore = givenNames != null && givenNames.Count == score.Tracks.Count;
        var names = fitsThisScore ? givenNames! : ShortNames([.. score.Tracks], families);
        for (int index = 0; index < score.Tracks.Count; index++)
        {
            score.Tracks[index].ShortName = names[index];
        }
    }

    /// <summary>The short name of each of these tracks, numbered among them: give all of a song's tracks for the names of its full score.</summary>
    public static List<string> ShortNames(IReadOnlyList<Track> tracks, IReadOnlyList<Music.InstrumentFamily> families)
    {
        var ownNames = tracks.Select(track => Editing.TrackLayout.ShortNameOf((track.Name ?? "").Trim())).ToList();
        var names = new List<string>();
        for (int index = 0; index < tracks.Count; index++)
        {
            var family = families[index];
            string? word = WordFor(family);
            bool ownNameTellsIt = word == null && ownNames[index].Length > 0 && IsOnlyOnce(ownNames, families, ownNames[index]);
            names.Add(ownNameTellsIt ? ownNames[index] : Numbered(FamilyWord(family) ?? ownNames[index], families, index));
        }

        return names;
    }

    /// <summary>The word that stands for a track of these families whatever its name; null for the others.</summary>
    private static string? WordFor(Music.InstrumentFamily family) => family switch
    {
        Music.InstrumentFamily.Guitars => "Gtr.",
        Music.InstrumentFamily.Bass => "Bass",
        Music.InstrumentFamily.Drums => "Dr.",
        Music.InstrumentFamily.Vocals => "Voc.",
        _ => null,
    };

    /// <summary>The family's word, also for a track whose own name cannot be used; null when the family has none.</summary>
    private static string? FamilyWord(Music.InstrumentFamily family) => family switch
    {
        Music.InstrumentFamily.Keys => "Keys",
        Music.InstrumentFamily.Strings => "Str.",
        Music.InstrumentFamily.Winds => "Wind",
        Music.InstrumentFamily.Synth => "Syn.",
        _ => WordFor(family),
    };

    /// <summary>True when no other track that is called by its name would get this text.</summary>
    private static bool IsOnlyOnce(List<string> ownNames, IReadOnlyList<Music.InstrumentFamily> families, string name) =>
        ownNames.Where((other, index) => WordFor(families[index]) == null && other == name).Count() == 1;

    /// <summary>The word, with the track's place in its family when the family has several tracks.</summary>
    private static string Numbered(string word, IReadOnlyList<Music.InstrumentFamily> families, int index)
    {
        var family = families[index];
        int sameFamily = families.Count(other => other == family);
        int number = families.Take(index + 1).Count(other => other == family);
        return sameFamily > 1 ? $"{word} {number}" : word;
    }

    /// <summary>
    /// Songs from MIDI or alphaTex give a bass track the treble clef at sounding pitch, which draws a forest of ledger
    /// lines. Like Guitar Pro, the sheet writes bass in the bass clef an octave above the sound. Only the drawing
    /// changes; Guitar Pro files that already have a bass clef keep theirs.
    /// </summary>
    private static void UseBassClefForBass(Score score, IReadOnlyList<Music.InstrumentFamily> families)
    {
        const int OctaveUp = -12;
        foreach (var staff in score.Tracks.Where(track => families[(int)track.Index] == Music.InstrumentFamily.Bass).SelectMany(track => track.Staves))
        {
            if (staff.IsPercussion || staff.Bars.Count == 0 || staff.Bars.Any(bar => bar.Clef != Clef.G2))
            {
                continue;
            }

            foreach (var bar in staff.Bars)
            {
                bar.Clef = Clef.F4;
            }

            if (staff.DisplayTranspositionPitch == 0)
            {
                staff.DisplayTranspositionPitch = OctaveUp;
            }
        }
    }

    /// <summary>
    /// Songs from MIDI or alphaTex give a drum staff the treble clef; drummers read the neutral (percussion) clef.
    /// Only the drawing changes.
    /// </summary>
    private static void UseNeutralClefForDrums(Score score)
    {
        foreach (var bar in score.Tracks.SelectMany(track => track.Staves).Where(staff => staff.IsPercussion).SelectMany(staff => staff.Bars))
        {
            bar.Clef = Clef.Neutral;
        }
    }

    /// <summary>
    /// alphaTab names a group of grace notes only by its time and voice, so two staves with grace notes at the same
    /// moment share a name, and a longer group then overflows the shorter one's space in alphaTab's layout (it stops
    /// with "Index was out of range"). Adding the track and staff makes every name unique; only the drawing uses it.
    /// </summary>
    private static void GiveGraceGroupsOwnNames(Score score)
    {
        var groups = score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars)
            .SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats)
            .Select(beat => beat.GraceGroup).OfType<GraceGroup>().Distinct();
        foreach (var group in groups.ToList())
        {
            var staff = group.Beats[0].Voice.Bar.Staff;
            group.Id = $"{staff.Track.Index}_{staff.Index}_{group.Id}";
        }
    }

    /// <summary>
    /// A song file lists every chord of the song; the sheet shows boxes only for chords played in this part, and only
    /// for chords whose fingering is known (the chord name above the notes stays).
    /// </summary>
    private static void RemoveUnusedChordBoxes(Score score)
    {
        foreach (var staff in score.Tracks.SelectMany(track => track.Staves))
        {
            // A chord name that points to no chord would stop alphaTab; the sheet leaves it off.
            Loading.MissingChordFixer.Fix(staff);
            var used = UsedChords.Of(staff);
            if (staff.Chords == null)
            {
                continue;
            }

            var unused = staff.Chords.Keys().Where(chordId => !used.Contains(chordId)).ToList();
            foreach (string chordId in unused)
            {
                staff.Chords.Delete(chordId);
            }

            // Many files name a chord without its fingering; an empty box (every string crossed out) tells nothing.
            foreach (var chord in staff.Chords.Values().Where(chord => !chord.Strings.Any(fret => fret >= 0)))
            {
                chord.ShowDiagram = false;
            }
        }
    }
}
