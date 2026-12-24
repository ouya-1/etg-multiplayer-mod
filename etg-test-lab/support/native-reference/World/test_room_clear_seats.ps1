#requires -Version 7.0
param([string]$NativeRoot = (Join-Path $PSScriptRoot '../../../../../decompiled'))
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../t3/Session/HighLockSources.ps1') (Join-Path $PSScriptRoot '../../../../src')
function NativeMethod([string]$unit, [string]$name) {
    $text = [IO.File]::ReadAllText((Join-Path $NativeRoot "$unit.cs"))
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $methods = @($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name })
    if ($methods.Count -ne 1) { throw "Ambiguous native input $unit.$name" }
    $methods[0]
}
$reward = (NativeMethod Dungeonator/RoomHandler HandleRoomClearReward).Body.Statements
$tick = Get-T3Member Rooms TickNetworkRooms
$notify = (Get-T3Statement $tick 'gm.PrimaryPlayer.OnRoomCleared();').Ancestors() |
    Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] } | Select-Object -First 1
$source = @(
    [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RoomClearSeatTests.cs'))
    'namespace EtgMultiplayer {'
    'public partial class RoomHandler {'
    (NativeMethod Dungeonator/RoomHandler NotifyPlayerRoomCleared).ToString()
    (NativeMethod Dungeonator/RoomHandler HasActiveEnemies).ToString()
    (NativeMethod Dungeonator/RoomHandler DeregisterEnemy).ToString()
    (NativeMethod Dungeonator/RoomHandler HandleTimedReinforcementLayer).ToString()
    'public void HandleRoomClearReward() {'
    $reward[0].ToString()
    $reward[1].ToString()
    'rewards++; } }'
    'public partial class PlayerController {'
    (NativeMethod PlayerController OnRoomCleared).ToString()
    '} public partial class PlayerItem {'
    (NativeMethod PlayerItem ClearedRoom).ToString()
    '} partial class SpawnItemOnRoomClearItem {'
    (NativeMethod SpawnItemOnRoomClearItem RoomCleared).ToString()
    '}'
    Get-T3Members NetworkRoomApplyLedgerCore NetworkRoomApplyLedgerCore ''
    'public partial class EtgMultiplayerPlugin {'
    Get-T3Members Rooms 'HostRoomClear hostRoomClears BeginRoomClearCombat SettleRoomClearSeats FinishRoomClear SettlePendingRoomClear notifyingRoomClear
        NetworkRoom ClientRoomClearWitness ClientRoomClearBirthStamp networkRooms networkRoomLedger
        roomPageOffsets roomPageDepth RoomRecordSize TimedWavePending NetworkRoomKey clientRoomClearWitnesses
        clientRoomClearEnemyRooms pendingClientRoomClearBirths remoteEntryDoorRevisions
        HandleRoomState GetClientRoomClearWitness RoomCombatPending ConsumeClientRoomClear NoteClientRoomClearBirth
        NoteClientRoomClearTerminal CaptureClientRoomClearBirth ResolveClientRoomClearBirth AdvanceRoomClearBirthSequence'
    Get-T3Members RoomAdmission IsLivingLocalRoomOccupant
    Get-T3Members WorldLoot 'OwnerRoomClear recentOwnerClears ClientWorldRewardGuard RecordRoomClearOwners PassiveClearDrop SpawnOwnerRoomClearDrop'
    'void Tick() { var gm = GameManager.Instance; var room = target; int roomKey = Key; NetworkRoom state = networkRooms[roomKey];'
    Get-T3Statements $tick 'var:cleared'
    'if (' + $notify.Condition.ToString() + ') ' + $notify.Statement.ToString()
    '}'
    '} }'
) -join "`n"
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/nowarn:0649'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
