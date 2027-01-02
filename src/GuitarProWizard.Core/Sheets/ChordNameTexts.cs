using AlphaTab.Model;
using AlphaTab.Rendering.Utils;

namespace GuitarProWizard.Core.Sheets;

/// <summary>
/// alphaTab puts a chord name and another mark of the same beat (a vibrato, 8va, palm mute ...) in one row, over each other. A text of a beat always has a row of
/// its own, in the same letters: a staff with such a beat gives all its chord names to alphaTab as texts, for the drawing only, so they stand alike.
/// </summary>
internal sealed class ChordNameTexts
{
    private readonly Dictionary<Staff, List<(Beat Beat, string ChordId, string? Text)>> changed = [];

    /// <summary>True while a chord name is given as a text.</summary>
    public bool IsOn => changed.Count > 0;

    /// <param name="bars">The bars that are drawn, of every drawn staff.</param>
    /// <param name="keepsChords">Staves whose chord names stay as they are (<see cref="StavesWithoutRoom"/>).</param>
    public static ChordNameTexts Show(Score score, IEnumerable<Bar> bars, IReadOnlySet<Staff> keepsChords)
    {
        var shown = new ChordNameTexts();
        // With the chord boxes in the score the name belongs to its box.
        if (score.Stylesheet.GlobalDisplayChordDiagramsInScore)
        {
            return shown;
        }

        foreach (var barsOfStaff in bars.GroupBy(bar => bar.Staff).Where(group => !keepsChords.Contains(group.Key)))
        {
            var named = barsOfStaff.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).Where(HasShownName).ToList();
            if (named.Any(HasMarkInTheSameRow))
            {
                shown.changed[barsOfStaff.Key] = [.. named.Select(beat => (beat, beat.ChordId!, beat.Text))];
                named.ForEach(GiveAsText);
            }
        }

        return shown;
    }

    /// <summary>
    /// The staves on which a text of the song would run into the next chord name: a name on a vibrato sign is easier to read than a name inside a text.
    /// </summary>
    /// <param name="narrowest">A text with at least this room is broken into lines instead (<see cref="BeatTextWrap"/>).</param>
    /// <param name="measure">The drawn width of a piece of text.</param>
    public List<Staff> StavesWithoutRoom(BoundsLookup lookup, double narrowest, Func<string, double> measure)
    {
        var found = new List<Staff>();
        foreach (var system in lookup.StaffSystems)
        {
            var beats = system.Bars.SelectMany(masterBar => masterBar.Bars).SelectMany(bar => bar.Beats).DistinctBy(bounds => bounds.Beat).ToList();
            foreach (var (staff, named) in changed)
            {
                var ownTexts = named.ToDictionary(item => item.Beat, item => item.Text);
                var places = beats.Where(bounds => bounds.Beat.Voice.Bar.Staff == staff && !string.IsNullOrEmpty(bounds.Beat.Text)).ToList();
                var nameStarts = places.Where(bounds => ownTexts.ContainsKey(bounds.Beat)).Select(bounds => bounds.OnNotesX).ToList();
                bool isCramped = places.Any(bounds =>
                {
                    string text = ownTexts.TryGetValue(bounds.Beat, out string? own) ? own ?? "" : bounds.Beat.Text!;
                    double room = nameStarts.Where(start => start > bounds.OnNotesX).Select(start => start - bounds.OnNotesX).DefaultIfEmpty(double.MaxValue).Min();
                    return room < narrowest && text.Split('\n').Max(measure) > room;
                });
                if (isCramped)
                {
                    found.Add(staff);
                }
            }
        }

        return [.. found.Distinct()];
    }

    public void Restore()
    {
        foreach (var (beat, chordId, text) in changed.Values.SelectMany(items => items))
        {
            beat.ChordId = chordId;
            beat.Text = text;
        }

        changed.Clear();
    }

    private static bool HasShownName(Beat beat) => beat.Chord is { ShowName: true } chord && !string.IsNullOrEmpty(chord.Name);

    private static void GiveAsText(Beat beat)
    {
        string name = beat.Chord!.Name;
        beat.Text = string.IsNullOrEmpty(beat.Text) ? name : $"{name}\n{beat.Text}";
        beat.ChordId = null;
    }

    private static bool HasMarkInTheSameRow(Beat beat) =>
        beat.Vibrato != VibratoType.None || beat.Ottava != Ottavia.Regular || beat.Tap || beat.Slap || beat.Pop || beat.WahPedal != WahPedal.None
        || beat.Fade != FadeType.None || beat.PickStroke != PickStroke.None
        || beat.Notes.Any(note => note.Vibrato != VibratoType.None || note.IsTrill || note.Ornament != NoteOrnament.None || note.IsPalmMute || note.HarmonicType != HarmonicType.None);
}
