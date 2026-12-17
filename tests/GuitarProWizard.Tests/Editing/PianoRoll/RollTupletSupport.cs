using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>What the tuplet tests of the piano roll share: a screen, the change a roll edit makes, a one-line text of a bar, and a gesture rig.</summary>
internal static class RollTupletSupport
{
    public const int Quarter = 960;
    public const int OpenLowA = 45;

    public static EditorScreen Screen(string bars) =>
        new(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . " + bars), "", SongPlace.New, [], []));

    public static RollChangeCommand Command(IReadOnlyList<RollNoteChange> additions, int gridStepTicks, GridTuplet tuplet) =>
        new(0, 0, 0, [], additions, "Test change", gridStepTicks, tuplet);

    public static RollNoteChange NewNote(long start, int ticks, int pitch = OpenLowA) => new(start, ticks, ticks, pitch);

    public static bool IsTuplet(Beat beat) => beat.TupletNumerator > 1 || beat.TupletDenominator > 1;

    /// <summary>One text per beat, "start+length:duration-or-rest[tuplet]", so a test checks beat by beat.</summary>
    public static string Describe(Score score, int bar = 0)
    {
        var parts = new List<string>();
        double cursor = 0;
        foreach (var beat in score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats)
        {
            string what = beat.Notes.Count == 0 ? "r" : string.Join(",", beat.Notes.Select(note => (int)note.RealValue));
            string tuplet = IsTuplet(beat) ? $"[{beat.TupletNumerator}:{beat.TupletDenominator}]" : "";
            parts.Add($"{Math.Round(cursor)}+{Math.Round(beat.DisplayDuration)}:{beat.Duration}{(beat.Dots > 0 ? "." : "")}:{what}{tuplet}");
            cursor += beat.DisplayDuration;
        }

        return string.Join(" ", parts);
    }

    /// <summary>The beats of the first bar that carry notes.</summary>
    public static List<Beat> NoteBeats(Score score, int bar = 0) =>
        [.. score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats.Where(beat => beat.Notes.Count > 0)];

    /// <summary>The notes of the song as the roll reads them: "start+length", in time order.</summary>
    public static List<string> NotesRead(Score score)
    {
        var model = RollModel.Build(score, 0, 0);
        return [.. Enumerable.Range(0, model.Time.BarCount).SelectMany(model.NotesInBar).Where(note => !note.IsFaint).OrderBy(note => note.Start).Select(note => $"{note.Start}+{note.SoundTicks}")];
    }

    /// <summary>The start of place <paramref name="place"/> of a tuplet group of <paramref name="notes"/> places that sounds <paramref name="length"/> ticks from <paramref name="start"/>.</summary>
    public static long PlaceStart(long start, int length, int notes, int place) => start + (long)Math.Round((double)length * place / notes, MidpointRounding.AwayFromZero);

    /// <summary>A screen, the roll model of its first staff, a viewport with 0.1 pixel per tick (a quarter is 96 px) and the pencil gestures on a grid.</summary>
    internal sealed class Rig
    {
        public Rig(EditorScreen screen, int gridStepTicks, GridTuplet tuplet)
        {
            Screen = screen;
            Model = RollModel.Build(Screen.Score, 0, 0);
            View = new RollViewport { Width = 900, Height = 400 };
            View.SetSong(Model.Time);
            View.BeatWidth = 96;
            View.RowHeight = 14;
            View.TopPitch = 70;
            Gestures = new RollGestures(Model, View) { Tool = RollTool.Pencil, GridStepTicks = gridStepTicks, TripletGrid = tuplet, PencilTicks = Quarter };
        }

        public EditorScreen Screen { get; }

        public RollModel Model { get; private set; }

        public RollViewport View { get; }

        public RollGestures Gestures { get; }

        public double X(long tick) => View.XOf(tick) + 1;

        public double Y(int pitch) => View.YOf(pitch) + (View.RowHeight / 2);

        /// <summary>Changes the grid the next gestures snap to.</summary>
        public void UseGrid(int gridStepTicks, GridTuplet tuplet)
        {
            Gestures.GridStepTicks = gridStepTicks;
            Gestures.TripletGrid = tuplet;
        }

        public RollAction? Click(long tick, int pitch)
        {
            Gestures.Press(X(tick), Y(pitch), RollButton.Left, RollModifiers.None, 1);
            Gestures.Release(X(tick), Y(pitch));
            return Gestures.Finished;
        }

        public RollAction? Drag(double fromX, double fromY, double toX, double toY)
        {
            Gestures.Press(fromX, fromY, RollButton.Left, RollModifiers.None, 1);
            Gestures.Move((fromX + toX) / 2, (fromY + toY) / 2, RollModifiers.None);
            Gestures.Move(toX, toY, RollModifiers.None);
            Gestures.Release(toX, toY);
            return Gestures.Finished;
        }

        /// <summary>Drags the middle of the note that starts at <paramref name="start"/> by <paramref name="ticks"/> ticks.</summary>
        public RollAction? DragNote(long start, int pitch, int ticks)
        {
            double fromX = X(start) + 8;
            return Drag(fromX, Y(pitch), fromX + (ticks * View.PixelsPerTick), Y(pitch));
        }

        /// <summary>Drags the end edge of the note that ends at <paramref name="end"/> to <paramref name="toTick"/>.</summary>
        public RollAction? DragEnd(long end, int pitch, long toTick) => Drag(View.XOf(end) - 2, Y(pitch), X(toTick), Y(pitch));

        /// <summary>Applies the finished edit to the song and reads the model again; returns the edit.</summary>
        public RollEdit Apply(RollAction? action)
        {
            var edit = Assert.IsType<RollEdit>(action);
            var result = Screen.Apply(edit.Command);
            Assert.True(result.Success, result.Message);
            Model = RollModel.Build(Screen.Score, 0, 0);
            Gestures.Model = Model;
            return edit;
        }
    }
}
