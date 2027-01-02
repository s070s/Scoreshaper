using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Maps;

/// <summary>Writes entries of the map into the texts of the beats and takes them off, and gives the song back as it was.</summary>
internal sealed class MapTextEdit(Score score)
{
    private readonly List<(Beat Beat, string? Text)> before = [];
    private readonly BarRebuild filled = new();
    private readonly List<Bar> filledBars = [];

    public void TakeOff(Beat beat, string part) => SetText(beat, MapAnchor.Without(beat.Text, part));

    public void Add(Beat beat, string part) => SetText(beat, MapAnchor.Added(beat.Text, part));

    /// <summary>Writes the text <paramref name="format"/> gives for the beat number.</summary>
    public void Put(MapRuler ruler, MapPlace place, Func<double?, string> format)
    {
        var (beat, beatNumber) = AnchorAt(ruler, place);
        Add(beat, format(beatNumber));
    }

    /// <summary>
    /// The beat that carries an entry at the place: one <paramref name="isPreferred"/> says yes to when the bar has any. A bar with nothing but empty space
    /// gets rests first, as a file keeps no text there.
    /// </summary>
    public MapAnchorPlace AnchorAt(MapRuler ruler, MapPlace place, Func<Beat, bool>? isPreferred = null)
    {
        var anchor = MapAnchor.Find(score, ruler, place, isPreferred) ?? MapAnchor.Find(score, ruler, place);
        if (anchor is null)
        {
            FillWithRests(score.Tracks[0].Staves[0].Bars[place.Bar].Voices[0]);
            anchor = MapAnchor.Find(score, ruler, place);
        }

        return anchor!.Value;
    }

    public void Undo()
    {
        for (int index = before.Count - 1; index >= 0; index--)
        {
            before[index].Beat.Text = before[index].Text;
        }

        filled.Undo();
        BarRules.Finish(filledBars);
    }

    private void SetText(Beat beat, string? text)
    {
        before.Add((beat, beat.Text));
        beat.Text = text;
    }

    private void FillWithRests(Voice voice)
    {
        var rests = BarRebuild.SpaceForUnused(voice, new IdSource(score));
        rests.ForEach(rest => rest.IsEmpty = false);
        filled.SetBeats(voice, rests);
        filledBars.Add(voice.Bar);
        BarRules.Finish([voice.Bar]);
    }
}
