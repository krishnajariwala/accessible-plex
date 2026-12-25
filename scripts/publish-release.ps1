param(
    [Parameter(Mandatory = $true)]
    [string]$Version,
    [string]$Notes = "Bug fixes and improvements.",
    [string]$Repo = "krishnajariwala/accessible-plex"
)

$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot "..")
Set-Location $root

Write-Host "=== Publishing Accessible Plex v$Version ==="

# 1. Bump version in csproj and both Inno Setup scripts
$csproj = Join-Path $root "src\AccessiblePlex\AccessiblePlex.csproj"
(Get-Content $csproj -Raw) -replace '<Version>[^<]+</Version>', "<Version>$Version</Version>" | Set-Content $csproj -NoNewline

foreach ($iss in @("installer\AccessiblePlex.iss", "installer\AccessiblePlex-Update.iss")) {
    $issPath = Join-Path $root $iss
    (Get-Content $issPath -Raw) -replace '#define MyAppVersion "[^"]+"', "#define MyAppVersion `"$Version`"" | Set-Content $issPath -NoNewline
}

# 2. Build & run unit tests
& "C:\Program Files\dotnet\dotnet.exe" build AccessiblePlex.sln --configuration Release
if ($LASTEXITCODE -ne 0) { throw "Build failed." }
& "C:\Program Files\dotnet\dotnet.exe" test AccessiblePlex.sln --configuration Release --no-build
if ($LASTEXITCODE -ne 0) { throw "Tests failed." }

# 3. Publish self-contained win-x64
$pubDir = Join-Path $root "publish\win-x64"
if (Test-Path $pubDir) { Remove-Item $pubDir -Recurse -Force }
& "C:\Program Files\dotnet\dotnet.exe" publish "src\AccessiblePlex\AccessiblePlex.csproj" -c Release -r win-x64 --self-contained true -o $pubDir
if ($LASTEXITCODE -ne 0) { throw "Publish failed." }

# 4. Compile full & app-only installers
$iscc = @(
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw "Inno Setup ISCC.exe not found." }

& $iscc (Join-Path $root "installer\AccessiblePlex.iss")
if ($LASTEXITCODE -ne 0) { throw "Full installer build failed." }
& $iscc (Join-Path $root "installer\AccessiblePlex-Update.iss")
if ($LASTEXITCODE -ne 0) { throw "App-only updater build failed." }

# 5. Generate SHA256SUMS.txt
$outDir = Join-Path $root "installer\output"
$fullExe = Join-Path $outDir "AccessiblePlex-Setup-$Version.exe"
$updExe = Join-Path $outDir "AccessiblePlex-Update-$Version.exe"
$sumsFile = Join-Path $outDir "SHA256SUMS.txt"

$fullHash = (Get-FileHash $fullExe -Algorithm SHA256).Hash.ToLowerInvariant()
$updHash = (Get-FileHash $updExe -Algorithm SHA256).Hash.ToLowerInvariant()
@(
    "$fullHash  AccessiblePlex-Setup-$Version.exe"
    "$updHash  AccessiblePlex-Update-$Version.exe"
) | Set-Content -Path $sumsFile -Encoding ascii

Write-Host "SHA256SUMS.txt generated:"
Get-Content $sumsFile

# 6. Upload GitHub Release via gh CLI
$gh = "C:\Users\krish\.gemini\config\plugins\github\skills\github\scripts\gh.cmd"
if (-not (Test-Path $gh)) { $gh = "gh" }
& $gh release create "v$Version" $fullExe $updExe $sumsFile -R $Repo --title "Accessible Plex v$Version" --notes $Notes
Write-Host "=== Release v$Version published to https://github.com/$Repo/releases/tag/v$Version ==="
