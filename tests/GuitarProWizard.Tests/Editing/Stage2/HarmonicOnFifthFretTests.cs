using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>
/// The owner could not set a natural, artificial or pinch harmonic on fret 5 of the fifth string. Every way the editor offers (the Harmonic dialog and the roll's
/// harmonic tools, which the keys, the Tools window, the menus and the right-click menu all run) sets each kind on a plain note of every string of a guitar and a bass,
/// keeps the fret (or moves it only to keep the pitch), and sounds the harmonic's pitch. A refusal is only where no harmonic rings (natural on an open string or on frets 1, 2, 10, 11).
/// </summary>
public class HarmonicOnFifthFretTests
{
    private const int OctaveAbove = 12;

    /// <summary>Open string pitches, highest string first (Guitar Pro numbering: string 1 is the highest).</summary>
    private static readonly int[] GuitarOpen = [64, 59, 55, 50, 45, 40];
    private static readonly int[] BassOpen = [43, 38, 33, 28];

    private static Score Make(bool isBass, int guitarProString, int fret)
    {
        string tuning = isBass ? "\\tuning g2 d2 a1 e1 " : "";
        return TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"G\" {tuning}:4 {fret}.{guitarProString} r r r |");
    }

    private static EditResult Run(Score score, string toolId, params (string Key, string Text)[] settings)
    {
        var tool = EditorTools.Registry.ForId(toolId)!;
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.Selection.SelectNote(NoteAt(score, GuitarTrack, 0));
        var values = settings.Aggregate(ToolValues.Defaults(tool.Fields), (current, setting) => current.With(setting.Key, setting.Text));
        return tool.Run(screen, values);
    }

    /// <summary>The ways: the Harmonic dialog (key, Tools window, Technique menu), and the roll's natural and other-harmonic tools.</summary>
    private static EditResult SetKind(Score score, string way, HarmonicType kind)
    {
        if (way == "dialog")
        {
            return Run(score, "harmonic", ("type", kind == HarmonicType.Tap ? "Tapped" : kind.ToString()));
        }

        return kind switch
        {
            HarmonicType.Natural => Run(score, "natural-harmonic"),
            HarmonicType.Artificial => Run(score, "other-harmonics", ("type", "Artificial harmonic")),
            HarmonicType.Pinch => Run(score, "other-harmonics", ("type", "Pinch harmonic")),
            _ => Run(score, "other-harmonics", ("type", "Tapped harmonic")),
        };
    }

    public static TheoryData<string, bool, int, int, HarmonicType> Cases()
    {
        var cases = new TheoryData<string, bool, int, int, HarmonicType>();
        foreach (string way in new[] { "dialog", "roll" })
        {
            foreach (bool isBass in new[] { false, true })
            {
                int strings = isBass ? BassOpen.Length : GuitarOpen.Length;
                for (int guitarProString = 1; guitarProString <= strings; guitarProString++)
                {
                    foreach (int fret in new[] { 0, 1, 2, 3, 4, 5, 7, 9, 10, 12 })
                    {
                        var kinds = way == "dialog"
                            ? new[] { HarmonicType.Natural, HarmonicType.Artificial, HarmonicType.Pinch, HarmonicType.Tap, HarmonicType.Semi, HarmonicType.Feedback }
                            : new[] { HarmonicType.Natural, HarmonicType.Artificial, HarmonicType.Pinch, HarmonicType.Tap };
                        kinds.ToList().ForEach(kind => cases.Add(way, isBass, guitarProString, fret, kind));
                    }
                }
            }
        }

        return cases;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void EachKind_OnAPlainNote_IsSetWhereAHarmonicRings_AndSoundsTheHarmonicPitch(string way, bool isBass, int guitarProString, int fret, HarmonicType kind)
    {
        var score = Make(isBass, guitarProString, fret);
        int openPitch = (isBass ? BassOpen : GuitarOpen)[guitarProString - 1];
        bool isNatural = kind == HarmonicType.Natural;

        var result = SetKind(score, way, kind);

        var note = NoteAt(score, GuitarTrack, 0);
        if (isNatural && !HarmonicPitches.Rings(fret))
        {
            Assert.False(result.Success);
            Assert.Contains("natural harmonic rings only", result.Message);
            Assert.Equal(HarmonicType.None, note.HarmonicType);
            return;
        }

        Assert.True(result.Success, result.Message);
        Assert.Equal(kind, note.HarmonicType);
        // Natural: the harmonic of its fret (a plain fret 12 keeps its fret). Others: the fret keeps, the harmonic rings an octave up; from the 12th fret up the note moves down and keeps its pitch.
        int expectedPitch = isNatural ? openPitch + HarmonicPitches.Above(fret) : openPitch + (fret >= OctaveAbove ? fret : fret + OctaveAbove);

        Assert.Equal(expectedPitch, (int)note.RealValue);
        Assert.Equal(isNatural ? fret : fret >= OctaveAbove ? fret - OctaveAbove : fret, (int)note.Fret);
    }
}
