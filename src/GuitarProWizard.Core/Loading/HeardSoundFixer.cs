using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// The player skips an unused voice together with the sound, volume and pan changes on its beats. Songs can hold such changes on the unused first
/// voice of a bar whose notes stand in another voice (and alphaTab puts every change of a .gp or .gpx file on the first voice), so they are moved to the
/// first used voice. Only the first staff of a track with pitches is looked at.
/// </summary>
internal static class HeardSoundFixer
{
    public static void Fix(Score score)
    {
        foreach (var staff in score.Tracks.Select(track => track.Staves[0]).Where(staff => !staff.IsPercussion))
        {
            foreach (var bar in staff.Bars.Where(HasOnlyLaterVoices))
            {
                MoveChanges(staff, bar);
            }
        }
    }

    private static bool HasOnlyLaterVoices(Bar bar) => bar.Voices.Count > 1 && bar.Voices[0].IsEmpty && bar.Voices.Any(voice => !voice.IsEmpty);

    private static void MoveChanges(Staff staff, Bar bar)
    {
        // The kinds a beat had before anything was moved to it: those stay as they are.
        var ownKinds = new Dictionary<Beat, HashSet<AutomationType>>();
        foreach (var beat in bar.Voices[0].Beats)
        {
            foreach (var change in beat.Automations.Where(IsMoved).ToList())
            {
                Move(staff, beat, change, ownKinds);
            }
        }
    }

    private static bool IsMoved(Automation change) =>
        change.Type is AutomationType.Instrument or AutomationType.Bank or AutomationType.Volume or AutomationType.Balance
        && !SoundCarrier.IsEmptyInstrumentChange(change);

    private static void Move(Staff staff, Beat from, Automation change, Dictionary<Beat, HashSet<AutomationType>> ownKinds)
    {
        int barIndex = (int)from.Voice.Bar.Index;
        var target = SoundChangePlaces.BeatFor(staff, barIndex, from.PlaybackStart);
        // After the last note of the song's last bar there is no later beat: the change stays, as it is never put earlier.
        if (target.Voice.Bar.Index == barIndex && target.PlaybackStart < from.PlaybackStart)
        {
            return;
        }

        from.Automations.Remove(change);
        if (!ownKinds.TryGetValue(target, out var own))
        {
            own = [.. target.Automations.Where(IsMoved).Select(mark => mark.Type)];
            ownKinds[target] = own;
        }

        // A bank belongs to its instrument change.
        var kind = change.Type == AutomationType.Bank ? AutomationType.Instrument : change.Type;
        if (own.Contains(kind))
        {
            return;
        }

        // Of several changes that come to one beat the latest counts.
        var earlier = target.Automations.Where(mark => mark.Type == change.Type).ToList();
        earlier.ForEach(mark => target.Automations.Remove(mark));
        target.Automations.Add(change);
    }
}
