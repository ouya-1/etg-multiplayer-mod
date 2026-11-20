#requires -Version 7
param([string]$SourceDirectory = (Join-Path $PSScriptRoot '../src'), [string]$OutputDirectory, [switch]$NoMutations)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (!$OutputDirectory) { $OutputDirectory = Join-Path $tempRoot ('boss-death-view-' + [guid]::NewGuid().ToString('N')) }
$run = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($run) -ne $tempRoot -or (Test-Path -LiteralPath $run)) { throw 'OUTPUT_NOT_FRESH_TEMP_CHILD' }
$null = New-Item -ItemType Directory -Path $run
$owner = (Get-Acl -LiteralPath $run).Owner
try {
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$source = Join-Path $SourceDirectory 'EtgMultiplayerBossDeathView.cs'
$fixture = Join-Path $PSScriptRoot 'BossDeathViewTests.cs'
$dependencies = @('EtgMultiplayerBossDeathViewWire.cs', 'EtgMultiplayerBossPresentationLifetime.cs',
    'EtgMultiplayerBossChildrenWire.cs', 'EtgMultiplayerProtocol.cs',
    'EtgMultiplayerReliableStream.cs') | ForEach-Object { Join-Path $SourceDirectory $_ }
$exe = Join-Path $run 'BossDeathViewTests.exe'
& $compiler -nologo -codepage:65001 -langversion:5 "-out:$exe" $source $fixture @dependencies
if ($LASTEXITCODE -ne 0) { throw 'Death view compilation failed' }
& $exe 2>&1 | Tee-Object -FilePath (Join-Path $run 'result.log')
if ($LASTEXITCODE -ne 0) { throw 'Death view regression failed' }
$mutations = @(
    @{ Name = 'omit-fade'; Before = 'bossDeathPixelator.fade = bossDeathAppliedFade;';
        After = ''; Expected = 'FAIL white fade mirrored' },
    @{ Name = 'omit-lock-release'; Before = 'SetBossDeathViewLocked(false);';
        After = ''; Expected = 'FAIL only owned input lock released' },
    @{ Name = 'omit-room-guard'; Before = '|| player.CurrentRoom.area.basePosition != new IntVector2(bossDeathView.RoomX, bossDeathView.RoomY)';
        After = ''; Expected = 'FAIL resolved other room cannot seize local camera' },
    @{ Name = 'omit-timeout'; Before = '|| bossDeathView.Finished(Time.unscaledTime, BraveTime.ScaledTimeSinceStartup)';
        After = ''; Expected = 'FAIL unplaced replica releases view' },
    @{ Name = 'overwrite-new-fade'; Before = '&& bossDeathPixelator.fade == bossDeathAppliedFade';
        After = ''; Expected = 'FAIL cleanup preserves newer camera and fade' },
    @{ Name = 'drop-fade-tail'; Before = 'retirement.lifetime.Ended && pixelator.fade >= 1f && !locked';
        After = 'retirement.lifetime.Ended'; Expected = 'FAIL actor removal keeps fade tail' },
    @{ Name = 'require-native-parent'; Before = 'var room = actor.ParentRoom;';
        After = 'var room = actor.ParentRoom; if (room == null) return;';
        Expected = 'FAIL unplaced replica resolves display room' },
    @{ Name = 'nearest-room-outside-map'; Before = 'if (!gm.Dungeon.data.CheckInBoundsAndValid(cell)) return;';
        After = ''; Expected = 'FAIL invalid replica cell cannot choose nearest room' }
)
foreach ($mutation in $(if ($NoMutations) { @() } else { $mutations })) {
    $original = [IO.File]::ReadAllText($source)
    if (-not $original.Contains($mutation.Before)) { throw "Mutation target missing: $($mutation.Name)" }
    $mutant = Join-Path $run ($mutation.Name + '.cs')
    [IO.File]::WriteAllText($mutant, $original.Replace($mutation.Before, $mutation.After))
    $mutantExe = Join-Path $run ($mutation.Name + '.exe')
    & $compiler -nologo -codepage:65001 -langversion:5 "-out:$mutantExe" $mutant $fixture @dependencies
    if ($LASTEXITCODE -ne 0) { throw "Mutation compilation failed: $($mutation.Name)" }
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $output = @(& $mutantExe 2>&1)
    $code = $LASTEXITCODE
    $ErrorActionPreference = $previous
    $text = $output -join "`n"
    $text | Set-Content -LiteralPath (Join-Path $run ($mutation.Name + '.log')) -Encoding utf8
    if ($code -eq 0 -or -not $text.Contains($mutation.Expected)) { throw "Mutation not detected: $($mutation.Name)" }
    Write-Output "MUTATION-REJECTED $($mutation.Name)"
}
Write-Output "BOSS-DEATH-VIEW-EVIDENCE $run"
} finally {
    $ancestor = Get-Item -LiteralPath $run
    while ($null -ne $ancestor) {
        if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'OUTPUT_REPARSE' }
        $ancestor = $ancestor.Parent
    }
    if ((Get-Acl -LiteralPath $run).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
    $consumers = @(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and
        (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($run + '\', [StringComparison]::OrdinalIgnoreCase)) -or
         ($_.CommandLine -and $_.CommandLine.IndexOf($run, [StringComparison]::OrdinalIgnoreCase) -ge 0)) })
    if ($consumers.Count) { throw 'OUTPUT_HAS_CONSUMER' }
    foreach ($item in Get-ChildItem -LiteralPath $run -File) {
        if ($item.Extension -notin @('.cs', '.exe')) { continue }
        if ($item.DirectoryName -ne $run -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            (Get-Acl -LiteralPath $item.FullName).Owner -ne $owner) { throw 'OUTPUT_ITEM_INVALID' }
        Remove-Item -LiteralPath $item.FullName -Confirm:$false
    }
    Write-Output "CLEANUP generated source/executables removed; logs retained: $run"
}
