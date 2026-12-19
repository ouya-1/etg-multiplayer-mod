#requires -Version 7.0
# Scoped extraction of the already-offline entry-seal and run-reset contracts.
# This does not execute the historical wrapper, full Live fixture or Round2Audit.Main.
$ErrorActionPreference='Stop'
$src=Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
$opt=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Member([string]$file,[string]$name){
    $full=Join-Path $src $file
    $root=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($full),$opt).GetRoot()
    $m=@($root.DescendantNodes() | Where-Object { $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and
        ($_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name) })
    if($m.Count -ne 1){throw "Expected one current member $file/$name"}
    $m[0].ToString()
}
$guard=Member 'World/EtgMultiplayerRooms.cs' RemoteEntrySealGuard
$mag='Gameplay/ItemsAndOther/Economy/EtgMultiplayerMagnificence.cs'
$reset=@(foreach($n in 'ResetMagnificenceRun','ClearMagnificenceLocalLedger','NextMagnificenceId'){Member $mag $n}) -join [Environment]::NewLine
$fixture=@"
using System;
namespace OfflineRound2 {
public sealed class EtgMultiplayerPlugin {
    public enum RoomEventTriggerAction { SEAL_ROOM, BECOME_TERRIFYING_AND_DARK }
    public sealed class RoomHandler { public string GetRoomName(){return "fixture";} }
    sealed class PlayerController { internal RoomHandler CurrentRoom, Footprint; internal bool Living=true; }
    sealed class GameManager { internal static GameManager Instance; internal PlayerController PrimaryPlayer; }
    static EtgMultiplayerPlugin Instance;
    bool remoteEntry; int doorIntents, published, mirrored, broadcasts;
    bool IsSyntheticRemoteRoomEvent(){return remoteEntry;}
    bool IsLivingLocalRoomOccupant(PlayerController p){return p!=null && p.Living;}
    static RoomHandler SampleRoomFootprint(PlayerController p){return p.Footprint;}
    RoomHandler ResolveFootprintRoom(RoomHandler p,object hints){return p;}
    void SetRemoteEntryDoorSealed(RoomHandler room,bool sealedDoor){if(sealedDoor)doorIntents++;}
    void PublishNetworkRoom(RoomHandler room){published++;}
    void LogBoth(string value){}
    $guard
    const int MagnificenceSlots=5;
    readonly float[] magnificenceAcceptedSum=new float[MagnificenceSlots];
    readonly int[] magnificenceAcceptedLedger=new int[MagnificenceSlots];
    string magnificenceResetReason;
    float magnificenceItem,magnificenceGenerated;
    int magnificencePickupsApplied,magnificenceRevision,magnificenceFloor,magnificenceResets;
    byte magnificenceRunEpoch,magnificenceAdoptedEpoch;
    bool magnificenceRunActive,magnificenceHaveState,magnificenceStateDirty,IsClient,sessionStarted;
    int myFloor,hostFloorCounter;
    sealed class LocalLedger { internal float magnificenceLocalSum; internal int magnificenceLocalSeq,magnificenceLocalLastPickupId; internal byte magnificenceLocalLedger; }
    readonly LocalLedger magnificenceLocalState=new LocalLedger();
    void BroadcastMagnificenceState(){broadcasts++;}
    void MirrorMagnificenceToNative(){mirrored++;}
    $reset
    static int checks;
    static void Check(bool b,string label){if(!b)throw new Exception(label);checks++;}
    public static int RunPure(){
        var room=new RoomHandler();
        Check(RemoteEntrySealGuard(room,RoomEventTriggerAction.SEAL_ROOM),"no plug-in preserves native entry");
        var a=Instance=new EtgMultiplayerPlugin();
        Check(RemoteEntrySealGuard(room,RoomEventTriggerAction.SEAL_ROOM),"ordinary native entry");
        a.remoteEntry=true;
        Check(!RemoteEntrySealGuard(room,RoomEventTriggerAction.SEAL_ROOM) && a.doorIntents==1 && a.published==1,"remote entry suppresses seal only");
        Check(RemoteEntrySealGuard(room,RoomEventTriggerAction.BECOME_TERRIFYING_AND_DARK) && a.doorIntents==1,"other actions remain active");
        var player=new PlayerController{CurrentRoom=room,Footprint=room};
        GameManager.Instance=new GameManager{PrimaryPlayer=player};
        Check(RemoteEntrySealGuard(room,RoomEventTriggerAction.SEAL_ROOM) && a.published==1,"living occupant keeps native seal");
        player.Footprint=new RoomHandler();
        Check(!RemoteEntrySealGuard(room,RoomEventTriggerAction.SEAL_ROOM) && a.published==2,"wrong footprint cannot authorize seal");
        player.Footprint=room;player.Living=false;
        Check(!RemoteEntrySealGuard(room,RoomEventTriggerAction.SEAL_ROOM) && a.published==3,"dead occupant cannot authorize seal");
        a.magnificenceItem=5f;a.magnificenceGenerated=2f;a.magnificenceAcceptedSum[2]=9f;a.magnificenceAcceptedLedger[2]=7;
        a.hostFloorCounter=3;a.ResetMagnificenceRun("session ended");
        Check(!a.magnificenceRunActive && a.broadcasts==0 && a.magnificenceFloor==3,"idle reset disarms without publish");
        Check(a.magnificenceItem==0 && a.magnificenceGenerated==0 && a.magnificenceAcceptedSum[2]==0 && a.magnificenceAcceptedLedger[2]==0,"new accounting ledger");
        a.sessionStarted=true;a.magnificenceRunEpoch=255;a.ResetMagnificenceRun("new session");
        Check(a.magnificenceRunActive && a.magnificenceRunEpoch==1 && a.magnificenceRevision==1 && a.broadcasts==1,"host restart publishes new epoch");
        var c=new EtgMultiplayerPlugin{IsClient=true,sessionStarted=true,magnificenceAdoptedEpoch=4,magnificenceHaveState=true,myFloor=8};
        c.magnificenceLocalState.magnificenceLocalLedger=255;c.magnificenceLocalState.magnificenceLocalSeq=9;
        c.ResetMagnificenceRun("client reset");
        Check(c.magnificenceAdoptedEpoch==0 && !c.magnificenceHaveState && c.broadcasts==0 && c.magnificenceFloor==8,"client awaits host");
        Check(c.magnificenceLocalState.magnificenceLocalLedger==1 && c.magnificenceLocalState.magnificenceLocalSeq==0
            && a.mirrored==2 && c.mirrored==1,"reset exactly once per invocation, isolated");
        return checks;
    }
}
}
"@
Add-Type -TypeDefinition $fixture -Language CSharp -CompilerOptions '/langversion:5','/nowarn:0649,0414'
$checks=[OfflineRound2.EtgMultiplayerPlugin]::RunPure()
"PASS Round2 offline projection checks=$checks (room-entry seal and magnificence reset only; Round2Audit.Main not executed)"
