using AlphaTab;
using AlphaTab.Model;
using AlphaTab.Rendering;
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

    /// <summary>The piece's size as a share of the chosen note size (below 1 when drawn smaller to fit more bars on a line).</summary>
    public double Size { get; init; } = 1;

    /// <summary>The song's own number (1-based) of the line's first bar, or 0 when the line carries no number of its own.</summary>
    public int SongBar { get; init; }
}

/// <summary>A section name (Intro, Verse …) drawn above the bar where the section starts.</summary>
public sealed record SectionLabel(double X, string Text);

/// <summary>The drawn pieces of one part, top to bottom, and the music symbols the font could not draw.</summary>
public sealed record SheetDrawing(IReadOnlyList<SheetPiece> Pieces, IReadOnlyCollection<int> MissingSymbols)
{
    /// <summary>The size of the lines of music as a share of the chosen note size (the tuning and chord boxes may differ).</summary>
    public double MusicSize => Pieces.FirstOrDefault(piece => piece.FirstBar != SheetRenderer.NoBar)?.Size ?? 1;
}

/// <summary>Lays out and draws a score with alphaTab's page layout onto vector pictures (SheetCanvas).</summary>
public static class SheetRenderer
{
    private const string EngineName = "scoreshaper-sheet";
    /// <summary>alphaTab's number for "no bar" on pieces that are not a line of music.</summary>
    public const int NoBar = -1;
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
    public static SheetDrawing Draw(Score score, SheetSettings sheet, double width, IReadOnlyList<Music.InstrumentFamily>? families = null,
        IReadOnlyList<int>? songBars = null)
    {
        bool numbersBySong = SongBarsFit(score, songBars);
        var stored = score.Stylesheet.BarNumberDisplay; // the score must come back unchanged: the print may draw another look
        var barNumbers = Editing.BarNumberChoice.PrintDisplay(score);
        var storedNames = Editing.StaffNameStyle.Of(score); // the print's own name look must not be read back as a choice of the song
        PrepareForPrint(score, sheet, FamiliesOf(score, families), numbersBySong, barNumbers);
        var settings = PrintSettings(sheet);
        var renderer = new ScoreRenderer(settings) { Width = width };
        var pieces = new List<(double Top, double Left, SheetPiece Piece)>();
        var hiddenSigns = new List<(Note Note, NoteAccidentalMode Mode)>();
        Exception? failure = null;
        renderer.PartialRenderFinished.On(piece =>
        {
            if (piece.RenderResult is SKPicture picture)
            {
                int firstBar = (int)piece.FirstMasterBarIndex;
                int songBar = numbersBySong && barNumbers != BarNumberDisplay.Hide && firstBar >= 0 ? songBars![firstBar % songBars.Count] : 0;
                pieces.Add((piece.Y, piece.X, new SheetPiece(picture, piece.Width, piece.Height, firstBar) { SongBar = songBar }));
            }
        });
        renderer.Error.On(error => failure = error);
        try
        {
            var trackIndexes = score.Tracks.Select(track => track.Index).ToList();
            // A slashed beat keeps its notes, and alphaTab would draw their signs over the slash: hidden for the drawing only.
            hiddenSigns = Editing.SlashedBeatSigns.Hide(score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars));
            renderer.RenderScore(score, trackIndexes, null!);
            if (failure != null)
            {
                throw new InvalidDataException($"This part could not be drawn. {ErrorText.TryAgainOrSupport}", failure);
            }

            var missing = renderer.Canvas is SheetCanvas canvas ? canvas.MissingSymbols : [];
            var ordered = pieces.OrderBy(piece => piece.Top).Select(piece => WithSectionLabels(piece.Piece, piece.Left, score, renderer)).ToList();
            return new SheetDrawing(KeepMusicPieces(ordered), missing);
        }
        finally
        {
            // The same score is drawn again at smaller sizes: it must still hold the song's choice.
            score.Stylesheet.BarNumberDisplay = stored;
            storedNames.ApplyTo(score);
            Editing.SlashedBeatSigns.Restore(hiddenSigns);
            renderer.Destroy();
        }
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
    private static void PrepareForPrint(Score score, SheetSettings sheet, IReadOnlyList<Music.InstrumentFamily> families, bool numbersBySong, BarNumberDisplay barNumbers)
    {
        foreach (var staff in score.Tracks.SelectMany(track => track.Staves))
        {
            // Guitar Pro stores strings for every track (even vocals), so the instrument decides who gets tab.
            var family = families[(int)staff.Track.Index];
            bool playsTab = family is Music.InstrumentFamily.Guitars or Music.InstrumentFamily.Bass;
            bool showsTab = playsTab && staff.IsStringed && !staff.IsPercussion && sheet.Staves != SheetStaves.NotesOnly;
            staff.ShowTablature = showsTab;
            staff.ShowStandardNotation = !showsTab || sheet.Staves == SheetStaves.NotesAndTab;
            staff.ShowSlash = false;
            staff.ShowNumbered = false;
        }

        var style = score.Stylesheet;
        // The song's own numbers are drawn by the sheet (SheetPiece.SongBar, on the first bar of each line), so alphaTab's count of the part's bars is off; a whole song
        // is numbered by alphaTab with the choice of the song (Bar numbers in the View menu).
        style.BarNumberDisplay = numbersBySong ? BarNumberDisplay.Hide : barNumbers;
        style.HideEmptyStaves = sheet.HideEmptyStaves;
        style.HideEmptyStavesInFirstSystem = false;
        style.MultiTrackMultiBarRest = sheet.MultiBarRests;
        style.PerTrackMultiBarRest = sheet.MultiBarRests ? new AlphaTab.Core.EcmaScript.Set<double>(score.Tracks.Select(track => track.Index)) : null;
        RemoveUnusedChordBoxes(score);
        GiveShortNames(score, families);
        UseBassClefForBass(score, families);
        UseNeutralClefForDrums(score);
        GiveGraceGroupsOwnNames(score);
        if (sheet.ConcertPitch)
        {
            // Every staff at the sounding pitch (the drawing only: this is a copy of the part).
            score.Tracks.SelectMany(track => track.Staves).Where(staff => !staff.IsPercussion).ToList().ForEach(staff => staff.DisplayTranspositionPitch = 0);
        }
        else
        {
            // A written pitch also moves the key (this is a copy of the part, so the bars keep it).
            Editing.WrittenKeySignature.Show(score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars));
        }

        // A song whose track names were chosen in the Editor keeps its choice.
        if (Editing.StaffNames.Of(score) is not null)
        {
            return;
        }

        // Long track names written sideways overlap each other; short names across the page read like a printed score.
        style.SingleTrackTrackNamePolicy = TrackNamePolicy.Hidden;
        style.MultiTrackTrackNamePolicy = TrackNamePolicy.AllSystems;
        style.FirstSystemTrackNameMode = TrackNameMode.ShortName;
        style.OtherSystemsTrackNameMode = TrackNameMode.ShortName;
        style.FirstSystemTrackNameOrientation = TrackNameOrientation.Horizontal;
        style.OtherSystemsTrackNameOrientation = TrackNameOrientation.Horizontal;
    }

    /// <summary>
    /// The section names that start in this line of music, placed at their bars (alphaTab's bar positions count from
    /// the whole drawing, so the line's own left edge is taken off).
    /// </summary>
    private static SheetPiece WithSectionLabels(SheetPiece piece, double pieceLeft, Score score, ScoreRenderer renderer)
    {
        var system = renderer.BoundsLookup?.StaffSystems
            .FirstOrDefault(candidate => candidate.Bars.Any(bar => (int)bar.Index == piece.FirstBar));
        if (piece.FirstBar < 0 || system == null)
        {
            return piece;
        }

        var labels = system.Bars
            .Where(bar => score.MasterBars[(int)bar.Index].Section != null)
            .Select(bar => new SectionLabel(bar.VisualBounds.X - pieceLeft, SectionName(score.MasterBars[(int)bar.Index].Section)))
            .Where(label => label.Text.Length > 0)
            .ToList();
        return piece with { Labels = labels };
    }

    private static string SectionName(Section? section) => section == null ? "" :
        !string.IsNullOrWhiteSpace(section.Text) ? section.Text.Trim() : (section.Marker ?? "").Trim();

    /// <summary>
    /// The usual score abbreviations at the left of each line (Voc., Gtr. 1, Gtr. 2, Bass, Dr.): Guitar Pro gives most
    /// tracks the same short name ("s.guit."), which tells nothing.
    /// </summary>
    private static void GiveShortNames(Score score, IReadOnlyList<Music.InstrumentFamily> families)
    {
        for (int index = 0; index < score.Tracks.Count; index++)
        {
            var family = families[index];
            int sameFamily = families.Count(other => other == family);
            int number = families.Take(index + 1).Count(other => other == family);
            string label = family switch
            {
                Music.InstrumentFamily.Guitars => "Gtr.",
                Music.InstrumentFamily.Bass => "Bass",
                Music.InstrumentFamily.Drums => "Dr.",
                Music.InstrumentFamily.Vocals => "Voc.",
                Music.InstrumentFamily.Keys => "Keys",
                Music.InstrumentFamily.Strings => "Str.",
                Music.InstrumentFamily.Winds => "Wind",
                Music.InstrumentFamily.Synth => "Syn.",
                _ => ShortOf(score.Tracks[index].Name),
            };
            score.Tracks[index].ShortName = sameFamily > 1 ? $"{label} {number}" : label;
        }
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

    private static string ShortOf(string name)
    {
        const int MostLetters = 6;
        string trimmed = (name ?? "").Trim();
        return trimmed.Length <= MostLetters ? trimmed : trimmed[..MostLetters] + ".";
    }

    /// <summary>
    /// A song file lists every chord of the song; the sheet shows boxes only for chords played in this part, and only
    /// for chords whose fingering is known (the chord name above the notes stays).
    /// </summary>
    private static void RemoveUnusedChordBoxes(Score score)
    {
        foreach (var staff in score.Tracks.SelectMany(track => track.Staves))
        {
            var chordBeats = staff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats)
                .Where(beat => !string.IsNullOrEmpty(beat.ChordId)).ToList();
            // A chord name that points to no chord (a damaged file) would stop alphaTab; the sheet leaves it off.
            foreach (var beat in chordBeats.Where(beat => staff.Chords == null || !staff.Chords.Has(beat.ChordId!)))
            {
                beat.ChordId = null;
            }

            var used = chordBeats.Select(beat => beat.ChordId).OfType<string>().ToHashSet();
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
