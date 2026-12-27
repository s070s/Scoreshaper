using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Export;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// alphaTab's reader for Guitar Pro 6 to 8 passes over the volume and pan changes of the tracks and the changes of the master volume. They are read from the
/// score text and put on the beats of each track's first staff, as alphaTab does for the older files, so Play, MIDI, WAV and parts have them. The master volume
/// is worked into every track, measured by its highest value in the song: a song without a fade does not change and no track gets louder than its own volume.
/// A change at the very start of the song becomes the track's own volume or pan. Changes under BypassedAutomations are not read.
/// </summary>
internal static class MixChangeFixer
{
    private const string Mark = "DSPParam_";
    private const string MasterVolume = "DSPParam_00";
    private const string TrackPan = "DSPParam_11";
    private const string TrackVolume = "DSPParam_12";
    private const string MasterVolumeEffect = "I01_VolumeAndPan";
    private const int PanNumber = 11; // places in the channel strip's list of numbers
    private const int VolumeNumber = 12;
    private const double LevelsPerFileValue = 16;
    private const double MidiPerLevel = 8;
    private const double SameValue = 0.001;

    /// <summary>One change as the file holds it: the bar, the place in it (a share of the bar), the value (0 to 1) and whether it glides to the next one.</summary>
    private sealed record FileChange(int Bar, double Position, double Value, bool Glides);

    /// <summary>A change at its place in the song's ticks.</summary>
    internal sealed record Point(double Tick, double Value, bool Glides);

    /// <summary>A beat that can hold a change, and where it starts and ends in the song's ticks.</summary>
    internal sealed record Slot(Beat Beat, double Start, double End);

    /// <summary>A value over the song's time: the points, and what holds before the first one.</summary>
    internal sealed record Curve(List<Point> Points, double Before)
    {
        public bool IsAlways(double value) => Before == value && Points.All(point => point.Value == value);

        /// <summary>The value of a beat: of the last change that falls into it, or else what holds where it starts.</summary>
        public double Of(Slot slot)
        {
            int last = LastBefore(slot.End);
            if (last >= 0 && Points[last].Tick >= slot.Start)
            {
                return Points[last].Value;
            }

            if (last < 0)
            {
                return Before;
            }

            var from = Points[last];
            if (!from.Glides || last + 1 >= Points.Count)
            {
                return from.Value;
            }

            var to = Points[last + 1];
            return from.Value + ((to.Value - from.Value) * (slot.Start - from.Tick) / (to.Tick - from.Tick));
        }

        // The points are in time order; a binary search, as a long glide asks once for every beat.
        private int LastBefore(double tick)
        {
            int low = 0;
            int high = Points.Count;
            while (low < high)
            {
                int middle = (low + high) / 2;
                if (Points[middle].Tick < tick)
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle;
                }
            }

            return low - 1;
        }
    }

    public static void Fix(Score score, string? scoreText)
    {
        if (scoreText is null || !scoreText.Contains(Mark, StringComparison.Ordinal))
        {
            return;
        }

        var (masterTrack, tracks) = ReadTrackElements(scoreText);
        if (masterTrack is null || tracks is null)
        {
            return;
        }

        var master = MasterCurve(score, masterTrack);
        var trackIds = (masterTrack.Element("Tracks")?.Value ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var tracksById = TracksById(tracks);
        for (int index = 0; index < trackIds.Length && index < score.Tracks.Count; index++)
        {
            if (tracksById.TryGetValue(trackIds[index], out var element))
            {
                GiveChanges(score.Tracks[index], element, master);
            }
        }
    }

    /// <summary>Two tracks can have the same number in a file; the later one counts, as it does for alphaTab.</summary>
    private static Dictionary<string, XElement> TracksById(XElement tracks)
    {
        var tracksById = new Dictionary<string, XElement>();
        foreach (var track in tracks.Elements("Track"))
        {
            if (track.Attribute("id") is { } id)
            {
                tracksById[id.Value] = track;
            }
        }

        return tracksById;
    }

    /// <summary>The two parts of the text that hold the changes; reading stops behind them, far before the notes.</summary>
    private static (XElement? MasterTrack, XElement? Tracks) ReadTrackElements(string scoreText)
    {
        XElement? masterTrack = null;
        try
        {
            using var reader = XmlReader.Create(new StringReader(scoreText));
            reader.MoveToContent();
            reader.Read();
            while (!reader.EOF)
            {
                if (reader.NodeType != XmlNodeType.Element)
                {
                    reader.Read();
                }
                else if (reader.Name == "MasterTrack")
                {
                    masterTrack = (XElement)XNode.ReadFrom(reader);
                }
                else if (reader.Name == "Tracks")
                {
                    return (masterTrack, (XElement)XNode.ReadFrom(reader));
                }
                else
                {
                    reader.Skip();
                }
            }
        }
        catch (XmlException)
        {
            // alphaTab read the file, so it is a song; only these changes are left out.
        }

        return (masterTrack, null);
    }

    /// <summary>The master volume as a share of its highest value in the song; 1 always when there is none or the highest is 0.</summary>
    private static Curve MasterCurve(Score score, XElement masterTrack)
    {
        var effect = masterTrack.Element("RSE")?.Element("Master")?.Elements("Effect").FirstOrDefault(found => found.Attribute("id")?.Value == MasterVolumeEffect);
        var changes = ChangesOf(effect, MasterVolume);
        double highest = changes.Count == 0 ? 0 : changes.Max(change => change.Value);
        if (highest <= 0)
        {
            return new Curve([], 1);
        }

        var points = PointsOf(score, changes, value => value / highest);
        return new Curve(points, points.Count == 0 ? 1 : points[0].Value);
    }

    private static void GiveChanges(Track track, XElement element, Curve master)
    {
        var strip = element.Element("RSE")?.Element("ChannelStrip");
        var volumes = ChangesOf(strip, TrackVolume);
        var pans = ChangesOf(strip, TrackPan);
        double ownVolume = track.PlaybackInfo.Volume;
        double ownPan = track.PlaybackInfo.Balance;
        var volume = LevelCurve(track.Score, strip, volumes, VolumeNumber, ownVolume);
        var pan = LevelCurve(track.Score, strip, pans, PanNumber, ownPan);
        bool hasVolume = !volume.IsAlways(ownVolume) || !master.IsAlways(1);
        bool hasPan = !pan.IsAlways(ownPan);
        if ((!hasVolume && !hasPan) || track.Staves.Count == 0)
        {
            return;
        }

        var slots = SlotsOf(track.Staves[0]);
        if (slots.Count == 0)
        {
            return;
        }

        if (hasVolume)
        {
            GiveVolumes(track, slots, volume, master);
        }

        if (hasPan)
        {
            GivePans(track, slots, pan);
        }
    }

    /// <summary>The pan at the start becomes the track's own; every later change stands on its beat.</summary>
    internal static void GivePans(Track track, List<Slot> slots, Curve pan)
    {
        double start = pan.Of(slots[0]);
        track.PlaybackInfo.Balance = start;
        Put(slots.Skip(1), AutomationType.Balance, start, pan.Of);
    }

    internal static void GiveVolumes(Track track, List<Slot> slots, Curve volume, Curve master)
    {
        double VolumeOf(Slot slot) => ToMidiStep(volume.Of(slot) * master.Of(slot));

        double own = track.PlaybackInfo.Volume;
        double start = VolumeOf(slots[0]);
        // The track's own change at the start is its own volume from now on. A master fade-in is not: it would be saved as the track's volume.
        bool becomesOwn = start > 0 && master.Of(slots[0]) == 1;
        if (becomesOwn)
        {
            track.PlaybackInfo.Volume = start;
            Put(slots.Skip(1), AutomationType.Volume, start, VolumeOf);
            return;
        }

        // A silent start is a change even where the track's own volume is 0 too: the first notes stay silent when the track gets a level.
        bool isSilentStart = start == 0;
        if (isSilentStart || start != own)
        {
            ReplacedStartVolume.Remember(track);
        }

        Put(slots, AutomationType.Volume, isSilentStart ? double.NaN : own, VolumeOf);
        // A track at 0 which the song turns up gets the level of the file's first change above 0 as its own. Done here and not by the start volume repair,
        // which runs next: it would take the first small step of a glide, and a saved file would hold the track nearly silent.
        if (own == 0 && volume.Points.Find(point => point.Value > 0) is { } turnedUp)
        {
            track.PlaybackInfo.Volume = turnedUp.Value;
        }
    }

    /// <summary>Adds a change on every beat where the value is not the one in force.</summary>
    private static void Put(IEnumerable<Slot> slots, AutomationType type, double inForce, Func<Slot, double> valueOf)
    {
        foreach (var slot in slots)
        {
            double value = valueOf(slot);
            if (value != inForce)
            {
                slot.Beat.Automations.Add(new Automation { Type = type, Value = value, RatioPosition = 0, IsLinear = false });
                inForce = value;
            }
        }
    }

    /// <summary>The changes of a volume or pan in Guitar Pro levels (0 to 16); the track's own value as the file holds it stands for the own level.</summary>
    private static Curve LevelCurve(Score score, XElement? strip, List<FileChange> changes, int parameter, double ownLevel)
    {
        string[] numbers = (strip?.Element("Parameters")?.Value ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        double own = numbers.Length > parameter ? NumberOf(numbers[parameter]) : double.NaN;
        double LevelOf(double value) => Math.Abs(value - own) < SameValue ? ownLevel : ToMidiStep(value * LevelsPerFileValue);
        return new Curve(PointsOf(score, changes, LevelOf), ownLevel);
    }

    /// <summary>A level whose MIDI value (eight times the level) is a whole number.</summary>
    private static double ToMidiStep(double level) => Math.Round(level * MidiPerLevel, MidpointRounding.AwayFromZero) / MidiPerLevel;

    private static List<FileChange> ChangesOf(XElement? holder, string type) =>
    [
        .. (holder?.Element("Automations")?.Elements("Automation") ?? [])
            .Where(change => change.Element("Type")?.Value == type)
            .Select(change => new FileChange(
                (int)NumberOf(change.Element("Bar")?.Value), NumberOf(change.Element("Position")?.Value), NumberOf(change.Element("Value")?.Value),
                change.Element("Linear")?.Value == "true")),
    ];

    private static double NumberOf(string? text) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) ? number : 0;

    /// <summary>The place of a change is the start of its bar plus its share of the bar's length.</summary>
    private static List<Point> PointsOf(Score score, List<FileChange> changes, Func<double, double> valueOf) =>
    [
        .. changes.Where(change => change.Bar >= 0 && change.Bar < score.MasterBars.Count)
            .Select(change =>
            {
                var bar = score.MasterBars[change.Bar];
                return new Point(bar.Start + (change.Position * bar.CalculateDuration()), valueOf(change.Value), change.Glides);
            })
            .OrderBy(point => point.Tick),
    ];

    /// <summary>The beats of the staff that are played, in time order; grace notes have no time of their own.</summary>
    internal static List<Slot> SlotsOf(Staff staff)
    {
        var beats = staff.Bars
            .SelectMany(bar => (SoundPlace.HeardBeat(bar) is { } heard ? heard.Voice.Beats : Enumerable.Empty<Beat>()).Where(beat => beat.GraceType == GraceType.None)
                .Select(beat => (Beat: beat, Start: bar.MasterBar.Start + beat.PlaybackStart)))
            .ToList();
        return [.. beats.Select((found, index) => new Slot(found.Beat, found.Start, index + 1 < beats.Count ? beats[index + 1].Start : SongEndOf(staff)))];
    }

    private static double SongEndOf(Staff staff)
    {
        var last = staff.Bars[staff.Bars.Count - 1].MasterBar;
        return last.Start + last.CalculateDuration();
    }
}
