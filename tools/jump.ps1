# Whether people get from old versions to this one, on a machine that has nothing to lose: it wipes the installed Dyna and its settings.
# An old version starts the complete exe of the newest release without arguments, so that is what this does.
param([Parameter(Mandatory)][string]$New, [Parameter(Mandatory)][string]$Version, [Parameter(Mandatory)][string]$Next, [Parameter(Mandatory)][string[]]$From)
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true') { throw 'Only on a machine of GitHub: this deletes the installed Dyna and its settings.' }

$folder = "$env:LOCALAPPDATA\Programs\Dyna"; $exe = "$folder\Dyna.exe"; $data = "$env:LOCALAPPDATA\Dyna"; $settings = "$env:APPDATA\Dyna\settings.json"
$newExe = (Resolve-Path "$New\Dyna.exe").Path; $small = (Get-Item "$Next\Dyna-update-*.zip").FullName

function Get-Dyna { Get-Process Dyna -ErrorAction Ignore }
function Wait-For([string]$what, [scriptblock]$check, [int]$seconds = 60) {
    for ($i = 0; $i -lt $seconds * 2; $i++) { if (& $check) { Write-Host "  ok  $what ($([int]($i / 2)) s)"; return }; Start-Sleep -Milliseconds 500 }
    Get-Dyna | Format-Table Id, Path, StartTime, MainWindowTitle | Out-Host
    Get-ChildItem $folder, $data -ErrorAction Ignore | Out-Host
    Get-WinEvent -FilterHashtable @{ LogName = 'Application'; Level = 2 } -MaxEvents 5 -ErrorAction Ignore | Format-List Message | Out-Host
    throw "FAILED: $what"
}
function Test-Runs([string]$version) {
    $p = @(Get-Dyna)
    $signal = $null
    $p.Count -eq 1 -and $p[0].Path -eq $exe -and [Diagnostics.FileVersionInfo]::GetVersionInfo($exe).FileVersion.StartsWith("$version.") -and [Threading.EventWaitHandle]::TryOpenExisting('Local\Dyna.Quit', [ref]$signal) -and $(if ($signal) { $signal.Dispose() }; $true)
}
function Clear-All {
    Get-Dyna | Stop-Process -Force; Start-Sleep 1
    Remove-Item $folder, $data, "$env:APPDATA\Dyna" -Recurse -Force -ErrorAction Ignore
}
function Install-New { # as Updater of every version does
    New-Item -ItemType Directory -Force "$data\update" | Out-Null
    Copy-Item $newExe "$data\update\Dyna.exe"
    Start-Process "$data\update\Dyna.exe"
}
function Test-Own([string]$version) {
    Wait-For 'runs on the .NET next to it' { (Get-Dyna).Modules.FileName -like "$folder\runtime\*\coreclr.dll" }
    Wait-For 'what the update left is gone' { !(Test-Path "$data\update") -and !(Test-Path "$exe.old") -and !(Test-Path "$folder\Dyna.new.exe") }
    if ((Get-Content $settings -Raw | ConvertFrom-Json).AutoUpdate -ne $false) { throw 'FAILED: the settings were lost' }
    if (!(Test-Runs $version)) { throw 'FAILED: it stopped again' }
    Write-Host '  ok  the settings are kept'
}

foreach ($old in $From) {
    Write-Host "From $old to $Version"
    Clear-All
    gh release download "v$old" --pattern Dyna.exe --pattern "Dyna-update-*.zip" --dir "old\$old" --clobber
    if ($LASTEXITCODE) { throw "No Dyna $old" }
    New-Item -ItemType Directory -Force $folder, (Split-Path $settings) | Out-Null
    '{ "AutoUpdate": false }' | Set-Content $settings # a choice that isn't the usual one; also, it must not update by itself here
    if ($alone = Get-Item "old\$old\Dyna-update-*.zip") {
        # Since 5.9.0 Dyna.exe only unpacks. Over a copy without its .NET it installs all of it, without asking.
        Expand-Archive $alone $folder -Force
        Start-Process "old\$old\Dyna.exe"
    }
    else {
        Copy-Item "old\$old\Dyna.exe" $exe
        Start-Process $exe '--background'
    }
    Wait-For "$old runs" { Test-Runs $old }
    Wait-For 'it has cleaned up after itself' { !(Test-Path "$data\update") }
    Install-New
    Wait-For "$Version took its place" { Test-Runs $Version }
    Test-Own $Version
}

Write-Host 'The small update, to a version after it'
Expand-Archive $small "$env:RUNNER_TEMP\small" -Force
Copy-Item "$env:RUNNER_TEMP\small\Dyna.exe" "$folder\Dyna.new.exe"
Start-Process "$folder\Dyna.new.exe"
Wait-For 'the next version took its place' { Test-Runs '99.0.0' }
Test-Own '99.0.0'

Write-Host 'Uninstalling'
Start-Process "$folder\unins.exe" '/quiet' -Wait
Wait-For 'nothing is left of the program' { !(Test-Path $folder) -and !(Test-Path "$data\update") -and !(Get-Dyna) }

Write-Host 'On a PC without Dyna'
Clear-All
Copy-Item $newExe "$env:RUNNER_TEMP\Dyna.exe"
Start-Process "$env:RUNNER_TEMP\Dyna.exe"
Wait-For 'the setup opens, and nothing is installed yet' { (Get-Dyna | Where-Object Path -Like "$data\update\*").MainWindowTitle -and !(Test-Path $folder) }

Write-Host 'Repairing one that lost a part of its .NET'
Clear-All
New-Item -ItemType Directory -Force $folder | Out-Null
Expand-Archive (Get-Item "$New\Dyna-update-*.zip") $folder -Force
New-Item -ItemType Directory -Force (Split-Path $settings) | Out-Null
'{ "AutoUpdate": false }' | Set-Content $settings
Start-Process "$env:RUNNER_TEMP\Dyna.exe"
Wait-For 'opening the download again made it whole' { Test-Runs $Version }
Test-Own $Version
Clear-All
Write-Host 'All jumps work.'
