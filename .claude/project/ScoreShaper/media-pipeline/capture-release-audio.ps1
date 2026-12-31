#Requires -Version 7
# The four Audio guide pictures of a release (guide-<version>-audio.png, -audio-result.png, -audio-check.png and, in the same run,
# the Editor guide picture is made by capture-editor.ps1): the Audio area with a sound file chosen, the result page and the
# Editor with the check bar. Works on a COPY of the released app folder with the Audio Add-on unzipped beside it (the release
# folder stays as it was built). The sound is a generated test case (tests/audio-set/render-test-set.mjs makes it into
# %TEMP%\claude\ss-audio-set\<case>\mix.wav). Run through run-on-desktop.ps1:
#   pwsh -NoProfile -File run-on-desktop.ps1 -Script capture-release-audio.ps1 "-ScriptArguments:-ExePath '<exe>' -AddonZip '<zip>'"
# Frames (1366x768): <media>/frames/audio/audio.png, audio-result.png, audio-check.png.
[CmdletBinding()]
param(
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    [string]$Pipeline = $PSScriptRoot,
    [Parameter(Mandatory)][string]$ExePath,
    [Parameter(Mandatory)][string]$AddonZip,
    [string]$SoundFile = (Join-Path $env:TEMP 'claude/ss-audio-set/mono-clean/mix.wav')
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
. (Join-Path $Pipeline 'session.ps1')
. (Join-Path $Pipeline 'capture-lib.ps1')
. (Join-Path $Pipeline 'editor-lib.ps1')

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class DialogControl
{
    delegate bool EnumProc(IntPtr window, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumProc callback, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr window, StringBuilder name, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr window, StringBuilder text, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, string text);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    /// <summary>The first child window (any depth) of a class whose text, without the access-key mark, equals the given text ('' = any).</summary>
    public static IntPtr FindChild(IntPtr parent, string className, string text)
    {
        IntPtr found = IntPtr.Zero;
        EnumChildWindows(parent, (window, data) => {
            var name = new StringBuilder(256); GetClassName(window, name, name.Capacity);
            var title = new StringBuilder(256); GetWindowText(window, title, title.Capacity);
            if (found == IntPtr.Zero && name.ToString() == className && (text == "" || title.ToString().Replace("&", "") == text)) found = window;
            return true;
        }, IntPtr.Zero);
        return found;
    }
    public static void SetText(IntPtr window, string text) { SendMessage(window, 0x000C, IntPtr.Zero, text); }
    public static void Click(IntPtr button) { PostMessage(button, 0x00F5, IntPtr.Zero, IntPtr.Zero); }
}
'@

function Find-Button {
    # A button by name (a stage title of the list can carry the same name).
    param([string]$Name)
    $both = New-Object System.Windows.Automation.AndCondition (
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, $Name)),
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)))
    $button = $script:MainWindow.FindFirst($script:Scope::Descendants, $both)
    if (-not $button) { throw "Button not found: $Name" }
    return $button
}

$frames = Join-Path $Media 'frames/audio'
Remove-Item -LiteralPath $frames -Recurse -Force -ErrorAction Ignore
$appCopy = Join-Path $Media 'app-audio'
Remove-Item -LiteralPath $appCopy -Recurse -Force -ErrorAction Ignore
New-Item -ItemType Directory -Force -Path $appCopy | Out-Null
Copy-Item -LiteralPath $ExePath -Destination $appCopy
$addonUnzipped = Join-Path $Media 'addon-unzipped'
Remove-Item -LiteralPath $addonUnzipped -Recurse -Force -ErrorAction Ignore
Expand-Archive -LiteralPath $AddonZip -DestinationPath $addonUnzipped
Copy-Item -LiteralPath (Join-Path $addonUnzipped 'Audio Add-on') -Destination $appCopy -Recurse
$exeCopy = Join-Path $appCopy (Split-Path $ExePath -Leaf)

# A songs folder of its own: the song of the run lands in its "From audio" folder, never among the demo songs.
$root = Join-Path $Media 'audio-songs'
Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction Ignore
New-Item -ItemType Directory -Force -Path (Join-Path $root 'Guitar Tabs') | Out-Null
$template = Join-Path $Media 'settings-template.json'

Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $exeCopy -SongsRoot $root -Width 1366 -Height 768 -SettingsTemplate $template -Scene {
    $radio = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::RadioButton)
    $rail = @($script:MainWindow.FindAll($script:Scope::Descendants, $radio) | Where-Object { $_.Current.Name -eq 'Audio' })[0]
    Select-Element -Element $rail
    Start-Sleep -Milliseconds 1500
    foreach ($tip in 'Got it') { try { Invoke-Element -Element (Find-Element -Name $tip -TimeoutSeconds 3) } catch { Write-Output 'no tip' } }

    # The Windows file dialog is modal; UI Automation answers from its own thread, so the Invoke returns and the dialog is filled from here.
    $choose = Find-Element -Name 'Choose a sound file'
    $choose.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    $dialog = $null
    $deadline = (Get-Date).AddSeconds(20)
    while (-not $dialog -and (Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 400
        # A modal dialog is a child window of the app's window in the UI Automation tree.
        $dialog = $script:MainWindow.FindAll($script:Scope::Children, [System.Windows.Automation.Condition]::TrueCondition) |
            Where-Object { $_.Current.Name -eq 'Choose a sound file' } | Select-Object -First 1
    }
    if (-not $dialog) {
        Save-Frame -Name 'audio-failed' | Out-Null
        $seen = $script:MainWindow.FindAll($script:Scope::Children, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { "'$($_.Current.Name)' $($_.Current.ClassName) pid $($_.Current.ProcessId)" }
        throw "The file dialog did not open (windows of the app: $($seen -join '; '))."
    }
    # The common file dialog shows UI Automation only panes, so its two controls are reached by window messages sent to
    # the dialog's own child windows (text into the File name box, a posted click on Open); no keys or mouse.
    $dialogHandle = [IntPtr]$dialog.Current.NativeWindowHandle
    $fileNameBox = [DialogControl]::FindChild($dialogHandle, 'Edit', '')
    $openButton = [DialogControl]::FindChild($dialogHandle, 'Button', 'Open')
    if ($fileNameBox -eq [IntPtr]::Zero -or $openButton -eq [IntPtr]::Zero) { throw 'The file dialog has no File name box or Open button window.' }
    [DialogControl]::SetText($fileNameBox, $SoundFile)
    [DialogControl]::Click($openButton)
    Start-Sleep -Milliseconds 2500
    Save-Frame -Name 'audio' -SettleMilliseconds 800 | Out-Null

    Invoke-Element -Element (Find-Button -Name 'Find the notes')
    # The finished page names the sound file ("mix is ready to check").
    Find-Element -Name 'mix is ready to check' -TimeoutSeconds 240 | Out-Null
    Save-Frame -Name 'audio-result' -SettleMilliseconds 1500 | Out-Null

    Invoke-Element -Element (Find-Button -Name 'Check the notes')
    Start-Sleep -Milliseconds 4000
    Find-Element -Name 'Next unsure note' -TimeoutSeconds 20 | Out-Null
    # The Details panel is hidden: at 1366 pixels it would cut the check bar (Previous unsure note, Next unsure note, Accept all unsure notes).
    Switch-ElementToggle -Element (Find-Element -Name 'Side panel') -On $false
    Start-Sleep -Milliseconds 1200
    Save-Frame -Name 'audio-check' -SettleMilliseconds 1500 | Out-Null
}
