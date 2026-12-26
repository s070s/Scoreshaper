using System.Runtime.CompilerServices;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// MusicXML can hide notes; Guitar Pro cannot, and score programs play them. alphaTab calls a beat with only hidden notes empty, so a voice of such
/// beats was left out of the Guitar Pro file and the beat was silent in the MIDI. Hidden notes become normal notes.
/// </summary>
internal static class HiddenNoteFixer
{
    private static readonly ConditionalWeakTable<Score, List<string>> Shown = new();

    public static void Fix(Score score)
    {
        var hidden = ScoreFacts.AllNotes(score).Where(note => !note.IsVisible).ToList();
        if (hidden.Count == 0)
        {
            return;
        }

        foreach (var note in hidden)
        {
            note.IsVisible = true;
            note.Beat.IsEmpty = false;
        }

        // Which voices are used is worked out again, for the steps and writers that ask.
        score.Finish(ScoreReader.CreateAlphaTabSettings());
        Shown.GetOrCreateValue(score).Add(hidden.Count == 1 ? "1 hidden note is shown." : $"{hidden.Count} hidden notes are shown.");
    }

    public static IReadOnlyList<string> WarningsFor(Score score) => Shown.TryGetValue(score, out var warnings) ? warnings : [];
}
