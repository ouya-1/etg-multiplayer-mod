$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\boss-death-view-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$source = Join-Path $project 'src\EtgMultiplayerBossDeathView.cs'
$fixture = Join-Path $PSScriptRoot 'BossDeathViewTests.cs'
$dependencies = @('src\EtgMultiplayerBossDeathViewWire.cs', 'src\EtgMultiplayerBossPresentationLifetime.cs',
    'src\EtgMultiplayerBossChildrenWire.cs', 'src\EtgMultiplayerProtocol.cs',
    'src\EtgMultiplayerReliableStream.cs') | ForEach-Object { Join-Path $project $_ }
$exe = Join-Path $run 'BossDeathViewTests.exe'
& $compiler -nologo -codepage:65001 -langversion:5 "-out:$exe" $source $fixture @dependencies
if ($LASTEXITCODE -ne 0) { throw 'Death view compilation failed' }
& $exe | Tee-Object -FilePath (Join-Path $run 'result.log')
if ($LASTEXITCODE -ne 0) { throw 'Death view regression failed' }
$mutations = @(
    @{ Name = 'omit-fade'; Before = 'bossDeathPixelator.fade = bossDeathAppliedFade;';
        After = ''; Expected = 'FAIL white fade mirrored' },
    @{ Name = 'omit-lock-release'; Before = 'SetBossDeathViewLocked(false);';
        After = ''; Expected = 'FAIL only owned input lock released' },
    @{ Name = 'omit-room-guard'; Before = '|| player.CurrentRoom.area.basePosition != new IntVector2(bossDeathView.RoomX, bossDeathView.RoomY)';
        After = ''; Expected = 'FAIL resolved other room cannot seize local camera' },
    @{ Name = 'omit-timeout'; Before = '|| bossDeathView.Finished(Time.unscaledTime)';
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
foreach ($mutation in $mutations) {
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
@($source, $fixture, $PSCommandPath) + $dependencies |
    Get-FileHash -Algorithm SHA256 | Export-Csv -LiteralPath (Join-Path $run 'inputs.csv') -NoTypeInformation
Write-Output "BOSS-DEATH-VIEW-EVIDENCE $run"
