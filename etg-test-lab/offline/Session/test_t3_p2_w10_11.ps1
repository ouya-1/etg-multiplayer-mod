$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../../..'
. (Join-Path $root 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceFiles @(foreach ($path in @(
    'Gameplay/ItemsAndOther/Loot/EtgMultiplayerPlayerArmorDrop.cs',
    'Gameplay/ItemsAndOther/Coop/EtgMultiplayerVitals.cs',
    'Session/EtgMultiplayerModNetworkHeartbeat.cs',
    'Networking/EtgMultiplayerPlayerArmorDropWire.cs',
    'Networking/EtgMultiplayerProtocol.cs'
)) { Join-Path $root "src/$path" })
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
function Member([string]$id) { (Get-TestMember -Index $index -Id $id).Node }
$gate = Member "F:$plugin.armorDropSequenceGate"
$trigger = @($gate.Parent.Members | Where-Object { $_.Identifier.ValueText -ceq 'PlayerArmorDropTrigger' })
if ($trigger.Count -ne 1) { throw 'Expected one physical trigger' }
$wire = Member 'T:EtgMultiplayer.PlayerArmorDropWire'
$encode = foreach ($name in 'Message','Size','NativeWord','Build','Read') {
    $wire.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name }
}
$reset = (Member "M:$plugin.ResetVitalsSession").Body.Statements
$start = [array]::IndexOf([string[]]@($reset | ForEach-Object ToString),'hasReceivedVitals = false;')
if ($start -lt 0) { throw 'Missing vitals reset' }
$report = foreach ($name in 'vitalsSendTimer','ReportCountdown','RequestImmediateReport','TakeReportTick') {
    (Member "T:$plugin.LocalRecoveryVitalsCore").Members | Where-Object {
        $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
    }
}
$model = @"
using System;
using System.Reflection;
using System.Runtime.InteropServices;
$(Member 'T:EtgMultiplayer.ArmorDropSequenceGateCore')
$(Member 'T:EtgMultiplayer.PlayerArmorDropEvent')
static class WireProtocol { $(Member 'F:EtgMultiplayer.WireProtocol.Magic') }
static class PlayerArmorDropWire { $($encode -join [Environment]::NewLine) }
public class EtgMultiplayerPlugin {
    const byte ProtocolRevision = 255;
    $gate
    sealed class Peer { $(Member "F:$plugin.Peer.assignedSlot") $(Member "F:$plugin.Peer.armorDrops") }
    $($trigger[0])
    $(Member "M:$plugin.HandlePlayerArmorDropUplink(System.Byte[],${plugin}.Peer)")
    $(Member "M:$plugin.HandlePlayerArmorDrop(System.Byte[])")
    sealed class LocalRecoveryVitalsCore { $($report -join [Environment]::NewLine) }
    readonly LocalRecoveryVitalsCore localRecoveryVitals = new LocalRecoveryVitalsCore();
    bool hasReceivedVitals = true;
    float vitalsBroadcastTimer = 3;
    void Reset() { $($reset[$start..($start+3)] -join [Environment]::NewLine) }

    public struct Vector3 { public float x,y,z; }
    public class DebrisObject {
        public Vector3 position;
        public DebrisObject transform { get { return this; } }
        public float angularVelocity;
        public void Trigger(Vector3 force, float height, float spin) { angularVelocity=spin; }
    }
    public class GameObject { public PlayerController GetComponent<T>() { return GameManager.Instance.PrimaryPlayer; } }
    public enum PlayableCharacters { Soldier }
    public class PlayerController {
        public PlayableCharacters characterIdentity;
        public GameObject lostAllArmorAltVfx = new GameObject();
    }
    class GameManager {
        internal static GameManager Instance = new GameManager();
        internal PlayerController PrimaryPlayer = new PlayerController();
    }
    static class BraveResources { internal static object Load(string name) { return new GameObject(); } }
    static EtgMultiplayerPlugin Instance;
    bool LocalVitalsReady() { return true; }
    bool IsClient;
    byte mySlot = 1;
    int manualPeer = 42;
    byte[] sent;
    int broadcasts, replays;
    bool failReplay;
    PlayerArmorDropEvent replay;
    void SendWorldPacket(byte[] packet,int target) { Check(target==42,"wrong host"); sent=packet; }
    void BroadcastWorldPacket(byte[] packet) { sent=packet; broadcasts++; }
    void ReplayPlayerArmorDrop(PlayerArmorDropEvent value) {
        if (!IsClient) Check(sent!=null && PlayerArmorDropWire.Read(sent).Sequence==value.Sequence,"broadcast before replay");
        replays++;
        replay=value;
        if (failReplay) throw new InvalidOperationException();
    }
    static byte[] Packet(uint sequence,byte slot) {
        return PlayerArmorDropWire.Build(new PlayerArmorDropEvent { Sequence=sequence, Slot=slot },ProtocolRevision);
    }
    void Receive(uint sequence,byte slot) { HandlePlayerArmorDrop(Packet(sequence,slot)); }
    void Drop() {
        Instance=this;
        var player=GameManager.Instance.PrimaryPlayer;
        PlayerArmorDropTrigger(new DebrisObject(),new Vector3(),3,7,player.lostAllArmorAltVfx,player);
    }
    static int assertions;
    static void Check(bool ok,string message) { if(!ok)throw new Exception(message); assertions++; }
    const BindingFlags PrivateInstance=BindingFlags.NonPublic|BindingFlags.Instance;
    uint History() {
        object receiver=typeof(ArmorDropSequenceGateCore).GetField("downstream",PrivateInstance).GetValue(armorDropSequenceGate);
        return (uint)receiver.GetType().GetField("previous",PrivateInstance).GetValue(receiver);
    }
    public static int Run() {
        foreach (var owner in new[] { typeof(ArmorDropSequenceGateCore),typeof(ArmorDropSequenceGateCore.Receiver) }) {
            foreach (var field in owner.GetFields(PrivateInstance|BindingFlags.Public|BindingFlags.Static))
                Check(field.IsPrivate && !field.IsStatic,"shared or exposed sequence storage");
        }
        var client=new EtgMultiplayerPlugin { IsClient=true };
        var other=new EtgMultiplayerPlugin { IsClient=true };
        var host=new EtgMultiplayerPlugin();
        var first=new Peer { assignedSlot=1 };
        var second=new Peer { assignedSlot=2 };
        client.Drop();
        var local=PlayerArmorDropWire.Read(client.sent);
        Check(client.broadcasts==0 && local.Slot==1 && local.Sequence==1 && local.Alternate && local.Spin==7,"local event after trigger");
        host.Drop();
        Check(host.broadcasts==1 && PlayerArmorDropWire.Read(host.sent).Slot==0 && PlayerArmorDropWire.Read(host.sent).Sequence==1,"host event");
        host.HandlePlayerArmorDropUplink(client.sent,second);
        Check(host.broadcasts==1 && host.replays==0,"wrong seat");
        host.HandlePlayerArmorDropUplink(client.sent,first);
        Check(host.broadcasts==2 && host.replays==1 && host.replay.Sequence==2 && host.replay.Alternate && host.replay.Spin==7,"global relay sequence");
        host.HandlePlayerArmorDropUplink(client.sent,first);
        host.HandlePlayerArmorDropUplink(Packet(0x80000001u,1),first);
        host.HandlePlayerArmorDropUplink(Packet(uint.MaxValue,1),first);
        Check(host.broadcasts==2 && host.replays==1,"duplicate, half-range, stale");
        host.HandlePlayerArmorDropUplink(Packet(1,2),second);
        Check(host.replay.Sequence==3 && host.replay.Slot==2,"per-connection admission and rejected slot did not advance");
        host.HandlePlayerArmorDropUplink(Packet(uint.MaxValue,1),new Peer { assignedSlot=1 });
        Check(host.replay.Sequence==4,"replacement accepts first");
        host.failReplay=true;
        bool hostThrew=false;
        try { host.HandlePlayerArmorDropUplink(Packet(2,1),first); } catch(InvalidOperationException) { hostThrew=true; }
        host.HandlePlayerArmorDropUplink(Packet(2,1),first);
        Check(hostThrew && host.broadcasts==5 && host.replays==4,"throw cannot reopen relay");
        client.Receive(0xfffffffeu,1);
        client.Receive(0xfffffffeu,2); client.Receive(0xfffffffdu,2); client.Receive(0x7ffffffeu,2);
        Check(client.replays==0,"own seat recorded; duplicate, backward, half-range rejected");
        client.Receive(1,2); client.Receive(uint.MaxValue,2);
        Check(client.replays==1 && client.replay.Slot==2 && client.replay.Sequence==1,"forward wrap and late packet");
        client.Receive(0x80000000u,3);
        Check(client.replays==2,"maximum positive delta");
        other.Receive(10,2);
        Check(client.localRecoveryVitals.TakeReportTick(0f) && client.localRecoveryVitals.ReportCountdown>0f,"active timer");
        Check(client.History()==0x80000000u,"accepted history");
        client.Reset();
        Check(client.History()==0x80000000u,"reset preserves history");
        Check(!client.hasReceivedVitals && client.vitalsBroadcastTimer==0 && client.localRecoveryVitals.ReportCountdown==0,"vitals reset");
        other.Receive(10,2);
        Check(other.replays==1,"isolated reset");
        client.Receive(0x80000000u,2); client.Reset(); client.Receive(5,2);
        Check(client.replays==4,"same and lower first after reset");
        client.Drop();
        Check(PlayerArmorDropWire.Read(client.sent).Sequence==2,"reset retains outgoing");
        client.failReplay=true;
        bool threw=false;
        try { client.Receive(6,2); } catch(InvalidOperationException) { threw=true; }
        client.Receive(6,2);
        Check(threw && client.replays==5,"throw cannot reopen accepted event");
        typeof(ArmorDropSequenceGateCore).GetField("outgoing",PrivateInstance).SetValue(host.armorDropSequenceGate,uint.MaxValue);
        host.Drop();
        Check(PlayerArmorDropWire.Read(host.sent).Sequence==1,"skip zero");
        return assertions;
    }
}
"@
$types = Add-Type -TypeDefinition $model -CompilerOptions '/langversion:5','/checked+','/nowarn:0649' -PassThru
$entry = $types | Where-Object Name -ceq 'EtgMultiplayerPlugin'
$checks = $entry::Run()
"PASS ArmorDrop C#5 checks=$checks; real trigger body, codec, relay, receive and vitals reset; native=false"
