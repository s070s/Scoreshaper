namespace GuitarProWizard.Core.Music;

/// <summary>
/// One sounding note inside a bar. Start and Duration are MIDI ticks (960 per quarter) relative to the bar start.
/// Pitch is the sounding MIDI pitch, or the drum sound number on drum tracks.
/// Technique is empty when comparing "Notes and rhythm"; with "Exact" it lists techniques and dynamics. Notes tied inside
/// a bar are one long note; in both choices Technique ends with a mark when the note is tied to an earlier note that it
/// does not follow straight on (see <see cref="MusicReader"/>).
/// </summary>
public readonly record struct NoteEvent(int Start, int Duration, int Pitch, string Technique)
{
    /// <summary>The one value every muted hit (x) is written with: it has no pitch, and it sorts before every real note.</summary>
    public const int MutedPitch = -1000;

    /// <summary>A muted hit of a pitched track: no shift moves it and it says nothing about the key.</summary>
    public bool IsMuted => Pitch == MutedPitch;
}

/// <summary>All notes of one track in one bar, sorted by Start, then Pitch, Duration and Technique.</summary>
public sealed class BarMusic
{
    public BarMusic(IReadOnlyList<NoteEvent> notes)
    {
        Notes = notes;
    }

    public IReadOnlyList<NoteEvent> Notes { get; }

    public bool IsEmpty => Notes.Count == 0;
}

/// <summary>The music of one score track, one entry per bar (index = source bar index).</summary>
public sealed class TrackMusic
{
    public required int TrackIndex { get; init; }
    public required string Name { get; init; }
    public required bool IsDrums { get; init; }
    public required IReadOnlyList<BarMusic> Bars { get; init; }
}

/// <summary>The music of the chosen tracks of a song (analysis tracks or output tracks).</summary>
public sealed class SongMusic
{
    public required IReadOnlyList<TrackMusic> Tracks { get; init; }
    public required int BarCount { get; init; }

    /// <summary>The time signature of each bar: bars of another length are other music.</summary>
    public required IReadOnlyList<(int Beats, int Unit)> Meters { get; init; }

    /// <summary>
    /// The tracks that play a note in one of these bars, so a silent track makes no other music; every track when none
    /// of them plays (a silent guitar and silent drums stay two things).
    /// </summary>
    public IReadOnlyList<TrackMusic> TracksWithNotes(IReadOnlyList<int> bars)
    {
        var playing = Tracks.Where(track => bars.Any(bar => !track.Bars[bar].IsEmpty)).ToList();
        return playing.Count > 0 ? playing : Tracks;
    }

    /// <summary>True when the bar holds only rests in every track of this music.</summary>
    public bool IsBarEmpty(int barIndex)
    {
        foreach (var track in Tracks)
        {
            if (!track.Bars[barIndex].IsEmpty)
            {
                return false;
            }
        }

        return true;
    }
}
