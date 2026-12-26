using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Sheets;
using GuitarProWizard.Tests.Editing.Stage3;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>
/// SS-ED3-ALLROWS-TEST (E3-0470): one generated song uses every stage 3 feature that was built, as the Editor's own commands make them. It is saved as .gp
/// (no refusal), reopened and every feature is read back, it is drawn, exported as MIDI, PDF and PNG, and undoing every step gives the first song back.
/// Skipped by the owner (a Guitar Pro file loses them, or alphaTab cannot draw them), so not in the song: notehead shapes, display lengths, hidden notes, voice
/// colours, tempo marks on other staves, local key signatures, key signature display, hidden barlines, barline types other than double, bar number offsets,
/// grace-note bend, drum sticking, nested tuplets and tuplet looks, stem length and hiding, breath marks, tremolo between two notes, page size, margins and scale.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public sealed class Stage3AllRowsTests : IDisposable
{
    private const int BarCount = 33;
    private const int TupletBar = 22;
    private const int StemBar = 23;
    private const int BeamBar = 24;
    private const int RespellBar = 25;
    private const int SlashBar = 26;
    private const int FirstEmptyBar = 27;
    private const int LastEmptyBar = 30;
    private const double PageWidth = 1200;

    private const int Lead = 0;
    private const int Piano = 1;
    private const int Sax = 2;
    private const int Strum = 3;

    private readonly TempFolder folder = new("allrows");

    public Stage3AllRowsTests() => SongParts.Store = new PartStore(folder.Path);

    public void Dispose() => folder.Dispose();

    private static string Rests(int bars) => string.Concat(Enumerable.Repeat("r.1 | ", bars));

    private static string LeadBar(int bar) => bar switch
    {
        TupletBar => ":16 5.6 6.6 7.6 8.6 5.6 6.6 7.6 8.6 5.6 6.6 7.6 8.6 5.6 6.6 7.6 8.6 | ",
        BeamBar => ":8 5.6 6.6 7.6 8.6 5.6 6.6 7.6 8.6 | ",
        RespellBar => ":4 2.6 4.6 6.6 9.6 | ",
        >= FirstEmptyBar and <= LastEmptyBar => "r.1 | ",
        31 => ":4 5.6 6.6 7.6 r | ",
        _ => ":4 5.6 6.6 7.6 8.6 | ",
    };

    /// <summary>Voices 2, 3 and 4 hold notes in bar 2 only (the other bars have a whole-bar rest, as every bar of a staff keeps the same voices).</summary>
    private static string Voice(string notes) => "\\voice " + Enumerable.Range(0, BarCount).Select(bar => bar == 1 ? notes : "r.1 | ").Aggregate("", (all, one) => all + one);

    private static string AlphaTex() =>
        "\\title \"All rows\" \\tempo 100 . "
        + "\\track \"Lead Guitar\" " + string.Concat(Enumerable.Range(0, BarCount).Select(LeadBar))
        + Voice(":4 7.5 7.5 7.5 7.5 | ") + Voice(":2 9.4 9.4 | ") + Voice(":1 11.3 | ")
        + "\\track \"Piano\" \\instrument 0 :4 (c5 c3) e4 g2 b4 | :4 c4 b3 d5 c2 | " + Rests(BarCount - 2)
        + "\\track \"Sax\" \\instrument 65 :4 c4 d4 e4 f4 | " + Rests(BarCount - 1)
        + "\\track \"Strum\" :4 3.2 0.1 3.1 (3.2 0.1) | " + Rests(BarCount - 1)
        + "\\track \"Drums\" \\instrument percussion :4 42 38 42 38 | " + Rests(BarCount - 1);

    private static SelectedItem Item(int bar, int voice, int beat, int track = Lead) => new(new BeatPosition(track, 0, bar, voice, beat), null);

    private static List<SelectedItem> Items(int bar, params int[] beats) => [.. beats.Select(beat => Item(bar, 0, beat))];

    private static List<BeatPosition> Group(int bar, int notes) => [.. Enumerable.Range(0, notes).Select(beat => new BeatPosition(Lead, 0, bar, 0, beat))];

    private static Score Song()
    {
        var score = TestSongs.FromAlphaTex(AlphaTex());
        score.Tracks[Lead].ShortName = "Ld";
        score.Stylesheet.BarNumberDisplay = BarNumberDisplay.Hide;
        return score;
    }

    private static SongSaver Saver() => new(path => { File.Delete(path); return ""; }, _ => true, null, false);

    /// <summary>Every stage 3 command, in the order the test applies them. Time signatures first: they lay the last bars out again.</summary>
    private static List<IEditCommand> Commands(Score score)
    {
        var information = SongInformation.Of(score) with { Subtitle = "Sub title", Artist = "The Artist", Album = "An Album", Words = "Some Words", Music = "Some Music" };
        return
        [
            new TimeSignatureCommand(31, 3, 4),
            new TimeSignatureCommand(32, 6, 8),
            new SetClefCommand(Lead, 0, Clef.G2, Ottavia._8vb),
            new SetClefCommand(Lead, 7, Clef.F4, Ottavia.Regular),
            new SetClefCommand(Lead, 9, Clef.C3, Ottavia.Regular),
            new SetClefCommand(Lead, 11, Clef.G2, Ottavia.Regular),
            new DynamicCommand([Item(2, 0, 0)], DynamicValue.PP),
            new DynamicCommand([Item(2, 0, 2)], DynamicValue.FF),
            new HairpinCommand([Item(3, 0, 0), Item(3, 0, 3)], CrescendoType.Crescendo),
            new SlurCommand([Item(4, 0, 0), Item(4, 0, 2)], false),
            new FermataCommand([Item(4, 0, 3)], FermataType.Medium),
            new OctaveLineCommand([Item(5, 0, 0), Item(5, 0, 3)], Ottavia._8va),
            new AccidentalCommand(Items(6, 0, 1, 2), AccidentalShow.Shown),
            new SetBarlineCommand(12, true),
            RepeatCommand.End(16, 2),
            RepeatCommand.End(17, 3),
            RepeatCommand.Start(14, true),
            RepeatCommand.Start(15, true),
            RepeatCommand.End(20, 2),
            RepeatCommand.Start(19, true),
            new EndingCommand(20, 20, 1),
            new EndingCommand(21, 21, 2),
            new TupletCommand(Group(TupletBar, 5), 5, 4),
            new Stage3MarkCommand(Items(StemBar, 0), StemTool.Stem, "up"),
            new Stage3MarkCommand(Items(StemBar, 1), StemTool.Stem, "down"),
            new Stage3MarkCommand(Items(BeamBar, 1), BeamTool.Beam, "broken after this note"),
            new Stage3MarkCommand(Items(BeamBar, 4), BeamTool.Beam, "joined to the next note"),
            .. Enumerable.Range(0, 4).Select(beat => new SpellingCommand(new BeatPosition(Lead, 0, RespellBar, 0, beat), LowestString, NoteAccidentalMode.ForceFlat)),
            new Stage3MarkCommand(Items(SlashBar, 0, 1), SlashTool.Slash, "slash"),
            new PickupBarCommand(4),
            new SetStavesCommand(Piano, true),
            new SetWrittenPitchCommand(Sax, 2),
            new ChangeInstrumentCommand(Strum, InstrumentSetups.Find("Ukulele")!, false),
            new BarNumbersCommand(BarNumberDisplay.AllBars),
            new BarsPerLineCommand(4),
            new StaffNamesCommand(StaffNameChoice.Short, false),
            new SongInformationCommand(information),
        ];
    }

    /// <summary>What a Guitar Pro file keeps of every built feature, one line each, so a song and its reopened file compare line by line.</summary>
    private static List<string> Facts(Score score)
    {
        var lead = score.Tracks[Lead].Staves[0];
        var facts = new List<string>
        {
            "voices " + string.Join(",", lead.Bars.Select(bar => bar.Voices.Count(voice => voice.Beats.Any(beat => beat.Notes.Count > 0)))),
            "marks " + string.Join(",", lead.Bars.SelectMany(bar => bar.Voices.Select((voice, index) => (bar, voice, index))).SelectMany(entry =>
                entry.voice.Beats.Select((beat, number) => $"{entry.bar.Index}.{entry.index}.{number}:{Stage3Marks.TipFor(beat)}")).Where(text => !text.EndsWith(':'))),
            "clefs " + string.Join(",", lead.Bars.Select(bar => $"{bar.Clef}/{bar.ClefOttava}")),
            "accidentals " + string.Join(",", lead.Bars[RespellBar].Voices[0].Beats.Select(beat => beat.Notes[0].AccidentalMode)),
            "shown " + string.Join(",", lead.Bars[6].Voices[0].Beats.Take(3).Select(beat => beat.Notes[0].AccidentalMode)),
            "tuplets " + string.Join(",", lead.Bars[TupletBar].Voices[0].Beats.Select(beat => $"{beat.TupletNumerator}:{beat.TupletDenominator}")),
            "pickup " + (score.MasterBars[0].IsAnacrusis ? score.MasterBars[0].CalculateDuration() : 0),
            "double " + string.Join(",", score.MasterBars.Where(bar => SetBarlineCommand.IsDouble(bar)).Select(bar => bar.Index)),
            "numbers " + score.Stylesheet.BarNumberDisplay,
            "times " + string.Join(",", score.MasterBars.Select(bar => $"{bar.TimeSignatureNumerator}/{bar.TimeSignatureDenominator}")),
            "repeats " + string.Join(",", score.MasterBars.Select(bar => $"{(bar.IsRepeatStart ? "s" : "")}{bar.RepeatCount}.{bar.AlternateEndings}")),
            "double staff " + score.Tracks[Piano].Staves.Count + " " + string.Join(",", score.Tracks[Piano].Staves.Select(staff => staff.Bars[0].Clef)),
            "written pitch " + SetWrittenPitchCommand.Of(score.Tracks[Sax]),
            "instrument " + score.Tracks[Strum].PlaybackInfo.Program + " " + string.Join(" ", Tunings.LowToHigh(score.Tracks[Strum].Staves[0])),
            // The number itself: a 4 out of a file counts as chosen only with the note a save in the app keeps beside it (Stage3BarsPerLineTests).
            "bars per line " + score.DefaultSystemsLayout,
            "track names " + StaffNames.Of(score),
            "title frame " + string.Join("|", score.Title, score.SubTitle, score.Artist, score.Album, score.Words, score.Music),
        };
        return facts;
    }

    /// <summary>The song with every command applied; the batch tests (<see cref="Stage3BatchTests"/>) run it through the batch tools.</summary>
    internal static Score BuildSong()
    {
        var score = Song();
        ApplyAll(new EditHistory(score), score);
        return score;
    }

    private static void ApplyAll(EditHistory history, Score score)
    {
        foreach (var command in Commands(score))
        {
            var result = history.Do(command);
            Assert.True(result.Success, $"{command.Description}: {result.Message}");
        }
    }

    [Fact]
    public void TheWholeSong_IsSavedAsGuitarPro_ReadsBackEveryFeature_IsDrawnAndExported_AndUndoGivesTheFirstSongBack()
    {
        var score = Song();
        var history = new EditHistory(score);
        var original = EditTestHelper.SavedContent(score);

        ApplyAll(history, score);
        Assert.StartsWith("voices 1,4,1", Facts(score)[0]); // bar 2 has all four voices

        // Save as .gp: the save check refuses nothing, then every feature reads back from the file.
        string path = Path.Combine(folder.Path, "all rows.gp");
        Assert.Equal("", SongParts.Add(score, "Guitar and piano", out var part));
        Assert.Equal("", SongParts.SetTrack(part!, score.Tracks[Sax], false));
        Assert.Equal("", SongParts.SetTrack(part!, score.Tracks[Strum], false));
        Assert.Equal("", SongParts.SetTrack(part!, score.Tracks[4], false));
        Assert.Equal("", Saver().Save(score, path, null, out string warning));
        Assert.DoesNotContain("lost", warning, StringComparison.OrdinalIgnoreCase);
        var reopened = ScoreReader.LoadFile(path);

        var expected = Facts(score);
        var actual = Facts(reopened);
        Assert.Equal(expected.Count, actual.Count);
        for (int index = 0; index < expected.Count; index++)
        {
            Assert.Equal(expected[index], actual[index]);
        }

        SongParts.Store.Load(path, reopened); // the editor does this when it opens a file
        Assert.Equal("Guitar and piano", SongParts.Of(reopened).Single().Name);
        Assert.Equal(["Lead Guitar", "Piano"], SongParts.Of(reopened).Single().Tracks.Select(track => track.Name));

        // Every feature is on the page: the editor draws it in both pitch displays, with multi-bar rests, and the page drawing finds the signs.
        Assert.NotEmpty(Stage3Drawing.Symbols(score));
        Assert.Contains("1", Stage3Drawing.Texts(score).Select(text => text.Trim()));
        var shown = Enumerable.Range(0, score.Tracks.Count).ToList();
        foreach (bool concertPitch in new[] { false, true })
        {
            using var page = new EditorPage(score, shown, EditorLayout.Page, PageWidth, concertPitch: concertPitch);
            var lines = page.DrawWindow(0, score.MasterBars.Count);
            Assert.Equal(score.MasterBars.Count, lines.Sum(line => line.Bars.Count));
            Assert.Equal([FieldKind.Title, FieldKind.Subtitle, FieldKind.Artist, FieldKind.Album, FieldKind.Words, FieldKind.Music],
                lines[0].Fields.Where(field => TitleFrame.KeyOf(field.Kind) is not null).Select(field => field.Kind));
        }

        Assert.Equal([(FirstEmptyBar, LastEmptyBar)], MultiBarRestRuns.Runs(score, [.. score.Tracks], 0, score.MasterBars.Count - 1));
        Assert.NotEmpty(SongParts.PrintedSheet(score, null, new SheetSettings { MultiBarRests = true }).Bytes);

        // MIDI, PDF and PNG export of all tracks, and of the part.
        string output = Directory.CreateDirectory(Path.Combine(folder.Path, "out")).FullName;
        foreach (var format in new[] { ExportFormat.Midi, ExportFormat.Pdf, ExportFormat.Png, ExportFormat.GuitarPro })
        {
            var exported = EditorExport.Run(score, [], new ExportRequest(format, output, "All rows", [null, part]), new SheetSettings(), Saver());
            Assert.Equal("", exported.Problem);
            Assert.True(exported.Files.Count >= 2, format.ToString());
            Assert.All(exported.Files, file => Assert.True(new FileInfo(file).Length > 0, file));
        }

        // Undo of every step gives the first song back.
        while (history.UndoSteps > 0)
        {
            Assert.True(history.Undo().Success);
        }

        var afterUndo = EditTestHelper.SavedContent(score);
        Assert.Equal(original.Keys.Order(), afterUndo.Keys.Order());
        var changedEntries = original.Keys.Where(key => original[key] != afterUndo[key]).ToList();
        Assert.True(changedEntries.Count == 0, "Undo left these entries changed: " + string.Join(", ", changedEntries));
    }
}
