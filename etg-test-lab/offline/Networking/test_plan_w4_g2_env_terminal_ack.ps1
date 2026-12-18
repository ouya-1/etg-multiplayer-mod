$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$source = & (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source (Join-Path $PSScriptRoot '../../../src') -Domain Environment
foreach ($gate in @('if (done) ConfirmEnvironmentApplied(packet);','if (old.terminalApplied && revision == old.revision',
    'if (terminal && AllTerminalPeersApplied(state)) continue;', 'terminal && state.publishedAudience != environmentState.terminalAudience',
    'Array.Clear(environmentState.terminalPeers, 0, environmentState.terminalPeers.Length);','entry.owner != connection || entry.binding != connection.originBinding',
    'packet[25] == 0 && packet[24] == EnvironmentAppliedReceipt')) {
    if (!$source.Contains($gate)) { throw "Missing integration: $gate" }
}
# Exercise production receipt methods in memory with stand-ins for Unity and transport.
$start = $source.IndexOf('private const byte EnvironmentAppliedReceipt')
$fieldEnd = $source.IndexOf('private const float TrapIndexRefreshSeconds', $start)
$methods = $source.IndexOf('internal sealed class EnvironmentReceipts', $fieldEnd)
$end = $source.IndexOf('private void HandleEnvironmentRequest(', $methods)
$logic = $source.Substring($start, $fieldEnd - $start) + $source.Substring($methods, $end - $methods)
$rules = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerEnvironmentRefactorRules.cs')
$holder = [IO.File]::ReadAllText((Resolve-EtgmSrc 'EtgMultiplayerEnvironmentState.cs'))
function ReceiptMember([string]$pattern) {
    $hit=[regex]::Matches($holder,$pattern)
    if($hit.Count -ne 1){throw "Missing/ambiguous receipt state member: $pattern"}
    $hit[0].Value
}
$qFields=@(ReceiptMember 'private uint terminalAudience;'; ReceiptMember 'internal uint TerminalAudience \{[^\r\n]+\}'; ReceiptMember 'internal void TerminalPeerChanged\(\) \{[^\r\n]+\}') -join [char]10
$hFields=@(ReceiptMember 'internal readonly EtgMultiplayerPlugin\.EnvironmentReceipts\[\] terminalPeers\s*=\s*new EtgMultiplayerPlugin\.EnvironmentReceipts\[[^\]]+\];'; ReceiptMember 'internal uint terminalAudience \{[^\r\n]+\}') -join [char]10
$hFields=$hFields.Replace('EtgMultiplayerPlugin.EnvironmentReceipts','EnvironmentReceipts')
Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using PeerHandle = System.Int32;
using EtgMultiplayer;
$rules
public class ReceiptTest {
    const byte MaxPeers=3, EnvironmentMinor=1, EnvironmentMajor=2, EnvironmentObject=3,
        EnvironmentColumn=12, EnvironmentPedestal=24, EnvironmentChest=5, EnvironmentTrap=6,
        EnvironmentBroken=1, EnvironmentOpened=3, EnvironmentTriggered=5,
        EnvironmentChestMimicTransformed=12, EnvironmentChestFuseExploded=11,
        EnvironmentPacketSize=40, ProtocolRevision=255, MsgEnvironmentState=125;
    const int PeerTimeout=10, manualPeer=1;
    const uint Magic=123;
    bool IsClient=true, HasManualPeer=true;
    byte mySlot=1;
    internal class Peer { public int assignedSlot; public float lastRx=0; public uint originBinding=1;
        public Guid admissionAttempt=Guid.NewGuid(); public bool recoveryRequired=false, hostResumeRequired=false; }
    class EnvironmentState { public byte kind=1,lastStatus=1; public int id; public uint revision=1;
        public bool terminalTrigger=false,terminalApplied=false; }
    Dictionary<int,Peer> peers=new Dictionary<int,Peer>();
    class QueueProjection { $qFields }
    class EnvironmentHolder {
        $hFields
        internal readonly QueueProjection replayQueue=new QueueProjection();
        internal readonly Dictionary<int,EnvironmentState> environmentStates=new Dictionary<int,EnvironmentState>();
    }
    readonly EnvironmentHolder environmentState=new EnvironmentHolder();
    Dictionary<int,EnvironmentState> environmentStates { get { return environmentState.environmentStates; } }
    uint terminalAudience { get { return environmentState.terminalAudience; } }
    EnvironmentReceipts[] terminalPeers { get { return environmentState.terminalPeers; } }
    static class ProjectileWire { public static void WriteUInt32(byte[] b,int i,uint v) { BitConverter.GetBytes(v).CopyTo(b,i); } }
    bool PeerSendable(int id){return true;}
    bool ClientRecoveryEnvironmentHeld(){return false;}
    byte[] sent;
    void SendWorldPacket(byte[] b,int peer){sent=b;}
    $logic
    void Check(bool ok,string reason){ if(!ok)throw new Exception(reason); }
    void Ack(int slot,int id) {
        EnvironmentState s=environmentStates[id];
        byte[] p=new byte[40]; p[24]=s.lastStatus; p[25]=s.kind;
        ProjectileWire.WriteUInt32(p,8,(uint)id); ProjectileWire.WriteUInt32(p,12,s.revision);
        mySlot=(byte)slot; sent=null;
        ConfirmEnvironmentApplied(p);
        Check(sent!=null && sent[4]==125 && sent[25]==0 && sent[24]==254 && s.terminalApplied,"receipt");
        HandleTerminalReceipt(sent,peers[slot]);
    }
    public void Run() {
        peers[1]=new Peer{assignedSlot=1}; peers[2]=new Peer{assignedSlot=2}; RefreshTerminalPeers();
        int count=0;
        for(int i=1;i<=40;i++) {
            EnvironmentState s=environmentStates[i]=new EnvironmentState{id=i,revision=(uint)i};
            if(!AllTerminalPeersApplied(s))count++;
            Ack(1,i); Check(!AllTerminalPeersApplied(s),"one peer");
            if(i!=2)Ack(2,i);
        }
        EnvironmentState hole=environmentStates[2];
        Check(!AllTerminalPeersApplied(hole) && AllTerminalPeersApplied(environmentStates[40]),"hole");
        Ack(2,2); Ack(2,2);
        for(int tick=1;tick<60;tick++) foreach(EnvironmentState s in environmentStates.Values)
            if(!AllTerminalPeersApplied(s))count++;
        Check(count==40,"steady resend");
        Console.WriteLine("PASS 40 objects x 60 eligible ticks: 2400 -> "+count+" broadcasts; steady 0; reduction 98.33%");
        hole.revision++; HandleTerminalReceipt(sent,peers[2]);
        Check(!AllTerminalPeersApplied(hole),"stale revision"); Ack(1,2); Ack(2,2);
        hole.lastStatus=3; Check(!AllTerminalPeersApplied(hole),"wrong status"); hole.lastStatus=1;
        uint before=terminalAudience;
        peers[3]=new Peer{assignedSlot=3}; RefreshTerminalPeers();
        Check(before!=terminalAudience && !AllTerminalPeersApplied(hole),"join");
        Ack(3,2); Check(AllTerminalPeersApplied(hole),"join applied");
        peers[3]=new Peer{assignedSlot=3}; RefreshTerminalPeers();
        Check(!AllTerminalPeersApplied(hole),"same slot reconnect");
        peers.Remove(3); RefreshTerminalPeers(); Check(AllTerminalPeersApplied(hole),"disconnect");
        peers[2].recoveryRequired=true; RefreshTerminalPeers(); peers[2].recoveryRequired=false; RefreshTerminalPeers();
        Check(!AllTerminalPeersApplied(hole),"resync"); Ack(2,2);
        Array.Clear(terminalPeers,0,terminalPeers.Length); RefreshTerminalPeers();
        Check(!AllTerminalPeersApplied(hole),"floor reset");
        Console.WriteLine("PASS all peers, holes, duplicate, stale revision/status, join, reconnect, disconnect, recovery, reset");
    }
}
"@
[ReceiptTest]::new().Run()
