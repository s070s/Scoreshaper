#Requires -Version 7
# Prepares and undoes a capture session: backs up the owner's ScoreShaper settings folder, maps the demo songs to
# drive T: (so the window shows T:\Guitar Tabs), writes the settings the scenes start from, and restores everything
# byte for byte afterwards (the recovery copies the run made in the app's Backups folder are removed too). Dot-source this file.
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'

$script:AppDataFolder = Join-Path ([Environment]::GetFolderPath('ApplicationData')) 'ScoreShaper'
# The app's recovery copies. Like the settings folder, it is under the Claude desktop app's private copy when run from there (owner's real files untouched).
$script:BackupsFolder = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'ScoreShaper/Backups'
$script:DemoDrive = 'T:'
# The released build of the version being shown (never rebuilt: its published checksum must stay valid).
$script:ReleaseVersion = '2.10.0'
$script:DefaultExePath = Join-Path $PSScriptRoot "../../../Dev/ScoreShaper/ScoreShaper/release/out/ScoreShaper-$script:ReleaseVersion-win-x64/ScoreShaper-$script:ReleaseVersion/ScoreShaper.exe"

function Get-FolderHash {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Folder)
    if (-not (Test-Path -LiteralPath $Folder)) { return @() }
    Get-ChildItem -LiteralPath $Folder -Recurse -File -Force |
        ForEach-Object { '{0} {1}' -f $_.FullName.Substring($Folder.Length), (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash } |
        Sort-Object
}

function Backup-AppSetting {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$BackupFolder)
    if (Test-Path -LiteralPath $BackupFolder) { throw "A settings backup already exists at $BackupFolder; restore it first." }
    New-Item -ItemType Directory -Force -Path $BackupFolder | Out-Null
    if (Test-Path -LiteralPath $script:AppDataFolder) {
        Copy-Item -LiteralPath $script:AppDataFolder -Destination (Join-Path $BackupFolder 'ScoreShaper') -Recurse -Force
    }
    # -Value, not the pipeline: an empty list must still write an (empty) hashes file.
    Set-Content -LiteralPath (Join-Path $BackupFolder 'hashes.txt') -Value @(Get-FolderHash $script:AppDataFolder) -Encoding utf8NoBOM
}

function Restore-AppSetting {
    # Puts the settings folder back exactly as it was and proves it with the hashes taken before.
    [CmdletBinding(SupportsShouldProcess)]
    param([Parameter(Mandatory)][string]$BackupFolder)
    $saved = Join-Path $BackupFolder 'ScoreShaper'
    $before = @(Get-Content -LiteralPath (Join-Path $BackupFolder 'hashes.txt'))
    if ($PSCmdlet.ShouldProcess($script:AppDataFolder, 'restore')) {
        if (Test-Path -LiteralPath $script:AppDataFolder) { Remove-Item -LiteralPath $script:AppDataFolder -Recurse -Force }
        # Run from the Claude desktop app, %APPDATA% is a private copy over the real folder: deleting the copy shows the
        # real folder again, untouched. That is the backup already when its hashes match; anything else is a real write.
        $cameBack = Test-Path -LiteralPath $script:AppDataFolder
        if ($cameBack -and ((@(Get-FolderHash $script:AppDataFolder) -join "`n") -ne ($before -join "`n"))) {
            throw "Something wrote $script:AppDataFolder again during the restore; the backup is kept at $BackupFolder."
        }
        # A folder that is back already would make Copy-Item nest the backup inside it.
        if (-not $cameBack -and (Test-Path -LiteralPath $saved)) { Copy-Item -LiteralPath $saved -Destination $script:AppDataFolder -Recurse -Force }
    }
    # Joined text, not Compare-Object: with no settings folder at backup time both lists are empty.
    $after = @(Get-FolderHash $script:AppDataFolder)
    if (($before -join "`n") -ne ($after -join "`n")) { throw 'The restored ScoreShaper settings differ from the backup.' }
    Remove-Item -LiteralPath $BackupFolder -Recurse -Force
    Write-Output 'settings restored, hashes match'
}

function Get-BackupFileState {
    # The app's crash-recovery copies (%LOCALAPPDATA%\ScoreShaper\Backups) as "name|last write ticks"; an empty list when the folder is not there.
    # The time is part of the entry because the app writes a song's copy under the same name every time, so a copy this run rewrote has its old name.
    [CmdletBinding()]
    param()
    if (-not (Test-Path -LiteralPath $script:BackupsFolder)) { return @() }
    @(Get-ChildItem -LiteralPath $script:BackupsFolder -File -Force | ForEach-Object { '{0}|{1}' -f $_.Name, $_.LastWriteTimeUtc.Ticks })
}

function Remove-NewBackup {
    # Removes only the recovery copies this run made or rewrote: those not in $Before (the list taken at the start of the run). A copy of a stopped
    # app must not block the next run, and a copy that was already there and is untouched is not this run's to delete.
    [CmdletBinding(SupportsShouldProcess)]
    param([string[]]$Before = @())
    foreach ($state in Get-BackupFileState) {
        if ($Before -contains $state) { continue }
        $path = Join-Path $script:BackupsFolder ($state -split '\|')[0]
        if ($PSCmdlet.ShouldProcess($path, 'remove the recovery copy this run made')) { Remove-Item -LiteralPath $path -Force }
    }
}

function Mount-DemoDrive {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$SongsRoot)
    if (Test-Path -LiteralPath "$script:DemoDrive\") { throw "Drive $script:DemoDrive is already in use." }
    & subst.exe $script:DemoDrive $SongsRoot
    if ($LASTEXITCODE -ne 0) { throw "subst failed with exit code $LASTEXITCODE" }
}

function Dismount-DemoDrive {
    [CmdletBinding()]
    param()
    & subst.exe $script:DemoDrive /d
    if (Test-Path -LiteralPath "$script:DemoDrive\") { throw "Drive $script:DemoDrive is still mapped." }
}

function Invoke-CaptureSession {
    # Backs up the owner's settings, maps T:, starts the app with the demo folders, runs the scene, and always undoes
    # all of it (app closed, T: removed, settings restored byte for byte; the demo output folders are emptied unless
    # -SongsRoot is given).
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Media,
        [Parameter(Mandatory)][string]$FrameFolder,
        [Parameter(Mandatory)][scriptblock]$Scene,
        [string]$InputFolder = 'T:\Guitar Tabs',
        [string]$OutputFolder = 'T:\Practice Parts',
        [string]$ExePath = $script:DefaultExePath,
        # The folder shown as T:\ instead of the demo songs (the owner's real folders, or a temp copy of one song);
        # its output folder is then kept, never emptied.
        [string]$SongsRoot,
        [int]$StartTimeoutSeconds = 60,
        [int]$Width = 1936,
        [int]$Height = 1168,
        # The settings every scene starts from (default: <media>/settings-template.json).
        [string]$SettingsTemplate
    )
    if (-not $SettingsTemplate) { $SettingsTemplate = Join-Path $Media 'settings-template.json' }
    # SCORESHAPER_SONGS_ROOT (set by the person running a store-picture job) names a folder of real songs shown as T:\ in place of the demo songs; its output is kept.
    if (-not $SongsRoot -and $env:SCORESHAPER_SONGS_ROOT) { $SongsRoot = $env:SCORESHAPER_SONGS_ROOT }
    $backup = Join-Path $Media 'settings-backup'
    if (-not $SongsRoot) {
        $SongsRoot = Join-Path $Media 'songs'
        Clear-DemoOutput -Media $Media
    }
    Backup-AppSetting -BackupFolder $backup
    $backupsBefore = @(Get-BackupFileState)
    try {
        Mount-DemoDrive -SongsRoot $SongsRoot
        try {
            Write-AppSetting -TemplatePath $SettingsTemplate -InputFolder $InputFolder -OutputFolder $OutputFolder
            # Opening inside the try: an app that starts but never shows its main window is still closed.
            try {
                Open-CaptureApp -ExePath $ExePath -FrameFolder $FrameFolder -Width $Width -Height $Height -StartTimeoutSeconds $StartTimeoutSeconds
                & $Scene
            } finally { Close-CaptureApp }
        } finally {
            Dismount-DemoDrive
        }
    } finally {
        # The app is closed by now, so no copy is still being written; the settings are restored even when this fails.
        try { Remove-NewBackup -Before $backupsBefore } finally { Restore-AppSetting -BackupFolder $backup }
    }
}

function Clear-DemoOutput {
    # Every folder under the demo songs root except the song folders themselves is run output.
    [CmdletBinding(SupportsShouldProcess)]
    param([Parameter(Mandatory)][string]$Media)
    $keep = @('Guitar Tabs', 'MIDI Songs')
    foreach ($folder in Get-ChildItem -LiteralPath (Join-Path $Media 'songs') -Directory) {
        if ($keep -contains $folder.Name) { continue }
        if ($PSCmdlet.ShouldProcess($folder.FullName, 'remove run output')) { Remove-Item -LiteralPath $folder.FullName -Recurse -Force }
    }
}

function Write-AppSetting {
    # The scenes start from the app's own defaults with the demo folders, the window placed on the left screen
    # (it is moved off every screen right after it opens) and any extra values the scene needs.
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$TemplatePath,
        [string]$InputFolder = 'T:\Guitar Tabs',
        [string]$OutputFolder = 'T:\Practice Parts',
        [hashtable]$Changes = @{}
    )
    $settings = Get-Content -LiteralPath $TemplatePath -Raw | ConvertFrom-Json -AsHashtable
    $settings.Input.InputFolder = $InputFolder
    $settings.Output.OutputFolder = $OutputFolder
    foreach ($path in $Changes.Keys) {
        $group, $key = $path -split '\.', 2
        $settings[$group][$key] = $Changes[$path]
    }
    New-Item -ItemType Directory -Force -Path $script:AppDataFolder | Out-Null
    $settings | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $script:AppDataFolder 'settings.json') -Encoding utf8NoBOM
    $place = @{ Left = -1900; Top = 20; Width = 1880; Height = 1000; IsMaximised = $false; Version = 2 }
    $place | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $script:AppDataFolder 'window.json') -Encoding utf8NoBOM
}
