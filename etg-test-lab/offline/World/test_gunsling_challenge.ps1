#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$repo = Join-Path $PSScriptRoot '../../..'
. (Join-Path $repo 'tools/test_input_index.ps1')
$fixture = Join-Path $PSScriptRoot 'GunslingChallengeTests.cs'
$roomIndex = New-TestInputIndex -SourceFiles (Join-Path $PSScriptRoot '../Session/RoomAdmissionTests.cs')
$boundary = [IO.File]::ReadAllText($fixture) + "`n" + (Get-TestMember -Index $roomIndex -Id 'T:IntVector2').Source
$inputs = @(
    @{ Path = $fixture; Text = $boundary }
    foreach ($unit in 'World/NpcCoopFixes','World/NpcCoopRules','World/NpcGunslingChallenge',
            'World/NpcGunslingTaskRecovery','World/Rooms','World/NetworkRoomApplyLedgerCore',
            'World/ChallengeRooms','World/ChallengeSnapshotClockCore','Networking/ChallengeRoomWire',
            'Networking/Protocol','Session/ModSessionFloorBridge') {
        $domain, $name = $unit.Split('/')
        $path = (Get-TestInputPlainItem (Join-Path $repo "src/$domain/EtgMultiplayer$name.cs")).FullName
        @{ Path = $path; Text = [IO.File]::ReadAllText($path) }
    }
)
$index = New-TestInputIndex -VirtualSource $inputs
$owner = 'EtgMultiplayer.EtgMultiplayerPlugin'
$tick = (Get-TestMember -Index $index -TypeName $owner -Kind Method -Name TickActiveNetworkChallengeRooms).Node
$branches = $tick.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] }
$hostEnd = @($branches | Where-Object { $_.Condition.ToString().Contains('GunslingKingTemporary') })
$profile = @($branches | Where-Object { $_.ToString().Contains('ChallengeRoomWire.OwnerProfile') })
if ($hostEnd.Count -ne 1 -or $profile.Count -ne 1) { throw 'Missing or ambiguous challenge lifecycle branch' }
$source = @(
    $boundary
    'namespace EtgMultiplayer {'
    foreach ($type in 'NpcCoopRules','NetworkRoomApplyLedgerCore','ChallengeSnapshotClockCore') {
        (Get-TestMember -Index $index -Id "T:EtgMultiplayer.$type").Source
    }
    'static class WireProtocol {'
    (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.WireProtocol.Magic').Source
    '} static class ChallengeRoomWire {'
    foreach ($member in 'F:Message','F:OwnerProfile','T:NativeBytes') {
        $kind, $name = $member.Split(':')
        (Get-TestMember -Index $index -Id "${kind}:EtgMultiplayer.ChallengeRoomWire.$name").Source
    }
    foreach ($name in 'Write16','Write32','WriteEvent') {
        (Get-TestMember -Index $index -TypeName EtgMultiplayer.ChallengeRoomWire -Kind Method -Name $name).Source
    }
    '} public partial class EtgMultiplayerPlugin {'
    foreach ($name in 'NetworkRoom','ClientRoomClearWitness','ClientRoomClearBirthStamp','NpcGunslingTargetRoomCore',
            'NpcGunslingPhase','NpcGunslingTask') {
        (Get-TestMember -Index $index -Id "T:$owner.$name").Source
    }
    foreach ($name in 'NpcGunslingCheckTalkDoer','npcGunslingTargetRoom','networkRooms','networkRoomLedger',
            'roomPageOffsets','roomPageDepth','RoomRecordSize','TimedWavePending','remoteEntryDoorRevisions','clientRoomClearWitnesses',
            'clientRoomClearEnemyRooms','pendingClientRoomClearBirths','npcGunslingTasks') {
        (Get-TestMember -Index $index -Id "F:$owner.$name").Source
    }
    (Get-TestMember -Index $index -Id "P:$owner.localNpcGunslingTarget").Source
    foreach ($name in 'NetworkRoomKey','HandleRoomState','GetClientRoomClearWitness','RoomCombatPending','ConsumeClientRoomClear',
            'NoteClientRoomClearBirth','NoteClientRoomClearTerminal','CaptureClientRoomClearBirth',
            'ResolveClientRoomClearBirth','AdvanceRoomClearBirthSequence','SetRemoteEntryDoorSealed',
            'ClientHasNoActiveEnemies','IsRoomExploredByParty','NpcGunslingCheckRoomPrefix','EvaluateGunslingTargetRoom',
            'NpcGunslingChallengeEntered','NpcGunslingLateUpdatePrefix','IsGunslingCombatCleared',
            'IsNpcGunslingAction','FindNpcGunslingTask','NpcGunslingTaskEntered','NpcGunslingTaskResolved') {
        (Get-TestMember -Index $index -TypeName $owner -Kind Method -Name $name).Source
    }
    'void TickHost(ChallengeManager root) {'
    $hostEnd[0].ToString()
    '} int SendProfile() { GameManager manager = GameManager.Instance; challengeRoomCache.challengeProfileTimer = 0; profilePacket = null;'
    $profile[0].ToString()
    'return BitConverter.ToInt32(profilePacket, 28); } } }'
) -join "`n"
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/nowarn:0649'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
