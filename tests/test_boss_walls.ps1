param([switch]$ExpectMissingPublication)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build/boss-walls-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputs
$manifest = foreach ($relative in @('src/EtgMultiplayerBossWall.cs', 'src/EtgMultiplayerRooms.cs',
    'src/EtgMultiplayerProtocol.cs', 'decompiled/BulletKingWallOpenDoer.cs', 'tests/BossWallTests.cs', 'tests/test_boss_walls.ps1')) {
    $source = Join-Path $project $relative
    $snapshot = Join-Path $inputs (Split-Path -Leaf $source)
    Copy-Item -LiteralPath $source -Destination $snapshot
    [pscustomobject]@{ source=$source; snapshot=$snapshot; sha256=(Get-FileHash -LiteralPath $snapshot).Hash }
}
function Extract([string]$text, [string]$name, [string]$indent) {
    $m = [regex]::Matches($text, '(?ms)^' + $indent + '(?:private|public) (?:static )?[^\r\n]*\b' +
        $name + '\([^\r\n]*\).*?^' + $indent + '\}')
    if ($m.Count -ne 1) { throw "Extraction mismatch: $name" }
    $m[0].Value
}
$wall = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerBossWall.cs'))
$rooms = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerRooms.cs'))
$native = [IO.File]::ReadAllText((Join-Path $inputs 'BulletKingWallOpenDoer.cs'))
$methods = 'using System; using System.Collections.Generic; using Dungeonator; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' +
    (@('BuildRoomStatePacket', 'HandleRoomState', 'PublishNetworkRoom') | ForEach-Object { Extract $rooms $_ '        ' }) -join "`r`n"
$methods += "`r`n} } public partial class BulletKingWallOpenDoer {`r`n" + (Extract $native 'OnBossKill' "`t") + "`r`n}"
foreach ($contract in @(
    @((Extract $rooms 'InstallNetworkRoomHooks' '        ').Contains('InstallBossWallHooks(harmony);'), 'hook installation'),
    @((Extract $rooms 'TickNetworkRooms' '        ').Contains('TickBossWalls();'), 'room tick'),
    @((Extract $rooms 'ClearNetworkRooms' '        ').Contains('ClearBossWalls();'), 'world reset'),
    @((-not $wall.Contains('.OnEnemiesCleared()')), 'no multicast replay'),
    @((-not [regex]::IsMatch($wall, '\.Enabled\s*=')), 'no direct collision writes')
)) { if (-not $contract[0]) { throw "Source contract failed: $($contract[1])" } }
$fixture = [IO.File]::ReadAllText((Join-Path $inputs 'BossWallTests.cs'))
$revision = [regex]::Match([IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerProtocol.cs')), 'public const byte Revision = (\d+);').Groups[1].Value
$fixture = $fixture.Replace('ProtocolRevision = 102;', "ProtocolRevision = $revision;")
function Run-Case([string]$name, [string]$wallCode, [string]$methodCode, [string]$expected) {
    $source = Join-Path $run ($name + '.cs')
    $extracted = Join-Path $run ($name + '-methods.cs')
    $test = Join-Path $run ($name + '-fixture.cs')
    [IO.File]::WriteAllText($source, $wallCode)
    [IO.File]::WriteAllText($extracted, $methodCode)
    [IO.File]::WriteAllText($test, $fixture)
    $exe = Join-Path $run ($name + '.exe')
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -utf8output -langversion:5 "-out:$exe" $source $extracted $test 2>&1 |
        Set-Content -LiteralPath (Join-Path $run ($name + '-compile.log'))
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $name ($run)" }
    $output = @(& $exe)
    $exit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $run ($name + '.log'))
    if ($expected) {
        if ($exit -eq 0 -or $output -notcontains $expected) { throw "Expected regression not caught: $name ($run)" }
        Write-Output "MUTATION-REJECTED $name"
    } else {
        if ($exit -ne 0) { throw "Baseline failed: $run $output" }
        $output
    }
}
$mutations = @(
    @{Name='missing-publication'; Before='| BossWallRoomFlag(room)'; After=''; Expected='FAIL: native completion is published'},
    @{Name='clear-is-authority'; Before='(state.flags & BossWallCompletedFlag) == 0'; After='false'; Expected='FAIL: clear state without wall completion cannot open wall'},
    @{Name='seal-ignored'; Before='(state.flags & 1) != 0'; After='false'; Expected='FAIL: current combat seal holds terminal replay'},
    @{Name='enemies-ignored'; Before='state.enemies != 0'; After='false'; Expected='FAIL: current enemies hold terminal replay'},
    @{Name='client-native'; Before='!plugin.IsClient'; After='true'; Expected='FAIL: client native callback requires replay authority'},
    @{Name='lost-completion'; Before='binding.completed = true;'; After='binding.completed = false;'; Expected='FAIL: host native callback completes'},
    @{Name='not-all-walls'; Before='if (!binding.completed) return 0;'; After='{}'; Expected='FAIL: empty room alone cannot authorize a wall'},
    @{Name='scope-leak'; Before='finally { bossWallReplay = previous; }'; After='finally {}'; Expected='FAIL: replay restores scope'},
    @{Name='no-backoff'; Before='binding.retryAt > Time.unscaledTime'; After='false'; Expected='FAIL: failed native work observes backoff'},
    @{Name='no-world'; Before='binding.dungeon != dungeon'; After='false'; Expected='FAIL: old dungeon binding cannot replay'},
    @{Name='no-readiness'; Before='!CanCreateEnemyDummies()'; After='false'; Expected='FAIL: native readiness required'},
    @{Name='no-session'; Before='!sessionStarted || !IsClient'; After='!IsClient'; Expected='FAIL: session required'},
    @{Name='no-budget'; Before='budget = 4'; After='budget = 5'; Expected='FAIL: native replay budget is four'},
    @{Name='no-serial'; Before='unchecked((int)(sequence - previous.sequence)) > 0'; After='true'; Expected='FAIL: stale clear cannot bypass newer combat'}
)
if ($ExpectMissingPublication) {
    Run-Case 'missing-publication' $wall ($methods.Replace('| BossWallRoomFlag(room)', '')) 'FAIL: native completion is published'
} else {
    Run-Case 'baseline' $wall $methods ''
    foreach ($mutation in $mutations) {
        if (-not $wall.Contains($mutation.Before) -and -not $methods.Contains($mutation.Before)) { throw "Mutation anchor missing: $($mutation.Name)" }
        Run-Case $mutation.Name ($wall.Replace($mutation.Before, $mutation.After)) ($methods.Replace($mutation.Before, $mutation.After)) $mutation.Expected
    }
}
@($manifest) | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json')
@{ passed=$true; mutationCount=$(if ($ExpectMissingPublication) { 1 } else { $mutations.Count });
    nativeUnityExecution=$false; nativeMethodsExtracted=1; expectedRegression=[bool]$ExpectMissingPublication } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'result.json')
Write-Output "EVIDENCE $run"
$global:LASTEXITCODE = 0
