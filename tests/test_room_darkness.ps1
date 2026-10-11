$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root ('build/room-darkness-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$hashes = @{}
foreach ($path in @('src/EtgMultiplayerRoomDarkness.cs', 'src/EtgMultiplayerRooms.cs',
    'tests/RoomDarknessTests.cs', 'tests/test_room_darkness.ps1')) {
    $snapshot = Join-Path $out (Split-Path -Leaf $path)
    Copy-Item -LiteralPath (Join-Path $root $path) -Destination $snapshot
    $hashes[$path] = (Get-FileHash -LiteralPath $snapshot).Hash
}
$hashes | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8
$exe = Join-Path $out 'RoomDarknessTests.exe'
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -langversion:5 `
    "-out:$exe" (Join-Path $out 'EtgMultiplayerRoomDarkness.cs') (Join-Path $out 'RoomDarknessTests.cs')
if ($LASTEXITCODE -ne 0) { throw "Darkness compile failed: $out" }
& $exe | Tee-Object -FilePath (Join-Path $out 'result.log')
if ($LASTEXITCODE -ne 0) { throw "Darkness regression failed: $out" }
$source = [IO.File]::ReadAllText((Join-Path $out 'EtgMultiplayerRoomDarkness.cs'))
$mutations = @(
    @{name='missing-cleanup'; from='room.EndTerrifyingDarkRoom();'; to='return;'},
    @{name='ignore-enemies'; from=' || enemies != 0'; to=''},
    @{name='ignore-seal'; from=' || (flags & 1) != 0'; to=''},
    @{name='ignore-condition'; from='definition.condition != RoomEventTriggerCondition.ON_ENEMIES_CLEARED'; to='false'},
    @{name='ignore-action'; from='definition.action != RoomEventTriggerAction.END_TERRIFYING_AND_DARK'; to='false'},
    @{name='ignore-procedural'; from=' || room.area.IsProceduralRoom'; to=''}
)
foreach ($mutation in $mutations) {
    if (-not $source.Contains($mutation.from)) { throw "Mutation target missing: $($mutation.name)" }
    $mutated = Join-Path $out ($mutation.name + '.cs')
    $source.Replace($mutation.from, $mutation.to) | Set-Content -LiteralPath $mutated -Encoding utf8
    $mutantExe = Join-Path $out ($mutation.name + '.exe')
    & "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -langversion:5 `
        "-out:$mutantExe" $mutated (Join-Path $out 'RoomDarknessTests.cs')
    if ($LASTEXITCODE -ne 0) { throw "Mutation must compile: $($mutation.name)" }
    $psi = [Diagnostics.ProcessStartInfo]::new($mutantExe)
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $process = [Diagnostics.Process]::Start($psi)
    $stdout = $process.StandardOutput.ReadToEnd()
    $stderr = $process.StandardError.ReadToEnd()
    $process.WaitForExit()
    $code = $process.ExitCode
    $process.Dispose()
    ($stdout + $stderr) | Set-Content -LiteralPath (Join-Path $out ($mutation.name + '.log')) -Encoding utf8
    if ($code -eq 0) { throw "Mutation survived: $($mutation.name)" }
    Write-Output "CAUGHT $($mutation.name)"
}
$rooms = [IO.File]::ReadAllText((Join-Path $out 'EtgMultiplayerRooms.cs'))
if (-not $rooms.Contains('ReconcileClearedRoomDarkness(room, state.flags, state.enemies);')) {
    throw 'Missing client room-state wiring'
}
[ordered]@{passed=$true; mutationsCaught=$mutations.Count; nativeUnityExecution=$false} | ConvertTo-Json |
    Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Output "ROOM-DARKNESS PASS $out (offline only)"
