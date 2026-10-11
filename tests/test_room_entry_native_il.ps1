param([string]$RoomAdmissionRun)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
if (-not $RoomAdmissionRun) {
    $completed = @(Get-ChildItem -LiteralPath (Join-Path $project 'build') -Directory -Filter 'room-admission-*' |
        Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName 'summary.json') } | Sort-Object Name -Descending)
    if (-not $completed.Count) { throw 'Run test_room_admission.ps1 successfully first' }
    $RoomAdmissionRun = $completed[0].FullName
}
$RoomAdmissionRun = (Resolve-Path -LiteralPath $RoomAdmissionRun).Path
$previous = Get-Content -LiteralPath (Join-Path $RoomAdmissionRun 'summary.json') -Raw | ConvertFrom-Json
if (-not $previous.passed -or $previous.nativeUnityExecution) { throw 'Room admission baseline is not a completed offline regression' }
$priorManifest = @(Get-Content -LiteralPath (Join-Path $RoomAdmissionRun 'source-manifest.json') -Raw | ConvertFrom-Json)
foreach ($entry in $priorManifest) {
    if ((Get-FileHash -LiteralPath $entry.snapshot).Hash -cne $entry.sha256) { throw "Frozen admission input changed: $($entry.snapshot)" }
    if ((Test-Path -LiteralPath $entry.source -PathType Leaf) -and (Get-FileHash -LiteralPath $entry.source).Hash -cne $entry.sha256) {
        throw "Admission regression is stale: $($entry.source)"
    }
}
$run = Join-Path $project ('build/room-entry-native-il-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputs
$native = Join-Path $game 'EtG_Data/Managed/Assembly-CSharp.dll'
$files = @((Join-Path $RoomAdmissionRun 'baseline.exe'), (Join-Path $PSScriptRoot 'RoomEntryNativeIlTests.cs'), $PSCommandPath)
$files += @(Get-ChildItem -LiteralPath $RoomAdmissionRun -File -Filter '*.dll' | ForEach-Object FullName)
$manifest = foreach ($file in $files) {
    $snapshot = Join-Path $inputs (Split-Path -Leaf $file)
    Copy-Item -LiteralPath $file -Destination $snapshot
    [pscustomobject]@{ source=$file; snapshot=$snapshot; sha256=(Get-FileHash -LiteralPath $snapshot).Hash }
}
$manifest += [pscustomobject]@{ source=$native; snapshot=$native; sha256=(Get-FileHash -LiteralPath $native).Hash; readOnly=$true }
$manifest | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
$exe = Join-Path $inputs 'RoomEntryNativeIlTests.exe'
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -utf8output -codepage:65001 -langversion:5 `
    "-r:$inputs/0Harmony.dll" "-out:$exe" (Join-Path $inputs 'RoomEntryNativeIlTests.cs') 2>&1 |
    Set-Content -LiteralPath (Join-Path $run 'compile.log') -Encoding utf8
if ($LASTEXITCODE -ne 0) { throw "Native IL test compilation failed: $run" }
$output = @(& $exe (Join-Path $game 'EtG_Data/Managed') (Join-Path $inputs 'baseline.exe') $run 2>&1)
$code = $LASTEXITCODE
$output | Tee-Object -FilePath (Join-Path $run 'result.log') | Write-Output
$terminal = [regex]::Match(($output -join "`n"), 'ROOM-ENTRY-NATIVE-IL checks=(\d+) failures=0 originalInstructions=(\d+) nativeBodyReadOnly=true nativeUnityExecution=false')
foreach ($entry in $manifest) {
    if ((Get-FileHash -LiteralPath $entry.snapshot).Hash -cne $entry.sha256) { throw "Native IL test input changed: $($entry.snapshot)" }
}
[ordered]@{ passed=($code -eq 0 -and $terminal.Success); checks=$(if ($terminal.Success) {[int]$terminal.Groups[1].Value} else {0});
    roomAdmissionRun=$RoomAdmissionRun; nativeUnityExecution=$false; nativeBodyReadOnly=$true;
    originalInstructions=$(if ($terminal.Success) {[int]$terminal.Groups[2].Value} else {0}); exitCode=$code } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'summary.json') -Encoding utf8
if ($code -ne 0 -or -not $terminal.Success) { throw "Native IL shape regression failed: $run" }
Write-Output "ROOM-ENTRY-NATIVE-IL-EVIDENCE $run"
