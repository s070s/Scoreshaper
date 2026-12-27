using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>The beats of a voice as the pieces that stay together when music moves: a tuplet group, grace notes with the note after them, or one plain beat.</summary>
internal static class MovedBlocks
{
    public static List<List<Beat>> Of(IEnumerable<Beat> beats)
    {
        var blocks = new List<List<Beat>>();
        foreach (var barBeats in beats.GroupBy(beat => beat.Voice.Bar))
        {
            var groups = TupletGroups.Of(barBeats);
            var block = new List<Beat>();
            foreach (var beat in barBeats)
            {
                block.Add(beat);
                bool goesOn = beat.GraceType != GraceType.None || groups.Any(group => group.Contains(beat) && group[^1] != beat);
                if (!goesOn)
                {
                    blocks.Add(block);
                    block = [];
                }
            }

            if (block.Count > 0)
            {
                blocks.Add(block);
            }
        }

        return blocks;
    }

    /// <summary>True for more than a plain beat: a tuplet group, or grace notes with or without their note.</summary>
    public static bool IsWhole(List<Beat> block) => block.Count > 1 || VoiceFlow.IsTuplet(block[0]) || block[0].GraceType != GraceType.None;

    public static bool IsTupletGroup(List<Beat> block) => block.Any(beat => beat.GraceType == GraceType.None && VoiceFlow.IsTuplet(beat));

    public static bool IsIncompleteTuplet(List<Beat> block) =>
        IsTupletGroup(block) && !TupletGroups.IsComplete([.. block.Where(beat => beat.GraceType == GraceType.None)]);

    /// <summary>A grace note counts nothing; a tuplet group is rounded once, so its cut ticks do not add up to a gap.</summary>
    public static int LengthOf(List<Beat> block) => (int)Math.Round(block.Sum(beat => BarRules.WrittenLength(beat)));
}
