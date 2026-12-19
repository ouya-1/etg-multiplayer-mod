#requires -Version 7.0
# Extend the native stand-ins from F3 without replacing any product predicates or its checks.
# Run in a fresh pwsh; both fixtures compile C# 5 in memory.
$ErrorActionPreference = 'Stop'
# Reuse F3's unique recursive lookup of MapTeleportAdmissionRules and its compiled type.
. (Join-Path $PSScriptRoot '../World/test_plan_2359_f3_map_teleport.ps1')
$type = [EtgMultiplayer.EtgMultiplayerPlugin]
$flags = [Reflection.BindingFlags]'Public,NonPublic,Instance,Static'
$wireRevision = [byte]$type.GetField('ProtocolRevision',$flags).GetRawConstantValue()
$script:admissionChecks = 0
function Assert-Admission([bool]$Ok,[string]$Label) {
    if (!$Ok) { throw "FAIL $Label" }
    $script:admissionChecks++
    "PASS $Label"
}
function Invoke-AdmissionFixture([string]$Name,$Target,[object[]]$Arguments=@()) {
    $type.GetMethod($Name,$flags).Invoke($Target,$Arguments)
}
function Read-Fixture($Target,[string]$Name) {
    if ($Name -in "mapTeleportGranted","mapTeleportBlocked") { $Target = $type.GetField("mapTeleportTail",$flags).GetValue($Target) }
    ,$Target.GetType().GetField($Name,$flags).GetValue($Target)
}
function Host-Reason($HostPlugin,[single]$RoomX,[single]$RoomY,[bool]$Granted) {
    $actual = Invoke-AdmissionFixture HostAllows $HostPlugin @($RoomX,$RoomY)
    $packets = Read-Fixture $HostPlugin sent
    $reply = $packets[$packets.Count-1]
    [uint32]$txn=0; [byte]$value=0; [byte]$reason=0
    if ($actual -ne $Granted -or $reply.Length -ne 16 -or $reply[4] -ne 0xA3 -or
        ![EtgMultiplayer.MapTeleportWire]::ReadVerdict($reply,$wireRevision,[ref]$txn,[ref]$value,[ref]$reason) -or
        $txn -ne 3) { throw 'Invalid production A3 reply' }
    $reason
}

function Start-Tutorial([string]$RoomName,[bool]$AllSame) {
    $plugin = Invoke-AdmissionFixture New $null @($true)
    (Read-Fixture $plugin gm).InTutorial = $true
    $room = Read-Fixture $plugin shop
    $room.RevealedOnMap = $true
    $room.name = $RoomName
    $room.door = 'Sealed'
    (Read-Fixture $plugin one).CurrentRoom = $room
    if ($AllSame) { (Read-Fixture $plugin two).CurrentRoom = $room }
    $plugin
}
$plugin=Start-Tutorial 'tutorial_room_0065_TELEPORTER' $true
$null=Invoke-AdmissionFixture Click $plugin
Assert-Admission ((Read-Fixture $plugin sent).Count -eq 1) 'case-insensitive exact tutorial target, all local players in room: inactive pad may dispatch'
$null=Invoke-AdmissionFixture Grant $plugin @([uint32]1)
Assert-Admission ((Read-Fixture $plugin one).dispatches -eq 1 -and (Read-Fixture $plugin two).dispatches -eq 1) 'approved tutorial request repeats full preflight and dispatches both'
$plugin=Start-Tutorial 'Tutorial_Room_0065_teleporter' $false
$null=Invoke-AdmissionFixture Click $plugin
Assert-Admission ((Read-Fixture $plugin sent).Count -eq 0) 'one local traveller outside the target prevents tutorial activation exception'
$plugin=Start-Tutorial 'Tutorial_Room_0065_teleporter_other' $true
$null=Invoke-AdmissionFixture Click $plugin
Assert-Admission ((Read-Fixture $plugin sent).Count -eq 0) 'different tutorial room name cannot bypass native rules'
$plugin=Start-Tutorial 'Tutorial_Room_0065_teleporter' $true
$null=(Read-Fixture $plugin map).RoomToTeleportMap.Remove((Read-Fixture $plugin shop))
$null=Invoke-AdmissionFixture Click $plugin
Assert-Admission ((Read-Fixture $plugin sent).Count -eq 0) 'tutorial bypass still requires a registered icon'
$plugin=Start-Tutorial 'Tutorial_Room_0065_teleporter' $true
(Read-Fixture $plugin shop).hierarchyParent.child = $null
$null=Invoke-AdmissionFixture Click $plugin
Assert-Admission ((Read-Fixture $plugin sent).Count -eq 0) 'tutorial bypass still requires an actual pad'

$plugin=Invoke-AdmissionFixture Requested $null
$packets=Read-Fixture $plugin sent
Assert-Admission ($packets[0].Length -eq 32 -and $packets[0][4] -eq 0xA2 -and
    (Invoke-AdmissionFixture SentRequest $plugin @([int]0,[uint32]1))) 'real selection emits A2 32B with exact base and transaction'
(Read-Fixture $plugin shop).door='Sealed'
$null=Invoke-AdmissionFixture Grant $plugin @([uint32]1)
Assert-Admission ((Read-Fixture $plugin mapTeleportGranted) -eq 1 -and (Read-Fixture $plugin mapTeleportBlocked) -eq 1 -and
    (Read-Fixture $plugin one).dispatches -eq 0 -and (Read-Fixture $plugin two).dispatches -eq 0) 'sealed native door after selection blocks both local players at grant'
$plugin=Invoke-AdmissionFixture Requested $null
(Read-Fixture $plugin two).IsInCombat=$true
$null=Invoke-AdmissionFixture Grant $plugin @([uint32]1)
Assert-Admission ((Read-Fixture $plugin mapTeleportBlocked) -eq 1 -and
    (Read-Fixture $plugin one).dispatches -eq 0 -and (Read-Fixture $plugin two).dispatches -eq 0) 'one failing party member prevents any dispatch'

$plugin=Invoke-AdmissionFixture New $null @($false)
$type.GetField('HasManualPeer',$flags).SetValue($plugin,$false)
$room=Read-Fixture $plugin shop
Assert-Admission (!$room.RevealedOnMap -and !$room.TeleportersActive -and (Host-Reason $plugin 91 43 $true) -eq 0) 'A3 16B host grant does not consult local fog or pad'
$room.IsSealed=$true
Assert-Admission ((Host-Reason $plugin 91 43 $false) -eq 1) 'host rejects sealed room'
$room.IsSealed=$false; $room.combat=$true
Assert-Admission ((Host-Reason $plugin 91 43 $false) -eq 1) 'host rejects RoomClear enemies'
$room.combat=$false; $room.door='Sealed'
Assert-Admission ((Host-Reason $plugin 91 43 $false) -eq 1) 'host rejects native exit denial'
$room.door='Open'
$duplicate=[Dungeonator.RoomHandler]::new()
$duplicate.area.basePosition=$room.area.basePosition
(Read-Fixture $plugin gm).Dungeon.data.rooms.Add($duplicate)
Assert-Admission ((Host-Reason $plugin 91 43 $false) -eq 1) 'two matching room origins reject instead of using the first room'
$point=$room.area.basePosition; $point.x=-100000; $point.y=100000; $room.area.basePosition=$point
Assert-Admission ((Host-Reason $plugin -100000 100000 $true) -eq 0 -and (Host-Reason $plugin -100001 100000 $false) -eq 2 -and
    (Host-Reason $plugin -100000 100001 $false) -eq 2) 'host base-cell bounds include both signed endpoints only'
Assert-Admission ((Host-Reason $plugin 91 43.5 $false) -eq 2 -and (Host-Reason $plugin 92 43 $false) -eq 1) 'fractional cell is malformed; neighbouring integer cell is unknown'

$benchmark=@'
using System;
public static class Stage23AdmissionAllocation {
    static int Loop(Func<bool,bool,bool,bool> client, Func<bool,bool,bool> host,
        Func<float,float,bool> coords, int count) {
        int accepted=0;
        for(int i=0;i<count;i++) {
            bool direct=(i&1)==0;
            if(client(direct,true,false)&&host(true,direct)&&coords(i,43f)) accepted++;
        }
        return accepted;
    }
    public static long Measure(Func<bool,bool,bool,bool> client, Func<bool,bool,bool> host, Func<float,float,bool> coords) {
        for(int i=0;i<8;i++) Loop(client,host,coords,8192);
        long before=GC.GetAllocatedBytesForCurrentThread();
        int accepted=Loop(client,host,coords,100000);
        long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
        if(accepted!=50000) throw new Exception("mixed admission decisions");
        return allocated;
    }
}
'@
Add-Type -TypeDefinition $benchmark -CompilerOptions '/langversion:5'
$rules=$type.Assembly.GetType('EtgMultiplayer.MapTeleportAdmissionRules',$true)
$client=$rules.GetMethod('CanDispatchTraveller',$flags).CreateDelegate([Func[bool,bool,bool,bool]])
$hostRule=$rules.GetMethod('CanGrantHostRoom',$flags).CreateDelegate([Func[bool,bool,bool]])
$coords=$rules.GetMethod('ValidHostCoordinates',$flags).CreateDelegate([Func[single,single,bool]])
$bytes=[Stage23AdmissionAllocation]::Measure($client,$hostRule,$coords)
Assert-Admission ($bytes -eq 0) "100000 warm pure admission iterations, allocated $bytes B"
"PASS #2430 MapTeleport admission: $admissionChecks checks (C# 5, in memory; F3 above)"
