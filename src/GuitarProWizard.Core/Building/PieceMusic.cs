using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Building;

/// <summary>
/// Every N beats: shares music that was read bar by bar out over the pieces of the cut song. The tracks that are only
/// compared need this: the cutting takes their notes out of the copy it cuts.
/// </summary>
public static class PieceMusic
{
    // Tick values are cut to whole numbers, so a tuplet's note can end one tick beyond the cut.
    private const int RoundingTicks = 1;

    public static SongMusic ShareOut(SongMusic wholeBars, IReadOnlyList<BeatChunk> chunks, IReadOnlyList<(int Beats, int Unit)> meters)
    {
        var tracks = wholeBars.Tracks.Select(track => new TrackMusic
        {
            TrackIndex = track.TrackIndex,
            Name = track.Name,
            IsDrums = track.IsDrums,
            Bars = chunks.Select(chunk => PieceOf(track.Bars[chunk.OriginalBar], chunk, track.IsDrums)).ToList(),
        }).ToList();
        return new SongMusic { Tracks = tracks, BarCount = chunks.Count, Meters = meters };
    }

    private static BarMusic PieceOf(BarMusic bar, BeatChunk chunk, bool isDrums)
    {
        if (chunk.IsWholeBar)
        {
            return bar;
        }

        // The matcher walks the notes in this order.
        var notes = bar.Notes.Where(note => SoundsIn(note, chunk, isDrums))
            .Select(note => CutTo(note, chunk))
            .OrderBy(note => note.Start).ThenBy(note => note.Pitch).ThenBy(note => note.Duration)
            .ThenBy(note => note.Technique, StringComparer.Ordinal)
            .ToList();
        return new BarMusic(notes);
    }

    /// <summary>A note belongs to the piece it starts in; a held note of a pitched track also rings in the later ones.</summary>
    private static bool SoundsIn(NoteEvent note, BeatChunk chunk, bool isDrums)
    {
        int start = Math.Max(0, note.Start);
        if (start >= chunk.EndTick)
        {
            return false;
        }

        bool ringsIn = !isDrums && note.Start + note.Duration > chunk.StartTick + RoundingTicks;
        return start >= chunk.StartTick || ringsIn;
    }

    private static NoteEvent CutTo(NoteEvent note, BeatChunk chunk)
    {
        int start = Math.Max(note.Start, chunk.StartTick);
        int end = Math.Min(note.Start + note.Duration, chunk.EndTick);
        string technique = note.Start < chunk.StartTick ? note.Technique + MusicReader.HeldOverMark : note.Technique;
        return new NoteEvent(start - chunk.StartTick, end - start, note.Pitch, technique);
    }
}
