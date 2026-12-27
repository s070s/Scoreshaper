using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

public sealed partial class SettingsViewModel
{
    // ----- Printed sheets (PDF) -----

    public bool MakeSheets
    {
        get => settings.Sheets.MakeSheets;
        set
        {
            if (SetProperty(settings.Sheets.MakeSheets, value, settings.Sheets, (sheets, newValue) => sheets.MakeSheets = newValue))
            {
                OnPropertyChanged(nameof(UsesSheets));
                OnPropertyChanged(nameof(UsesFitTwoBars));
                OnNotationRulesChanged();
            }
        }
    }

    /// <summary>The sheet settings only matter when sheets are made (and songs are written at all).</summary>
    public bool UsesSheets => SettingRules.UsesSheets(MakeSheets, Format);

    /// <summary>Fit at least 2 bars per line is used only with Note size Normal and while Bars per line is 0.</summary>
    public bool UsesFitTwoBars => UsesSheets && SheetBarsPerLine == 0 && SheetNoteSize == SheetNoteSize.Normal;

    public bool OnePdfPerSong
    {
        get => settings.Sheets.OnePdfPerSong;
        set => SetProperty(settings.Sheets.OnePdfPerSong, value, settings.Sheets, (sheets, newValue) => sheets.OnePdfPerSong = newValue);
    }

    public PaperSize SheetPaper
    {
        get => settings.Sheets.Paper;
        set => SetProperty(settings.Sheets.Paper, value, settings.Sheets, (sheets, newValue) => sheets.Paper = newValue);
    }

    public SheetStaves SheetStaves
    {
        get => settings.Sheets.Staves;
        set => SetProperty(settings.Sheets.Staves, value, settings.Sheets, (sheets, newValue) => sheets.Staves = newValue);
    }

    public int SheetBarsPerLine
    {
        get => settings.Sheets.BarsPerLine;
        set
        {
            if (SetProperty(settings.Sheets.BarsPerLine, value, settings.Sheets, (sheets, newValue) => sheets.BarsPerLine = newValue))
            {
                OnPropertyChanged(nameof(UsesFitTwoBars));
            }
        }
    }

    public bool SheetFitTwoBarsPerLine
    {
        get => settings.Sheets.FitTwoBarsPerLine;
        set => SetProperty(settings.Sheets.FitTwoBarsPerLine, value, settings.Sheets, (sheets, newValue) => sheets.FitTwoBarsPerLine = newValue);
    }

    public SheetNoteSize SheetNoteSize
    {
        get => settings.Sheets.NoteSize;
        set
        {
            if (SetProperty(settings.Sheets.NoteSize, value, settings.Sheets, (sheets, newValue) => sheets.NoteSize = newValue))
            {
                OnPropertyChanged(nameof(UsesFitTwoBars));
            }
        }
    }

    public bool SheetTidyRests
    {
        get => settings.Sheets.TidyRests;
        set => SetProperty(settings.Sheets.TidyRests, value, settings.Sheets, (sheets, newValue) => sheets.TidyRests = newValue);
    }

    public bool SheetHideEmptyVoices
    {
        get => settings.Sheets.HideEmptyVoices;
        set => SetProperty(settings.Sheets.HideEmptyVoices, value, settings.Sheets, (sheets, newValue) => sheets.HideEmptyVoices = newValue);
    }

    public bool SheetMultiBarRests
    {
        get => settings.Sheets.MultiBarRests;
        set => SetProperty(settings.Sheets.MultiBarRests, value, settings.Sheets, (sheets, newValue) => sheets.MultiBarRests = newValue);
    }

    public bool SheetHideEmptyStaves
    {
        get => settings.Sheets.HideEmptyStaves;
        set => SetProperty(settings.Sheets.HideEmptyStaves, value, settings.Sheets, (sheets, newValue) => sheets.HideEmptyStaves = newValue);
    }

    public SheetGapLimit SheetCloseGaps
    {
        get => settings.Sheets.CloseGaps;
        set => SetProperty(settings.Sheets.CloseGaps, value, settings.Sheets, (sheets, newValue) => sheets.CloseGaps = newValue);
    }
}
