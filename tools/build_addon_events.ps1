# SPDX-License-Identifier: GPL-3.0-only
# Copyright (C) 2026 ziiipfile
#
# Round End Sound - builds the sound part of your CS2 Workshop addon:
#   1. writes soundevents\soundevents_addon.vsndevts with one sound event per audio file,
#   2. compiles the audio files and the events with Valve's resourcecompiler,
#   3. adds the songs to res_list.cfg for the plugin (lines that are already there are kept).
#
# Usage (PowerShell, CS2 Workshop Tools installed):
#   powershell -ExecutionPolicy Bypass -File build_addon_events.ps1 `
#       -Game "D:\SteamLibrary\steamapps\common\Counter-Strike Global Offensive" -Addon example_addon
#
# Files and event names:
#   content\csgo_addons\<Addon>\sounds\<MusicFolder>\1.mp3     -> event "sound1"   (goes to res_list.cfg)
#   content\csgo_addons\<Addon>\sounds\<MusicFolder>\intro.mp3 -> event "<MusicFolder>.intro" (res_list.cfg)
#   content\csgo_addons\<Addon>\sounds\<other>\name.wav        -> event "<other>.name" (for other plugins)
# File names: Latin letters, digits, "_" and "-" only, no spaces. Formats: .mp3 and .wav.
#
# Every event is 2D, "like a music player": no position in the world, no distance fade,
# no reverb or occlusion, UI mix group (the same keys Valve uses for CS2 interface sounds).
#
# The previous soundevents_addon.vsndevts is saved as soundevents_addon.vsndevts.bak_<date>.
param(
    [Parameter(Mandatory = $true)] [string]$Game,
    [Parameter(Mandatory = $true)] [string]$Addon,
    [string]$MusicFolder = 'music',
    [string]$ResList = (Join-Path (Get-Location) 'res_list.cfg'),
    [switch]$MusicOnly
)
$ErrorActionPreference = 'Stop'

$content = Join-Path $Game "content\csgo_addons\$Addon"
$sounds = Join-Path $content 'sounds'
$compiler = Join-Path $Game 'game\bin\win64\resourcecompiler.exe'
$eventsDir = Join-Path $content 'soundevents'
$events = Join-Path $eventsDir 'soundevents_addon.vsndevts'

if (-not (Test-Path $compiler)) { throw "resourcecompiler.exe not found: $compiler. Check -Game and install CS2 Workshop Tools." }
if (-not (Test-Path $sounds)) { throw "Folder not found: $sounds. Check -Addon (the addon name in content\csgo_addons)." }
New-Item -ItemType Directory -Force $eventsDir | Out-Null

$exts = '.mp3', '.wav'
$validName = '^[A-Za-z0-9_\-]+$'
$curve = "`t`t[`n`t`t`t[ 0.0, 1.0, 0.0, 0.0, 2.0, 3.0, ],`n`t`t`t[ 100000.0, 1.0, 0.0, 0.0, 2.0, 3.0, ],`n`t`t]"
$sb = New-Object Text.StringBuilder
[void]$sb.Append("<!-- kv3 encoding:text:version{e21c7f3c-8a33-41c5-9977-a76d3a32aa0d} format:generic:version{7412167c-06e9-4698-aff2-e63eb59037e7} -->`n{`n")
$names = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)

function Add-Event([string]$name, [string]$vsnd) {
    if (-not $names.Add($name)) { Write-Warning "event $name already exists, $vsnd skipped"; return $false }
    [void]$sb.Append("`t`"$name`" =`n`t{`n")
    [void]$sb.Append("`t`ttype = `"csgo_mega`"`n")
    [void]$sb.Append("`t`tvolume = 1.0`n")
    [void]$sb.Append("`t`tpitch = 1.0`n")
    [void]$sb.Append("`t`tmixgroup = `"UI`"`n")
    [void]$sb.Append("`t`tuse_world_position = false`n")
    [void]$sb.Append("`t`tuse_distance_volume_mapping_curve = true`n")
    [void]$sb.Append("`t`tdistance_volume_mapping_curve =`n$curve`n")
    [void]$sb.Append("`t`tuse_distance_unfiltered_stereo_mapping_curve = true`n")
    [void]$sb.Append("`t`tdistance_unfiltered_stereo_mapping_curve =`n$curve`n")
    [void]$sb.Append("`t`tdistance_effect_mix = 0.0`n")
    [void]$sb.Append("`t`tocclusion_frequency_scale = 0.0`n")
    [void]$sb.Append("`t`treverb_wet = 0.0`n")
    [void]$sb.Append("`t`treverb_source_wet = 0.0`n")
    [void]$sb.Append("`t`tducking_bypass = 1.0`n")
    [void]$sb.Append("`t`tvsnd_pause_with_game = false`n")
    [void]$sb.Append("`t`tvsnd_files_track_01 = `"$vsnd`"`n")
    [void]$sb.Append("`t}`n")
    return $true
}

function Get-AudioFiles([string]$dir) {
    Get-ChildItem $dir -File | Where-Object { $exts -contains $_.Extension.ToLower() } | Where-Object {
        if ($_.BaseName -match $validName) { $true }
        else { Write-Warning "skipped $($_.Name): rename it using only A-Z, 0-9, _ and - (no spaces)"; $false }
    }
}

# 1. Songs: sounds\<MusicFolder>. Numbered files first, in number order.
$musicDir = Join-Path $sounds $MusicFolder
$songs = @()
if (Test-Path $musicDir) {
    $files = Get-AudioFiles $musicDir | Sort-Object @{ Expression = { if ($_.BaseName -match '^\d+$') { [int]$_.BaseName } else { [int]::MaxValue } } }, Name
    foreach ($f in $files) {
        $name = if ($f.BaseName -match '^\d+$') { "sound" + [int]$f.BaseName } else { "$MusicFolder.$($f.BaseName)" }
        if (Add-Event $name "sounds/$MusicFolder/$($f.BaseName).vsnd") { $songs += $name }
    }
} else {
    Write-Warning "music folder not found: $musicDir (parameter -MusicFolder)"
}

# 2. Every other sounds\<folder>: events "<folder>.<file>" (not added to res_list.cfg).
$others = 0
if (-not $MusicOnly) {
    foreach ($d in Get-ChildItem $sounds -Directory | Where-Object { $_.Name -ne $MusicFolder } | Sort-Object Name) {
        if ($d.Name -notmatch $validName) { Write-Warning "skipped folder $($d.Name): rename it using only A-Z, 0-9, _ and - (no spaces)"; continue }
        foreach ($f in Get-AudioFiles $d.FullName | Sort-Object Name) {
            if (Add-Event "$($d.Name).$($f.BaseName)" "sounds/$($d.Name)/$($f.BaseName).vsnd") { $others++ }
        }
    }
}
[void]$sb.Append("}`n")

if (Test-Path $events) {
    $backup = "$events.bak_" + (Get-Date -Format 'yyyyMMdd_HHmmss')
    Copy-Item $events $backup
    Write-Host "backup: $backup"
}
[IO.File]::WriteAllText($events, $sb.ToString(), (New-Object Text.UTF8Encoding($false)))
Write-Host "events written: $events (songs: $($songs.Count), other sounds: $others)"

# 3. Compile audio, then the events (compiled files go to game\csgo_addons\<Addon>).
foreach ($ext in 'mp3', 'wav') {
    if (Get-ChildItem $sounds -Recurse -Filter "*.$ext" -File) {
        & $compiler -r -i (Join-Path $sounds "*.$ext") -nop4 | Select-String 'OK:|FAIL|ERROR' | ForEach-Object { Write-Host "$ext`: $_" }
    }
}
& $compiler -i $events -nop4 | Select-String 'OK:|FAIL|ERROR|rror' | ForEach-Object { Write-Host "events: $_" }

# 4. res_list.cfg: keep what is there (tags, comments, order), append new songs as BOTH.
$known = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
$lines = New-Object 'System.Collections.Generic.List[string]'
if (Test-Path $ResList) {
    foreach ($l in [IO.File]::ReadAllLines($ResList, [Text.Encoding]::UTF8)) {
        $lines.Add($l)
        $clean = ($l -replace '(//|#|;).*$', '').Trim()
        if ($clean.Length -gt 0) { [void]$known.Add((($clean -split '=')[0]).Trim().Trim('"')) }
    }
} else {
    $lines.Add('// Round End Sound - track list. Format: event_name = BOTH | T | CT | MAPEND | ALL')
}
while ($lines.Count -gt 0 -and $lines[$lines.Count - 1].Trim().Length -eq 0) { $lines.RemoveAt($lines.Count - 1) }
$added = 0
foreach ($s in $songs) { if ($known.Add($s)) { $lines.Add("$s = BOTH"); $added++ } }
[IO.File]::WriteAllText($ResList, ($lines -join "`n") + "`n", (New-Object Text.UTF8Encoding($false)))
Write-Host "res_list.cfg: $ResList (new tracks added: $added, songs in the addon: $($songs.Count))"
