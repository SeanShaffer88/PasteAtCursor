# Builds the release: one .zip and one .7z, each containing the self-contained PasteAtCursor.exe,
# plus a CrimsonInstall installer (installer/installer.toml) when a CrimsonInstall exe is available.
#
#   ./tools/package.ps1                  # version from Directory.Build.props
#   ./tools/package.ps1 -Version 1.2.0   # what the release workflow runs
#   ./tools/package.ps1 -CrimsonInstall C:\path\crimsoninstall.exe -RequireInstaller
#
# Output (dist/):
#   PasteAtCursor-<version>-win-x64.zip
#   PasteAtCursor-<version>-win-x64.7z
#   PasteAtCursor-v<version>-x64-Setup.exe   # installer (CrimsonInstall v0.10.0+)
#   SHA256SUMS.txt
#   release-notes.md                         # changelog section + SHA-256 checksums
#
# The CrimsonInstall exe is both the pack tool and the installer stub. Looked up in order:
# -CrimsonInstall, $env:CRIMSONINSTALL_EXE, then a sibling ..\CrimsonInstall checkout's build output.
param(
    [string]$Version,
    [string]$Runtime = 'win-x64',
    [switch]$SkipTests,
    [string]$CrimsonInstall,
    [switch]$RequireInstaller,
    # Skip stamping the installer's icon/version (for local CrimsonInstall builds made without windres).
    [switch]$NoStamp
)
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
$name = 'PasteAtCursor'
$proj = Join-Path $root "src\$name\$name.csproj"
$dist = Join-Path $root 'dist'
$stage = Join-Path $root 'artifacts\package'

if (-not $Version) {
    $Version = ([xml](Get-Content (Join-Path $root 'Directory.Build.props'))).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
}
if ($Version -notmatch '^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$') { throw "Version '$Version' isn't semantic (e.g. 1.2.3 or 1.2.3-beta.1)." }

$sevenZip = @(
    (Get-Command 7z -ErrorAction SilentlyContinue).Source,
    (Get-Command 7za -ErrorAction SilentlyContinue).Source,
    "$env:ProgramFiles\7-Zip\7z.exe"
) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
if (-not $sevenZip) { throw '7-Zip not found. Install it (winget install 7zip.7zip) or add 7z.exe to PATH.' }

if (-not $SkipTests) {
    dotnet test (Join-Path $root "$name.sln") -c Release -nologo
    if ($LASTEXITCODE) { throw 'Tests failed.' }
}

Remove-Item $stage, $dist -Recurse -Force -ErrorAction SilentlyContinue
dotnet publish $proj -c Release -r $Runtime --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none -p:Version=$Version -o $stage -nologo
if ($LASTEXITCODE) { throw 'Publish failed.' }

$exe = Join-Path $stage "$name.exe"
$published = @(Get-ChildItem $stage -File)
if ($published.Count -ne 1) { throw "Publish should produce only $name.exe, got: $($published.Name -join ', ')" }
$fileVersion = (Get-Item $exe).VersionInfo.ProductVersion
if (-not $fileVersion.StartsWith($Version)) { throw "Built exe reports version '$fileVersion', expected '$Version'." }

New-Item -ItemType Directory $dist | Out-Null
$base = "$name-$Version-$Runtime"
$zip = Join-Path $dist "$base.zip"
$7z = Join-Path $dist "$base.7z"

Compress-Archive -Path $exe -DestinationPath $zip -CompressionLevel Optimal
& $sevenZip a -t7z -mx=9 -bso0 -bsp0 $7z $exe
if ($LASTEXITCODE) { throw '7-Zip failed.' }

# Both archives must hold exactly PasteAtCursor.exe, byte-identical to what was built.
$expected = (Get-FileHash $exe -Algorithm SHA256).Hash
Add-Type -AssemblyName System.IO.Compression.FileSystem
$entries = [IO.Compression.ZipFile]::OpenRead($zip)
try {
    if ($entries.Entries.Count -ne 1 -or $entries.Entries[0].FullName -ne "$name.exe") { throw 'Zip contents are wrong.' }
} finally { $entries.Dispose() }
$check = Join-Path $stage 'verify-zip'
Expand-Archive $zip -DestinationPath $check
if ((Get-FileHash (Join-Path $check "$name.exe") -Algorithm SHA256).Hash -ne $expected) { throw 'Zip round-trip mismatch.' }
$listing = & $sevenZip l -slt $7z | Select-String '^Path = ' | Select-Object -Skip 1
if (@($listing).Count -ne 1 -or $listing[0].Line -ne "Path = $name.exe") { throw '7z contents are wrong.' }
$check = Join-Path $stage 'verify-7z'
& $sevenZip e -bso0 -bsp0 "-o$check" $7z | Out-Null
if ((Get-FileHash (Join-Path $check "$name.exe") -Algorithm SHA256).Hash -ne $expected) { throw '7z round-trip mismatch.' }

# Installer: pack PasteAtCursor.exe with CrimsonInstall, then verify the result.
# crimsoninstall.exe is a GUI-subsystem exe, so PowerShell's & neither waits for it reliably nor sets
# $LASTEXITCODE; run it through Process instead.
function Invoke-Tool([string]$Exe, [string[]]$ArgList) {
    $psi = [Diagnostics.ProcessStartInfo]::new($Exe)
    foreach ($a in $ArgList) { $psi.ArgumentList.Add($a) }
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $p = [Diagnostics.Process]::Start($psi)
    $out = $p.StandardOutput.ReadToEndAsync()
    $err = $p.StandardError.ReadToEnd()
    $p.WaitForExit()
    [pscustomobject]@{ Code = $p.ExitCode; Out = $out.Result; Err = $err.Trim() }
}
$ci = @(
    $CrimsonInstall,
    $env:CRIMSONINSTALL_EXE,
    (Join-Path $root '..\CrimsonInstall\target\x86_64-pc-windows-gnu\release\crimsoninstall.exe'),
    (Join-Path $root '..\CrimsonInstall\target\release\crimsoninstall.exe')
) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
$setup = $null
if (-not $ci) {
    if ($RequireInstaller) { throw 'CrimsonInstall not found: pass -CrimsonInstall or set CRIMSONINSTALL_EXE.' }
    Write-Warning 'CrimsonInstall not found; skipping the installer.'
} else {
    $ci = (Resolve-Path $ci).Path
    $r = Invoke-Tool $ci @('inspect', $ci, '--json')
    if ($r.Code -or ($r.Out | ConvertFrom-Json).bundle) { throw "$ci can't be used as a stub: $($r.Err)$($r.Out)" }
    $payload = Join-Path $stage 'payload'
    New-Item -ItemType Directory $payload | Out-Null
    Copy-Item $exe $payload
    $setup = Join-Path $dist "$name-v$Version-x64-Setup.exe"
    $packArgs = @('pack', '--manifest', (Join-Path $root 'installer\installer.toml'), '--payload', $payload,
        '--stub', $ci, '--out', $setup, '--version', $Version, '--json')
    if ($NoStamp) { $packArgs += '--no-stamp' }
    $r = Invoke-Tool $ci $packArgs
    if ($r.Code) { throw "CrimsonInstall pack failed ($($r.Code)): $($r.Err)" }
    $r = Invoke-Tool $ci @('inspect', $setup, '--json')
    if ($r.Code) { throw "CrimsonInstall inspect failed: $($r.Err)" }
    $info = $r.Out | ConvertFrom-Json
    $files = @($info.payload)
    if (-not $info.bundle -or -not $info.crc_ok) { throw 'Installer bundle is missing or corrupt.' }
    if ($info.program_name -ne $name -or $info.version -ne $Version -or $info.exe_name -ne "$name.exe") {
        throw "Installer config is wrong: $($r.Out)"
    }
    if ($files.Count -ne 1 -or $files[0].path -ne "$name.exe" -or $files[0].size -ne (Get-Item $exe).Length) {
        throw "Installer payload is wrong: $($files | ConvertTo-Json -Compress)"
    }
    $check = Join-Path $stage 'verify-setup'
    $r = Invoke-Tool $ci @('extract', $setup, '--to', $check, '--json')
    if ($r.Code -or (Get-FileHash (Join-Path $check "$name.exe") -Algorithm SHA256).Hash -ne $expected) {
        throw 'Installer payload round-trip mismatch.'
    }
}

# Checksums, and release notes: this version's CHANGELOG section plus checksums.
$sums = foreach ($f in @($setup, $zip, $7z) | Where-Object { $_ }) { '{0}  {1}' -f (Get-FileHash $f -Algorithm SHA256).Hash.ToLowerInvariant(), (Split-Path $f -Leaf) }
$sums += '{0}  {1}.exe (inside both archives and the installer)' -f $expected.ToLowerInvariant(), $name
$sums | Set-Content (Join-Path $dist 'SHA256SUMS.txt') -Encoding utf8NoBOM

$changelog = Get-Content (Join-Path $root 'CHANGELOG.md') -Raw
$section = [regex]::Match($changelog, "(?ms)^## \[$([regex]::Escape($Version))\][^\n]*\n(.*?)(?=^## \[|\z)").Groups[1].Value.Trim()
if (-not $section) { Write-Warning "CHANGELOG.md has no section for $Version."; $section = '_No changelog entry._' }
@"
$section

### Download

**Installer** (``$name-v$Version-x64-Setup.exe``): installs for your account (no admin needed), adds a Start menu
shortcut, can start PasteAtCursor at sign-in and add it to Explorer's Send To menu. The uninstaller offers to delete
your settings.

**Portable**: both archives contain the same single file, ``$name.exe``: self-contained, nothing to install,
Windows 10/11 x64. Put a file named ``$name.portable`` next to it to keep settings beside the exe.

Windows SmartScreen may warn about the unsigned download: **More info > Run anyway**.

### SHA-256

``````
$($sums -join "`n")
``````
"@ | Set-Content (Join-Path $dist 'release-notes.md') -Encoding utf8

Get-ChildItem $dist | ForEach-Object { '{0,-40} {1,8:N1} MB' -f $_.Name, ($_.Length / 1MB) }
