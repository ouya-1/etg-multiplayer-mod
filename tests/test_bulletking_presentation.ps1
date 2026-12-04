#requires -Version 7
param(
    [string]$OutputDirectory = (Join-Path $env:TEMP ('etgm-bulletking-presentation-' + [guid]::NewGuid().ToString('N'))),
    [string]$PresentationSource = (Join-Path $PSScriptRoot '../src/EtgMultiplayerBulletKingPresentation.cs'),
    # Select the product revision for the compiled behavior comparison; static checks below audit the worktree.
    [string]$Revision
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
New-Item -ItemType Directory -Path $OutputDirectory | Out-Null
$source = Join-Path $project 'src'
$fullFiles = @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerBossChildrenWire.cs',
    'EtgMultiplayerEnemySubPartsWire.cs', 'EtgMultiplayerProjectileWire.cs', 'EtgMultiplayerBulletKingWire.cs', 'EtgMultiplayerRetiring.cs',
    'EtgMultiplayerWorkScheduler.cs', 'EtgMultiplayerTombstoneLedger.cs')
$members = @{
    'EtgMultiplayerDeathFx.cs' = @('EnemyDeathPlayback', 'activeEnemyDeaths', 'deathFxCorpses', 'ClearDeathFx')
    'EtgMultiplayerBossDeath.cs' = @('BossShowDeadlineSeconds', 'WatchBossDeathShow', 'RetireBossBody')
    'EtgMultiplayerProjectiles.cs' = @('TryFindEnemyActor')
    'EtgMultiplayerWorld.cs' = @('BuildEnemyDefinition', 'TryReadEnemyDefinitionSampleSequence', 'pendingEnemySpawnAt',
        'MaintainEnemyCaches', 'PendingEnemyPoseSeconds', 'EnemyTombstoneSeconds', 'MaxPendingEnemyPoses', 'MaxPendingEnemySpawns',
        'MaxMissingEnemyIds', 'removedEnemyIds', 'scratchEnemyIds', 'enemyPoseExpiries', 'enemyPoseRejects', 'enemySpawnEvictions',
        'enemyCacheMaintainAt', 'enemyCacheLogAt', 'enemyMissingClears', 'enemyTombstoneEvictions',
        'evictedEnemyTombstoneCount', 'exactDeadEnemyIds', 'IsEnemyTombstoned', 'BuryEnemyId', 'MaxEnemyTombstones')
    'EtgMultiplayerMod.cs' = @('Magic', 'MsgEnemySpawn', 'pendingEnemySpawns',
        'HandleEnemySpawn', 'DrainPendingEnemySpawns', 'MaterializeEnemySpawn', 'CanCreateEnemyDummies', '?enemyDummiesFrame', '?enemyDummiesRoom', '?enemyDummiesRooms',
        '?canCreateEnemyDummiesThisFrame', 'IsEnemySampleNewer', 'EnemyGuidFromSpawnPacket')
}
if ($Revision) {
    $source = $OutputDirectory
    foreach ($file in $fullFiles + @($members.Keys) + 'EtgMultiplayerBulletKingPresentation.cs') {
        & git -C $project cat-file blob "${Revision}:src/$file" > (Join-Path $source $file)
        if ($LASTEXITCODE) { throw "Cannot read $file at $Revision" }
    }
    $PresentationSource = Join-Path $source 'EtgMultiplayerBulletKingPresentation.cs'
}
$slice = Join-Path $OutputDirectory 'ProductMembers.cs'
& (Join-Path $project 'tools/extract_product_members.ps1') -Source $source -Out $slice -Usings @('System.Collections', 'Dungeonator') -Members $members
$mod = [IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerMod.cs'))
# Keep the two real dispatch arms and the client tick's drain call; omit unrelated opcodes and frame work.
$dispatch = foreach ($type in 'MsgEnemySpawn', 'BulletKingToadieWire.Message') {
    $arm = [regex]::Match($mod, 'else (if \(type == ' + [regex]::Escape($type) + '\)\s*\{\s*if \(IsClient\) [^;]+;\s*\})')
    if (!$arm.Success) { throw "Missing client dispatch: $type" }
    $arm.Groups[1].Value
}
$drain = [regex]::Match($mod, '(?m)^                DrainPendingEnemySpawns\(\);')
if (!$drain.Success) { throw 'Missing pending enemy drain' }
$routes = Join-Path $OutputDirectory 'SpawnRoutes.cs'
[IO.File]::WriteAllText($routes, "using System.Collections.Generic; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {
    void ReceiveForTest(byte[] data) { byte type = data[4]; $($dispatch -join ' else ') }
    void DrainForTest() { $($drain.Value) }
    private void RegisterRoomEnemyArrival(int id, byte[] data, int positionOffset) { }
    private readonly Dictionary<int, byte> pendingClientRoomClearBirths = new Dictionary<int, byte>();
    private readonly Queue<int> pendingClientRoomClearTerminals = new Queue<int>();
    private void NoteClientRoomClearTerminal(int id, bool silent) { }
    private void ApplyPendingClientRoomClearTerminal() { }
    private void DrainPendingClientRoomClearTerminals() { pendingClientRoomClearTerminals.Clear(); }
} }")
$fullPaths = $fullFiles | ForEach-Object { Join-Path $source $_ }
$out = Join-Path $OutputDirectory 'BulletKingPresentationTests.exe'
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' -nologo -codepage:65001 -langversion:5 "-out:$out" `
    @fullPaths $slice $routes $PresentationSource `
    (Join-Path $PSScriptRoot 'BulletKingEventReplayTests.cs') `
    (Join-Path $PSScriptRoot 'BulletKingPresentationTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Bullet king presentation offline test compilation failed.' }
$wireOutput = & $out
$wireOutput
if ($LASTEXITCODE -ne 0) { throw 'Bullet king presentation offline test failed.' }

# --- 观察器离线自证（Lead 2026-10-25 硬规则）：合成读数逐字段验证 N1..N5 有真实数值 ---
$verdictOut = Join-Path $OutputDirectory 'BulletKingVerdictsTests.exe'
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' -nologo -codepage:65001 -langversion:5 "-out:$verdictOut" `
    (Join-Path $PSScriptRoot 'BulletKingObservationVerdicts.cs') `
    (Join-Path $PSScriptRoot 'BulletKingObservationVerdictsTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Bullet king observer self-check compilation failed.' }
$verdictOutput = (& $verdictOut) -join "`n"
if ($LASTEXITCODE -ne 0) { throw ('Bullet king observer self-check failed: ' + $verdictOutput) }
if ($verdictOutput -notmatch 'checked=(\d+) passed=(\d+) failed=\[\]') { throw ('Bullet king observer self-check produced no summary: ' + $verdictOutput) }
Write-Host ('PASS bullet king observer self-check: ' + $Matches[0])

# --- 分析器自检（合成收据跑交叉判定层，正反向都覆盖） ---
$analyzerOutput = (& python (Join-Path $PSScriptRoot 'analyze_bulletking_receipts.py') --self-test) -join "`n"
if ($LASTEXITCODE -ne 0) { throw ('Bullet king analyzer self-check failed: ' + $analyzerOutput) }
if ($analyzerOutput -notmatch 'checked=(\d+) passed=(\d+) failed=\[\]') { throw ('Bullet king analyzer self-check produced no summary: ' + $analyzerOutput) }
Write-Host ('PASS bullet king analyzer self-check: ' + $Matches[0])

# --- 静态断言（只读源码文本；不算真机证据） ---
$presentation = Get-Content -LiteralPath (Join-Path $project 'src\EtgMultiplayerBulletKingPresentation.cs') -Raw
$death = Get-Content -LiteralPath (Join-Path $project 'src\EtgMultiplayerBossDeath.cs') -Raw
$subParts = Get-Content -LiteralPath (Join-Path $project 'src\EtgMultiplayerEnemySubParts.cs') -Raw
$statics = 0
function Assert-Static([bool]$condition, [string]$name) {
    $script:statics++
    if (-not $condition) { throw "STATIC ASSERT FAILED: $name" }
}
Assert-Static ($presentation.Contains('InstallBulletKingHooks')) 'hooks installer present'
Assert-Static ($presentation.Contains('DropScepter')) 'native DropScepter invoked'
Assert-Static ($presentation.Contains('LoseHat')) 'native LoseHat invoked'
Assert-Static ($presentation.Contains('ToadieDropScepterMethod')) 'reflected DropScepter MethodInfo'
Assert-Static ($presentation.Contains('ToadieLoseHatMethod')) 'reflected LoseHat MethodInfo'
Assert-Static ($presentation.Contains('PrepareBulletKingNativeDeathShow')) 'native death show takeover present'
Assert-Static ($presentation.Contains('RestoreBulletKingChildForNativeShow')) 'source renderer restore present'
Assert-Static ($presentation.Contains('ReplayToadieCryDrops')) 'cry drops replay present'
Assert-Static ($presentation.Contains('IsEnemyTombstoned')) 'tombstone gate present'
Assert-Static ($presentation.Contains('ResendInterval')) 'bounded resend present'
Assert-Static ((Get-Content -LiteralPath (Join-Path $project 'src\EtgMultiplayerBulletKingWire.cs') -Raw).Contains('0xCE')) '0xCE declared'
Assert-Static (-not $presentation.Contains('0xC5')) 'forbidden 0xC5 unused'
Assert-Static ($death.Contains('PrepareBulletKingNativeDeathShow(actor, controller, st);')) 'BossDeath calls takeover'
Assert-Static ($death.Contains('LogBulletKingNativeShow(token, reason);')) 'BossDeath logs show result'
Assert-Static ($subParts.Contains('ToadieScepterStaleSeconds')) 'bounded stale cleanup present'
Assert-Static ($subParts.Contains('toadieScepterAppliedSeq')) 'independent applied-seq table present'
# --- 共享块防漂移：观察器里内联的判据块必须与 tests/BulletKingObservationVerdicts.cs 逐字节一致 ---
$sharedVerdicts = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'BulletKingObservationVerdicts.cs') -Raw
$sharedDriver = Get-Content -LiteralPath (Join-Path $project 'tests/fixtures/boss-presentation-bulletking-room/RealPlayBossPresentationBulletKing.cs') -Raw
$blockPattern = '(?s)BK-VERDICT-BEGIN[^\n]*\n(.*?)// <<< BK-VERDICT-END'
$verdictsBlock = ([regex]::Match($sharedVerdicts, $blockPattern)).Groups[1].Value -replace "`r`n", "`n"
$driverBlock = ([regex]::Match($sharedDriver, $blockPattern)).Groups[1].Value -replace "`r`n", "`n"
Assert-Static ($verdictsBlock.Length -gt 2000) 'verdict block extracted from the canonical file'
Assert-Static ($verdictsBlock -ceq $driverBlock) 'observer mirror block equals the canonical verdict block (no drift)'
$sampleIdx = $subParts.IndexOf('QueueToadieScepterRecord(kv.Key, state.actor)')
$registeredIdx = $subParts.IndexOf('IsRegisteredGuid(state.guid)')
Assert-Static ($sampleIdx -gt 0 -and $sampleIdx -lt $registeredIdx) 'toadie branch precedes the generic binding path'
$acceptIdx = $subParts.IndexOf('AcceptToadieScepterRecord(record);')
$keyIdx = $subParts.IndexOf('long key = ((long)record.id << 1) | record.part;')
Assert-Static ($acceptIdx -gt 0 -and $acceptIdx -lt $keyIdx) 'part 2 is handled before the generic key packing'
$tickIdx = $subParts.IndexOf('TickToadieScepterParts();')
$earlyReturnIdx = $subParts.IndexOf('if (enemySubPartsPending.Count == 0) return;')
Assert-Static ($tickIdx -gt 0 -and $tickIdx -lt $earlyReturnIdx) 'toadie tick runs before the generic early return'
Assert-Static ($presentation.Contains('toadieEventsSent')) 'host-side dedupe mask present'
Assert-Static ($presentation.Contains('toadieEventsReplayed')) 'client-side replay dedupe mask present'
Assert-Static ($presentation.Contains('state.floor != hostFloorCounter')) 'floor scope gate present'
Assert-Static ($presentation.Contains('IsClient || !hosting || !sessionStarted')) 'host-only send gate present'
# --- call-site 接线读数（信封白名单 / 形状校验 / dispatch / hook 安装 / 策略表；只读源码文本） ---
$modText = Get-Content -LiteralPath (Join-Path $project 'src\EtgMultiplayerMod.cs') -Raw
$worldText = Get-Content -LiteralPath (Join-Path $project 'src\EtgMultiplayerWorld.cs') -Raw
$policyText = Get-Content -LiteralPath (Join-Path $project 'src\EtgMultiplayerTransportPolicy.cs') -Raw
Assert-Static ($modText.Contains('type == BulletKingToadieWire.Message')) 'call-site: dispatch branch present'
Assert-Static ($modText.Contains('HandleBulletKingToadieEvents(data)')) 'call-site: dispatch calls the client handler'
$branchAt = $modText.IndexOf('type == BulletKingToadieWire.Message')
$hostChainAt = $modText.LastIndexOf('private void HandleWorldPacket', $branchAt)
$clientChainAt = $modText.IndexOf('private void HandleClientWorldPacket')
Assert-Static ($branchAt -gt 0 -and $hostChainAt -gt 0 -and $hostChainAt -lt $branchAt) 'call-site: branch lives inside HandleWorldPacket'
Assert-Static ($clientChainAt -lt 0 -or $branchAt -lt $clientChainAt) 'call-site: branch is on the host-to-client chain'
Assert-Static ($modText.Contains('case BulletKingToadieWire.Message:')) 'call-site: IsCompletePacket shape case present'
Assert-Static ($modText.Contains('return BulletKingToadieWire.Valid(data, ProtocolRevision);')) 'call-site: shape case delegates to the Unity-free validator'
Assert-Static ($modText.Contains('InstallBulletKingHooks(h)')) 'call-site: harmony hook install called'
Assert-Static ($worldText.Contains('type == BulletKingToadieWire.Message')) 'call-site: IsWorldPayload whitelist entry present'
Assert-Static ($policyText.Contains('Row(0xCE, ChannelId.Event, DeliveryKind.ReliableNoNagle')) 'call-site: TransportPolicy row 0xCE present'
Assert-Static (-not $policyText.Contains('Row(0xC5,')) 'call-site: forbidden opcode 0xC5 still unused'
Write-Host "PASS bulletking presentation statics: $statics checks"
