using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App;

/// <summary>A track that has notes: its place in the song (it fixes the colour) and its name.</summary>
public sealed record PreviewTrack(int Index, string Name);

/// <summary>One line of the strip's legend: a track's name and the colour its notes have in the picture.</summary>
public sealed record PreviewLegendEntry(string Name, Brush Colour);

/// <summary>
/// The preview strip: one picture of every note of a part, fitted to the strip's width, and one line for the place in
/// it. The picture is a frozen bitmap made off the window's thread, only when the part, the size, the screen scaling
/// or the theme changes; the line is one element that is only moved. Click or drag to move, Left and Right move one beat.
/// </summary>
public sealed class PartPreview : FrameworkElement
{
    public static readonly DependencyProperty PreviewProperty = DependencyProperty.Register(
        nameof(Preview), typeof(NotePreview), typeof(PartPreview), new PropertyMetadata(null, OnPictureInputChanged));

    /// <summary>The line's place in seconds, set while a part plays (one way, the strip never writes it back).</summary>
    public static readonly DependencyProperty PositionProperty = DependencyProperty.Register(
        nameof(Position), typeof(double), typeof(PartPreview), new PropertyMetadata(0.0, OnPositionChanged));

    // The colours are theme brushes set in XAML with DynamicResource, so a switch between light and dark reaches them.
    public static readonly DependencyProperty BackgroundBrushProperty = DependencyProperty.Register(
        nameof(BackgroundBrush), typeof(Brush), typeof(PartPreview), new PropertyMetadata(null, OnPictureInputChanged));

    public static readonly DependencyProperty BorderBrushProperty = DependencyProperty.Register(
        nameof(BorderBrush), typeof(Brush), typeof(PartPreview), new PropertyMetadata(null, OnPictureInputChanged));

    public static readonly DependencyProperty NoteBrushProperty = DependencyProperty.Register(
        nameof(NoteBrush), typeof(Brush), typeof(PartPreview), new PropertyMetadata(null, OnPictureInputChanged));

    /// <summary>The tracks that have notes, for the legend (set with the picture).</summary>
    public static readonly DependencyProperty TracksProperty = DependencyProperty.Register(
        nameof(Tracks), typeof(IReadOnlyList<PreviewTrack>), typeof(PartPreview), new PropertyMetadata(null, OnPictureInputChanged));

    /// <summary>The track names with their colours, for the tooltip (made with the picture, one way).</summary>
    public static readonly DependencyProperty LegendProperty = DependencyProperty.Register(
        nameof(Legend), typeof(IReadOnlyList<PreviewLegendEntry>), typeof(PartPreview), new PropertyMetadata(null));

    public static readonly DependencyProperty LineBrushProperty = DependencyProperty.Register(
        nameof(LineBrush), typeof(Brush), typeof(PartPreview), new PropertyMetadata(null, OnPictureInputChanged));

    /// <summary>The colour of the notes that sound under the line (the theme's accent text colour, set in XAML like the other brushes).</summary>
    public static readonly DependencyProperty LitBrushProperty = DependencyProperty.Register(
        nameof(LitBrush), typeof(Brush), typeof(PartPreview), new PropertyMetadata(null, OnLitBrushChanged));

    /// <summary>The bars marked to practise (two ways: a drag or Shift+arrow sets it, the window clears it); null when nothing is marked.</summary>
    public static readonly DependencyProperty MarkedBarsProperty = DependencyProperty.Register(
        nameof(MarkedBars), typeof(BarRange), typeof(PartPreview),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnMarkedBarsChanged));

    public static readonly DependencyProperty MarkBrushProperty = DependencyProperty.Register(
        nameof(MarkBrush), typeof(Brush), typeof(PartPreview), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private const double MarkOpacity = 0.25;
    private const double DragStartDistance = 4;
    private const double LineWidth = 2;
    private const double TrackHueStep = 47;
    private const double FullTurn = 360;
    private const double HueSector = 60;
    private const int SeekWhileDraggingMilliseconds = 100;

    // Graphics need 3:1 against their background (WCAG 1.4.11); the colours are darkened or lightened until they have it.
    private const double MinimumNoteContrast = 3.0;
    private const double ContrastStep = 0.06;

    private readonly DrawingVisual litVisual = new();
    private readonly DrawingVisual lineVisual = new();
    private readonly TranslateTransform lineShift = new();
    // The notes lit now; the visual is drawn again only when this list changes, not on every move of the line.
    private List<SoundingNote> litNotes = [];
    private int litPixelWidth;
    private int litPixelHeight;
    private double litScale = 1;
    private BitmapSource? picture;
    private CancellationTokenSource? build;
    private double shownSeconds;
    private bool isDragging;
    // A press that moved far enough marks bars; one that did not is a click that jumps.
    private bool isMarking;
    private double pressX;
    private int pressBar;
    // The band shown while a drag is on; MarkedBars (and so the practice loop) changes only when the drag ends.
    private readonly BarMarkDrag markDrag = new();
    private readonly BarMarker marker = new();
    // A held arrow key moves the line on its own, like a drag, until the key comes up or the strip loses the keyboard.
    private readonly HeldSeek heldSeek = new();
    private double lastSentSeconds = -1;
    private long lastSentAt;

    public PartPreview()
    {
        Focusable = true;
        SetResourceReference(FocusVisualStyleProperty, "ListFocus");
        SnapsToDevicePixels = true;
        // The picture has one pixel per bar of notes; smoothing it where the strip sits between two screen pixels would
        // blur every line into a lighter colour.
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
        lineVisual.Transform = lineShift;
        AddVisualChild(litVisual);
        AddVisualChild(lineVisual);
        SizeChanged += (_, _) => RebuildPicture();
        Loaded += (_, _) =>
        {
            SystemParameters.StaticPropertyChanged += OnSystemParameterChanged;
            if (picture == null && Preview != null)
            {
                RebuildPicture();
            }
        };
        Unloaded += (_, _) =>
        {
            SystemParameters.StaticPropertyChanged -= OnSystemParameterChanged;
            build?.Cancel();
        };
    }

    /// <summary>Raised with the new place in seconds when the musician moves the line; at most about 10 times a second while dragging.</summary>
    public event Action<double>? SeekRequested;

    public NotePreview? Preview
    {
        get => (NotePreview?)GetValue(PreviewProperty);
        set => SetValue(PreviewProperty, value);
    }

    public double Position
    {
        get => (double)GetValue(PositionProperty);
        set => SetValue(PositionProperty, value);
    }

    public BarRange? MarkedBars
    {
        get => (BarRange?)GetValue(MarkedBarsProperty);
        set => SetValue(MarkedBarsProperty, value);
    }

    public Brush? MarkBrush
    {
        get => (Brush?)GetValue(MarkBrushProperty);
        set => SetValue(MarkBrushProperty, value);
    }

    public Brush? BackgroundBrush
    {
        get => (Brush?)GetValue(BackgroundBrushProperty);
        set => SetValue(BackgroundBrushProperty, value);
    }

    public Brush? BorderBrush
    {
        get => (Brush?)GetValue(BorderBrushProperty);
        set => SetValue(BorderBrushProperty, value);
    }

    public Brush? NoteBrush
    {
        get => (Brush?)GetValue(NoteBrushProperty);
        set => SetValue(NoteBrushProperty, value);
    }

    public IReadOnlyList<PreviewTrack>? Tracks
    {
        get => (IReadOnlyList<PreviewTrack>?)GetValue(TracksProperty);
        set => SetValue(TracksProperty, value);
    }

    public IReadOnlyList<PreviewLegendEntry>? Legend
    {
        get => (IReadOnlyList<PreviewLegendEntry>?)GetValue(LegendProperty);
        private set => SetValue(LegendProperty, value);
    }

    public Brush? LineBrush
    {
        get => (Brush?)GetValue(LineBrushProperty);
        set => SetValue(LineBrushProperty, value);
    }

    public Brush? LitBrush
    {
        get => (Brush?)GetValue(LitBrushProperty);
        set => SetValue(LitBrushProperty, value);
    }

    /// <summary>Where the line is now, in seconds.</summary>
    public double ShownSeconds => shownSeconds;

    public double DurationSeconds => Preview?.DurationSeconds ?? 0;

    /// <summary>One beat at the line's place; the step of the arrow keys and of a screen reader's small change.</summary>
    public double BeatSeconds => Preview?.BeatSecondsAt(shownSeconds) ?? 0;

    protected override int VisualChildrenCount => 2;

    // The lit notes are under the line.
    protected override Visual GetVisualChild(int index) => index == 0 ? litVisual : lineVisual;

    protected override AutomationPeer OnCreateAutomationPeer() => new PartPreviewAutomationPeer(this);

    /// <summary>One bar at the line's place; the large step of a screen reader.</summary>
    public double BarSeconds => Preview?.BarSecondsAt(shownSeconds) ?? 0;

    /// <summary>Moves the line and the sound to a place (used by screen readers and the keys; a held key is throttled like a drag).</summary>
    public void MoveTo(double seconds, bool force = true)
    {
        double clamped = Math.Clamp(seconds, 0, DurationSeconds);
        ShowLineAt(clamped);
        if (force)
        {
            lastSentSeconds = -1;
        }

        Send(clamped, force);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var size = new Rect(0, 0, ActualWidth, ActualHeight);
        drawingContext.DrawRectangle(BackgroundBrush ?? Brushes.Transparent, null, size);
        if (picture != null)
        {
            drawingContext.DrawImage(picture, size);
        }

        BarRange? shownMark = markDrag.Shown ?? MarkedBars;
        if (shownMark != null && Preview != null && MarkBrush != null)
        {
            BandEdges band = StripBars.EdgesOf(Preview, shownMark, ActualWidth);
            drawingContext.PushOpacity(MarkOpacity);
            drawingContext.DrawRectangle(MarkBrush, null, new Rect(band.Left, 0, Math.Max(1, band.Right - band.Left), ActualHeight));
            drawingContext.Pop();
        }

        if (BorderBrush != null)
        {
            drawingContext.DrawRectangle(null, new Pen(BorderBrush, 1), new Rect(0.5, 0.5, Math.Max(0, ActualWidth - 1), Math.Max(0, ActualHeight - 1)));
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (Preview == null)
        {
            return;
        }

        Focus();
        lastSentSeconds = -1;
        isDragging = CaptureMouse();
        isMarking = false;
        pressX = e.GetPosition(this).X;
        pressBar = StripBars.BarAtX(Preview, pressX, ActualWidth);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!isDragging || Preview == null || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        double x = e.GetPosition(this).X;
        isMarking = isMarking || Math.Abs(x - pressX) >= DragStartDistance;
        if (isMarking)
        {
            ShowMark(pressBar, StripBars.BarAtX(Preview, x, ActualWidth));
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!isDragging)
        {
            return;
        }

        bool wasMarking = isMarking;
        isDragging = false;
        ReleaseMouseCapture();
        if (wasMarking)
        {
            isMarking = false;
            CommitDragMark();
            return;
        }

        // A click without a drag jumps there and clears the mark.
        ClearMark();
        DragTo(e.GetPosition(this).X, force: true);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Preview == null)
        {
            return;
        }

        if (e.Key == Key.Escape && MarkedBars != null)
        {
            e.Handled = true;
            ClearMark();
            return;
        }

        if (e.Key is not (Key.Left or Key.Right))
        {
            return;
        }

        e.Handled = true;
        if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
        {
            // Shift+arrow marks bars from the play position; the line stays where it is.
            int direction = e.Key == Key.Right ? 1 : -1;
            int positionBar = Preview.BarBeatAt(shownSeconds).Bar;
            MarkedBars = marker.Extend(direction, positionBar, Preview.BarCount);
            return;
        }

        heldSeek.KeyDown(e.IsRepeat);

        double step = e.Key == Key.Right ? BeatSeconds : -BeatSeconds;
        MoveTo(shownSeconds + step, force: !e.IsRepeat);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.Key is not (Key.Left or Key.Right))
        {
            return;
        }

        EndHeldKey();
    }

    /// <summary>A key let go after a click elsewhere or in another program is never heard here, so the held key ends with the keyboard.</summary>
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        EndHeldKey();
    }

    /// <summary>The place where a held key was let go reaches the sound; a single press already sent its place.</summary>
    private void EndHeldKey()
    {
        if (heldSeek.EndHeldKey())
        {
            Send(shownSeconds, force: true);
        }
    }

    /// <summary>The mouse was taken away mid-drag (another window, Alt+Tab): the drag ends where the line is.</summary>
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        // A mark made so far stays; a jump that was not finished does not happen.
        CommitDragMark();
        isDragging = false;
        isMarking = false;
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        RebuildPicture();
    }

    private static void OnPictureInputChanged(DependencyObject owner, DependencyPropertyChangedEventArgs eventArgs) =>
        ((PartPreview)owner).RebuildPicture();

    private static void OnMarkedBarsChanged(DependencyObject owner, DependencyPropertyChangedEventArgs eventArgs)
    {
        var strip = (PartPreview)owner;
        if (eventArgs.NewValue == null)
        {
            strip.marker.Clear();
        }

        strip.InvalidateVisual();
    }

    private void ShowMark(int fromBar, int toBar)
    {
        marker.Set(fromBar, toBar);
        markDrag.Move(marker.Range!);
        InvalidateVisual();
    }

    private void CommitDragMark()
    {
        if (markDrag.Finish() is not { } reached)
        {
            return;
        }

        MarkedBars = reached;
        InvalidateVisual();
    }

    private void ClearMark()
    {
        marker.Clear();
        markDrag.Finish();
        MarkedBars = null;
    }

    private static void OnLitBrushChanged(DependencyObject owner, DependencyPropertyChangedEventArgs eventArgs) =>
        ((PartPreview)owner).ShowLitNotes(force: true);

    private static void OnPositionChanged(DependencyObject owner, DependencyPropertyChangedEventArgs eventArgs)
    {
        var strip = (PartPreview)owner;
        if (!strip.isDragging && strip.heldSeek.FollowsPlayback)
        {
            strip.ShowLineAt((double)eventArgs.NewValue);
        }
    }

    private void OnSystemParameterChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName == nameof(SystemParameters.HighContrast))
        {
            RebuildPicture();
        }
    }

    private void DragTo(double x, bool force)
    {
        double fraction = ActualWidth > 0 ? Math.Clamp(x / ActualWidth, 0, 1) : 0;
        double seconds = fraction * DurationSeconds;
        ShowLineAt(seconds);
        Send(seconds, force);
    }

    /// <summary>Tells the sound where to go: at most 10 times a second while dragging, never twice for the same place.</summary>
    private void Send(double seconds, bool force)
    {
        long now = Environment.TickCount64;
        bool tooSoon = !force && now - lastSentAt < SeekWhileDraggingMilliseconds;
        if (tooSoon)
        {
            heldSeek.HoldBack();
            return;
        }

        if (seconds == lastSentSeconds)
        {
            return;
        }

        heldSeek.Sent();
        lastSentSeconds = seconds;
        lastSentAt = now;
        SeekRequested?.Invoke(seconds);
    }

    /// <summary>Moves the one line element; nothing is redrawn.</summary>
    private void ShowLineAt(double seconds)
    {
        double previous = shownSeconds;
        shownSeconds = seconds;
        double duration = DurationSeconds;
        double x = duration > 0 ? Math.Clamp(seconds / duration, 0, 1) * ActualWidth : 0;
        lineShift.X = x;
        ShowLitNotes(force: false);
        // The place counts as a value for screen readers; tell them once per second, and only when one listens.
        if (Math.Floor(previous) != Math.Floor(seconds)
            && AutomationPeer.ListenerExists(AutomationEvents.PropertyChanged)
            && UIElementAutomationPeer.FromElement(this) is PartPreviewAutomationPeer peer)
        {
            peer.RaiseValueChanged(previous, seconds);
        }
    }

    /// <summary>Lights the notes under the line. Only when the notes that sound have changed is the small visual drawn again.</summary>
    private void ShowLitNotes(bool force)
    {
        var notes = Preview;
        bool canLight = notes != null && LitBrush != null && litPixelWidth > 0 && litPixelHeight > 0;
        List<SoundingNote> sounding = canLight ? notes!.SoundingAt(shownSeconds, litPixelWidth, litPixelHeight) : [];
        if (!force && sounding.SequenceEqual(litNotes))
        {
            return;
        }

        litNotes = sounding;
        Brush? litBrush = ReadableLitBrush();
        using var context = litVisual.RenderOpen();
        foreach (var note in sounding)
        {
            double left = note.FirstColumn / litScale;
            double top = note.TopRow / litScale;
            double width = (note.LastColumn - note.FirstColumn + 1) / litScale;
            double height = (note.BottomRow - note.TopRow + 1) / litScale;
            context.DrawRectangle(litBrush, null, new Rect(left, top, width, height));
        }
    }

    /// <summary>
    /// The lit notes' brush: the main colour, moved toward the other side of the theme until it stands out from the note colour it
    /// lights and from the strip (3:1 each; the main colour alone is only 2:1 against white notes in the dark theme). High
    /// contrast and brushes that are not one plain colour are used as they are.
    /// </summary>
    private Brush? ReadableLitBrush()
    {
        if (SystemParameters.HighContrast || LitBrush is not SolidColorBrush main || NoteBrush is not SolidColorBrush note)
        {
            return LitBrush;
        }

        bool isDarkTheme = IsDarkTheme();
        Color background = BackgroundOnSurface(isDarkTheme);
        Color noteOnStrip = Over(note.Color, background);
        Rgb lit = ContrastColours.LitNote(ToRgb(main.Color), ToRgb(noteOnStrip), ToRgb(background), isDarkTheme);
        var brush = new SolidColorBrush(Color.FromRgb(lit.Red, lit.Green, lit.Blue));
        brush.Freeze();
        return brush;
    }

    private static Rgb ToRgb(Color colour) => new(colour.R, colour.G, colour.B);

    /// <summary>The theme is dark when its staff-line colour is light.</summary>
    private bool IsDarkTheme() => Luminance((LineBrush as SolidColorBrush)?.Color ?? Colors.Black) > 0.5;

    private void DrawLine()
    {
        using var context = lineVisual.RenderOpen();
        if (Preview == null || LineBrush == null)
        {
            return;
        }

        // Centered on x = 0 so the transform puts its middle on the place.
        context.DrawRectangle(LineBrush, null, new Rect(-LineWidth / 2, 0, LineWidth, ActualHeight));
    }

    /// <summary>Reads the colours on the window's thread, then makes the bitmap on a worker; an older build is cancelled.</summary>
    private void RebuildPicture()
    {
        build?.Cancel();
        build?.Dispose();
        build = null;
        DrawLine();
        var notes = Preview;
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        int pixelWidth = (int)Math.Round(ActualWidth * scale);
        int pixelHeight = (int)Math.Round(ActualHeight * scale);
        litPixelWidth = notes == null ? 0 : pixelWidth;
        litPixelHeight = notes == null ? 0 : pixelHeight;
        litScale = scale;
        ShowLineAt(isDragging || !heldSeek.FollowsPlayback ? shownSeconds : Position);
        ShowLitNotes(force: true);
        // A hand shows that the picture can be clicked; with no picture there is nothing to click.
        Cursor = notes == null ? null : Cursors.Hand;
        if (notes == null || pixelWidth < 1 || pixelHeight < 1)
        {
            picture = null;
            Legend = null;
            InvalidateVisual();
            return;
        }

        uint[] colours = TrackColours(notes.PartCount);
        Legend = BuildLegend(colours);
        var source = new CancellationTokenSource();
        build = source;
        double dpi = 96 * scale;
        _ = Task.Run(() => Draw(notes, pixelWidth, pixelHeight, colours, dpi), source.Token)
            .ContinueWith(
                task =>
                {
                    if (task.IsCompletedSuccessfully && !source.IsCancellationRequested)
                    {
                        picture = task.Result;
                        InvalidateVisual();
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.None,
                TaskScheduler.FromCurrentSynchronizationContext());
    }

    private List<PreviewLegendEntry> BuildLegend(uint[] colours)
    {
        var legend = new List<PreviewLegendEntry>();
        foreach (var track in Tracks ?? [])
        {
            uint colour = colours[track.Index % colours.Length];
            var brush = new SolidColorBrush(Color.FromRgb((byte)(colour >> 16), (byte)(colour >> 8), (byte)colour));
            brush.Freeze();
            legend.Add(new PreviewLegendEntry(track.Name, brush));
        }

        return legend;
    }

    /// <summary>Lights the pixels of every bar in its track's colour; the result is frozen, so any thread may hold it.</summary>
    private static BitmapSource Draw(NotePreview notes, int width, int height, uint[] colours, double dpi)
    {
        var pixels = new uint[width * height];
        foreach (var bar in notes.Reduce(width, height))
        {
            uint colour = colours[bar.PartIndex % colours.Length];
            for (int row = bar.TopRow; row <= bar.BottomRow; row++)
            {
                pixels[(row * width) + bar.Column] = colour;
            }
        }

        var bitmap = BitmapSource.Create(width, height, dpi, dpi, PixelFormats.Pbgra32, null, pixels, width * 4);
        bitmap.Freeze();
        return bitmap;
    }

    /// <summary>One colour per track: the theme's note colour, turned around the colour wheel for each next track. High contrast keeps one colour.</summary>
    private uint[] TrackColours(int trackCount)
    {
        var baseColour = (NoteBrush as SolidColorBrush)?.Color
            ?? (LineBrush as SolidColorBrush)?.Color
            ?? SystemColors.HighlightColor;
        var colours = new uint[Math.Max(1, trackCount)];
        for (int track = 0; track < colours.Length; track++)
        {
            double turn = SystemParameters.HighContrast ? 0 : track * TrackHueStep;
            colours[track] = Pack(WithContrast(Rotate(baseColour, turn)));
        }

        return colours;
    }

    /// <summary>
    /// Darkens a colour (light theme) or lightens it (dark theme) until it is 3:1 against the strip's background. The
    /// background is the theme's strip fill laid over its card and the window's base colour, because those fills are
    /// see-through.
    /// </summary>
    private Color WithContrast(Color colour)
    {
        bool isDarkTheme = IsDarkTheme();
        Color background = BackgroundOnSurface(isDarkTheme);
        Color target = isDarkTheme ? Colors.White : Colors.Black;
        for (int step = 0; step < 20 && Contrast(colour, background) < MinimumNoteContrast; step++)
        {
            colour = Color.FromRgb(
                Blend(colour.R, target.R), Blend(colour.G, target.G), Blend(colour.B, target.B));
        }

        return colour;
    }

    /// <summary>The strip's fill laid over the card it sits on (the card's own fill is see-through too, over the window's base colour).</summary>
    private Color BackgroundOnSurface(bool isDarkTheme)
    {
        Color fallbackSurface = isDarkTheme ? Color.FromRgb(0x2C, 0x2C, 0x2C) : Colors.White;
        Color surface = fallbackSurface;
        if (TryFindResource("CardBackgroundFillColorDefaultBrush") is SolidColorBrush card
            && TryFindResource("SolidBackgroundFillColorBaseBrush") is SolidColorBrush windowBase)
        {
            surface = Over(card.Color, windowBase.Color);
        }

        var fill = (BackgroundBrush as SolidColorBrush)?.Color ?? surface;
        return Over(fill, surface);
    }

    /// <summary>A see-through colour laid over a see-through-free one.</summary>
    private static Color Over(Color top, Color bottom)
    {
        double alpha = top.A / 255.0;
        return Color.FromRgb(
            ToByte(((top.R * alpha) + (bottom.R * (1 - alpha))) / 255),
            ToByte(((top.G * alpha) + (bottom.G * (1 - alpha))) / 255),
            ToByte(((top.B * alpha) + (bottom.B * (1 - alpha))) / 255));
    }

    private static byte Blend(byte from, byte to) => (byte)Math.Round(from + ((to - from) * ContrastStep));

    private static double Contrast(Color first, Color second)
    {
        double light = Math.Max(Luminance(first), Luminance(second));
        double dark = Math.Min(Luminance(first), Luminance(second));
        return (light + 0.05) / (dark + 0.05);
    }

    /// <summary>WCAG relative luminance.</summary>
    private static double Luminance(Color colour) =>
        (0.2126 * Linear(colour.R)) + (0.7152 * Linear(colour.G)) + (0.0722 * Linear(colour.B));

    private static double Linear(byte channel)
    {
        double value = channel / 255.0;
        return value <= 0.03928 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }

    private static uint Pack(Color colour) => 0xFF000000u | ((uint)colour.R << 16) | ((uint)colour.G << 8) | colour.B;

    /// <summary>The same colour with its hue turned by some degrees (brightness and strength stay, so it fits the theme).</summary>
    private static Color Rotate(Color colour, double degrees)
    {
        if (degrees == 0)
        {
            return colour;
        }

        double red = colour.R / 255.0;
        double green = colour.G / 255.0;
        double blue = colour.B / 255.0;
        double highest = Math.Max(red, Math.Max(green, blue));
        double lowest = Math.Min(red, Math.Min(green, blue));
        double chroma = highest - lowest;
        if (chroma == 0)
        {
            // A grey has no hue to turn: lighter and darker greys still tell tracks apart a little.
            return colour;
        }

        double hue = highest == red ? ((green - blue) / chroma % 6)
            : highest == green ? ((blue - red) / chroma) + 2
            : ((red - green) / chroma) + 4;
        double turned = (((hue * HueSector) + degrees) % FullTurn + FullTurn) % FullTurn / HueSector;
        double second = chroma * (1 - Math.Abs((turned % 2) - 1));
        var (r, g, b) = (int)turned switch
        {
            0 => (chroma, second, 0.0),
            1 => (second, chroma, 0.0),
            2 => (0.0, chroma, second),
            3 => (0.0, second, chroma),
            4 => (second, 0.0, chroma),
            _ => (chroma, 0.0, second),
        };
        double match = lowest;
        return Color.FromRgb(ToByte(r + match), ToByte(g + match), ToByte(b + match));
    }

    private static byte ToByte(double fraction) => (byte)Math.Round(Math.Clamp(fraction, 0, 1) * 255);

    /// <summary>What a screen reader sees: a slider whose value is the place in seconds.</summary>
    private sealed class PartPreviewAutomationPeer(PartPreview strip) : FrameworkElementAutomationPeer(strip), IRangeValueProvider
    {
        public double Value => strip.ShownSeconds;

        public double Minimum => 0;

        public double Maximum => strip.DurationSeconds;

        public double SmallChange => strip.BeatSeconds;

        public double LargeChange => strip.BarSeconds;

        public bool IsReadOnly => strip.Preview == null;

        public override object? GetPattern(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.RangeValue ? this : base.GetPattern(patternInterface);

        public void SetValue(double value)
        {
            if (IsReadOnly)
            {
                throw new ElementNotEnabledException();
            }

            if (value < Minimum || value > Maximum)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The place must be inside the part.");
            }

            strip.MoveTo(value);
        }

        public void RaiseValueChanged(double oldValue, double newValue) =>
            RaisePropertyChangedEvent(RangeValuePatternIdentifiers.ValueProperty, oldValue, newValue);

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Slider;

        protected override string GetClassNameCore() => nameof(PartPreview);
    }
}
