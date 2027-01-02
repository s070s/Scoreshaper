using System.Xml.Linq;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.SettingsChecks;

/// <summary>
/// Contrast of every text and control colour pair the window uses, in light and dark, with ScoreShaper blue. The colours are the
/// values of WPF's Fluent.Light.xaml and Fluent.Dark.xaml (Windows 11 build of the .NET 10 runtime) and of App.xaml / AppLook,
/// written out here as constants, so a later change of any of them cannot silently break reading. Text needs 4.5:1, large text and
/// the parts of a control that show where it is need 3:1. Left out on purpose: the theme's tertiary text (the app does not use
/// it) and the faint control stroke around chips and buttons (the word identifies them, as in every Fluent button).
/// </summary>
public class ContrastTests
{
    /// <summary>Text needs 4.5:1; large text and the parts of a control that show where it is need 3:1 (WCAG 1.4.3 and 1.4.11).</summary>
    private const double MinimumTextContrast = 4.5;
    private const double MinimumGraphicContrast = 3.0;

    /// <summary>A colour as the theme writes it (alpha first) and what it is laid over to read it.</summary>
    private readonly record struct Layer(Rgb Colour, byte Alpha);

    private sealed record ThemeColours(
        string Name, bool IsDark, Layer Window, Layer Card, Layer Flyout, Layer ControlFill, Layer TextPrimary, Layer TextSecondary,
        Layer TextDisabled, Layer ControlStroke, Layer StrongStroke, Layer FocusOuter, Layer NeutralBackground, Layer Success,
        Layer SuccessBackground, Layer Caution, Layer CautionBackground, Layer Critical, Layer CriticalBackground, Layer Attention,
        Layer Unsure, Layer NoteColour, Layer StaffLine, Layer TextOnAccent, Layer TextBoxFill);

    private static readonly ThemeColours Light = new(
        "light", false, Argb("FFF3F3F3"), Argb("B3FFFFFF"), Argb("FFF9F9F9"), Argb("B3FFFFFF"), Argb("E4000000"), Argb("9E000000"),
        Argb("5C000000"), Argb("0F000000"), Argb("72000000"), Argb("E4000000"), Argb("06000000"), Argb("FF0F7B0F"),
        Argb("FFDFF6DD"), Argb("FF9D5D00"), Argb("FFFFF4CE"), Argb("FFC42B1C"), Argb("FFFDE7E9"), Argb("FF0078D4"),
        Argb("FF9A5100"), Argb("E4000000"), Argb("9E000000"), Argb("FFFFFFFF"), Argb("FFFFFFFF"));

    private static readonly ThemeColours Dark = new(
        "dark", true, Argb("FF202020"), Argb("0DFFFFFF"), Argb("FF2C2C2C"), Argb("0FFFFFFF"), Argb("FFFFFFFF"), Argb("C5FFFFFF"),
        Argb("5DFFFFFF"), Argb("12FFFFFF"), Argb("8BFFFFFF"), Argb("FFFFFFFF"), Argb("08FFFFFF"), Argb("FF6CCB5F"),
        Argb("FF393D1B"), Argb("FFFCE100"), Argb("FF433519"), Argb("FFFF99A4"), Argb("FF442726"), Argb("FF0078D4"),
        Argb("FFFFB547"), Argb("FFFFFFFF"), Argb("C5FFFFFF"), Argb("FF000000"), Argb("B71E1E1E"));

    /// <summary>One row per pair: what it is, text or graphic colour, the colour behind it (both as RRGGBB) and the least ratio.</summary>
    public static IEnumerable<object[]> Pairs()
    {
        foreach (ThemeColours theme in new[] { Light, Dark })
        {
            foreach ((string name, Rgb foreground, Rgb background, double minimum) in PairsOf(theme))
            {
                yield return [$"{theme.Name}: {name}", Hex(foreground), Hex(background), minimum];
            }
        }
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void EveryPair_MeetsItsContrast(string name, string foreground, string background, double minimum)
    {
        double ratio = ContrastColours.Between(FromHex(foreground), FromHex(background));

        Assert.True(ratio >= minimum, $"{name}: {foreground} on {background} is {ratio:0.00}:1, needs {minimum}:1");
    }

    /// <summary>A row of the overview strip in a track's own colour, drawn at full strength, against the empty cells (the staff line colour at 12 %).</summary>
    [Fact]
    public void EveryTrackColour_StandsOutFromAnEmptyCellOfTheOverview()
    {
        foreach (ThemeColours theme in new[] { Light, Dark })
        {
            RollColours sheet = theme.IsDark ? RollColours.Dark : RollColours.Light;
            Rgb empty = Over(Flat(theme.StaffLine, Strip(theme)), 0.12, Strip(theme));
            for (int number = 0; number < RollTrackColours.Count; number++)
            {
                var colour = RollTrackColours.Of(number, sheet);
                double ratio = ContrastColours.Between(new Rgb(colour.Red, colour.Green, colour.Blue), empty);

                Assert.True(ratio >= MinimumGraphicContrast, $"{theme.Name}: colour {number} is {ratio:0.00}:1");
            }
        }
    }

    [Fact]
    public void SecondaryText_OnWhite_IsAbout6To1AndOnDark2b2b2b_AboutNineTo1()
    {
        Assert.InRange(ContrastColours.Between(Flat(Light.TextSecondary, new Rgb(255, 255, 255)), new Rgb(255, 255, 255)), 6.0, 7.0);
        Assert.InRange(ContrastColours.Between(Flat(Dark.TextSecondary, new Rgb(0x2B, 0x2B, 0x2B)), new Rgb(0x2B, 0x2B, 0x2B)), 8.5, 10.0);
    }

    [Fact]
    public void Over_FullStrengthGivesTheTopColourAndNoneGivesTheBottom()
    {
        Assert.Equal(new Rgb(10, 20, 30), Laid(new Rgb(10, 20, 30), 255, new Rgb(200, 200, 200)));
        Assert.Equal(new Rgb(200, 200, 200), Laid(new Rgb(10, 20, 30), 0, new Rgb(200, 200, 200)));
    }

    [Fact]
    public void HighContrast_FollowsWindowsAlone_ItHasNoSwitchInTheLookOrTheEditorSettings()
    {
        // The owner settled "automatic when Windows is in it, no new switch": AppLook reads SystemParameters.HighContrast, and every theme then gives Windows' own colours.
        Assert.DoesNotContain(typeof(LookSettings).GetProperties(), property => property.Name.Contains("Contrast", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(typeof(EditorSettings).GetProperties(), property => property.Name.Contains("Contrast", StringComparison.OrdinalIgnoreCase));
        Assert.All(Enum.GetValues<LookTheme>(), theme => Assert.Equal("Fluent.HC.xaml", LookChoices.FluentDictionary(theme, highContrast: true, windowsIsDark: false)));
    }

    private static IEnumerable<(string Name, Rgb Foreground, Rgb Background, double Minimum)> PairsOf(ThemeColours theme)
    {
        Rgb window = Flat(theme.Window, new Rgb(0, 0, 0));
        Rgb card = Flat(theme.Card, window);
        Rgb flyout = Flat(theme.Flyout, window);
        Rgb control = Flat(theme.ControlFill, card);
        Rgb controlOnWindow = Flat(theme.ControlFill, window);
        Rgb textBox = Flat(theme.TextBoxFill, card);
        Rgb accent = theme.IsDark ? LookChoices.BlueOnDark : LookChoices.BlueOnLight;
        Rgb onAccent = Flat(theme.TextOnAccent, accent);
        Rgb strip = Strip(theme);
        Rgb note = Flat(theme.NoteColour, strip);
        Rgb infoBackground = Over(theme.Attention, 0.1, card);
        double text = MinimumTextContrast;
        double graphic = MinimumGraphicContrast;

        // Text on every surface.
        foreach ((string surface, Rgb behind) in new[] { ("window", window), ("card", card), ("flyout", flyout) })
        {
            yield return ($"primary text on {surface}", Flat(theme.TextPrimary, behind), behind, text);
            yield return ($"secondary text on {surface}", Flat(theme.TextSecondary, behind), behind, text);
        }

        yield return ("search hint on the text box", Flat(theme.TextSecondary, textBox), textBox, text);
        yield return ("error text on window", theme.Critical.Colour, window, text);
        yield return ("error text on card", theme.Critical.Colour, card, text);
        // Greyed text is exempt from 4.5:1 (WCAG 1.4.3); it must still not fade below this.
        yield return ("greyed text on card", Flat(theme.TextDisabled, card), card, 2.5);

        // Accent: links, chips, buttons in every state.
        yield return ("accent text and links on window", accent, window, text);
        yield return ("accent text and links on card", accent, card, text);
        yield return ("accent text on a chip", accent, control, text);
        yield return ("accent focus bar and step badge on window", accent, window, graphic);
        yield return ("accent focus bar and step badge on card", accent, card, graphic);
        yield return ("button text on the accent fill", onAccent, accent, text);
        yield return ("button text on the hovered accent fill", onAccent, Over(accent, LookChoices.HoverStrength, card), text);
        yield return ("button text on the pressed accent fill", onAccent, Over(accent, LookChoices.PressedStrength, card), text);
        Rgb chosenChip = Over(accent, 0.14, control);
        yield return ("accent text on the chosen chip", accent, chosenChip, text);
        yield return ("primary text on the chosen chip", Flat(theme.TextPrimary, chosenChip), chosenChip, text);
        yield return ("primary text on a chip", Flat(theme.TextPrimary, control), control, text);
        yield return ("accent text on the drop zone", accent, Over(accent, 0.08, card), text);

        // The red button of a question that removes files: its white or black text (the same as the "on accent" text here) on the critical fill, in every state.
        yield return ("danger button text", onAccent, theme.Critical.Colour, text);
        yield return ("danger button text, hovered", onAccent, Over(theme.Critical, LookChoices.HoverStrength, window), text);
        yield return ("danger button text, pressed", onAccent, Over(theme.Critical, LookChoices.PressedStrength, window), text);

        // Status pills (12 px text).
        yield return ("Done pill", theme.Success.Colour, Flat(theme.SuccessBackground, card), text);
        yield return ("Check pill", theme.Caution.Colour, Flat(theme.CautionBackground, card), text);
        yield return ("Failed pill", theme.Critical.Colour, Flat(theme.CriticalBackground, card), text);
        Rgb neutral = Flat(theme.NeutralBackground, card);
        yield return ("Working and Skipped pill", Flat(theme.TextSecondary, neutral), neutral, text);

        // Notices: the text is the primary colour; the icon and the outline are graphics.
        yield return ("info notice text", Flat(theme.TextPrimary, infoBackground), infoBackground, text);
        yield return ("info notice icon", accent, infoBackground, graphic);
        foreach ((string kind, Layer colour, Layer background) in new[]
        {
            ("success", theme.Success, theme.SuccessBackground),
            ("warning", theme.Caution, theme.CautionBackground),
            ("error", theme.Critical, theme.CriticalBackground),
        })
        {
            Rgb noticeBackground = Flat(background, card);
            yield return ($"{kind} notice text", Flat(theme.TextPrimary, noticeBackground), noticeBackground, text);
            yield return ($"{kind} notice icon", colour.Colour, noticeBackground, graphic);
        }

        // The music: unsure marks, notes, staff lines, the play line and the lit notes.
        yield return ("amber unsure mark on card", theme.Unsure.Colour, card, graphic);
        yield return ("amber unsure mark on window", theme.Unsure.Colour, window, graphic);
        yield return ("amber unsure mark on the check bar", theme.Unsure.Colour, Flat(theme.CautionBackground, card), graphic);
        yield return ("note colour on the strip", note, strip, graphic);
        yield return ("staff line on card", Flat(theme.StaffLine, card), card, graphic);
        yield return ("play line and cursor box on card", accent, card, graphic);
        yield return ("frame of a sounding note on the strip", Flat(theme.TextPrimary, strip), strip, graphic);

        // Controls: borders that show where a control is, focus outline, key caps, the Demo bar, rail and menu texts.
        yield return ("control border on card", Flat(theme.StrongStroke, card), card, graphic);
        yield return ("control border on window", Flat(theme.StrongStroke, window), window, graphic);
        yield return ("focus outline on window", theme.FocusOuter.Colour, window, graphic);
        yield return ("focus outline on card", theme.FocusOuter.Colour, card, graphic);
        yield return ("key cap text", Flat(theme.TextPrimary, controlOnWindow), controlOnWindow, text);
        yield return ("key cap border", Flat(theme.StrongStroke, window), window, graphic);
        yield return ("Demo amber bar on window", theme.Caution.Colour, window, graphic);
        yield return ("Demo amber bar on card", theme.Caution.Colour, card, graphic);
        yield return ("rail item text", Flat(theme.TextSecondary, window), window, text);
        yield return ("frame of the chosen menu line", Flat(theme.StrongStroke, flyout), flyout, graphic);
        yield return ("frame of the chosen menu bar title", Flat(theme.StrongStroke, window), window, graphic);
        yield return ("menu key text on flyout", Flat(theme.TextSecondary, flyout), flyout, text);
    }

    /// <summary>
    /// The marks of the fretboard and the keyboard: the fret number on a filled mark is in the sheet's colour, and on a black or played key the
    /// mark lies on a disc of that colour. ScoreSheet of App.xaml is white in light and 2B2B2B in dark.
    /// </summary>
    [Theory]
    [InlineData(false, "FFFFFF", "0F7B0F")]
    [InlineData(true, "2B2B2B", "6CCB5F")]
    public void PaneMarks_NumberOnTheMarkAndMarkOnTheDisc_AreReadable(bool isDark, string sheet, string success)
    {
        Rgb accent = isDark ? LookChoices.BlueOnDark : LookChoices.BlueOnLight;

        foreach (Rgb mark in new[] { accent, FromHex(success) })
        {
            double number = ContrastColours.Between(FromHex(sheet), mark);
            Assert.True(number >= MinimumTextContrast, $"number on its mark: {number:0.00}");
            double onDisc = ContrastColours.Between(mark, FromHex(sheet));
            Assert.True(onDisc >= MinimumGraphicContrast, $"mark on the disc: {onDisc:0.00}");
        }
    }

    [Theory]
    [InlineData("Aquatic", "202020", "8EE3F0")]
    [InlineData("Desert", "FFFAEF", "903909")]
    [InlineData("Dusk", "2D3236", "A1BFDE")]
    [InlineData("Night sky", "000000", "D6B4FD")]
    public void ContrastThemes_TheFretNumberOnItsMark_IsReadable(string theme, string window, string highlight)
    {
        // The sheet is the window colour and the accent of a mark is the highlight colour.
        double ratio = ContrastColours.Between(FromHex(window), FromHex(highlight));

        Assert.True(ratio >= MinimumTextContrast, $"{theme}: {ratio:0.00}");
    }

    [Fact]
    public void ThePanes_DrawTheNumberInTheSheetColour_TheRootRingWithAGap_AndADiscOnDarkKeys()
    {
        string drawing = Editing.AppSource.File("PaneDrawing.cs");
        string fretboard = Editing.AppSource.File("FretboardControl.cs");
        string piano = Editing.AppSource.File("PianoControl.cs");

        Assert.Contains("public const double PlayedDotRadius = 9;", drawing);
        Assert.Contains("DrawRootRing(drawingContext, text, middle, radius);", drawing);
        Assert.Contains("filledSpots.Contains(spot) ? sheet : ink", fretboard);
        Assert.Contains("radius = PaneDrawing.PlayedDotRadius;", fretboard);
        Assert.Contains("if (key.IsBlack || isPlayed)", piano);
        Assert.Contains("PaneDrawing.DrawDisc(drawingContext, mark, markMiddle);", piano);
    }

    [Fact]
    public void TheFretboardPane_HasACopyPictureButton_OffWithoutAFretboard()
    {
        string view = Editing.AppSource.File("EditorView.xaml");
        string picture = Editing.AppSource.File("FretboardPicture.cs");

        Assert.Contains("Content=\"Copy picture\" local:FretboardPicture.Of=\"{Binding ElementName=FretboardView}\"", view);
        Assert.Contains("<DataTrigger Binding=\"{Binding HasNoBoard}\" Value=\"True\">", view);
        Assert.Contains("Dialogs.CopyPicture(Draw(board), button);", picture);
        Assert.Contains("private const int Scale = 2;", picture);
        Assert.Contains("Could not copy because another program is using the clipboard. Try again.", Editing.AppSource.File("Dialogs.cs"));
    }

    /// <summary>The four contrast themes of Windows: window, link colour, highlight and highlighted text.</summary>
    [Theory]
    [InlineData("Aquatic", "202020", "75E9FC", "8EE3F0", "263B50")]
    [InlineData("Desert", "FFFAEF", "1C5E75", "903909", "FFF5E3")]
    [InlineData("Dusk", "2D3236", "70EBDE", "A1BFDE", "212D3B")]
    [InlineData("Night sky", "000000", "8080FF", "D6B4FD", "2B2B2B")]
    public void ContrastThemes_AccentTextMarksAndTextOnAccent_AreReadable(
        string theme, string window, string linkColour, string highlight, string highlightText)
    {
        var colours = new Dictionary<ContrastRole, Rgb>
        {
            [ContrastRole.LinkColour] = FromHex(linkColour),
            [ContrastRole.Highlight] = FromHex(highlight),
            [ContrastRole.HighlightText] = FromHex(highlightText),
        };
        Rgb ColourOf(string brush) => colours[LookChoices.ContrastBrushes[brush]];

        foreach (string strength in new[] { "Primary", "Secondary", "Tertiary" })
        {
            double text = ContrastColours.Between(ColourOf($"AccentTextFillColor{strength}Brush"), FromHex(window));
            Assert.True(text >= 4.5, $"{theme}: accent text on the window is {text:0.00}");
        }

        foreach (string strength in new[] { "Default", "Secondary", "Tertiary" })
        {
            Rgb fill = ColourOf($"AccentFillColor{strength}Brush");
            double mark = ContrastColours.Between(fill, FromHex(window));
            double word = ContrastColours.Between(ColourOf("TextOnAccentFillColorPrimaryBrush"), fill);
            Assert.True(mark >= 3, $"{theme}: accent fill on the window is {mark:0.00}");
            Assert.True(word >= 4.5, $"{theme}: text on the accent fill is {word:0.00}");
        }
    }

    [Theory]
    [InlineData("AccentButtonBackground")]
    [InlineData("AccentButtonBackgroundPointerOver")]
    [InlineData("AccentButtonBackgroundPressed")]
    public void ContrastThemes_LeaveTheButtonColoursToTheTheme(string brush) => Assert.False(LookChoices.ContrastBrushes.ContainsKey(brush));

    [Theory]
    [InlineData("ChipButton")]
    [InlineData("SegmentedItem")]
    [InlineData("FilterChip")]
    public void ContrastThemes_AChosenThing_HasTheHighlightGroundAndItsTextColour(string style)
    {
        string xaml = Editing.AppSource.File("App.xaml");
        string body = xaml[xaml.IndexOf($"x:Key=\"{style}\"", StringComparison.Ordinal)..];
        body = body[..body.IndexOf("</Style>", StringComparison.Ordinal)];

        Assert.Contains("(SystemParameters.HighContrast)", body);
        Assert.Contains("SystemColors.HighlightBrushKey", body);
        Assert.Contains("SystemColors.HighlightTextBrushKey", body);
    }

    /// <summary>Words and check marks on the red and the green ground: the window colour on the text colour, the pair Windows keeps readable in every contrast theme.</summary>
    [Theory]
    [InlineData("Aquatic", "202020", "FFFFFF")]
    [InlineData("Desert", "FFFAEF", "3D3D3D")]
    [InlineData("Dusk", "2D3236", "FFFFFF")]
    [InlineData("Night sky", "000000", "FFFFFF")]
    public void ContrastThemes_WindowColourOnTextColour_IsReadable(string theme, string window, string windowText)
    {
        double ratio = ContrastColours.Between(FromHex(window), FromHex(windowText));

        Assert.True(ratio >= MinimumTextContrast, $"{theme}: {ratio:0.00}");
    }

    [Fact]
    public void TheStatusTextBrush_IsTheWindowColourWithAContrastTheme_AndElseBlackOrWhite()
    {
        string look = Editing.AppSource.File("AppLook.cs");

        Assert.Contains("resources[\"TextOnStatusFillBrush\"]", look);
        Assert.Contains("highContrast ? SystemColors.WindowColor : isDark ? Colors.Black : Colors.White", look);
    }

    [Theory]
    [InlineData("PageStyles.xaml")]
    [InlineData("App.xaml")]
    [InlineData("MainWindow.xaml")]
    public void TheDangerButtonAndTheCheckMarks_UseTheStatusTextBrush(string file) =>
        Assert.Contains("{DynamicResource TextOnStatusFillBrush}", Editing.AppSource.File(file));

    [Fact]
    public void TheTextOnAccentBrush_NeverStandsOnTheRedOrTheGreenGround()
    {
        var wrong = Editing.AppSource.XamlFiles()
            .SelectMany(file => file.Document.Descendants().Where(IsTemplate).SelectMany(AccentTextOnAStatusGround).Select(_ => file.Name))
            .ToList();

        Assert.Empty(wrong);
    }

    private static bool IsTemplate(XElement element) => element.Name.LocalName is "ControlTemplate" or "DataTemplate";

    /// <summary>In a template with a red or green ground the "on accent" colour may stand only in a trigger that puts the accent colour under it.</summary>
    private static IEnumerable<XElement> AccentTextOnAStatusGround(XElement template)
    {
        var own = template.Descendants().Where(element => element.Ancestors().First(IsTemplate) == template).ToList();
        bool hasStatusGround = own.Any(element => Grounds(element).Any(value => value is "{DynamicResource SystemFillColorCriticalBrush}"
            or "{DynamicResource SystemFillColorSuccessBrush}"));
        if (!hasStatusGround)
        {
            return [];
        }

        return own.Where(element => element.Attributes().Any(attribute => attribute.Value.Contains("TextOnAccentFillColorPrimaryBrush", StringComparison.Ordinal))
            && !element.ElementsBeforeSelf().Concat(element.ElementsAfterSelf()).SelectMany(Grounds).Any(value => value.Contains("AccentFillColor", StringComparison.Ordinal)));
    }

    /// <summary>What the element paints behind: its own Fill or Background, or the one it sets as a Setter.</summary>
    private static IEnumerable<string> Grounds(XElement element)
    {
        bool isGroundSetter = element.Name.LocalName == "Setter" && element.Attribute("Property")?.Value is "Fill" or "Background";
        return element.Attributes()
            .Where(attribute => attribute.Name.LocalName is "Fill" or "Background" || (isGroundSetter && attribute.Name.LocalName == "Value"))
            .Select(attribute => attribute.Value);
    }

    /// <summary>The background of the preview strip: it sits on the card, with no fill of its own.</summary>
    private static Rgb Strip(ThemeColours theme)
    {
        Rgb window = Flat(theme.Window, new Rgb(0, 0, 0));
        return Flat(theme.Card, window);
    }

    /// <summary>A colour with a strength (0 to 255) laid over an opaque colour, as the theme's see-through fills are.</summary>
    private static Rgb Laid(Rgb top, byte alpha, Rgb bottom)
    {
        double strength = alpha / 255.0;
        return new Rgb(Mix(top.Red, bottom.Red, strength), Mix(top.Green, bottom.Green, strength), Mix(top.Blue, bottom.Blue, strength));
    }

    private static byte Mix(byte top, byte bottom, double strength) => (byte)Math.Round((top * strength) + (bottom * (1 - strength)));

    private static Rgb Over(Layer top, double strength, Rgb bottom) => Laid(top.Colour, (byte)Math.Round(strength * 255), bottom);

    private static Rgb Over(Rgb top, double strength, Rgb bottom) => Laid(top, (byte)Math.Round(strength * 255), bottom);

    private static Rgb Flat(Layer top, Rgb bottom) => Laid(top.Colour, top.Alpha, bottom);

    private static Layer Argb(string hex) => new(FromHex(hex[2..]), Convert.ToByte(hex[..2], 16));

    private static Rgb FromHex(string hex) =>
        new(Convert.ToByte(hex[..2], 16), Convert.ToByte(hex[2..4], 16), Convert.ToByte(hex[4..6], 16));

    private static string Hex(Rgb colour) => $"{colour.Red:X2}{colour.Green:X2}{colour.Blue:X2}";
}
