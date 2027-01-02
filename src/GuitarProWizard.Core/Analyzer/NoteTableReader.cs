using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Library;
using GuitarProWizard.Core.Maps;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Analyzer;

/// <summary>Reads the sounding notes of a song into a <see cref="NoteTable"/>.</summary>
internal sealed class NoteTableReader
{
    // Tick values are cut to whole numbers, so a tuplet's note can end one tick beside the next one.
    private const int RoundingTicks = 1;

    private sealed record BarFacts(long Start, int Bar, int Shift, int Meter, int BeatTicks, long WrittenStart, TableBar Length);

    private readonly NoteTableBuilder builder = new();
    private readonly TempoCurve tempos;
    private readonly MapRuler ruler;

    /// <summary>For each note: its row, and how far its place in the table lies behind its written place.</summary>
    private readonly Dictionary<Note, (int Row, long Shift)> rowOf = [];

    private NoteTableReader(Score score, MapRuler ruler)
    {
        tempos = new TempoCurve(score);
        this.ruler = ruler;
    }

    public static NoteTable Read(Score score, NoteTableOptions options)
    {
        var map = SongMap.Read(score);
        var reader = new NoteTableReader(score, map.Ruler);
        List<int> order = options.AsPlayed ? PlayedBarOrder.Read(score) : [.. Enumerable.Range(0, score.MasterBars.Count)];
        var bars = reader.BarsOf(score, order);
        foreach (var track in score.Tracks)
        {
            reader.rowOf.Clear();
            foreach (var bar in bars)
            {
                reader.AddBar(track, bar);
            }
        }

        var song = new NoteTableSong([.. bars.Select(bar => bar.Length)], [.. score.Tracks.Select(track => ShownTrackNames.Of(track))], []);
        return reader.builder.Build(song).WithMap(map);
    }

    private List<BarFacts> BarsOf(Score score, List<int> order)
    {
        var bars = new List<BarFacts>(order.Count);
        long start = 0;
        var seconds = SongTiming.Read(score).BarSeconds;
        foreach (int bar in order)
        {
            var masterBar = score.MasterBars[bar];
            var meter = ((int)masterBar.TimeSignatureNumerator, (int)masterBar.TimeSignatureDenominator);
            int shift = NoteTable.PickupShift(meter, ruler.BarTicks(bar));
            int ticks = ruler.BarTicks(bar);
            // A pickup bar sounds for its own part of the measure only.
            double sounds = ticks == 0 ? 0 : seconds[bar] * ticks / (ticks + shift);
            bars.Add(new BarFacts(
                start, bar, shift, NoteTable.MeterValue(meter.Item1, meter.Item2), ruler.BeatTicks(bar), ruler.SongTick(new MapPlace(bar, 0)), new TableBar(bar, ticks, sounds)));
            start += ticks;
        }

        return bars;
    }

    private void AddBar(Track track, BarFacts bar)
    {
        foreach (var staff in track.Staves.Where(staff => bar.Bar < staff.Bars.Count))
        {
            // A bar marked "repeat the previous bar" sounds like that bar.
            foreach (var voice in SimileWriter.PlayedBar(staff.Bars[bar.Bar]).Voices)
            {
                foreach (var beat in voice.Beats.Where(beat => !beat.IsRest))
                {
                    AddBeat(beat, track, bar);
                }
            }
        }
    }

    private void AddBeat(Beat beat, Track track, BarFacts bar)
    {
        var (startInBar, length) = SoundedTiming.Of(beat);
        long start = bar.Start + startInBar;
        long shift = bar.Start - ruler.SongTick(new MapPlace((int)beat.Voice.Bar.Index, 0));
        int? firstRow = null;
        foreach (var note in beat.Notes)
        {
            if (HeldRow(note, shift) is { } held)
            {
                HoldOn(held, note, start, length);
                rowOf[note] = (held, shift);
                continue;
            }

            int row = builder.Add();
            rowOf[note] = (row, shift);
            FillBeatValues(row, beat, track, bar, startInBar, length, firstRow);
            firstRow ??= row;
            FillNoteValues(row, note);
        }
    }

    /// <summary>
    /// The row of the note a tie holds on, or null when the note is struck. Where a repeat or a jump brings another bar before the tied note than the
    /// written one, nothing sounds that it could hold on, so it counts as struck.
    /// </summary>
    private int? HeldRow(Note note, long shift)
    {
        bool isHeld = note is { IsTieDestination: true, TieOrigin: { } origin } && MusicReader.IsOnOneString(note, origin)
            && rowOf.TryGetValue(origin, out var found) && found.Shift == shift;
        return isHeld ? rowOf[note.TieOrigin!].Row : null;
    }

    private void HoldOn(int row, Note note, long start, int length)
    {
        int end = (int)start + length - builder[row, NoteProperty.Start];
        builder[row, NoteProperty.Length] = Math.Max(builder[row, NoteProperty.Length], end);
        builder[row, NoteProperty.Technique] |= TechniquesOf(note);
    }

    private void FillBeatValues(int row, Beat beat, Track track, BarFacts bar, int startInBar, int length, int? sameBeat)
    {
        if (sameBeat is { } known)
        {
            foreach (var property in BeatProperties)
            {
                builder[row, property] = builder[known, property];
            }

            return;
        }

        int place = startInBar + bar.Shift;
        builder[row, NoteProperty.Start] = (int)bar.Start + startInBar;
        builder[row, NoteProperty.Length] = length;
        builder[row, NoteProperty.Track] = (int)track.Index;
        builder[row, NoteProperty.Bar] = bar.Bar;
        builder[row, NoteProperty.PlaceInBar] = place;
        builder[row, NoteProperty.Beat] = (Math.Max(0, place + RoundingTicks) / bar.BeatTicks) + 1;
        builder[row, NoteProperty.IsTriplet] = IsTriplet(beat) ? 1 : 0;
        builder[row, NoteProperty.Tempo] = (int)Math.Round(tempos.At(bar.WrittenStart + startInBar));
        builder[row, NoteProperty.Meter] = bar.Meter;
    }

    private static readonly NoteProperty[] BeatProperties =
    [
        NoteProperty.Start, NoteProperty.Length, NoteProperty.Track, NoteProperty.Bar, NoteProperty.PlaceInBar, NoteProperty.Beat, NoteProperty.IsTriplet, NoteProperty.Tempo,
        NoteProperty.Meter,
    ];

    /// <summary>Three in the time of two, also written as six in the time of four.</summary>
    private static bool IsTriplet(Beat beat) => beat.HasTuplet && beat.TupletNumerator * 2 == beat.TupletDenominator * 3;

    private void FillNoteValues(int row, Note note)
    {
        builder[row, NoteProperty.Loudness] = NoteFilter.VelocityOf(note);
        builder[row, NoteProperty.Technique] = TechniquesOf(note);
        if (note.IsPercussion)
        {
            builder[row, NoteProperty.DrumPiece] = MusicReader.SoundingPitch(note);
            return;
        }

        if (note.IsStringed)
        {
            builder[row, NoteProperty.String] = note.Beat.Voice.Bar.Staff.Tuning.Count - (int)note.String + 1;
            builder[row, NoteProperty.Fret] = (int)note.Fret;
        }

        if (note.IsDead)
        {
            return;
        }

        int pitch = MusicReader.SoundingPitch(MusicReader.TieStart(note));
        builder[row, NoteProperty.Pitch] = pitch;
        builder[row, NoteProperty.NoteName] = KeyNames.Modulo(pitch, MusicLimits.SemitonesPerOctave);
        builder[row, NoteProperty.Octave] = (pitch / MusicLimits.SemitonesPerOctave) - 1;
    }

    /// <summary>A tie is no technique here: the table joins tied notes.</summary>
    private static int TechniquesOf(Note note) => (int)(NoteFilter.AllTechniquesOf(note) & ~NoteTechnique.Tie);
}
