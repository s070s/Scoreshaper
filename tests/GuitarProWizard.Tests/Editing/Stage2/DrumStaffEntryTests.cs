using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>Entering drums on the staff (E2-0156, E2-0160..E2-0165, E2-0510..E2-0513): a tooltip with the piece name, up to 6 hits on a beat, and no ties on a drum track.</summary>
[Collection(AlphaTabCollection.Name)]
public class DrumStaffEntryTests
{
    private const string DrumSong = "\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 36 42 38 42 | r r r r |";
    private const string GuitarSong = "\\title \"T\" . \\track \"G\" :4 0.6 2.6 3.6 5.6 |";
    private const int MostHits = 6;
    private const int ViewportWidth = 1100;
    private const int ViewportHeight = 700;
    private const int ProbeStep = 6;

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static List<string> TipsOver(EditorScreen screen)
    {
        screen.SetViewport(ViewportWidth, ViewportHeight, 1);
        screen.Draw().Dispose();
        var tips = new List<string>();
        for (int y = 0; y < ViewportHeight; y += ProbeStep)
        {
            for (int x = 0; x < ViewportWidth; x += ProbeStep)
            {
                string tip = screen.DrumTipAt(x, y);
                if (tip.Length > 0)
                {
                    tips.Add(tip);
                }
            }
        }

        return tips;
    }

    [Fact]
    public void AnEmptyBeat_TakesUpTo6Hits_AndTheSeventhIsRefusedWithAPlainSentence()
    {
        var screen = Open(DrumSong);
        Assert.True(screen.Apply(new SetKitMapCommand(0, KitMap.Standard(screen.Score.Tracks[0]))).Success);
        screen.Cursor.GoToBar(1);
        var pieces = DrumKit.PiecesOf(screen.Score.Tracks[0].Staves[0]);

        for (int index = 0; index < MostHits; index++)
        {
            var added = PaneEntry.ToggleDrum(screen, pieces[index].Sound);
            Assert.True(added.Success, added.Message);
        }

        var seventh = PaneEntry.ToggleDrum(screen, pieces[MostHits].Sound);

        Assert.False(seventh.Success);
        Assert.Equal("A drum beat holds up to 6 hits, one for each drum. Take one off first.", seventh.Message);
        Assert.Equal(MostHits, screen.Score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Notes.Count);
        Assert.True(PaneEntry.ToggleDrum(screen, pieces[0].Sound).Success);
        Assert.True(PaneEntry.ToggleDrum(screen, pieces[MostHits].Sound).Success);
    }

    [Fact]
    public void ADrumHit_CannotBeTied_TheTieButtonIsRefused()
    {
        var screen = Open(DrumSong);
        screen.Cursor.GoToBar(0, 0);
        screen.Cursor.NextBeat();
        var tie = new TieCommand([BeatPosition.Of(screen.Cursor.CurrentBeat!)]);

        var result = screen.Apply(tie);

        Assert.False(result.Success);
        Assert.Equal("Drum hits do not tie.", result.Message);
    }

    [Fact]
    public void OverADrumStaff_TheTooltipNamesThePieceAndItsMidiNumber_AndAGuitarStaffHasNone()
    {
        var tips = TipsOver(Open(DrumSong));

        Assert.NotEmpty(tips);
        Assert.Contains("Kick, MIDI 36", tips);
        Assert.Contains("Closed hi-hat, MIDI 42", tips);
        Assert.All(tips, tip => Assert.Matches(@"^.+, MIDI \d+$", tip));
        Assert.Empty(TipsOver(Open(GuitarSong)));
    }

    [Fact]
    public void ARenamedPiece_ShowsItsNewNameInTheTooltipAndOnTheHit()
    {
        var screen = Open(DrumSong);
        var state = new KitMapWindowState(screen, 0);
        state.Rows.Single(row => row.Sound == 36).Name = "Boom";
        Assert.True(state.Commit().Success);

        var tips = TipsOver(screen);
        var hit = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];

        Assert.Contains("Boom, MIDI 36", tips);
        Assert.Equal("Boom", DrumKit.NameOf(screen.Score.Tracks[0].Staves[0], MusicReader.SoundingPitch(hit)));
    }

    /// <summary>A point of the drawn music, over the empty second bar, where the tooltip says these words; the first one from the left.</summary>
    private static (double X, double Y) PointInTheEmptyBar(EditorScreen screen, string words)
    {
        for (int x = ViewportWidth - 1; x >= 0; x -= ProbeStep)
        {
            for (int y = 0; y < ViewportHeight; y += 2)
            {
                if (screen.HitAt(x, y) is { Note: null } hit && hit.Beat.Voice.Bar.Index == 1 && screen.DrumTipAt(x, y) == words)
                {
                    return (x, y);
                }
            }
        }

        throw new InvalidOperationException($"No place in bar 2 says {words}.");
    }

    /// <summary>alphaTex gives a track only the drums it uses; a drum track of the app has the whole built-in list, with the side stick on the snare's line.</summary>
    private static EditorScreen OpenWithTheBuiltInList(string song)
    {
        var screen = Open(song);
        var builtInList = KitMapWindowTests.OpenNewDrums().Score.Tracks[1].PercussionArticulations.ToList();
        builtInList.ForEach(screen.Score.Tracks[0].PercussionArticulations.Add);
        return screen;
    }

    [Fact]
    public void AClickOnTheSnaresPlaceInAnEmptyBar_NamesAndWritesTheSnare()
    {
        var screen = OpenWithTheBuiltInList(DrumSong);
        screen.SetViewport(ViewportWidth, ViewportHeight, 1);
        screen.Draw().Dispose();
        var (x, y) = PointInTheEmptyBar(screen, "Snare, MIDI 38");

        new EditorMouse(screen).Press(x, y, false, false);
        var typed = new EditorKeyActions(screen, new EditorToolbar(screen)).Do(EditorAction.Fret);

        Assert.True(typed.Success, typed.Message);
        var hit = Assert.Single(screen.Score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats.SelectMany(beat => beat.Notes));
        Assert.Equal(38, MusicReader.SoundingPitch(hit));
    }

    [Fact]
    public void AClickOnASideStickThatIsThere_StillTakesTheSideStick()
    {
        var screen = OpenWithTheBuiltInList(DrumSong.Replace("r r r r", "37 r r r", StringComparison.Ordinal));
        screen.SetViewport(ViewportWidth, ViewportHeight, 1);
        screen.Draw().Dispose();
        var points = Enumerable.Range(0, ViewportWidth).SelectMany(x => Enumerable.Range(0, ViewportHeight / 2).Select(y => (X: (double)x, Y: y * 2.0)));
        var (noteX, noteY) = points.First(point => screen.HitAt(point.X, point.Y) is { Note: not null } hit && hit.Beat.Voice.Bar.Index == 1);

        Assert.Equal("Side stick, MIDI 37", screen.DrumTipAt(noteX, noteY));
        new EditorMouse(screen).Press(noteX, noteY, false, false);

        Assert.Equal(37, screen.Cursor.Pitch);
    }
}
