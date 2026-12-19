#requires -Version 7.0
# Offline C#5. Compile the complete production dispatcher and real host forwarders.
# Instrument only the six downstream validators so ownership and call order are observable.
$ErrorActionPreference='Stop'
$src=Join-Path (([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))) src
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$c5=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Unit($file) {
    $paths=@(Get-ChildItem $src -File -Recurse -Filter $file)
    if($paths.Count -ne 1){throw "Missing/ambiguous: $file"}
    $str=[IO.File]::ReadAllText($paths[0].FullName)
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($str,$c5)
    if(@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count){throw "Not C#5: $file"}
    return $tree.GetRoot().Members[0]
}
function Member($owner,$name) {
    $hits=@($owner.Members|Where-Object {$_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name})
    if($hits.Count -ne 1){throw "Missing/ambiguous $($owner.Identifier).$name"}
    return $hits[0]
}
function Source($file,$type,$names) {
    $owner=Member (Unit $file) $type
    foreach($name in $names){(Member $owner $name).ToString()}
}
$ns=Unit EtgMultiplayerPacketValidation.cs
$service=Member $ns PacketValidationDispatcher
if($ns.Members.Count -ne 1 -or ($service.Modifiers.Text -join ' ') -cne 'internal static'){throw 'Dispatcher must be standalone'}
$hostSrc=Member (Unit EtgMultiplayerActiveEffectFeedback.cs) EtgMultiplayerPlugin
foreach($shim in 'PlayerPacketAccess','ActorPacketAccess','CombatPacketAccess','EconomyPacketAccess'){[void](Member $hostSrc $shim)}
# For a concrete integration path use the actual player-domain superhot cases.
$player=Member (Unit EtgMultiplayerPacketPlayer.cs) PacketPlayer
$realMethod=Member $player TryValidate
$switch=$realMethod.Body.Statements[0]
$sections=@($switch.Sections|Where-Object {$_.Labels.Value -and $_.Labels.Value.ToString() -ceq 'Port.MsgSuperhotReport'})
if($sections.Count -ne 1){$sections=@($switch.Sections|Where-Object {($_.Labels|ForEach-Object ToString) -ccontains 'case Port.MsgSuperhotReport:'})}
if($sections.Count -ne 1){throw 'Expected canonical grouped superhot cases'}
$actualCases=$sections[0].ToString()
# Keep the real World entry, including its guards and PacketSlice reads. Isolate one
# grouped production case and the no-owner default; only the synthetic 0..6 cases
# record which validator the dispatcher called, as in the other five domains.
$worldNs=Unit EtgMultiplayerPacketWorld.cs
$world=Member $worldNs WorldPacketShapePolicy
$entry=Member $world TryValidate
$sw=@($entry.Body.Statements | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchStatementSyntax]})
if($sw.Count -ne 1){throw 'Expected one world dispatch switch'}
$sw=$sw[0]
$floor=@($sw.Sections | Where-Object {($_.Labels | ForEach-Object ToString) -join ',' -ceq 'case Port.MsgFloorReady:,case Port.MsgRoomSeal:'})
$otherwise=@($sw.Sections | Where-Object {($_.Labels | ForEach-Object ToString) -ccontains 'default:'})
if($floor.Count -ne 1 -or $otherwise.Count -ne 1){throw 'Missing or ambiguous grouped world cases or default'}
$probe=[Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseStatement(
    'switch(opcode){case 0:case 1:case 2:case 3:case 4:case 5:case 6:return EtgMultiplayerPlugin.Route(4,data,offset,length,opcode,entry,out valid);}').Sections[0]
$cases=[Activator]::CreateInstance($sw.Sections.GetType()).Add($probe).Add($floor[0]).Add($otherwise[0])
$body=$entry.Body.WithStatements($entry.Body.Statements.Replace($sw,$sw.WithSections($cases)))
$members=[Activator]::CreateInstance($world.Members.GetType())
$projectedWorld=$world.WithMembers($members.Add($entry.WithBody($body)))
$worldSource=$worldNs.WithMembers($members.Add($projectedWorld)).ToString()
$code=@(
    'using System;'
    $ns.ToString()
    (Unit EtgMultiplayerPlayerPacketRules.cs).ToString()
    $worldSource
    'namespace EtgMultiplayer {'
    (Member (Unit EtgMultiplayerPacketSlice.cs) PacketSlice).ToString()
    'internal static class PacketInput {'
    Source EtgMultiplayerPacketInput.cs PacketInput Slice
    '}'
    'internal static class WireProtocol {'
    Source EtgMultiplayerProtocol.cs WireProtocol @('Magic','Revision','MaxInnerPayload','DatagramBudget','EnvelopeSize','MsgEnemyHitBatch')
    '} internal sealed class ParticipantIdentityFlow {'
    Source EtgMultiplayerIdentity.cs ParticipantIdentityFlow ProtocolRevision
    '} public partial class EtgMultiplayerPlugin {'
    Source EtgMultiplayerEnvironmentRequests.cs EtgMultiplayerPlugin @('PacketEntry','PacketWorld')
    Source EtgMultiplayerMod.cs EtgMultiplayerPlugin @('Magic','PacketSize','IsCompletePacket','MsgRoomSeal')
    Source EtgMultiplayerFloors.cs EtgMultiplayerPlugin MsgFloorReady
    'internal static class WorldPacketAccess {'
    $worldPort=Member (Member (Unit EtgMultiplayerEnvironmentRequests.cs) EtgMultiplayerPlugin) WorldPacketAccess
    foreach($cn in 'PacketSize','MsgRoomSeal','MsgFloorReady'){(Member $worldPort $cn).ToString()}
    '}'
    Source EtgMultiplayerSessionAuthorityAccess.cs EtgMultiplayerPlugin ProtocolRevision
    Source EtgMultiplayerBosses.cs EtgMultiplayerPlugin BossRecordSize
    Source EtgMultiplayerRooms.cs EtgMultiplayerPlugin RoomRecordSize
    Source EtgMultiplayerCombat.cs EtgMultiplayerPlugin @('StatsRecordSize','StatsMaxRecordsPerPacket','StatsCardSize','StatsSharesSize','StatsMaxShares','StatsShareSize','StatsCardItemsSize','StatsMaxCardItems','StatsCardItemsTextBytes','StatsCardResourceBytes','IsFinite')
    Source EtgMultiplayerVitals.cs EtgMultiplayerPlugin @('VitalsRecordSize','VitalsEquipBytes')
    Source EtgMultiplayerSuperhot.cs EtgMultiplayerPlugin @('MsgSuperhotReport','MsgSuperhotState')
    'internal static class PlayerPacketAccess {'
    foreach($cn in 'MsgSuperhotReport','MsgSuperhotState','PacketSize'){(Member (Member $hostSrc PlayerPacketAccess) $cn).ToString()}
    '}'
    (Member $hostSrc PacketValidationValues).ToString()
    foreach($name in 'IsCompletePacket','IsCompletePacketCore','TryReadPacketOpcode','TryValidatePacketRange','TryValidatePacketShape','IsCompleteProjectileRemoveRange'){
        (Member $hostSrc $name).ToString()
    }
@'
    // The test double can claim an opcode but report false; further dispatch is a failure.
    internal static int seen, calls, lastOffset, lastLength;
    internal static PacketEntry mode;
    internal static bool Route(int n,byte[] data,int at,int len,byte op,PacketEntry e,out bool valid) {
        seen=seen*10+n;calls++;mode=e;lastOffset=at;lastLength=len;
        valid=(op==n && data[at+5]==1);
        return op==n;
    }
    private static int checks;
    private static void Check(bool yes,string message){if(!yes)throw new Exception(message);checks++;}
    private static void Put(byte[] d,int at,byte[] b){Buffer.BlockCopy(b,0,d,at,b.Length);}
    public static string Verify(){
        var a=new byte[24];var pad=new byte[54];int off=17;bool valid;byte op;
        Put(a,0,BitConverter.GetBytes(Magic));
        for(byte n=1;n<=6;n++)for(int okay=0;okay<=1;okay++){
            a[4]=n;a[5]=(byte)okay;Put(pad,off,a);int trace=0;for(int j=1;j<=n;j++)trace=trace*10+j;
            seen=calls=0;
            Check(IsCompletePacket(a)==(okay!=0)&&seen==trace&&calls==n&&mode==PacketEntry.Whole&&lastOffset==0&&lastLength==24,"whole owner");
            seen=calls=0;
            Check(IsCompletePacket(pad,off,24)==(okay!=0)&&seen==trace&&calls==n&&mode==PacketEntry.Slice&&lastOffset==off&&lastLength==24,"slice owner");
            seen=calls=0;
            Check(TryValidatePacketShape(pad,off,24,n,out valid)&&valid==(okay!=0)&&seen==trace&&calls==n&&mode==PacketEntry.Shape,"shape ownership");
        }
        a[4]=0;seen=calls=0;
        Check(!TryValidatePacketRange(a,0,24,out valid)&&!valid&&seen==123456,"unowned zero");
        a[4]=WireProtocol.MsgEnemyHitBatch;seen=calls=0;
        Check(!TryValidatePacketRange(a,0,24,out valid)&&!valid&&calls==0,"batch deferred before dispatch");
        Check(!TryReadPacketOpcode(null,0,8,out op)&&op==0,"null");
        Check(!TryReadPacketOpcode(pad,off,7,out op)&&!TryReadPacketOpcode(pad,-1,8,out op)&&!TryReadPacketOpcode(pad,off,100,out op),"bounds");
        a[0]^=1;Check(TryValidatePacketRange(a,0,24,out valid)&&!valid&&calls==0,"magic rejected before ownership");
        Put(pad,off+8,BitConverter.GetBytes((uint)1));pad[off+6]=1;pad[off+7]=ProtocolRevision;Put(pad,off+12,BitConverter.GetBytes(0.5f));
        Check(PlayerPacketRules.IsCompleteSuperhotPacket(pad,off,24,true,PacketSize),"finite");
        Put(pad,off+12,BitConverter.GetBytes(float.NaN));Check(!PlayerPacketRules.IsCompleteSuperhotPacket(pad,off,24,true,PacketSize),"nonfinite");
        pad[off+6]=1;pad[off+7]=0;Check(IsCompleteProjectileRemoveRange(pad,off,12),"flags clear");pad[off+7]=1;Check(!IsCompleteProjectileRemoveRange(pad,off,12),"flags set");
        // A real player packet, evaluated through its unchanged production case.
        a[0]^=1;a[4]=MsgSuperhotReport;a[6]=1;a[7]=ProtocolRevision;Put(a,8,BitConverter.GetBytes((uint)1));
        foreach(float v in new float[]{0f,0.5f,1f,-1f,2f,float.NaN,float.PositiveInfinity}){
            Put(a,12,BitConverter.GetBytes(v));Put(pad,off,a);bool good=v>=0f&&v<=1f;
            Check(IsCompletePacket(a)==good && IsCompletePacket(pad,off,24)==good && TryValidatePacketShape(pad,off,24,a[4],out valid)&&valid==good,"real player modes");
        }
        foreach(byte kind in new byte[]{MsgFloorReady,MsgRoomSeal})foreach(int length in new int[]{23,24,25}){
            byte[] world=new byte[length]; Put(world,0,BitConverter.GetBytes(Magic));world[4]=kind;Put(pad,off,world);
            bool good=length>=24;
            Check(IsCompletePacket(world)==good && IsCompletePacket(pad,off,length)==good &&
                TryValidatePacketShape(pad,off,length,kind,out valid) && valid==good,"world owner, all entry modes");
        }
        a[4]=6;a[5]=1;
        for(int i=0;i<1024;i++)IsCompletePacket(a);
        long before=GC.GetAllocatedBytesForCurrentThread();int accepted=0;
        for(int i=0;i<8192;i++)if(IsCompletePacket(a))accepted++;
        long delta=GC.GetAllocatedBytesForCurrentThread()-before;Check(accepted==8192&&delta==0,"hot allocations");
        return checks+" checks, 8192 warmed dispatches "+delta+" B";
    }
'@
    $domains='PacketPlayer','PacketActors','CombatPacketRules','PacketWorld','PacketEconomy','PacketSession'
    '}'
    for($i=0;$i -lt 6;$i++){
        if($i -eq 3){continue}
        $sig='EtgMultiplayerPlugin.PacketEntry e';$mode='e'
        if($i -eq 2){$sig='bool whole,bool shape';$mode='whole?EtgMultiplayerPlugin.PacketEntry.Whole:shape?EtgMultiplayerPlugin.PacketEntry.Shape:EtgMultiplayerPlugin.PacketEntry.Slice'}
        if($i -eq 0){
            $cases=$actualCases.Replace('Port.', 'EtgMultiplayerPlugin.PlayerPacketAccess.')
            "internal static class PacketPlayer {internal static bool TryValidate(byte[] data,int offset,int length,byte opcode,$sig,out bool valid){switch(opcode){$cases}return EtgMultiplayerPlugin.Route(1,data,offset,length,opcode,e,out valid);} }"
        } else {
            "internal static class $($domains[$i]) {internal static bool TryValidate(byte[] d,int o,int l,byte op,$sig,out bool v){return EtgMultiplayerPlugin.Route($($i+1),d,o,l,op,$mode,out v);} }"
        }
    }
    '}'
) -join [Environment]::NewLine
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+'
"T3-P3-W16-05 PASS: $([EtgMultiplayer.EtgMultiplayerPlugin]::Verify())"
