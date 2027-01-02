using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Media;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App;

/// <summary>
/// The whole-song strip of the Editor (SongOverview is its model): one row per track, one cell per bar, drawn in one
/// OnRender like PartPreview (a run of filled bars is one rectangle, so a song with hundreds of bars and many tracks
/// stays cheap). Clicks and drags are handled by EditorView, which gives the model the pointer and the strip's width.
/// Colours are the score colours of App.xaml, looked up at each drawing, so a Windows theme change shows at once.
/// </summary>
public sealed class EditorOverview : FrameworkElement
{
    public static readonly DependencyProperty ModelProperty = DependencyProperty.Register(
        nameof(Model), typeof(SongOverview), typeof(EditorOverview),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Changes after every edit, cursor move or selection change: the model is the same object, so this makes the strip draw again.</summary>
    public static readonly DependencyProperty VersionProperty = DependencyProperty.Register(
        nameof(Version), typeof(int), typeof(EditorOverview),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender, OnVersionChanged));

    private const double EmptyCellOpacity = 0.12;
    private const double FilledCellOpacity = 0.6;
    private const double RowGap = 1;
    private const double CursorThickness = 1.5;
    private const int MarkLanes = 5;
    private const double LabelFontSize = 12;

    private double measuredHeight;

    public SongOverview? Model
    {
        get => (SongOverview?)GetValue(ModelProperty);
        set => SetValue(ModelProperty, value);
    }

    public int Version
    {
        get => (int)GetValue(VersionProperty);
        set => SetValue(VersionProperty, value);
    }

    /// <summary>An added track or section makes the strip taller. A cursor move changes no height, so it measures nothing.</summary>
    private static void OnVersionChanged(DependencyObject sender, DependencyPropertyChangedEventArgs eventArgs)
    {
        var strip = (EditorOverview)sender;
        if ((strip.Model?.Height ?? 0) != strip.measuredHeight)
        {
            strip.InvalidateMeasure();
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        measuredHeight = Model?.Height ?? 0;
        return new(double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width, measuredHeight);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (Model is not { BarCount: > 0, TrackCount: > 0 } model)
        {
            return;
        }

        double unit = ActualWidth / model.BarCount;
        Brush note = ResourceBrush("ScoreNoteBrush", Brushes.Black);
        Brush line = ResourceBrush("ScoreStaffLineBrush", Brushes.Gray);
        Brush fill = ResourceBrush("ScoreCursorFillBrush", Brushes.Transparent);
        Brush box = ResourceBrush("ScoreCursorBoxBrush", Brushes.DodgerBlue);
        double rowHeight = model.RowHeight;
        double cellHeight = rowHeight >= RowGap * 4 ? rowHeight - RowGap : rowHeight;

        // A clear rectangle over the whole strip, so a click in the gaps and in the marks band reaches it too.
        drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, model.Height));
        drawingContext.PushOpacity(EmptyCellOpacity);
        for (int track = 0; track < model.TrackCount; track++)
        {
            drawingContext.DrawRectangle(line, null, new Rect(0, model.RowTop(track), ActualWidth, cellHeight));
        }

        drawingContext.Pop();
        for (int track = 0; track < model.TrackCount; track++)
        {
            // A track the person gave a colour (track menu, Colour) shows its row in it, at full strength so that the colour stands out from the empty cells.
            Brush? ownColour = TrackColourBrushes.Of(model.ColourOf(track));
            drawingContext.PushOpacity(ownColour is null ? FilledCellOpacity : 1);
            Brush rowBrush = ownColour ?? note;
            model.FilledRuns(track).ToList().ForEach(run => drawingContext.DrawRectangle(rowBrush, null, RunRectangle(run, unit, model.RowTop(track), cellHeight)));
            drawingContext.Pop();
        }

        var outline = new Pen(box, 1);
        for (int track = 0; track < model.TrackCount; track++)
        {
            model.SelectedRuns(track).ToList().ForEach(run => drawingContext.DrawRectangle(fill, outline, RunRectangle(run, unit, model.RowTop(track), cellHeight)));
        }

        DrawMarks(drawingContext, model, box, unit);
        DrawLabels(drawingContext, model, note, unit);
        double cursorWidth = Math.Max(unit, CursorThickness);
        drawingContext.DrawRectangle(null, new Pen(box, CursorThickness), new Rect(model.CursorBar * unit, 0, cursorWidth, model.Height));
        AutomationProperties.SetItemStatus(this, $"Bar {model.CursorBar + 1} of {model.BarCount}");
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new OverviewPeer(this);

    /// <summary>Five thin lanes in the top band: key changes, time changes, tempo changes, section markers and jumps.</summary>
    private static void DrawMarks(DrawingContext drawingContext, SongOverview model, Brush brush, double unit)
    {
        double laneHeight = SongOverview.MarkRowHeight / MarkLanes;
        var lanes = new[] { OverviewMarks.Key, OverviewMarks.Time, OverviewMarks.Tempo, OverviewMarks.Section, OverviewMarks.Jump };
        for (int lane = 0; lane < lanes.Length; lane++)
        {
            foreach (int bar in model.BarsWith(lanes[lane]))
            {
                drawingContext.DrawRectangle(brush, null, new Rect(bar * unit, lane * laneHeight, Math.Max(unit, CursorThickness), laneHeight - RowGap));
            }
        }
    }

    /// <summary>The name of each marker under the marks, from its bar to the next marker's bar (cut with an ellipsis when it does not fit).</summary>
    private void DrawLabels(DrawingContext drawingContext, SongOverview model, Brush brush, double unit)
    {
        var typeface = new Typeface(SystemFonts.MessageFontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var labels = model.Labels;
        for (int index = 0; index < labels.Count; index++)
        {
            double left = labels[index].Bar * unit;
            double right = index + 1 < labels.Count ? labels[index + 1].Bar * unit : ActualWidth;
            if (right - left < LabelFontSize)
            {
                continue;
            }

            var text = new FormattedText(labels[index].Text, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection, typeface, LabelFontSize, brush, pixelsPerDip)
            {
                MaxTextWidth = right - left,
                MaxLineCount = 1,
                Trimming = TextTrimming.CharacterEllipsis,
            };
            drawingContext.DrawText(text, new Point(left, SongOverview.MarkRowHeight));
        }
    }

    private static Rect RunRectangle(BarRun run, double unit, double top, double height) =>
        new(run.FirstBar * unit, top, (run.LastBar - run.FirstBar + 1) * unit, height);

    private static Brush ResourceBrush(string key, Brush fallback) => Application.Current.TryFindResource(key) as Brush ?? fallback;

    /// <summary>UI Automation reads the strip as a range: the cursor's bar number, from 1 to the number of bars. Setting it moves the cursor there.</summary>
    private sealed class OverviewPeer(EditorOverview owner) : FrameworkElementAutomationPeer(owner), IRangeValueProvider
    {
        public bool IsReadOnly => true;

        public double LargeChange => 10;

        public double Maximum => Math.Max(1, owner.Model?.BarCount ?? 1);

        public double Minimum => 1;

        public double SmallChange => 1;

        public double Value => (owner.Model?.CursorBar ?? 0) + 1;

        public override object? GetPattern(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.RangeValue ? this : base.GetPattern(patternInterface);

        public void SetValue(double value) => throw new InvalidOperationException("The overview is read only: click a bar or use Go to.");

        protected override string GetHelpTextCore() => GuitarProWizard.Core.Music.Counts.Of(owner.Model?.SelectedCells ?? 0, "cell") + " selected";

        protected override string GetClassNameCore() => nameof(EditorOverview);

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Custom;
    }
}
