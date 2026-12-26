param(
    [Parameter(Mandatory = $true)]
    [string]$DeviceIp,
    [int]$Port = 5555,
    [string]$ApkPath = ""
)

$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot "..")
$adb = Join-Path $env:LOCALAPPDATA "Android\Sdk\platform-tools\adb.exe"
if (-not (Test-Path $adb)) {
    $adb = "adb"
}

if ([string]::IsNullOrWhiteSpace($ApkPath)) {
    $ApkPath = Get-ChildItem (Join-Path $root "android-tv\app\build\outputs\apk\dist") -Filter "AccessiblePlexTV-*.apk" -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending |
        Select-Object -First 1 -ExpandProperty FullName
}
if ([string]::IsNullOrWhiteSpace($ApkPath) -or -not (Test-Path $ApkPath)) {
    throw "Release APK not found. Build it first with: cd android-tv; .\gradlew.bat exportReleaseApk"
}

Write-Host "=== Pushing Accessible Plex TV to ${DeviceIp}:${Port} ==="
Write-Host "Tip: On your Nvidia Shield / Google TV, enable Developer Options -> Network/Wireless Debugging first."
& $adb connect "${DeviceIp}:${Port}"
if ($LASTEXITCODE -ne 0) { throw "adb connect failed." }

& $adb -s "${DeviceIp}:${Port}" install -r $ApkPath
if ($LASTEXITCODE -ne 0) { throw "adb install failed." }

Write-Host "Installed $ApkPath! Launching Accessible Plex TV..."
& $adb -s "${DeviceIp}:${Port}" shell monkey -p com.accessibleplex.tv -c android.intent.category.LEANBACK_LAUNCHER 1
Write-Host "Done!"
