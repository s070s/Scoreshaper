using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GuitarProWizard.Core.Midi;

namespace GuitarProWizard.App;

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

    public static readonly DependencyProperty LineBrushProperty = DependencyProperty.Register(
        nameof(LineBrush), typeof(Brush), typeof(PartPreview), new PropertyMetadata(null, OnPictureInputChanged));

    private const double LineWidth = 2;
    private const double TrackHueStep = 47;
    private const double FullTurn = 360;
    private const double HueSector = 60;
    private const int SeekWhileDraggingMilliseconds = 100;

    private readonly DrawingVisual lineVisual = new();
    private readonly TranslateTransform lineShift = new();
    private BitmapSource? picture;
    private CancellationTokenSource? build;
    private double shownSeconds;
    private bool isDragging;
    // A held arrow key moves the line on its own, like a drag, until the key comes up.
    private bool isKeyHeld;
    // A place that Send held back (too soon after the last seek) and that has not reached the sound yet.
    private bool hasHeldBackSeek;
    private double lastSentSeconds = -1;
    private long lastSentAt;

    public PartPreview()
    {
        Focusable = true;
        SnapsToDevicePixels = true;
        lineVisual.Transform = lineShift;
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

    public Brush? LineBrush
    {
        get => (Brush?)GetValue(LineBrushProperty);
        set => SetValue(LineBrushProperty, value);
    }

    /// <summary>Where the line is now, in seconds.</summary>
    public double ShownSeconds => shownSeconds;

    public double DurationSeconds => Preview?.DurationSeconds ?? 0;

    /// <summary>One beat at the line's place; the step of the arrow keys and of a screen reader's small change.</summary>
    public double BeatSeconds => Preview?.BeatSecondsAt(shownSeconds) ?? 0;

    protected override int VisualChildrenCount => 1;

    protected override Visual GetVisualChild(int index) => lineVisual;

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
        DragTo(e.GetPosition(this).X, force: true);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (isDragging && e.LeftButton == MouseButtonState.Pressed)
        {
            DragTo(e.GetPosition(this).X, force: false);
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!isDragging)
        {
            return;
        }

        isDragging = false;
        ReleaseMouseCapture();
        // The last place always reaches the sound, even when the throttle held it back.
        DragTo(e.GetPosition(this).X, force: true);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Preview == null || e.Key is not (Key.Left or Key.Right))
        {
            return;
        }

        e.Handled = true;
        if (e.IsRepeat)
        {
            isKeyHeld = true;
        }

        double step = e.Key == Key.Right ? BeatSeconds : -BeatSeconds;
        MoveTo(shownSeconds + step, force: !e.IsRepeat);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (Preview == null || e.Key is not (Key.Left or Key.Right))
        {
            return;
        }

        isKeyHeld = false;
        // The place where a held key was let go reaches the sound; a single press already sent its place.
        if (hasHeldBackSeek)
        {
            Send(shownSeconds, force: true);
        }
    }

    /// <summary>The mouse was taken away mid-drag (another window, Alt+Tab): the drag ends where the line is.</summary>
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (isDragging)
        {
            isDragging = false;
            Send(shownSeconds, force: true);
        }
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        RebuildPicture();
    }

    private static void OnPictureInputChanged(DependencyObject owner, DependencyPropertyChangedEventArgs eventArgs) =>
        ((PartPreview)owner).RebuildPicture();

    private static void OnPositionChanged(DependencyObject owner, DependencyPropertyChangedEventArgs eventArgs)
    {
        var strip = (PartPreview)owner;
        if (!strip.isDragging && !strip.isKeyHeld)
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
            hasHeldBackSeek = true;
            return;
        }

        if (seconds == lastSentSeconds)
        {
            return;
        }

        hasHeldBackSeek = false;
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
        // The place counts as a value for screen readers; tell them once per second, and only when one listens.
        if (Math.Floor(previous) != Math.Floor(seconds)
            && AutomationPeer.ListenerExists(AutomationEvents.PropertyChanged)
            && UIElementAutomationPeer.FromElement(this) is PartPreviewAutomationPeer peer)
        {
            peer.RaiseValueChanged(previous, seconds);
        }
    }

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
        ShowLineAt(isDragging || isKeyHeld ? shownSeconds : Position);
        var notes = Preview;
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        int pixelWidth = (int)Math.Round(ActualWidth * scale);
        int pixelHeight = (int)Math.Round(ActualHeight * scale);
        if (notes == null || pixelWidth < 1 || pixelHeight < 1)
        {
            picture = null;
            InvalidateVisual();
            return;
        }

        uint[] colours = TrackColours(notes.PartCount);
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
            colours[track] = Pack(Rotate(baseColour, turn));
        }

        return colours;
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
