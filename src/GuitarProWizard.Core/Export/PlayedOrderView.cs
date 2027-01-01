using AlphaTab.Model;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// A light second song that alphaTab's writer plays straight through in a given bar order: new master bars without repeat signs, endings and jumps, and
/// new tracks whose lists hold the song's own bars. The notes, and the exact values kept beside them, are the song's own; nothing of the song changes,
/// so the window may go on drawing it.
/// </summary>
internal static class PlayedOrderView
{
    public static Score Of(Score song, IReadOnlyList<int> order)
    {
        var view = new Score();
        foreach (var track in song.Tracks)
        {
            view.Tracks.Add(TrackOf(view, track, order));
        }

        foreach (int index in order)
        {
            var barCopy = CopyOf(song.MasterBars[index]);
            FermataHold.Carry(song.MasterBars[index], barCopy);
            view.AddMasterBar(barCopy);
        }

        return view;
    }

    // The bars go straight into the lists: AddBar would take them away from the song's staff.
    private static Track TrackOf(Score view, Track track, IReadOnlyList<int> order)
    {
        var copy = new Track { Score = view, Index = track.Index, Name = track.Name, PlaybackInfo = track.PlaybackInfo };
        foreach (var staff in track.Staves)
        {
            var staffCopy = new Staff { Track = copy, Index = staff.Index };
            foreach (int index in order)
            {
                staffCopy.Bars.Add(staff.Bars[index]);
            }

            copy.Staves.Add(staffCopy);
        }

        return copy;
    }

    private static MasterBar CopyOf(MasterBar bar) => new()
    {
        TimeSignatureNumerator = bar.TimeSignatureNumerator,
        TimeSignatureDenominator = bar.TimeSignatureDenominator,
        TimeSignatureCommon = bar.TimeSignatureCommon,
        TripletFeel = bar.TripletFeel,
        IsAnacrusis = bar.IsAnacrusis,
        IsFreeTime = bar.IsFreeTime,
        TempoAutomations = bar.TempoAutomations,
        Fermata = bar.Fermata,
    };
}
