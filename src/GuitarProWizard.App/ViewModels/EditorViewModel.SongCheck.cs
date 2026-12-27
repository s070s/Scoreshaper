using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App.ViewModels;

/// <summary>The Check menu's Song check: Check bar lengths (F4) and Check song… (SongCheckWindowState holds the logic, the window only shows it).</summary>
public sealed partial class EditorViewModel
{
    /// <summary>F4: the first press puts the + and - marks over the bar numbers and lists the bars; the next press takes the marks away.</summary>
    private void RunCheckBarLengths()
    {
        if (screen is null)
        {
            return;
        }

        if (screen.ShowsBarLengthMarks)
        {
            screen.ShowsBarLengthMarks = false;
            RebuildOverlay();
            ShowNotice(KeySentences.BarLengthMarksOff);
            return;
        }

        screen.ShowsBarLengthMarks = true;
        OpenSongCheck(onlyBarLengths: true);
    }

    /// <summary>Opens the Song check window: all problems, or only the wrong bar lengths. A click on a line goes to its bar; Fix all changes the song.</summary>
    private void OpenSongCheck(bool onlyBarLengths)
    {
        if (screen is null)
        {
            return;
        }

        var state = new SongCheckWindowState(screen, onlyBarLengths);
        Dialogs.ShowSongCheck(state, ShowSongCheckPlace, DrawAfterSongCheckFix);
        RebuildOverlay();
    }

    /// <summary>A click on a line of the Song check moved the cursor: it is shown, and a playing song goes on from there.</summary>
    private void ShowSongCheckPlace()
    {
        ShowCursorMove();
        PlayFromNewPlace();
    }

    /// <summary>Fix all changed bars the window does not name: every line is drawn again and the result is said in the status line.</summary>
    private void DrawAfterSongCheckFix(EditResult result)
    {
        if (screen is null)
        {
            return;
        }

        ShowResult(result);
        if (result.Success)
        {
            screen.SetTracks(screen.ShownTracks.ToList());
            Redraw();
        }
    }
}
