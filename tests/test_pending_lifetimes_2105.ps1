#requires -Version 7.0
param([string]$OutputDirectory, [ValidateSet('', 'cold-full-only')][string]$NegativeControl = '')
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-pending2105-'
$source = Join-Path (Split-Path -Parent $PSScriptRoot) 'src'

function Read-Members([string]$File) {
    $text = Get-Content -Raw -LiteralPath (Join-Path $source "EtgMultiplayer$File.cs")
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
    ($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
    }).Members
}

function Select-Member($Nodes, [string]$Name) {
    $found = @($Nodes | Where-Object {
        $_.Identifier.ValueText -ceq $Name -or
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            $_.Declaration.Variables.Identifier.ValueText -ccontains $Name)
    })
    if ($found.Count -ne 1) { throw "Expected one product member: $Name" }
    $found[0]
}

$sets = @{
    DoorLock = 'DoorLockRetryInterval DoorStateLifetime DoorLockAppliesPerFrame DoorLockQueueLimit PendingDoorLockState pendingDoorStates doorStateOrder expiredDoorStates doorStateDrainAt doorStateDrainReady TryApplyDoorState DrainDoorStates'
    Vitals = 'PendingProjectileContact pendingProjectileContacts expiredProjectileContacts ProjectileContactLifetime ProjectileContactRetrySeconds QueueProjectileContact TickProjectileContactRetries'
    HeartStorageDrops = 'HeartStorageDropOrigin pendingHeartStorageDropSpawns'
    HeartStorage = 'MsgHeartWithdraw PendingHeartRequest pendingHeartRequests coldHeartWithdrawals heartWithdrawalDebt expiredHeartRequests HeartRequestRetryInterval HeartRequestTotalTimeout HeartColdRecoveryAttempts HeartStorageRetryPending RecoverColdHeartWithdrawals HeartStorageMirrorToNative HandleHeartStoragePacket ResetHeartStorageFloor HeartStorageNativeSetPrefix HeartStorageNativeSetPostfix HeartStorageReconcileNative RequestHeartWithdraw NextHeartTxn HandleHeartWithdrawPacket SendHeartStorageSlot SendHeartStorageFull HeartTxnSeen HeartTxnRecord HeartTxnReset heartTransactions heartRequestCounter heartScratchSlots heartScratchValues heartLocalHalfHearts CreditHostHeartStorage'
    ProjectileReflectionNative = 'ClientReflectionPending clientReflectionPending clientReflectionReportSweepAt ForgetClientReflectionReport PruneClientReflectionReports RetryClientReflectionReports'
    ProjectilePooling = 'ClearPooledProjectileState'
    World = 'TryReadEnemyDefinitionSampleSequence'
}
$parts = foreach ($file in $sets.Keys) {
    $members = Read-Members $file
    foreach ($name in ($sets[$file] -split ' ')) { (Select-Member $members $name).ToString() }
}
$mod = Read-Members 'Mod'
$parts += (Select-Member $mod 'EnemyGuidFromSpawnPacket').ToString()
$parts += (Select-Member $mod 'HandleEnemySpawn').ToString()
$parts += 'private void RegisterRoomEnemyArrival(int id, byte[] data, int positionOffset) { }'
$parts += 'private readonly Dictionary<int, byte> pendingClientRoomClearBirths = new Dictionary<int, byte>();'
$parts += 'private readonly Queue<int> pendingClientRoomClearTerminals = new Queue<int>();'
$parts += 'private void NoteClientRoomClearTerminal(int id, bool silent) { }'
$parts += 'private void ApplyPendingClientRoomClearTerminal() { }'
$parts += 'private void DrainPendingClientRoomClearTerminals() { pendingClientRoomClearTerminals.Clear(); }'
$parts += (Select-Member $mod 'DrainPendingEnemySpawns').ToString()
$spawn = Select-Member $mod 'MaterializeEnemySpawn'
$parts += $spawn.ToString().Substring(0, $spawn.Body.SpanStart - $spawn.SpanStart) + '{ RecordBirth(id, spawnReceivedAt); return true; }'
$settlement = @((Select-Member (Read-Members 'Scoreboard') 'TickSettlement').DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'IsClient' -and
    $_.Statement.ToString().Contains('MsgFinalStatsReady')
})
$ack = @((Select-Member $mod 'HandleWorldPacket').DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'type == MsgProjectileContactAck'
})
if ($settlement.Count -ne 1 -or $ack.Count -ne 1) { throw 'Product settlement or ACK branch missing' }
$parts += 'private void TickClientSettlement(float dt) ' + $settlement[0].Statement.ToString()
$parts += 'private void AcceptContactAck(byte[] data) { ' + $ack[0].Statement.ToString() + ' }'
if ($NegativeControl -eq 'cold-full-only') {
    $pattern = '\(full \|\| \(data\[EtgMultiplayerHeartStorageWire.StorageRecordsOffset\] == mySlot\s*&& coldHeartWithdrawals.Count > 0\)\)'
    $matched = @($parts | Where-Object { $_ -match $pattern })
    if ($matched.Count -ne 1) { throw 'Cold recovery mutation target missing' }
    $parts = @($parts | ForEach-Object { $_ -replace $pattern, 'full' })
}
$compiled = Join-Path $run.Scratch 'Product.cs'
$exe = Join-Path $run.Scratch 'PendingLifetimes.exe'
[IO.File]::WriteAllText($compiled, "using System; using System.Collections.Generic; namespace EtgMultiplayer { internal partial class EtgMultiplayerPlugin {`n" + ($parts -join "`n") + "`n} }")
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$result = Invoke-OfflineFixtureProcess $run $compiler @('-nologo', '-utf8output', '-langversion:5', '-optimize+', "-out:$exe", $compiled,
    (Join-Path $source 'EtgMultiplayerDoorLockWire.cs'), (Join-Path $source 'EtgMultiplayerHeartStorageWire.cs'),
    (Join-Path $source 'EtgMultiplayerWorkScheduler.cs'),
    (Join-Path $PSScriptRoot 'PendingLifetimes2105Tests.cs')) 'compile'
if ($result.ExitCode -ne 0) { throw $result.Text }
$result = Invoke-OfflineFixtureProcess $run $exe @() 'test'
Write-Output $result.Text
Remove-OfflineFixtureScratch $run
if ($result.ExitCode -ne 0) { throw 'B5 lifecycle fixture failed.' }
