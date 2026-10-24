$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project 'build\BulletKingPresentationTests.exe'
New-Item -ItemType Directory -Force (Split-Path -Parent $out) | Out-Null
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' -nologo -codepage:65001 -langversion:5 "-out:$out" `
    (Join-Path $project 'src\EtgMultiplayerProtocol.cs') `
    (Join-Path $project 'src\EtgMultiplayerReliableStream.cs') `
    (Join-Path $project 'src\EtgMultiplayerBossChildrenWire.cs') `
    (Join-Path $project 'src\EtgMultiplayerEnemySubPartsWire.cs') `
    (Join-Path $project 'src\EtgMultiplayerBulletKingWire.cs') `
    (Join-Path $PSScriptRoot 'BulletKingPresentationTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Bullet king presentation offline test compilation failed.' }
& $out
if ($LASTEXITCODE -ne 0) { throw 'Bullet king presentation offline test failed.' }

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
$sampleIdx = $subParts.IndexOf('IsToadieGuid(state.guid)')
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
Write-Host "PASS bulletking presentation statics: $statics checks"
