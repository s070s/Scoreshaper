using System.Text.RegularExpressions;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public partial class ToolPreviewCountTests
{
    private const string OneNote = "\\title \"T\" . \\track \"A\" :4 0.6 r r r |";

    // "1 notes", "1 beats": a count of one that kept the plural noun ("Bar 1 is" is no count).
    [GeneratedRegex(@"(?<!\bBar )\b1 [a-z]+s\b|\b1 (random )?note (get|are|sound|stay|go)\b|\(s\)")]
    private static partial Regex OneWithPluralNoun();

    [Fact]
    public void EveryToolPreview_OnOneSelectedNote_NeverWritesAPluralNounAfterOne()
    {
        var wrong = new List<string>();
        foreach (var tool in EditorTools.Registry.All.Where(tool => tool.Preview is not null))
        {
            var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(OneNote), "", SongPlace.New, [], []));
            screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
            string preview = tool.Preview!(screen, ToolValues.Defaults(tool.Fields));
            if (OneWithPluralNoun().IsMatch(preview))
            {
                wrong.Add($"{tool.Id}: {preview}");
            }
        }

        Assert.Empty(wrong);
    }
}
