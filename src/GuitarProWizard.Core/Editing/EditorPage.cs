using System.Globalization;
using AlphaTab;
using AlphaTab.Model;
using AlphaTab.Rendering;
using AlphaTab.Rendering.Utils;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Sheets;
using SkiaSharp;
using AlphaTabColor = AlphaTab.Model.Color;

namespace GuitarProWizard.Core.Editing;

/// <summary>How the bars are laid out: lines wrapped at the page width, or one long line to scroll sideways.</summary>
public enum EditorLayout
{
    Page,
    HorizontalLine,
}

/// <summary>The colours the music is drawn in (the score colours of the window's theme); alpha is kept. <paramref name="Sheet"/>: the sheet behind the music, none when not given.</summary>
public readonly record struct EditorColours(SKColor Note, SKColor StaffLine, SKColor? Sheet = null);

/// <summary>A box in the line's own drawing units, measured from the line's top left corner.</summary>
public readonly record struct SpotBox(double X, double Y, double Width, double Height)
{
    public bool Contains(double x, double y) => x >= X && x <= X + Width && y >= Y && y <= Y + Height;
}

/// <summary>Where a bar (a master bar, all shown tracks) is drawn.</summary>
public sealed record BarSpot(int Bar, SpotBox Box);

/// <summary>Where one track's bar is drawn on one staff (standard staff or tab): its box covers the staff lines.</summary>
public sealed record StaffSpot(Bar Bar, StaffKind Kind, SpotBox Box, bool ConcertPitch = false);

/// <summary>Where a beat is drawn, once per staff shown (standard staff and tab).</summary>
public sealed record BeatSpot(Beat Beat, StaffKind Kind, SpotBox Box, double NotesX = 0);

/// <summary>Where a note head (or tab number) is drawn, once per staff shown.</summary>
public sealed record NoteSpot(Note Note, StaffKind Kind, SpotBox Box);

/// <summary>The kinds of mark a field click can be on (tempo, time and key signature, tuning, capo, repeat dots, and the lines of the title frame).</summary>
public enum FieldKind
{
    Tempo,
    Capo,
    TimeSignature,
    KeySignature,
    Tuning,
    RepeatStart,
    RepeatEnd,
    Title,
    Subtitle,
    Artist,
    Album,
    Words,
    Music,
}

/// <summary>
/// Where a mark is drawn, for the field clicks. alphaTab records no box for these marks: the box is worked out from the
/// bar and beat boxes (see <see cref="FieldRegions"/>); the tuning's is found in its picture.
/// </summary>
public sealed record FieldSpot(FieldKind Kind, int Bar, SpotBox Box, double RatioPosition = 0);

/// <summary>One drawn line of music: its picture, where it sits in the drawing, and where everything on it is.</summary>
public sealed record EditorLine(int FirstBar, int LastBar, SKPicture Picture, double Left, double Top,
    IReadOnlyList<BarSpot> Bars, IReadOnlyList<StaffSpot> Staves, IReadOnlyList<BeatSpot> Beats, IReadOnlyList<NoteSpot> Notes,
    IReadOnlyList<FieldSpot> Fields)
{
    /// <summary>A mark of the pixels of the tuning and chord boxes drawn above this line ("" without them): they show what the whole song holds.</summary>
    public string SongRowsAbove { get; init; } = "";

    /// <summary>The marks of the song written above the line because its first track is hidden in it (<see cref="LineMarks"/>).</summary>
    public IReadOnlyList<SectionLabel> Labels { get; init; } = [];

    public double Width => Picture.CullRect.Width;

    public double Height => Picture.CullRect.Height;
}

/// <summary>
/// Draws only the bars in view for the editor (alphaTab on the sheet surface, no window) and records where every bar,
/// beat and note head is, from alphaTab's layout data. After an edit <see cref="RedrawChangedLine"/> draws the changed
/// line alone, then <see cref="DrawWindow"/> the whole window, keeping only the old picture of its first line when that is
/// still true. The song is never drawn whole: that took 170-360 ms per edit, a window of bars 25-55 ms.
/// </summary>
public sealed class EditorPage : IDisposable
{
    public const int MostBarsPerStep = 40;
    public const int FewestBarsPerStep = 12;
    private const int BarsLostPerExtraTrack = 5;
    private const int AutomaticBarsPerRow = -1;
    private const int InkFromAlpha = 128;
    private const byte FadedVoiceAlpha = 90;
    private const int MarkBandHeight = 20;
    private const float MarkSize = 12;
    private const float MarkGap = 8;

    private readonly Score score;
    private readonly List<double> trackIndexes;
    private readonly EditorLayout layout;
    private readonly double width;
    private readonly bool hideEmptyStaves;
    private readonly EditorColours? colours;
    private readonly bool colourVoices;
    private readonly int? editedVoice;
    private readonly bool hideEmptyRests;
    private readonly Func<int>? openMultiBarRestAt;
    private readonly bool concertPitch;
    private readonly SongReadGate gate;
    private readonly Dictionary<(int First, int Last), EditorLine> cache = [];
    private readonly HashSet<int> changedBars = [];

    // Staves with a long text right before a chord name: found once, so a line drawn alone looks like the whole window.
    private readonly HashSet<Staff> keepsChordNames = [];
    private List<EditorLine> lines = [];

    /// <param name="tracks">Indexes of the tracks shown.</param>
    /// <param name="width">Page width in drawing units (the line's width for the one-line layout is as long as the bars need).</param>
    /// <param name="hideEmptyStaves">alphaTab's own setting: a track whose bars in a line are all empty is left out of that line (TRK-015).</param>
    /// <param name="readGate">The song's gate (<see cref="EditHistory.ReadGate"/>): drawing changes the song for a moment, so it tells the gate, and a sound being written on a pool thread is made again.</param>
    /// <param name="colourVoices">Voices 2 to 4 are drawn in their <see cref="VoiceColours"/> (the drawing only: the song keeps no colour).</param>
    /// <param name="editedVoice">Edit one voice: the voice (0 = voice 1) drawn in full, every other voice faded (a bar without that voice shows voice 1 in full); null draws all voices in full.</param>
    /// <param name="hideEmptyRests">Hide empty rests: the whole-bar rests of voices 2 to 4 are not drawn (the rests stay in the song).</param>
    /// <param name="openMultiBarRestAt">Multi-bar rests: null draws every bar; else two or more empty bars are drawn as one number over a thick bar, except the run that holds the bar this gives (the cursor's), which is drawn bar by bar. The song is not changed.</param>
    /// <param name="concertPitch">Concert pitch: every staff is drawn at the sounding pitch, whatever written pitch its track has (the drawing only: the song keeps its written pitch).</param>
    public EditorPage(Score score, IEnumerable<int> tracks, EditorLayout layout, double width, bool hideEmptyStaves = false,
        EditorColours? colours = null, SongReadGate? readGate = null, bool colourVoices = false, int? editedVoice = null, bool hideEmptyRests = false,
        Func<int>? openMultiBarRestAt = null, bool concertPitch = false)
    {
        this.concertPitch = concertPitch;
        this.openMultiBarRestAt = openMultiBarRestAt;
        this.colourVoices = colourVoices;
        this.editedVoice = editedVoice;
        this.hideEmptyRests = hideEmptyRests;
        this.score = score;
        trackIndexes = tracks.Select(track => (double)track).ToList();
        this.layout = layout;
        this.width = width;
        this.hideEmptyStaves = hideEmptyStaves;
        this.colours = colours;
        gate = readGate ?? new SongReadGate();
    }

    /// <summary>The lines of the last drawn window, top to bottom.</summary>
    public IReadOnlyList<EditorLine> Lines => lines;

    /// <summary>How many bars one step draws: fewer the more tracks are shown, so a change still shows in time.</summary>
    public int BarsPerStep => Math.Max(FewestBarsPerStep, MostBarsPerStep - ((trackIndexes.Count - 1) * BarsLostPerExtraTrack));

    /// <summary>Tells the page that a bar changed, so the line holding it is drawn again.</summary>
    public void MarkChanged(int bar) => changedBars.Add(bar);

    /// <summary>The multi-bar rest drawn as one number that holds this bar, by its first and last bar; null when the bar is drawn on its own.</summary>
    public (int First, int Last)? JoinedRestAt(int bar) => JoinsRests && RestAt(bar) is { } rest && rest != OpenRest() ? rest : null;

    /// <summary>
    /// Draws the window of bars. Every line is the one just drawn, except the first: its fresh picture knows nothing of the line before it
    /// (a tie from there is cut off), so its kept picture stays while it shows the same, unchanged bars.
    /// </summary>
    /// <param name="barCount">How many bars as they are drawn: a multi-bar rest counts as one. 0 for <see cref="BarsPerStep"/>.</param>
    public IReadOnlyList<EditorLine> DrawWindow(int firstBar, int barCount = 0)
    {
        int start = Math.Clamp(firstBar, 0, score.MasterBars.Count - 1);
        int count = BarsOfWindow(start, barCount > 0 ? barCount : BarsPerStep);
        var drawn = Render(start, count, BarsPerRow());
        if (drawn.Count > 0)
        {
            drawn[0] = UseCachedPicture(drawn[0]);
        }

        // Pictures that are replaced are not disposed: the screen asks for their size until it draws again.
        lines = drawn;
        cache.Clear();
        lines.ForEach(line => cache[(line.FirstBar, line.LastBar)] = line);
        changedBars.Clear();
        return lines;
    }

    /// <summary>The first and last bar of every line a window drawn from this bar has; nothing is kept. The first line starts at the given bar, so the bar must be a start of a line for the answer to be the song's own line breaks.</summary>
    public List<(int First, int Last)> ProbeLines(int firstBar)
    {
        int count = BarsOfWindow(firstBar, BarsPerStep);
        var probed = Render(firstBar, count, BarsPerRow());
        probed.ForEach(line => line.Picture.Dispose());
        return probed.Select(line => (line.FirstBar, line.LastBar)).ToList();
    }

    /// <summary>Draws just the line that holds the changed bar, with the bars it had, and puts it in place of the old one.</summary>
    public EditorLine RedrawChangedLine(int bar)
    {
        int index = lines.FindIndex(line => bar >= line.FirstBar && bar <= line.LastBar);
        if (index < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(bar), "The bar is not in the drawn window.");
        }

        var old = lines[index];
        int barCount = old.LastBar - old.FirstBar + 1;
        var redrawn = Render(old.FirstBar, barCount, barCount)[0] with { Top = old.Top };
        lines[index] = redrawn;
        cache.Remove((old.FirstBar, old.LastBar));
        cache[(redrawn.FirstBar, redrawn.LastBar)] = redrawn;
        changedBars.RemoveWhere(changed => changed >= old.FirstBar && changed <= old.LastBar);
        return redrawn;
    }

    /// <summary>The line as pixels at the scale (1 = drawing units), on white or on the given background.</summary>
    public static SKBitmap ToBitmap(EditorLine line, double scale, SKColor? background = null)
    {
        var bitmap = new SKBitmap((int)Math.Ceiling(line.Width * scale), (int)Math.Ceiling(line.Height * scale));
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(background ?? SKColors.White);
        canvas.Scale((float)scale);
        canvas.DrawPicture(line.Picture);
        return bitmap;
    }

    /// <summary>Forgets the drawn lines (a window that could not be drawn shows nothing).</summary>
    public void ShowNothing() => Dispose();

    public void Dispose()
    {
        foreach (var line in lines.Concat(cache.Values).Distinct())
        {
            line.Picture.Dispose();
        }

        lines.Clear();
        cache.Clear();
    }

    /// <summary>
    /// The kept picture of a line with these bar numbers, when no bar from the one before the line to its end has changed and it holds the very same
    /// bars (after bars are put in or taken out, other music has these numbers); else the fresh line.
    /// </summary>
    private EditorLine UseCachedPicture(EditorLine fresh)
    {
        bool changed = changedBars.Any(bar => bar >= fresh.FirstBar - 1 && bar <= fresh.LastBar);
        // The tuning and chord boxes change with edits in any later line, so a line whose rows above differ is not the kept one.
        if (changed || !cache.TryGetValue((fresh.FirstBar, fresh.LastBar), out var kept) || !HoldsTheSameBars(kept, fresh)
            || kept.SongRowsAbove != fresh.SongRowsAbove || !kept.Labels.SequenceEqual(fresh.Labels))
        {
            return fresh;
        }

        fresh.Picture.Dispose();
        return kept with { Top = fresh.Top, Left = fresh.Left };
    }

    private static bool HoldsTheSameBars(EditorLine kept, EditorLine fresh) =>
        kept.Staves.Select(staff => staff.Bar).SequenceEqual(fresh.Staves.Select(staff => staff.Bar), ReferenceEqualityComparer.Instance);

    /// <summary>
    /// The sheet's print settings with what the editor shows on top of them: the print settings leave out the score-info texts that make the title frame (the sheet
    /// draws its own header), so the editor turns them on. Section names stay off: the page draws them above the line itself, as the sheet does. Repeat counts and the text of
    /// alternate endings are on in both; they are set here too, so the page never loses them.
    /// </summary>
    public static AlphaTab.Settings ElementSettings()
    {
        var settings = SheetRenderer.PrintSettings(new SheetSettings());
        settings.Notation.Elements.Set(NotationElement.RepeatCount, true);
        settings.Notation.Elements.Set(NotationElement.EffectAlternateEndings, true);
        TitleFrame.Show(settings, true);
        return settings;
    }

    private bool JoinsRests => openMultiBarRestAt is not null && SimileRests.CanCountAsMusic;

    /// <summary>
    /// The bars of the song that a window of this many drawn bars takes: a multi-bar rest counts as one and is never cut, so its number is right. The rest
    /// under the cursor is drawn bar by bar and counts so.
    /// </summary>
    private int BarsOfWindow(int firstBar, int drawnBars)
    {
        int barCount = score.MasterBars.Count;
        if (!JoinsRests)
        {
            return Math.Min(drawnBars, barCount - firstBar);
        }

        var open = OpenRest();
        var lastBarOfRest = MultiBarRestRuns.Runs(score, ShownTracks(), firstBar, barCount - 1)
            .Where(rest => open is not { } opened || rest.First > opened.Last || rest.Last < opened.First)
            .ToDictionary(rest => rest.First, rest => rest.Last);
        int next = firstBar;
        for (int drawn = 0; drawn < drawnBars && next < barCount; drawn++)
        {
            next = lastBarOfRest.GetValueOrDefault(next, next) + 1;
        }

        return next - firstBar;
    }

    /// <summary>The rest the cursor is in, drawn bar by bar; null when it is in none.</summary>
    private (int First, int Last)? OpenRest() => RestAt(openMultiBarRestAt!());

    // Looked for in the whole song: a window holds only a part of a long rest, and the cursor may be in another part.
    private (int First, int Last)? RestAt(int bar) => MultiBarRestRuns.RunAt(score, ShownTracks(), 0, score.MasterBars.Count - 1, bar);

    /// <summary>The song's own bars per line when it has one, else as many as fit.</summary>
    private int BarsPerRow() => BarsPerLineChoice.Of(score) is > 0 and var bars ? bars : AutomaticBarsPerRow;

    private List<EditorLine> Render(int firstBar, int barCount, int barsPerRow)
    {
        var settings = ElementSettings();
        ShowDynamicsCommand.ApplyToDrawing(score, settings);
        // alphaTab draws the score-info texts above the first line of every window, even mid-song: the title frame is kept for the window that starts at the first bar of the page layout.
        var titleRows = firstBar == 0 && layout == EditorLayout.Page ? TitleFrame.Rows(score, settings) : [];
        if (titleRows.Count == 0)
        {
            TitleFrame.Show(settings, false);
        }

        settings.Core.IncludeNoteBounds = true;
        settings.Display.LayoutMode = layout == EditorLayout.Page ? LayoutMode.Page : LayoutMode.Horizontal;
        // alphaTab counts the start bar from 1.
        settings.Display.StartBar = firstBar + 1;
        settings.Display.BarCount = barCount;
        settings.Display.BarsPerRow = barsPerRow;
        settings.Display.StretchForce = EditorSheet.StretchForce;
        EditorSheet.Tighten(settings.Display);
        // A window is drawn bar by bar, so its last line is cut short: it fills the width like the others, unless it is the song's own last line (Guitar Pro leaves that one at its natural width).
        settings.Display.JustifyLastSystem = firstBar + barCount < score.MasterBars.Count;
        UseColours(settings.Display.Resources);

        var pieces = new List<Piece>();
        Exception? failure = null;
        var renderer = new ScoreRenderer(settings) { Width = width };
        int lastDrawnBar = -1;
        renderer.PartialRenderFinished.On(piece =>
        {
            if (piece.RenderResult is SKPicture picture)
            {
                lastDrawnBar = Math.Max(lastDrawnBar, (int)piece.LastMasterBarIndex);
                pieces.Add(new Piece(piece.X, piece.Y, picture, (int)piece.FirstMasterBarIndex));
            }
        });
        renderer.Error.On(error => failure = error);

        // Drawing reads the song's display rules, so they are set for the drawing only and put back (they are saved in the file).
        var style = score.Stylesheet;
        var names = StaffNameStyle.Of(score);
        // The change below is put back, but a sound being written on a pool thread may have seen it: the gate tells it to start again. No wait: scrolling must not freeze.
        gate.MarkTouched();
        var hiddenLinks = LinksFromBefore.Hide(BarsIn(firstBar, barCount), firstBar);
        var voiceStyles = new VoiceStyleKeeper(VoiceColours.IsDarkSheet(colours?.Sheet ?? SKColors.White));
        bool hadHidingOn = style.HideEmptyStaves;
        bool hadFirstSystemHidingOn = style.HideEmptyStavesInFirstSystem;
        bool hadMultiTrackRest = style.MultiTrackMultiBarRest;
        var hadPerTrackRest = style.PerTrackMultiBarRest;
        var openedBars = new List<MasterBar>();
        var apartBars = new List<MasterBar>();
        var hiddenMarks = new List<Automation>();
        var hiddenBoxes = new List<Chord>();
        var hiddenSigns = new List<Action>();
        var redNumbers = new List<(Bar Bar, BarStyle? Style)>();
        var writtenShifts = new List<(Staff Staff, double Shift)>();
        var writtenKeys = new List<(Bar Bar, KeySignature Key)>();
        var writtenNames = new List<(Chord Chord, string Name)>();
        ChordNameTexts? chordTexts = null;
        Action countRepeatsAsRests = () => { };
        try
        {
            // Without the way to keep bars that repeat notes out of the rests, no staff is hidden and no rest joined.
            style.HideEmptyStaves = hideEmptyStaves && SimileRests.CanCountAsMusic;
            style.HideEmptyStavesInFirstSystem = hideEmptyStaves && SimileRests.CanCountAsMusic;
            if (layout == EditorLayout.Page && firstBar > 0)
            {
                NamesOfALaterLine(names).ApplyTo(score);
            }

            if (colourVoices)
            {
                voiceStyles.Colour(ExtraVoicesIn(firstBar, barCount));
            }

            if (editedVoice is { } edited)
            {
                var ink = colours?.Note ?? SKColors.Black;
                voiceStyles.Fade(VoicesIn(firstBar, barCount).Where(voice => (int)voice.Index != VoiceShownIn(voice.Bar, edited)), ink, FadedVoiceAlpha, colourVoices);
            }

            if (hideEmptyRests)
            {
                voiceStyles.HideRests(ExtraVoicesIn(firstBar, barCount).Where(VoiceRests.IsRestOnly));
            }

            // Before the rests are set apart: only a mark that is drawn keeps a bar out of a joined rest.
            hiddenMarks = TempoMarkRoom.HideCrowded(score.MasterBars.Skip(firstBar).Take(barCount));
            int lastBar = Math.Min(firstBar + barCount, score.MasterBars.Count) - 1;
            countRepeatsAsRests = SimileRests.CountAsMusic(BarsIn(firstBar, barCount));
            // A song can bring its own switches from its file; with the choice off every bar is drawn.
            style.MultiTrackMultiBarRest = false;
            style.PerTrackMultiBarRest = null;
            if (JoinsRests)
            {
                style.MultiTrackMultiBarRest = true;
                style.PerTrackMultiBarRest = new AlphaTab.Core.EcmaScript.Set<double>(trackIndexes);
                apartBars = MultiBarRestRuns.SetApart(score, ShownTracks(), firstBar, lastBar);
                openedBars = OpenRunOfCursor(firstBar, barCount);
            }

            if (concertPitch)
            {
                writtenShifts = ShowAtSoundingPitch();
            }
            else
            {
                writtenKeys = WrittenKeySignature.Show(BarsIn(firstBar, barCount));
                // Of the whole song: the row of chord boxes above the first line names chords of later bars too.
                writtenNames = WrittenKeySignature.ShowChordNames(ShownTracks().SelectMany(track => track.Staves).SelectMany(staff => staff.Bars));
            }

            bool showsPageHeader = firstBar == 0 && layout == EditorLayout.Page;
            if (showsPageHeader)
            {
                hiddenBoxes = ChordBoxRow.HideUnprinted(ShownTracks());
            }

            hiddenSigns = SlashDrawing.Hide(BarsIn(firstBar, barCount));
            redNumbers = EmptySpaceBarNumbers.Show(BarsIn(firstBar, barCount), VoiceColours.IsDarkSheet(colours?.Sheet ?? SKColors.White));
            MultiBarRestRuns.DrawApart(score, ShownTracks(), apartBars, firstBar, lastBar, openMultiBarRestAt is not null, () => lastDrawnBar + 1, () =>
            {
                chordTexts?.Restore();
                chordTexts = ChordNameTexts.Show(score, BarsIn(firstBar, barCount), keepsChordNames);
                DrawPieces();
                if (chordTexts.IsOn && StavesWithoutRoom(chordTexts, renderer.BoundsLookup!, settings) is { Count: > 0 } cramped)
                {
                    keepsChordNames.UnionWith(cramped);
                    chordTexts.Restore();
                    chordTexts = ChordNameTexts.Show(score, BarsIn(firstBar, barCount), keepsChordNames);
                    DrawPieces();
                }
            });

            void DrawPieces()
            {
                // A drawing that failed or is made again leaves pieces behind.
                pieces.ForEach(piece => piece.Picture.Dispose());
                pieces.Clear();
                failure = null;
                lastDrawnBar = -1;
                renderer.RenderScore(score, trackIndexes, null!);
                if (failure != null)
                {
                    throw new InvalidDataException($"These bars could not be drawn. {ErrorText.TryAgainOrSupport}", failure);
                }
            }

            var drawnLines = LinesOf(pieces, renderer.BoundsLookup!, titleRows, showsPageHeader, lastBar);
            return openMultiBarRestAt is null ? drawnLines : CountCollapsedBars(drawnLines, firstBar + barCount - 1);
        }
        finally
        {
            style.MultiTrackMultiBarRest = hadMultiTrackRest;
            style.PerTrackMultiBarRest = hadPerTrackRest;
            MultiBarRestRuns.Rejoin(openedBars);
            MultiBarRestRuns.Rejoin(apartBars);
            TempoMarkRoom.Restore(hiddenMarks);
            ChordBoxRow.Restore(hiddenBoxes);
            SlashDrawing.Restore(hiddenSigns);
            chordTexts?.Restore();
            EmptySpaceBarNumbers.Restore(redNumbers);
            writtenShifts.ForEach(entry => entry.Staff.DisplayTranspositionPitch = entry.Shift);
            WrittenKeySignature.Restore(writtenKeys);
            WrittenKeySignature.RestoreChordNames(writtenNames);
            style.HideEmptyStaves = hadHidingOn;
            style.HideEmptyStavesInFirstSystem = hadFirstSystemHidingOn;
            names.ApplyTo(score);
            voiceStyles.Restore();
            countRepeatsAsRests();
            renderer.Destroy();
            hiddenLinks.ForEach(putBack => putBack());
        }
    }

    /// <summary>The page breaks no long text, so any text that is wider than its room keeps the chord names in their own row.</summary>
    private static List<Staff> StavesWithoutRoom(ChordNameTexts chordTexts, AlphaTab.Rendering.Utils.BoundsLookup lookup, AlphaTab.Settings settings)
    {
        using var font = SheetRenderer.TextFont(settings);
        return chordTexts.StavesWithoutRoom(lookup, double.MaxValue, text => SheetFonts.MeasureText(text, font));
    }

    /// <summary>
    /// alphaTab takes the first line it draws for the first line of the song. A drawing that starts later gives it the names of the other lines,
    /// so it gets no first-line name and its bars do not move.
    /// </summary>
    private static StaffNameStyle NamesOfALaterLine(StaffNameStyle names) => names with
    {
        SingleTrackPolicy = WithoutFirstLineName(names.SingleTrackPolicy),
        MultiTrackPolicy = WithoutFirstLineName(names.MultiTrackPolicy),
        FirstSystemMode = names.OtherSystemsMode,
        FirstSystemOrientation = names.OtherSystemsOrientation,
    };

    private static TrackNamePolicy WithoutFirstLineName(TrackNamePolicy policy) => policy == TrackNamePolicy.FirstSystem ? TrackNamePolicy.Hidden : policy;

    /// <summary>Concert pitch: the staves of the shown tracks are drawn at the sounding pitch (only a whole-octave shift stays). Returns what to put back; the notes are not changed.</summary>
    private List<(Staff Staff, double Shift)> ShowAtSoundingPitch()
    {
        var staves = trackIndexes.SelectMany(index => score.Tracks[(int)index].Staves)
            .Where(staff => !staff.IsPercussion && staff.DisplayTranspositionPitch != WrittenKeySignature.ConcertShift(staff))
            .ToList();
        var before = staves.Select(staff => (staff, staff.DisplayTranspositionPitch)).ToList();
        staves.ForEach(staff => staff.DisplayTranspositionPitch = WrittenKeySignature.ConcertShift(staff));
        return before;
    }

    /// <summary>
    /// The bars of the multi-bar rest the cursor is in, set as pickup bars for the drawing only (alphaTab ends a multi-bar rest at a pickup bar and draws nothing else for it),
    /// so the rest is drawn bar by bar while the cursor is in it. The caller puts the flag back.
    /// </summary>
    private List<MasterBar> OpenRunOfCursor(int firstBar, int barCount)
    {
        int lastBar = Math.Min(firstBar + barCount, score.MasterBars.Count) - 1;
        if (OpenRest() is not { } rest)
        {
            return [];
        }

        int first = Math.Max(firstBar, rest.First);
        int last = Math.Min(lastBar, rest.Last);
        var opened = score.MasterBars.Where(masterBar => masterBar.Index >= first && masterBar.Index <= last && !masterBar.IsAnacrusis).ToList();
        opened.ForEach(masterBar => masterBar.IsAnacrusis = true);
        return opened;
    }

    /// <summary>
    /// alphaTab records the box of the first bar of a multi-bar rest only, so a line that ends in one would seem to end early: each line ends where the next one starts
    /// (the last one at the last bar drawn).
    /// </summary>
    private static List<EditorLine> CountCollapsedBars(List<EditorLine> lines, int lastDrawnBar) =>
        lines.Select((line, index) => line with { LastBar = index + 1 < lines.Count ? lines[index + 1].FirstBar - 1 : lastDrawnBar }).ToList();

    private List<Track> ShownTracks() => trackIndexes.Select(index => score.Tracks[(int)index]).ToList();

    /// <summary>The bars of the shown tracks in the window.</summary>
    private IEnumerable<Bar> BarsIn(int firstBar, int barCount)
    {
        int lastBar = Math.Min(firstBar + barCount, score.MasterBars.Count) - 1;
        return trackIndexes.Select(index => score.Tracks[(int)index]).SelectMany(track => track.Staves)
            .SelectMany(staff => staff.Bars.Skip(firstBar).Take(lastBar - firstBar + 1));
    }

    /// <summary>The voices 2 to 4 that hold something, in the shown tracks and the bars of the window.</summary>
    private IEnumerable<Voice> ExtraVoicesIn(int firstBar, int barCount) => VoicesIn(firstBar, barCount).Where(voice => voice.Index > 0);

    /// <summary>The voices that hold something, in the shown tracks and the bars of the window.</summary>
    private IEnumerable<Voice> VoicesIn(int firstBar, int barCount)
    {
        int lastBar = Math.Min(firstBar + barCount, score.MasterBars.Count) - 1;
        return trackIndexes.Select(index => score.Tracks[(int)index]).SelectMany(track => track.Staves)
            .SelectMany(staff => staff.Bars.Skip(firstBar).Take(lastBar - firstBar + 1))
            .SelectMany(bar => bar.Voices)
            .Where(voice => !voice.IsEmpty);
    }

    /// <summary>The voice a bar shows in full when <paramref name="edited"/> is edited: that voice, or voice 1 in a bar that does not have it.</summary>
    internal static int VoiceShownIn(Bar bar, int edited) => edited < bar.Voices.Count && !bar.Voices[edited].IsEmpty ? edited : 0;

    private void UseColours(RenderingResources resources)
    {
        if (colours is null)
        {
            return;
        }

        var note = ToAlphaTab(colours.Value.Note);
        var staffLine = ToAlphaTab(colours.Value.StaffLine);
        resources.StaffLineColor = staffLine;
        resources.BarSeparatorColor = staffLine;
        resources.BarNumberColor = note;
        resources.MainGlyphColor = note;
        resources.SecondaryGlyphColor = note;
        resources.ScoreInfoColor = note;
    }

    private static AlphaTabColor ToAlphaTab(SKColor color) => new(color.Red, color.Green, color.Blue, color.Alpha);

    /// <summary>
    /// One line per row of staff systems, its pieces joined into one picture. alphaTab draws the long line of the one-line layout in several pieces and lists
    /// the boxes of the whole line once for each, so only one system of a row is read. With <paramref name="showsPageHeader"/> (the page layout drawn from bar 1) the
    /// title frame, the tuning and the chord boxes are joined to the first line, above its music.
    /// </summary>
    private List<EditorLine> LinesOf(List<Piece> pieces, BoundsLookup lookup, List<TitleRow> titleRows, bool showsPageHeader, int lastDrawnBar)
    {
        var lines = new List<EditorLine>();
        // The title frame, the tuning and the chord boxes are pieces of their own above the first line, in this order.
        double firstLineTop = pieces.Where(piece => piece.FirstBar != SheetRenderer.NoBar).Select(piece => piece.Y).DefaultIfEmpty(0).Min();
        var aboveFirstLine = pieces.Where(piece => piece.FirstBar == SheetRenderer.NoBar && piece.Y < firstLineTop).OrderBy(piece => piece.Y).ToList();
        var titlePiece = titleRows.Count > 0 ? aboveFirstLine.FirstOrDefault() : null;
        // Below the title come the tuning and then the row of chord boxes, each only when the song has it.
        var belowTitle = aboveFirstLine.Where(piece => piece != titlePiece).ToList();
        int boxRows = ChordBoxRow.IsDrawn(score, ShownTracks()) ? 1 : 0;
        var tuningPiece = belowTitle.Count > boxRows ? belowTitle[0] : null;
        // Each band of marks above a line moves the lines below it down.
        double movedDown = 0;
        foreach (var row in lookup.StaffSystems.GroupBy(system => Math.Round(system.RealBounds.Y)).OrderBy(group => group.Key))
        {
            var masterBars = row.First().Bars.ToList();
            var own = pieces.Where(piece => masterBars.Any(bar => (int)bar.Index == piece.FirstBar)).ToList();
            if (own.Count == 0)
            {
                continue;
            }

            double left = own.Min(piece => piece.X);
            bool isFirstLine = own.Min(piece => piece.Y) == firstLineTop;
            bool isPageStart = showsPageHeader && isFirstLine;
            var frame = isPageStart ? titlePiece : null;
            var above = isPageStart ? aboveFirstLine.Where(piece => piece.Picture.CullRect.Height > 0).ToList() : [];
            double top = above.Count > 0 ? above[0].Y : own.Min(piece => piece.Y);
            var lostMarks = LostMarks(lookup, masterBars, lastDrawnBar, left);
            // The lost marks hold the section names too.
            var labels = lostMarks.Count > 0 ? lostMarks : SheetRenderer.SectionNames(score, masterBars, left);
            int band = labels.Count > 0 ? MarkBandHeight : 0;
            // The music sits below its band of marks, so its boxes are measured from that much higher up.
            double musicTop = top - band;
            var staffBars = masterBars.SelectMany(masterBar => masterBar.Bars).ToList();
            var kinds = StaffKinds(staffBars);
            var barSpots = masterBars.Select(bar => new BarSpot((int)bar.Index, Box(bar.RealBounds, left, musicTop))).ToList();
            var staffSpots = staffBars.Select(bar => new StaffSpot(bar.Bar, kinds[bar], Box(bar.RealBounds, left, musicTop), concertPitch)).ToList();
            var beatSpots = staffBars.SelectMany(bar => bar.Beats.Select(beat => new BeatSpot(beat.Beat, kinds[bar], Box(beat.RealBounds, left, musicTop), beat.OnNotesX - left))).ToList();
            var noteSpots = staffBars.SelectMany(bar => bar.Beats.SelectMany(beat => beat.Notes ?? []).Select(note => new NoteSpot(note.Note, kinds[bar], Box(note.NoteHeadBounds, left, musicTop)))).ToList();
            var tuning = isPageStart && tuningPiece is not null ? InkBox(tuningPiece, left, top) : null;
            var fields = FieldRegions.Of(barSpots, staffSpots, beatSpots, tuning);
            if (frame is not null)
            {
                fields.AddRange(TitleSpots(frame, titleRows, left, top));
            }

            // Read before the pieces are joined: Combine frees them.
            string songRows = MarkOf(above.Where(piece => piece != frame));
            lines.Add(new EditorLine(
                (int)masterBars.Min(bar => bar.Index), (int)masterBars.Max(bar => bar.Index), Combine(own, above, frame, left, top, labels), left, top + movedDown,
                barSpots, staffSpots, beatSpots, noteSpots, fields)
            {
                SongRowsAbove = songRows,
                Labels = labels,
            });
            movedDown += band;
        }

        // Pieces that belong to no line (alphaTab's credit line after the music) are not kept.
        pieces.Where(piece => !lines.Any(line => line.Picture == piece.Picture)).ToList().ForEach(piece => piece.Picture.Dispose());
        return lines.OrderBy(line => line.Top).ToList();
    }

    /// <summary>Hide empty staves: the marks of the song that leave a line together with the first shown track.</summary>
    private List<SectionLabel> LostMarks(BoundsLookup lookup, List<MasterBarBounds> bars, int lastDrawnBar, double left)
    {
        if (!hideEmptyStaves || !SimileRests.CanCountAsMusic)
        {
            return [];
        }

        int lastBar = LineMarks.LastBarOfLine(lookup, (int)bars[0].Index, lastDrawnBar);
        return LineMarks.Of(score, ShownTracks(), bars, lastBar, left);
    }

    /// <summary>
    /// alphaTab gives a staff that shows both its standard notation and its tab two bounds for the same bar and does not
    /// say which is which; the standard staff is drawn above the tab.
    /// </summary>
    private static Dictionary<BarBounds, StaffKind> StaffKinds(List<BarBounds> staffBars)
    {
        var kinds = new Dictionary<BarBounds, StaffKind>();
        foreach (var sameBar in staffBars.GroupBy(bounds => bounds.Bar))
        {
            var staff = sameBar.Key.Staff;
            var fromTop = sameBar.OrderBy(bounds => bounds.RealBounds.Y).ToList();
            for (int index = 0; index < fromTop.Count; index++)
            {
                bool isTab = staff.ShowTablature && (!staff.ShowStandardNotation || index == fromTop.Count - 1);
                kinds[fromTop[index]] = isTab ? StaffKind.Tab : StaffKind.Standard;
            }
        }

        return kinds;
    }

    private static SpotBox Box(Bounds bounds, double left, double top) => new(bounds.X - left, bounds.Y - top, bounds.W, bounds.H);

    private static string MarkOf(IEnumerable<Piece> pieces) => string.Concat(pieces.Select(piece =>
    {
        using var bitmap = new SKBitmap((int)Math.Ceiling(piece.Picture.CullRect.Width), (int)Math.Ceiling(piece.Picture.CullRect.Height));
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        canvas.DrawPicture(piece.Picture);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bitmap.Bytes));
    }));

    /// <summary>
    /// The box of the drawn pixels of a piece (whatever their colour), in the line's units; null when nothing is drawn. <paramref name="within"/> (the piece's own
    /// units) limits the search to a part of the piece.
    /// </summary>
    private static SpotBox? InkBox(Piece piece, double left, double top, SpotBox? within = null)
    {
        int pixelWidth = (int)Math.Ceiling(piece.Picture.CullRect.Width);
        int pixelHeight = (int)Math.Ceiling(piece.Picture.CullRect.Height);
        if (pixelWidth <= 0 || pixelHeight <= 0)
        {
            return null;
        }

        using var bitmap = new SKBitmap(pixelWidth, pixelHeight);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        canvas.DrawPicture(piece.Picture);
        var area = within ?? new SpotBox(0, 0, pixelWidth, pixelHeight);
        int fromX = Math.Max(0, (int)Math.Floor(area.X)), toX = Math.Min(pixelWidth, (int)Math.Ceiling(area.X + area.Width));
        int fromY = Math.Max(0, (int)Math.Floor(area.Y)), toY = Math.Min(pixelHeight, (int)Math.Ceiling(area.Y + area.Height));
        int minX = pixelWidth, minY = pixelHeight, maxX = -1, maxY = -1;
        for (int y = fromY; y < toY; y++)
        {
            for (int x = fromX; x < toX; x++)
            {
                if (bitmap.GetPixel(x, y).Alpha >= InkFromAlpha)
                {
                    minX = Math.Min(minX, x);
                    maxX = Math.Max(maxX, x);
                    minY = Math.Min(minY, y);
                    maxY = Math.Max(maxY, y);
                }
            }
        }

        return maxX < 0 ? null : new SpotBox(piece.X + minX - left, piece.Y + minY - top, maxX - minX + 1, maxY - minY + 1);
    }

    /// <summary>
    /// The box of each line of the title frame that holds a song field, where its text is drawn (the frame's own piece, in the line's units): each row's band, limited to the
    /// half of the row its text is aligned to when Words and Music share the row, and to the drawn pixels in it. A row whose text cannot be found gets no box.
    /// </summary>
    private static List<FieldSpot> TitleSpots(Piece frame, List<TitleRow> rows, double left, double top)
    {
        var spots = new List<FieldSpot>();
        double width = frame.Picture.CullRect.Width;
        foreach (var row in rows.Where(row => row.Kind is not null))
        {
            double x = row.Side == TitleSide.Right ? width / 2 : 0;
            double bandWidth = row.Side == TitleSide.Whole ? width : width / 2;
            if (InkBox(frame, left, top, new SpotBox(x, row.Top, bandWidth, row.Height)) is { } box)
            {
                spots.Add(new FieldSpot(row.Kind!.Value, 0, box));
            }
        }

        return spots;
    }

    /// <summary>
    /// The line's pieces joined into one picture, with the pieces drawn above it (title frame, tuning, chord boxes; their empty margins left of the line are cut off).
    /// A short line is made as wide as the tuning and the boxes need; the title frame does not widen it.
    /// </summary>
    private SKPicture Combine(List<Piece> own, List<Piece> above, Piece? frame, double left, double top, List<SectionLabel> labels)
    {
        if (own.Count == 1 && above.Count == 0 && labels.Count == 0)
        {
            return own[0].Picture;
        }

        double right = own.Concat(above.Where(piece => piece != frame)).Max(piece => piece.X + piece.Picture.CullRect.Width);
        double bottom = own.Max(piece => piece.Y + piece.Picture.CullRect.Height);
        int band = labels.Count > 0 ? MarkBandHeight : 0;
        using var recorder = new SKPictureRecorder();
        var canvas = recorder.BeginRecording(SKRect.Create((float)(right - left), (float)(bottom - top + band)));
        foreach (var piece in above)
        {
            canvas.DrawPicture(piece.Picture, (float)(piece.X - left), (float)(piece.Y - top));
            piece.Picture.Dispose();
        }

        // The band of marks goes between the rows above and the music.
        DrawMarks(canvas, labels, (float)(own.Min(piece => piece.Y) - top));
        foreach (var piece in own)
        {
            canvas.DrawPicture(piece.Picture, (float)(piece.X - left), (float)(piece.Y - top + band));
            piece.Picture.Dispose();
        }

        return recorder.EndRecording();
    }

    /// <summary>The marks side by side, each at its bar unless the one before it reaches that far.</summary>
    private void DrawMarks(SKCanvas canvas, List<SectionLabel> labels, float bandTop)
    {
        if (labels.Count == 0)
        {
            return;
        }

        using var letters = new SheetText();
        using var font = new SKFont(SheetFonts.FindTypeface(["Segoe UI"], bold: true, italic: false), MarkSize);
        using var paint = new SKPaint { IsAntialias = true, Color = colours?.Note ?? SKColors.Black };
        float firstFreeX = 0;
        foreach (var label in labels)
        {
            float x = Math.Max((float)label.X, firstFreeX);
            letters.Draw(canvas, label.Text, x, bandTop + MarkSize + 2, SKTextAlign.Left, font, paint);
            firstFreeX = x + SheetFonts.MeasureText(label.Text, font, paint) + MarkGap;
        }
    }

    private sealed record Piece(double X, double Y, SKPicture Picture, int FirstBar);
}

/// <summary>
/// Works out where the marks that alphaTab records no box for are, from the bar, staff and beat boxes and the song. The
/// distances (drawing units, at alphaTab's default size) were measured on drawn pictures: the tempo is drawn at the top of
/// the line, just below the top of the bar's box (whatever else sits over the staff), the capo text directly over the first staff; the time signature ends just before
/// the first beat and the key signature before it; repeat dots sit at the bar's edges. A tempo mark stands at its own
/// share of the bar and is as wide as its word, note and number; the capo text's width is fixed (a two-digit fret is a little wider).
/// </summary>
internal static class FieldRegions
{
    private const double GapAboveStaff = 16.5;
    private const double CapoHeight = 12;
    private const double CapoLeft = 6;
    private const double CapoWidth = 62;
    private const double TempoHeight = 21;
    private const double TempoLeft = -1;
    private const double TempoWidth = 51;
    private const double TempoNoteWidth = 12;
    private const double TempoNoteLeft = 10;
    private const double BarEndWidth = 10;
    private const float TempoFontSize = 14;
    private const double TimeDigitWidth = 11;
    private const double TempoBelowBarTop = 3;
    private const double TimeLeftOfBeat = 31;
    private const double TimeWidth = 16.5;
    private const double KeyRightOfBeatWithTime = 38;
    private const double KeyRightOfBeatAlone = 19;
    private const double AccidentalWidth = 9;
    private const double RepeatWidth = 15;

    public static List<FieldSpot> Of(IReadOnlyList<BarSpot> bars, IReadOnlyList<StaffSpot> staves, IReadOnlyList<BeatSpot> beats, SpotBox? tuning)
    {
        var fields = new List<FieldSpot>();
        double lineTop = staves.Count == 0 ? 0 : staves.Min(staff => staff.Box.Y);
        foreach (var bar in bars)
        {
            var own = staves.Where(staff => staff.Bar.MasterBar.Index == bar.Bar).ToList();
            var top = own.MinBy(staff => staff.Box.Y);
            if (top is null)
            {
                continue;
            }

            AddRepeats(fields, bar, own);
            var firstBeat = FirstBeatOf(beats, top);
            if (firstBeat is null)
            {
                continue;
            }

            AddCapos(fields, bar, own, beats);
            foreach (var staff in own)
            {
                AddSignatures(fields, bar, staff, own, beats, isFirstInLine: bar == bars[0]);
            }

            // The tempo stands at the top of the line, where it is drawn once.
            if (top.Box.Y <= lineTop + 0.5)
            {
                AddTempo(fields, bar, top, firstBeat);
            }
        }

        if (tuning is not null && bars.Count > 0)
        {
            fields.Add(new FieldSpot(FieldKind.Tuning, bars[0].Bar, tuning.Value));
        }

        return fields;
    }

    private static BeatSpot? FirstBeatOf(IReadOnlyList<BeatSpot> beats, StaffSpot staff) =>
        beats.Where(spot => spot.Kind == staff.Kind && spot.Beat.Voice.Bar == staff.Bar && spot.Beat.Voice.Index == 0).MinBy(spot => spot.Box.X);

    private static void AddRepeats(List<FieldSpot> fields, BarSpot bar, List<StaffSpot> own)
    {
        var master = own[0].Bar.MasterBar;
        double top = own.Min(staff => staff.Box.Y);
        double height = own.Max(staff => staff.Box.Y + staff.Box.Height) - top;
        if (master.IsRepeatStart)
        {
            fields.Add(new FieldSpot(FieldKind.RepeatStart, bar.Bar, new SpotBox(bar.Box.X, top, RepeatWidth, height)));
        }

        if (master.RepeatCount > 0)
        {
            fields.Add(new FieldSpot(FieldKind.RepeatEnd, bar.Bar, new SpotBox(bar.Box.X + bar.Box.Width - RepeatWidth, top, RepeatWidth, height)));
        }
    }

    /// <summary>
    /// The time and key signature of one staff. They are drawn on the first bar of the song and where they change; the key also at the start of every line.
    /// A tab staff draws the time only when its track shows no note staff, and never a key; drums have no key.
    /// </summary>
    private static void AddSignatures(List<FieldSpot> fields, BarSpot bar, StaffSpot staff, List<StaffSpot> own, IReadOnlyList<BeatSpot> beats, bool isFirstInLine)
    {
        bool isTabUnderNotes = staff.Kind == StaffKind.Tab
            && own.Any(other => other.Kind == StaffKind.Standard && other.Bar.Staff.Track == staff.Bar.Staff.Track);
        if (isTabUnderNotes || FirstBeatOf(beats, staff) is not { } firstBeat)
        {
            return;
        }

        double firstBeatX = firstBeat.Box.X;
        var master = staff.Bar.MasterBar;
        var before = master.PreviousMasterBar;
        bool showsTime = before is null
            || before.TimeSignatureNumerator != master.TimeSignatureNumerator
            || before.TimeSignatureDenominator != master.TimeSignatureDenominator;
        // A number of two digits, as in 12/8, reaches farther to the left, and the key stands before it.
        double moreDigits = showsTime ? (DigitsOf(master) - 1) * TimeDigitWidth : 0;
        if (showsTime)
        {
            var box = new SpotBox(firstBeatX - TimeLeftOfBeat - moreDigits, staff.Box.Y, TimeWidth + moreDigits, staff.Box.Height);
            fields.Add(new FieldSpot(FieldKind.TimeSignature, bar.Bar, box));
        }

        if (staff.Kind != StaffKind.Standard || staff.Bar.Staff.IsPercussion)
        {
            return;
        }

        int key = (int)WrittenKeySignature.Shown(staff.Bar, staff.ConcertPitch);
        int keyBefore = staff.Bar.PreviousBar is null ? 0 : (int)WrittenKeySignature.Shown(staff.Bar.PreviousBar, staff.ConcertPitch);
        if (key != keyBefore || (isFirstInLine && key != 0))
        {
            // A change to C major is drawn as naturals, one for each sharp or flat taken away.
            double width = AccidentalWidth * Math.Abs(key == 0 ? keyBefore : key);
            double right = firstBeatX - (showsTime ? KeyRightOfBeatWithTime + moreDigits : KeyRightOfBeatAlone);
            fields.Add(new FieldSpot(FieldKind.KeySignature, bar.Bar, new SpotBox(right - width, staff.Box.Y, width, staff.Box.Height)));
        }
    }

    private static int DigitsOf(MasterBar master)
    {
        int largest = (int)Math.Max(master.TimeSignatureNumerator, master.TimeSignatureDenominator);
        return largest.ToString(CultureInfo.InvariantCulture).Length;
    }

    /// <summary>The capo text above the first staff of each track, in bar 1.</summary>
    private static void AddCapos(List<FieldSpot> fields, BarSpot bar, List<StaffSpot> own, IReadOnlyList<BeatSpot> beats)
    {
        var firstOfEachTrack = own.GroupBy(staff => staff.Bar.Staff.Track).Select(track => track.MinBy(staff => staff.Box.Y)!);
        foreach (var staff in firstOfEachTrack.Where(staff => staff.Bar.MasterBar.Index == 0 && staff.Bar.Staff.Capo > 0))
        {
            if (FirstBeatOf(beats, staff) is { } firstBeat)
            {
                double capoTop = staff.Box.Y - GapAboveStaff - CapoHeight;
                fields.Add(new FieldSpot(FieldKind.Capo, bar.Bar, new SpotBox(firstBeat.Box.X + CapoLeft, capoTop, CapoWidth, CapoHeight)));
            }
        }
    }

    /// <summary>The tempo marks above the first staff of the line (over the capo text of the first bar when there is one).</summary>
    private static void AddTempo(List<FieldSpot> fields, BarSpot bar, StaffSpot top, BeatSpot firstBeat)
    {
        var master = top.Bar.MasterBar;
        // alphaTab paints each mark at its share of the way from the first notes to the end of the bar. Of two fields over each
        // other the later mark wins a click, so it is added first.
        double notesEnd = bar.Box.X + bar.Box.Width - BarEndWidth;
        foreach (var mark in master.TempoAutomations.Where(mark => mark.IsVisible).OrderByDescending(mark => mark.RatioPosition))
        {
            double markX = firstBeat.NotesX + ((notesEnd - firstBeat.NotesX) * mark.RatioPosition);
            var box = TempoBox(mark, markX, bar.Box.Y + TempoBelowBarTop);
            fields.Add(new FieldSpot(FieldKind.Tempo, bar.Bar, box, mark.RatioPosition));
        }
    }

    /// <summary>A word starts at the mark's place; without one the note stands half its width before the place.</summary>
    private static SpotBox TempoBox(Automation mark, double markX, double top)
    {
        using var font = new SKFont(SheetFonts.FindTypeface(["Georgia"], bold: true, italic: false), TempoFontSize);
        using var paint = new SKPaint();
        bool hasWord = !string.IsNullOrEmpty(mark.Text);
        double wordWidth = hasWord ? SheetFonts.MeasureText(mark.Text + " ", font, paint) : 0;
        string number = string.Create(CultureInfo.InvariantCulture, $" = {mark.Value}");
        double noteAndNumber = Math.Max(TempoWidth, TempoNoteWidth + SheetFonts.MeasureText(number, font, paint));
        double left = hasWord ? markX + TempoLeft : markX - TempoNoteLeft;
        return new SpotBox(left, top, wordWidth + noteAndNumber, TempoHeight);
    }
}
