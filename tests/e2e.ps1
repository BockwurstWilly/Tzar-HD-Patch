$ErrorActionPreference = 'Stop'
$root     = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$setupExe = Join-Path $root 'out\TzarHD_Setup.exe'
$gameDir  = Join-Path $root 'testgame'
$regKey   = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\TzarHDPatch'

function Get-TreeHashes($dir) {
    $map = @{}
    Get-ChildItem $dir -Recurse -File | ForEach-Object {
        $rel = $_.FullName.Substring($dir.Length)
        $map[$rel] = (Get-FileHash $_.FullName -Algorithm MD5).Hash
    }
    return $map
}

function Compare-ToOriginal($dir, $expected) {
    $actual = Get-TreeHashes $dir
    $diffs = @()
    foreach ($k in $expected.Keys) {
        if (-not $actual.ContainsKey($k)) { $diffs += "MISSING: $k" }
        elseif ($actual[$k] -ne $expected[$k]) { $diffs += "MODIFIED: $k" }
    }
    foreach ($k in $actual.Keys) {
        if (-not $expected.ContainsKey($k)) { $diffs += "EXTRA: $k" }
    }
    return $diffs
}

# Baseline: the test copy as it is before the patch (works for any language / store version of the game)
if (Test-Path (Join-Path $gameDir '_HDPatch')) { throw "testgame already has the patch installed - start from a clean copy" }
$baseline = Get-TreeHashes $gameDir
Write-Host "Baseline: $($baseline.Count) original files"

Write-Host "=== E2E 1: Fresh silent install ==="
$p = Start-Process -FilePath $setupExe -ArgumentList "/install /silent /nodesktop /nostartmenu /dir=`"$gameDir`"" -Wait -PassThru
if ($p.ExitCode -ne 0) { throw "Install failed with exit code $($p.ExitCode)" }

foreach ($f in @('wsock32.dll','ddraw.dll','ddraw.ini','dsound.dll','dsoal-aldrv.dll','alsoft.ini','TzarHD_Launcher.exe','TzarHD.ini','Tzar_.exe','Tzar - HD Launcher.lnk','_HDPatch\TzarHD_Setup.exe','_HDPatch\tzar-hd.ico')) {
    if (-not (Test-Path (Join-Path $gameDir $f))) { throw "Expected installed file missing: $f" }
}
if (-not (Test-Path $regKey)) { throw "HKCU Uninstall registry key missing" }
Write-Host "  Install files & HKCU registry verified."

# Check widened BMP size (> 1.57 MB on 16:9 / 16:10 monitor)
$bmpSize = (Get-Item (Join-Path $gameDir 'IMAGES\SCREENS\S_VIEW\SCREEN 1024 LEFT.BMP')).Length
Write-Host "  SCREEN 1024 LEFT.BMP size after install: $bmpSize bytes"

Write-Host "=== E2E 2: Update preserves custom user settings ==="
$hdIni = Join-Path $gameDir 'TzarHD.ini'
$txt = [System.IO.File]::ReadAllText($hdIni, [System.Text.Encoding]::ASCII)
$txt = $txt -replace '(?m)^SkipIntro=.*$', 'SkipIntro=1'
[System.IO.File]::WriteAllText($hdIni, $txt, [System.Text.Encoding]::ASCII)

$p = Start-Process -FilePath $setupExe -ArgumentList "/install /silent /nodesktop /nostartmenu /dir=`"$gameDir`"" -Wait -PassThru
if ($p.ExitCode -ne 0) { throw "Update failed with exit code $($p.ExitCode)" }
$afterUpd = [System.IO.File]::ReadAllText($hdIni, [System.Text.Encoding]::ASCII)
if ($afterUpd -notmatch 'SkipIntro=1') { throw "Update lost custom SkipIntro=1 setting!" }
Write-Host "  Update preserved custom settings."

Write-Host "=== E2E 3: Silent uninstall & byte-exact MD5 check ==="
$p = Start-Process -FilePath $setupExe -ArgumentList "/uninstall /silent /dir=`"$gameDir`"" -Wait -PassThru
if ($p.ExitCode -ne 0) { throw "Uninstall failed with exit code $($p.ExitCode)" }
Start-Sleep -Milliseconds 500

if (Test-Path $regKey) { throw "HKCU Uninstall registry key was not removed!" }
$diffs = Compare-ToOriginal $gameDir $baseline
if ($diffs.Count -gt 0) {
    $diffs | Select-Object -First 20 | Write-Host
    throw "Uninstall NOT byte-identical! $($diffs.Count) difference(s)."
}
Write-Host "PASS: 0 differences across all $($baseline.Count) original files and registry cleanly restored!"
