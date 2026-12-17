# -PrebuiltProxy <path>: use an already built wsock32.dll (e.g. from the previous release) on a PC without
#                   VS 2022 Build Tools; only when src\proxy is unchanged since that build.
param([string]$PrebuiltProxy)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$out  = Join-Path $root 'out'
$rel  = Join-Path $out 'release'
$ver  = '1.1.0'

New-Item -ItemType Directory -Force -Path $out, $rel | Out-Null

# 1. Verify third-party cnc-ddraw SHA-256
$ddZip = Join-Path $root 'payload\cnc-ddraw\cnc-ddraw.zip'
$expectedSha = '0B13AB89A64C9918189B1DADD449EF6ED3CB3B7B19CABD96D8ADBD95505BB908'
$actualSha = (Get-FileHash $ddZip -Algorithm SHA256).Hash
if ($actualSha -ne $expectedSha) {
    throw "cnc-ddraw.zip SHA-256 mismatch! Expected $expectedSha, got $actualSha"
}
Write-Host "[1/5] Third-party SHA-256 verified."

# 2. Build 32-bit zero-CRT wsock32.dll proxy
$proxyDll = Join-Path $out 'wsock32.dll'
if ($PrebuiltProxy) {
    Copy-Item $PrebuiltProxy $proxyDll -Force
    Write-Host "[2/5] Using prebuilt wsock32.dll ($((Get-Item $proxyDll).Length) bytes, SHA256 $((Get-FileHash $proxyDll -Algorithm SHA256).Hash))."
} else {
    $vcvars = 'C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\VC\Auxiliary\Build\vcvars32.bat'
    if (-not (Test-Path $vcvars)) { throw "VS 2022 BuildTools vcvars32.bat not found (or pass -PrebuiltProxy <prebuilt wsock32.dll>)." }
    $proxySrc = Join-Path $root 'src\proxy\wsock32.c'
    $proxyObj = Join-Path $out 'wsock32.obj'
    cmd /c "call `"$vcvars`" >nul && cl /nologo /O2 /GS- /W4 /WX /LD `"$proxySrc`" /Fe:`"$proxyDll`" /Fo:`"$proxyObj`" /link /NODEFAULTLIB /ENTRY:DllMain kernel32.lib /OPT:REF /OPT:ICF"
    if ($LASTEXITCODE -ne 0) { throw "Failed to compile wsock32.dll" }
    Write-Host "[2/5] Built wsock32.dll ($((Get-Item $proxyDll).Length) bytes)."
}

# 3. Build TzarHD_Launcher.exe (blade UI shared with the setup in src\ui; fallback icon drawn by tools\IconTool.cs)
$csc = 'C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe'
$ui = @('src\common\Text.cs', 'src\common\Files.cs', 'src\common\Theme.cs',
        'src\ui\BladeUi.cs', 'src\ui\GlyphIcon.cs', 'src\ui\MenuSounds.cs', 'src\ui\Pad.cs', 'src\ui\CrownArt.cs', 'src\common\IconArt.cs') |
      ForEach-Object { Join-Path $root $_ }
$iconTool = Join-Path $out 'IconTool.exe'
$appIco = Join-Path $out 'tzar-hd.ico'
& $csc /nologo /target:exe /optimize+ /codepage:65001 /warnaserror+ /out:"$iconTool" /r:System.Drawing.dll `
    (Join-Path $root 'src\common\IconArt.cs') (Join-Path $root 'tools\IconTool.cs')
if ($LASTEXITCODE -ne 0) { throw "Failed to compile IconTool.exe" }
& $iconTool fallback $appIco
if ($LASTEXITCODE -ne 0) { throw "IconTool failed" }

$launcherExe = Join-Path $out 'TzarHD_Launcher.exe'
& $csc /nologo /target:winexe /optimize+ /codepage:65001 /warnaserror+ `
    /out:"$launcherExe" /win32icon:"$appIco" `
    /resource:"$(Join-Path $root 'src\launcher\res\labs.png'),labs.png" /resource:"$appIco,tzar-hd.ico" `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll `
    $ui `
    (Join-Path $root 'src\launcher\Updater.cs') `
    (Join-Path $root 'src\launcher\LauncherForm.cs') `
    (Join-Path $root 'src\launcher\LauncherProgram.cs')
if ($LASTEXITCODE -ne 0) { throw "Failed to compile TzarHD_Launcher.exe" }
Write-Host "[3/5] Built TzarHD_Launcher.exe ($((Get-Item $launcherExe).Length) bytes)."

# 4. Pack payload.zip
$stage = Join-Path $out 'payload_stage'
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force -Path $stage, (Join-Path $stage 'doc\licenses') | Out-Null

Copy-Item $proxyDll (Join-Path $stage 'wsock32.dll')
Copy-Item $launcherExe (Join-Path $stage 'TzarHD_Launcher.exe')
Copy-Item (Join-Path $root 'payload\cnc-ddraw\extracted\ddraw.dll') (Join-Path $stage 'ddraw.dll')
Copy-Item (Join-Path $root 'payload\cnc-ddraw\extracted\Shaders') (Join-Path $stage 'Shaders') -Recurse
Copy-Item (Join-Path $root 'payload\dsoal\dsound.dll') (Join-Path $stage 'dsound.dll')
Copy-Item (Join-Path $root 'payload\dsoal\dsoal-aldrv.dll') (Join-Path $stage 'dsoal-aldrv.dll')
Copy-Item (Join-Path $root 'payload\alsoft.ini') (Join-Path $stage 'alsoft.ini')
Copy-Item (Join-Path $root 'THIRD-PARTY.txt') (Join-Path $stage 'doc\THIRD-PARTY.txt')
Copy-Item (Join-Path $root 'payload\licenses\*') (Join-Path $stage 'doc\licenses\')

$payloadZip = Join-Path $out 'payload.zip'
if (Test-Path $payloadZip) { Remove-Item $payloadZip -Force }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($stage, $payloadZip, [System.IO.Compression.CompressionLevel]::Optimal, $false)
Write-Host "[4/5] Packed payload.zip ($((Get-Item $payloadZip).Length) bytes)."

# 5. Build single-file TzarHD_Setup.exe with embedded payload.zip
$setupExe = Join-Path $out 'TzarHD_Setup.exe'
& $csc /nologo /target:winexe /optimize+ /codepage:65001 /warnaserror+ `
    /out:"$setupExe" /win32icon:"$appIco" `
    /resource:"$payloadZip,payload.zip" /resource:"$appIco,tzar-hd.ico" `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.IO.Compression.dll `
    $ui `
    (Join-Path $root 'src\setup\Installer.cs') `
    (Join-Path $root 'src\setup\SetupForm.cs') `
    (Join-Path $root 'src\setup\SetupProgram.cs')
if ($LASTEXITCODE -ne 0) { throw "Failed to compile TzarHD_Setup.exe" }

$setupSha = (Get-FileHash $setupExe -Algorithm SHA256).Hash
Set-Content -Path (Join-Path $rel 'TzarHD_Setup.exe.sha256') -Value "$setupSha  TzarHD_Setup.exe" -Encoding ASCII

# Package release ZIP
$relStage = Join-Path $out 'release_stage'
if (Test-Path $relStage) { Remove-Item $relStage -Recurse -Force }
New-Item -ItemType Directory -Force -Path $relStage, (Join-Path $relStage 'Lizenzen - Licenses') | Out-Null
Copy-Item $setupExe (Join-Path $relStage 'TzarHD_Setup.exe')
Copy-Item (Join-Path $root 'Liesmich - Readme.txt') (Join-Path $relStage 'Liesmich - Readme.txt')
Copy-Item (Join-Path $root 'LICENSE') (Join-Path $relStage 'LICENSE.txt')
Copy-Item (Join-Path $root 'THIRD-PARTY.txt') (Join-Path $relStage 'THIRD-PARTY.txt')
Copy-Item (Join-Path $root 'payload\licenses\*') (Join-Path $relStage 'Lizenzen - Licenses\')
$relZip = Join-Path $rel "TzarHD_Patch_$ver.zip"
if (Test-Path $relZip) { Remove-Item $relZip -Force }
[System.IO.Compression.ZipFile]::CreateFromDirectory($relStage, $relZip, [System.IO.Compression.CompressionLevel]::Optimal, $false)

Write-Host "[5/5] Built TzarHD_Setup.exe ($((Get-Item $setupExe).Length) bytes, SHA256 $setupSha)"
Write-Host "Release ZIP: $relZip"
