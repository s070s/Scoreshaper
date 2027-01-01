using System.Text.RegularExpressions;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Help;

[Collection(AlphaTabCollection.Name)]
public sealed class EditorGuideTests
{
    private const string KeysStart = "<!-- keys:start -->";
    private const string KeysEnd = "<!-- keys:end -->";

    [Fact]
    public void BothPartsAboutRecording_SayThatItNeedsLoopOff()
    {
        string guide = File.ReadAllText(FindRepositoryFile(Path.Combine("docs", "manual", "guide.md")));

        Assert.Equal(2, guide.Split("Recording needs **Loop** off.").Length - 1);
    }

    [Theory]
    [InlineData("randomize")]
    [InlineData("keyswitch")]
    public void Guide_NamesTheFieldsOfTheWindowAsTheyAreLabelled(string toolId)
    {
        string guide = Regex.Replace(File.ReadAllText(FindRepositoryFile(Path.Combine("docs", "manual", "guide.md"))), @"\s+", " ");

        foreach (var field in EditorTools.Registry.ForId(toolId)!.Fields)
        {
            Assert.Contains($"**{field.Label}**", guide, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("\\title \"Menu\" . \\track \"Lead\" :4 2.6 3.6 3.6 |")]
    [InlineData("\\title \"Menu\" . \\track \"Drums\" \\instrument percussion :4 36 38 42 r |")]
    public void TheRightClickPart_NamesEveryLineOfTheMenu(string alphaTex)
    {
        string guide = File.ReadAllText(FindRepositoryFile(Path.Combine("docs", "manual", "guide.md"))).ReplaceLineEndings("\n");
        int start = guide.IndexOf("Right-click for the menu.", StringComparison.Ordinal);
        string part = Regex.Replace(guide[start..guide.IndexOf("\n#### ", start, StringComparison.Ordinal)], @"\s+", " ");
        using var temp = new TempFolder("guide-menu");
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        var toolbar = new EditorToolbar(screen);
        var runner = new ToolRunner(new ToolSettingsStore(temp.Path), request => request.Values);
        var menu = new EditorMenu(screen, toolbar, new EditorKeyActions(screen, toolbar), tools: runner);

        var labels = new[] { MenuTarget.Note, MenuTarget.Bar, MenuTarget.Track }.SelectMany(target => LabelsOf(menu.Items(target))).Distinct().ToList();

        Assert.Contains("Lengths", labels);
        Assert.All(labels, label => Assert.Contains($"**{label}**", part, StringComparison.Ordinal));
    }

    [Fact]
    public void CopyingTheSettings_SaysToCloseScoreShaperFirst()
    {
        const string sentence = "keeps its settings and saved presets. Close ScoreShaper before you copy or change files there.";
        string guide = File.ReadAllText(FindRepositoryFile(Path.Combine("docs", "manual", "guide.md"))).ReplaceLineEndings("\n");
        int start = guide.IndexOf("**Where are my settings and logs?**", StringComparison.Ordinal);
        string answer = guide[start..guide.IndexOf("\n\n**", start + 10, StringComparison.Ordinal)];

        Assert.Contains(sentence, Regex.Replace(guide, @"\s+", " "), StringComparison.Ordinal);
        Assert.Contains(sentence, File.ReadAllText(FindRepositoryFile(Path.Combine("src", "GuitarProWizard.App", "SettingsPage.xaml"))), StringComparison.Ordinal);
        Assert.Contains("close ScoreShaper", answer, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(@"%AppData%\ScoreShaper", answer, StringComparison.Ordinal);
        Assert.Contains(@"%LocalAppData%\ScoreShaper", answer, StringComparison.Ordinal);
    }

    /// <summary>The lines of a menu and of its submenus. The guide gives Technique, Tools and Colour in a few words.</summary>
    private static IEnumerable<string> LabelsOf(IReadOnlyList<MenuEntry> items) => items.SelectMany(item =>
    {
        bool isSummedUp = item.Label == TechniqueMenu.Title || item.Label == EditorMenuBar.ToolsMenuTitle || item.Label == EditorMenuBar.ColourLine;
        return new[] { item.Label }.Concat(LabelsOf(isSummedUp ? [] : item.Children ?? []));
    });

    [Theory]
    [InlineData("docs/manual/guide.md")]
    [InlineData("release/QUICK-START.txt")]
    [InlineData("release/QUICK-START-Demo.txt")]
    public void HowToRemoveTheProgram_IsSaid_WithTheThreeFoldersItLeaves(string file)
    {
        string text = File.ReadAllText(FindRepositoryFile(file));

        Assert.Contains("How do I remove ScoreShaper?", text, StringComparison.Ordinal);
        Assert.Contains("%AppData%", text, StringComparison.Ordinal);
        Assert.Contains("%LocalAppData%", text, StringComparison.Ordinal);
        Assert.Contains("%TEMP%\\.net", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Guide_PlacesInTheToolsMenu_ExistAtThatLevel()
    {
        string guide = Regex.Replace(File.ReadAllText(FindRepositoryFile(Path.Combine("docs", "manual", "guide.md"))), @"\s+", " ");
        var top = EditorMenuBar.Menus.Single(menu => menu.Title == EditorMenuBar.ToolsMenuTitle).Items;
        var rollGroups = top.Single(item => item.Label == ToolRegistry.PianoRollMenuTitle).Children!;
        var places = Regex.Matches(guide, @"\*\*Tools\*\*(?: menu)? ?(?:,|>|→) ?\*\*(?<first>[^*]+)\*\*(?:(?:,| >| →) \*\*(?<second>[^*]+)\*\*)?");
        Assert.NotEmpty(places);

        foreach (Match place in places)
        {
            string first = place.Groups["first"].Value;
            // A place that ends in a line with a window ("Tempo changes…") names the line, not a group.
            if (first.EndsWith('…'))
            {
                continue;
            }

            Assert.True(top.Any(item => item.Label == first), $"Tools has no \"{first}\": {place.Value}");
            if (first == ToolRegistry.PianoRollMenuTitle && place.Groups["second"].Success)
            {
                Assert.True(rollGroups.Any(item => item.Label == place.Groups["second"].Value), $"Tools, Piano roll has no such group: {place.Value}");
            }
        }

        // A roll tool is never named as if its group stood directly under Tools.
        Assert.DoesNotContain(places, place => place.Groups["first"].Value is "Piano roll view" or "Piano roll playback");
    }

    private static string FindRepositoryFile(string relativePath)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "GuitarProWizard.sln")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        return Path.Combine(folder.FullName, relativePath);
    }

    /// <summary>
    /// The guide's key tables written from <see cref="AppKeys.Rows"/> (the Shortcuts window's list): a bold group name and a table of keys
    /// for each group, with a larger heading where the keys work ("In the Editor") above the Editor's and the piano roll's groups.
    /// </summary>
    private static string KeyTablesFromHelpText()
    {
        var rows = AppKeys.Rows();
        var blocks = new List<string>();
        string section = "";
        foreach (string group in AppKeys.Groups())
        {
            if (AppKeys.SectionOf(group).Length > 0 && AppKeys.SectionOf(group) != section)
            {
                section = AppKeys.SectionOf(group);
                blocks.Add($"#### {section}");
            }

            var lines = rows.Where(row => row.Group == group).Select(row => $"| `{row.Caption}` | {row.Words} |");
            blocks.Add($"**{group}**\n\n| Key | What it does |\n|---|---|\n" + string.Join("\n", lines));
        }

        return string.Join("\n\n", blocks);
    }

    [Fact]
    public void Guide_SaysHowFarASlideOrHammerOnReachesInAGuitarProFile()
    {
        string guide = File.ReadAllText(FindRepositoryFile(Path.Combine("docs", "manual", "guide.md")));

        Assert.Contains("go only to a note in the same bar or on the first beat of the next bar; others in a song you open are left out.", guide, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("In 6/8, 9/8 and 12/8 the metronome clicks every eighth note, while the counter counts dotted quarters.")]
    [InlineData("- **Recordings out of tune:** the notes are measured against A = 440. When a tape runs too slow or too fast, or the instrument is tuned between two notes, correct the speed or pitch in an audio program first.")]
    [InlineData("**sure** (all checks agree)")]
    [InlineData("\"Heard as …, but not all checks heard it at this moment\"")]
    public void Guide_SaysWhatTheMetronomeAndTheAudioChecksDo(string sentence)
    {
        string guide = File.ReadAllText(FindRepositoryFile(Path.Combine("docs", "manual", "guide.md")));

        Assert.Contains(sentence, guide, StringComparison.Ordinal);
    }

    [Fact]
    public void Guide_KeyTables_MatchTheEditorKeyList()
    {
        string guide = File.ReadAllText(FindRepositoryFile(Path.Combine("docs", "manual", "guide.md"))).Replace("\r\n", "\n");
        int start = guide.IndexOf(KeysStart, StringComparison.Ordinal);
        int end = guide.IndexOf(KeysEnd, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, "The guide has no key list between the keys:start and keys:end marks.");

        string written = guide[(start + KeysStart.Length)..end].Trim();

        Assert.True(KeyTablesFromHelpText() == written, "The key list of the guide differs from EditorKeys. It must read:\n\n" + KeyTablesFromHelpText());
    }

    [Fact]
    public void Guide_HasAnEditorChapter()
    {
        string guide = File.ReadAllText(FindRepositoryFile(Path.Combine("docs", "manual", "guide.md")));

        Assert.Contains("\n## " + "Editor", guide, StringComparison.Ordinal);
    }

    [Fact]
    public void Guide_HasAPianoRollChapter_RightAfterTheEditorChapter()
    {
        string guide = File.ReadAllText(FindRepositoryFile(Path.Combine("docs", "manual", "guide.md")));

        int editor = guide.IndexOf("\n## Editor", StringComparison.Ordinal);
        int pianoRoll = guide.IndexOf("\n## Piano roll", StringComparison.Ordinal);
        int audio = guide.IndexOf("\n## Audio input", StringComparison.Ordinal);
        Assert.True(editor >= 0 && pianoRoll > editor && audio > pianoRoll, "The Piano roll chapter must come right after the Editor chapter.");
    }

    [Fact]
    public void Guide_PianoRollChapter_NamesEveryRollToolByItsMenuName()
    {
        string guide = File.ReadAllText(FindRepositoryFile(Path.Combine("docs", "manual", "guide.md")));
        int start = guide.IndexOf("\n## Piano roll", StringComparison.Ordinal);
        int end = guide.IndexOf("\n## ", start + 1, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, "The guide has no Piano roll chapter.");
        string chapter = guide[start..end];

        var rollToolTypes = new[] { typeof(RollNoteTools), typeof(RollGuitarTools), typeof(RollViewTools) };
        var rollTools = EditorTools.Registry.All.Where(tool =>
            tool.Key.Scope == EditorKeyScope.Roll || rollToolTypes.Contains(tool.Run.Method.DeclaringType)).ToList();
        Assert.True(rollTools.Count > 0, "No roll tools are registered.");

        var missing = rollTools.Where(tool => !chapter.Contains(tool.Label, StringComparison.Ordinal)).Select(tool => tool.Label).ToList();

        Assert.True(missing.Count == 0, "The Piano roll chapter of the guide does not name these roll tools: " + string.Join(", ", missing));
    }

    private static string ReadGuide() =>
        File.ReadAllText(FindRepositoryFile(Path.Combine("docs", "manual", "guide.md"))).Replace("\r\n", "\n");

    /// <summary>The text from a heading to the next heading of the same or a higher level (or the guide's end).</summary>
    private static string PartOf(string guide, string heading)
    {
        int start = guide.IndexOf("\n" + heading + "\n", StringComparison.Ordinal);
        Assert.True(start >= 0, $"The guide has no part '{heading}'.");
        int level = heading.IndexOf(' ');
        int end = start + 1;
        while (true)
        {
            end = guide.IndexOf("\n#", end + 1, StringComparison.Ordinal);
            if (end < 0)
            {
                return guide[start..];
            }

            int headingLevel = guide.AsSpan(end + 1).IndexOf(' ');
            if (headingLevel <= level)
            {
                return guide[start..end];
            }
        }
    }

    [Fact]
    public void Guide_DrumTrackSentence_NamesExactlyTheGroupsThatWorkOnDrums()
    {
        string sentence = Regex.Match(ReadGuide(), @"On a \*\*drum track\*\* only the (.+?) groups work").Groups[1].Value;

        var named = Regex.Matches(sentence, @"\*\*(.+?)\*\*").Select(match => match.Groups[1].Value);

        Assert.Equal(TechniqueMenu.Groups.Where(group => group.IsOnDrumsToo || group.IsForDrums).Select(group => group.Title), named);
    }

    [Fact]
    public void GuideAndKeyTexts_NameNoSettingsPageThatDoesNotExist()
    {
        var wrongName = new Regex(@"(?<!All )(\*\*)?Settings(\*\*)? page");

        Assert.DoesNotMatch(wrongName, ReadGuide());
        Assert.All(AppKeys.Rows(), row => Assert.DoesNotMatch(wrongName, row.Words));
    }

    [Fact]
    public void GuidePage_KeepsTheBackslashOfTheTextTabSignBold()
    {
        string page = File.ReadAllText(FindRepositoryFile(Path.Combine("release", "ScoreShaper-Guide.html")));

        Assert.Contains("<strong>\\</strong> slide down", page, StringComparison.Ordinal);
        Assert.DoesNotContain("**\\**", ReadGuide(), StringComparison.Ordinal);
    }

    [Fact]
    public void Guide_EditorChapter_KeepsTheSentenceAboutFullNotationPrograms()
    {
        string guide = ReadGuide();

        Assert.Contains("It does not yet have\neverything a full notation program has, and it is not meant to replace one.", guide, StringComparison.Ordinal);
    }

    [Fact]
    public void Guide_HasTheStage2Parts_WhereTheOwnerSettledThem()
    {
        string guide = ReadGuide();

        int enter = guide.IndexOf("\n### Enter notes\n", StringComparison.Ordinal);
        int marks = guide.IndexOf("\n#### Marks on notes\n", StringComparison.Ordinal);
        int drums = guide.IndexOf("\n### Drums\n", StringComparison.Ordinal);
        int select = guide.IndexOf("\n### Select, copy and delete\n", StringComparison.Ordinal);
        int tracks = guide.IndexOf("\n### Tracks, bars and repeats\n", StringComparison.Ordinal);
        int structure = guide.IndexOf("\n#### Song structure and information\n", StringComparison.Ordinal);
        int lyrics = guide.IndexOf("\n### Lyrics, chord names and texts\n", StringComparison.Ordinal);
        int score = guide.IndexOf("\n### Score tools\n", StringComparison.Ordinal);

        Assert.True(enter >= 0 && enter < marks && marks < drums && drums < select, "Marks on notes comes in Enter notes and Drums right after it.");
        Assert.True(tracks >= 0 && tracks < structure && structure < lyrics && lyrics < score, "Song structure and information is under Tracks, bars and repeats, and Lyrics, chord names and texts comes after it.");
    }

    [Fact]
    public void Guide_MarksOnNotes_NamesEveryLineOfTheTechniqueMenu()
    {
        string part = PartOf(ReadGuide(), "#### Marks on notes");
        string drumsPart = PartOf(ReadGuide(), "### Drums");

        var missing = TechniqueMenu.Groups
            .SelectMany(group => group.ToolIds)
            .Select(id => EditorTools.Registry.ForId(id))
            .OfType<EditorTool>()
            .Where(tool => !part.Contains(tool.Label, StringComparison.Ordinal) && !drumsPart.Contains(tool.Label, StringComparison.Ordinal))
            .Select(tool => tool.Label)
            .ToList();

        Assert.True(missing.Count == 0, "Marks on notes does not name these Technique lines: " + string.Join(", ", missing));
        foreach (var group in TechniqueMenu.Groups)
        {
            Assert.Contains(group.Title, part + drumsPart, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Guide_NamesEveryStage2MenuLine()
    {
        string guide = ReadGuide();
        string[] lines =
        [
            EditorMenuBar.SongInformationLine, EditorMenuBar.BeatTextLine, EditorMenuBar.SectionLine, EditorMenuBar.JumpLine, EditorMenuBar.ChordNameLine,
            EditorMenuBar.NameFromNotesLine, EditorMenuBar.ChordBoxLine, EditorMenuBar.LyricsLine, EditorMenuBar.DuplicateSectionLine,
            EditorMenuBar.RenumberMarkersLine, EditorMenuBar.KitMapLine, "Clear techniques", "Previous section", "Next section",
        ];

        var missing = lines.Where(line => !guide.Contains("**" + line + "**", StringComparison.Ordinal)).ToList();

        Assert.True(missing.Count == 0, "The guide does not name these menu lines in bold: " + string.Join(", ", missing));
    }

    [Fact]
    public void Guide_MidiKeyboardInTheScore_NamesTheNoteAndPlayLines_TheDrumKeys_AndTheKeys()
    {
        string guide = ReadGuide();
        string part = PartOf(guide, "### MIDI keyboard in the score");

        Assert.Contains("**" + EditorMenuBar.MidiKeyboardLine + "**", part, StringComparison.Ordinal);
        Assert.Contains("**" + EditorMenuBar.RecordLine + "**", part, StringComparison.Ordinal);
        Assert.Contains("**Percussion**", part, StringComparison.Ordinal);
        Assert.Contains("no key", part, StringComparison.Ordinal);
        Assert.Contains("**Keyboard entry**", part, StringComparison.Ordinal);
        Assert.Contains("**Tidy takes**", part, StringComparison.Ordinal);
        Assert.Contains("**" + EditorMenuBar.RecordLine + "**", PartOf(guide, "### Play"), StringComparison.Ordinal);
    }

    [Fact]
    public void Guide_BackingAudio_NamesTheMenuLine_TheFileTypes_TheStartWindow_TheStripAndTheRow_AndTheSpeedList()
    {
        string guide = ReadGuide();
        string part = PartOf(guide, "### Play");

        Assert.Contains("**" + EditorMenuBar.AddAudioLine + "**", part, StringComparison.Ordinal);
        foreach (string word in new[] { "WAV, MP3, FLAC or M4A", "**Audio start**", "waveform strip", "**Audio** card", "**Remove**", "after the count-in", "100% only", "speed list is off", "sound.log", "was not found" })
        {
            Assert.Contains(word, part, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Guide_MusicXmlExport_NamesTheMenuLine_TheFileEndings_AndWhatTheFileDoesNotCarry()
    {
        string guide = ReadGuide();

        Assert.Contains("**" + EditorMenuBar.ExportMusicXmlLine + "**", guide, StringComparison.Ordinal);
        Assert.Contains("**.musicxml**", guide, StringComparison.Ordinal);
        Assert.Contains("**.mxl**", guide, StringComparison.Ordinal);
        Assert.Contains("**What a MusicXML file does not carry**", guide, StringComparison.Ordinal);
    }

    [Fact]
    public void Guide_AudioExport_NamesTheMenuLine_TheFileType_TheChoices_AndStop()
    {
        string guide = ReadGuide();

        Assert.Contains("**" + EditorMenuBar.ExportAudioLine + "**", guide, StringComparison.Ordinal);
        Assert.Contains("**.wav**", guide, StringComparison.Ordinal);
        foreach (string word in new[] { "**Whole song**", "**Selected bars**", "**Each track in its own file**", "**Replace**", "**Keep both**", "**Stop**", "**Made by ScoreShaper**" })
        {
            Assert.Contains(word, guide, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Guide_VoicePart_NamesTheVoiceMenuAndEveryLineOfIt_AndTheStatusLineLists()
    {
        string guide = ReadGuide();
        int start = guide.IndexOf("#### Voices", StringComparison.Ordinal);
        int end = guide.IndexOf("\n#", start + 1, StringComparison.Ordinal);
        string voices = guide[start..end];
        string[] lines =
        [
            EditorMenuBar.AddVoiceLine, EditorMenuBar.RemoveVoiceLine, EditorMenuBar.DeleteEmptyRestsLine, EditorMenuBar.MoveToVoiceLine, EditorMenuBar.CopyVoiceLine,
            EditorMenuBar.SplitIntoVoicesLine, EditorMenuBar.MergeVoicesLine, EditorMenuBar.MergeTracksLine, "Voice 1", "Voice 4",
        ];

        var missing = lines.Where(line => !voices.Contains("**" + line + "**", StringComparison.Ordinal)).ToList();

        Assert.True(missing.Count == 0, "The voice part does not name these Voice menu lines in bold: " + string.Join(", ", missing));
        Assert.Contains("**" + EditorMenuBar.VoiceMenuTitle + "** menu", voices, StringComparison.Ordinal);
        Assert.DoesNotContain("**Bar** menu", voices, StringComparison.Ordinal);
        Assert.Contains("**Ctrl+Alt+1** to **Ctrl+Alt+4**", voices, StringComparison.Ordinal);
    }

    [Fact]
    public void Guide_PianoRollChapter_PointsToMarksOnNotes()
    {
        string guide = ReadGuide();
        int start = guide.IndexOf("\n## Piano roll", StringComparison.Ordinal);
        int end = guide.IndexOf("\n## ", start + 1, StringComparison.Ordinal);

        Assert.Contains("**Marks on notes**", guide[start..end], StringComparison.Ordinal);
    }

    [Fact]
    public void Guide_HasAnAudioInputChapter_ThatGuideLinkNames()
    {
        string guide = File.ReadAllText(FindRepositoryFile(Path.Combine("docs", "manual", "guide.md")));

        Assert.Contains("\n## Audio input", guide, StringComparison.Ordinal);
        Assert.Equal("audio-input", GuideLink.AudioChapter);
    }

    [Fact]
    public void GuideLink_PianoRollChapter_IsTheIdOfThePianoRollHeading()
    {
        Assert.Equal("piano-roll", GuideLink.PianoRollChapter);
        Assert.Contains("#piano-roll", GuideLink.Address(@"C:\Help\Guide.html", GuideLink.PianoRollChapter), StringComparison.Ordinal);
        Assert.True(GuideLink.NeedsRedirectPage(GuideLink.PianoRollChapter));
    }

    [Fact]
    public void GuideLink_SettingsChapter_IsTheIdOfTheSettingsReferenceHeading()
    {
        string guide = File.ReadAllText(FindRepositoryFile(Path.Combine("docs", "manual", "guide.md")));

        Assert.Equal("settings-reference", GuideLink.SettingsChapter);
        Assert.Contains("\n## Settings reference", guide, StringComparison.Ordinal);
    }

    [Fact]
    public void GuideLink_NoChapter_IsTheFileItself()
    {
        Assert.Equal(@"C:\Help\Guide.html", GuideLink.Address(@"C:\Help\Guide.html", ""));
    }

    [Fact]
    public void GuideLink_Chapter_IsAFileAddressWithTheChapterAtTheEnd()
    {
        string address = GuideLink.Address(@"C:\My Help\Guide.html", GuideLink.EditorChapter);

        Assert.Equal("file:///C:/My%20Help/Guide.html#editor", address);
    }

    [Fact]
    public void GuideLink_RedirectPage_IsNeededOnlyWithAChapter()
    {
        Assert.True(GuideLink.NeedsRedirectPage(GuideLink.EditorChapter));
        Assert.False(GuideLink.NeedsRedirectPage(""));
    }

    [Fact]
    public void GuideLink_RedirectPage_GoesToTheFileAddressWithTheChapter()
    {
        string page = GuideLink.RedirectPage(@"C:\Help\Guide.html", GuideLink.EditorChapter);

        Assert.Contains("url=file:///C:/Help/Guide.html#editor\"", page);
        Assert.Contains("href=\"file:///C:/Help/Guide.html#editor\"", page);
    }

    [Fact]
    public void GuideLink_RedirectPage_EscapesSpacesAndGreekLetters()
    {
        string page = GuideLink.RedirectPage(@"C:\Users\Γιώργος Help\Guide.html", GuideLink.EditorChapter);

        Assert.Contains("file:///C:/Users/%CE%93%CE%B9%CF%8E%CF%81%CE%B3%CE%BF%CF%82%20Help/Guide.html#editor", page);
    }

    [Fact]
    public void TheGuide_SaysThatALetterOnTheStaffReplacesTheBeat()
    {
        Assert.Contains("a letter or **Enter** replaces the notes of the beat; to add a note to a chord", ReadGuide(), StringComparison.Ordinal);
    }
}
