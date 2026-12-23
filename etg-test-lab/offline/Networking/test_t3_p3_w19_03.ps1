$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '../../..')
$base = 'src/Gameplay/ItemsAndOther/Weapons/EtgMultiplayer'
$leaf = [IO.File]::ReadAllText((Resolve-Path ($base+'PlayerShotLease.cs')))
$hostSource = [IO.File]::ReadAllText((Resolve-Path ($base+'BigShotgun.cs')))
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$opts = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Nodes([string]$s) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$opts)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
    $tree.GetRoot().DescendantNodes()
}
function Member($items,[string]$name,[string]$kind) {
    $hits = @($items | Where-Object { $_.GetType().Name -eq $kind -and $_.Identifier.ValueText -ceq $name })
    if ($hits.Count -ne 1) { throw "Expected one $kind $name, got $($hits.Count)" }
    $hits[0].ToString()
}
$hostNodes = @(Nodes $hostSource)
$leafNodes = @(Nodes $leaf)
if ($leaf.Contains('partial class EtgMultiplayerPlugin') -or !$leaf.Contains('internal static class PlayerShotLeasePolicy')) { throw 'ownership' }
foreach($s in @('private const int SourceClockTraceCapacity = 512','new EtgMultiplayerSourceClockDiagnosticsCore(SourceClockTraceCapacity)','private readonly Dictionary<int, PlayerShotOwnerLease> playerShotOwners','RemoteGunOperation probe = null','bool secondary = false','ushort overrideGunId = NoRemoteGun','internal struct RemoteGunPlaybackHost','internal sealed class RemoteGunOperation')) {
    if (!$hostSource.Contains($s)) { throw "Missing host anchor $s" }
}
$ret=Member $hostNodes RetirePlayerShotOwner MethodDeclarationSyntax
$cursor=-1
foreach($s in @('!ReferenceEquals(current, expected)','playerShotOwners.Remove(slot)','ClearEndedTeammateShotsForSlot(slot)','playerShotSourceOffset[slot].Reset()','teammateShots.Remove(pair.Key)','RetirePlayerMeshes(slot)','DestroyPlayerShotVisual(pair.Value)')) {
    $idx=$ret.IndexOf($s); if ($idx -le $cursor) { throw "native retirement order: $s" }; $cursor=$idx
}
$motion=@(Nodes ([IO.File]::ReadAllText((Resolve-Path 'src/Gameplay/Combat/EtgMultiplayerProjectileMotion.cs'))))
$wire=@(Nodes ([IO.File]::ReadAllText((Resolve-Path 'src/Networking/EtgMultiplayerProjectileWire.cs'))))
$fixture=@'
namespace UnityEngine { static class Time { internal static float unscaledTime; } }
namespace EtgMultiplayer {
struct PeerHandle { public int id; }
static class AllocA1Pilot { public const int PlayerShotWireBit=1; public static bool Legacy(int bit){return false;} }
static class ProjectileWire { WRITE }
static class SourceClock { TO_MILLIS IS_NEWER }
class EtgMultiplayerPlugin {
    public const uint Magic=0x4D475445;
    public const byte ProtocolRevision=WireProtocol.Revision,MsgPlayerShots=0x77,MsgPlayerShotEnds=0x78;
    public const int MaxPeers=3,PlayerShotRecordSize=52;
    internal class Peer { internal int assignedSlot; internal uint originBinding; internal bool recoveryRequired,transportRecoveryPending; }
    LEASE
    PORT
    public bool sessionStarted=true,IsClient=true,ClientRecoveryBlocked;
    public Guid wireSessionId=Guid.NewGuid(); public uint sessionEpoch=1,currentEnvelopeBinding=3,playerShotSequence;
    public int mySlot=1,myFloor=2,hostFloorCounter=2,retired;
    public object playerShotLifetime=new object(); public PeerHandle manualPeer=new PeerHandle{id=9};
    public readonly Dictionary<int,PlayerShotOwnerLease> playerShotOwners=new Dictionary<int,PlayerShotOwnerLease>();
    public readonly Dictionary<int,Peer> peers=new Dictionary<int,Peer>();
    public readonly List<int> localPlayerShots=new List<int>(),pendingPlayerShotReplays=new List<int>(),pendingPlayerShotEnds=new List<int>();
    public PlayerShotOwnerLease localPlayerShotOwner { get { return playerShotSourceClock.LocalLease; } }
    CLOCK
    readonly PlayerShotSourceClockCore playerShotSourceClock=new PlayerShotSourceClockCore();
    public class Counters { public void WakeSnapshots(){} } public readonly Counters playerShotLifecycleCounters=new Counters();
    Peer PlayerShotPeer(int slot){Peer v;return peers.TryGetValue(slot,out v)?v:null;}
    uint LocalOriginBinding(){return currentEnvelopeBinding;}
    void RetirePlayerShotOwner(int slot,PlayerShotOwnerLease expected){if(playerShotOwners[slot]!=expected)throw new Exception("wrong retirement");retired++;playerShotOwners.Remove(slot);}
}
public static class W1903Tests {
 static void Check(bool yes,string why){if(!yes)throw new Exception(why);}
 public static void Run(){
  var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();var p=new Port(a);var q=new Port(b);
  var first=new Peer{assignedSlot=2,originBinding=3};a.peers[2]=first;a.peers[1]=first;
  Lease x,y;Check(!PlayerShotLeasePolicy.TryPlayerShotOwner(p,1,2,3,out y),"local seat");
  Check(PlayerShotLeasePolicy.TryPlayerShotOwner(p,2,2,3,out x)&&PlayerShotLeasePolicy.TryPlayerShotOwner(p,2,2,3,out y)&&x==y,"stable lease");
  Check(!PlayerShotLeasePolicy.PlayerShotOwnerCurrent(q,x),"plugin isolation");
  a.sessionEpoch++;Check(!PlayerShotLeasePolicy.PlayerShotOwnerCurrent(p,x),"epoch");
  Check(PlayerShotLeasePolicy.TryPlayerShotOwner(p,2,2,3,out y)&&y!=x&&a.retired==1,"epoch retirement");x=y;
  a.myFloor++;Check(!PlayerShotLeasePolicy.PlayerShotOwnerCurrent(p,x)&&!PlayerShotLeasePolicy.TryPlayerShotOwner(p,2,2,3,out y),"floor");
  a.peers[2]=new Peer{assignedSlot=2,originBinding=3};Check(PlayerShotLeasePolicy.TryPlayerShotOwner(p,2,3,3,out y)&&y.owner!=x.owner&&a.retired==2,"peer replacement");
  PlayerShotLeasePolicy.RetirePlayerShotPeer(p,first);Check(PlayerShotLeasePolicy.PlayerShotOwnerCurrent(p,y),"stale departure");
  var previous=y; a.peers[2]=new Peer{assignedSlot=2,originBinding=3};Check(!PlayerShotLeasePolicy.PlayerShotOwnerCurrent(p,previous)&&PlayerShotLeasePolicy.TryPlayerShotOwner(p,2,3,3,out y)&&y!=previous&&a.retired==3,"peer-only replacement");
  a.mySlot=2;Check(!PlayerShotLeasePolicy.PlayerShotOwnerCurrent(p,y),"slot reassigned");a.mySlot=1;
  a.ClientRecoveryBlocked=true;Check(!PlayerShotLeasePolicy.PlayerShotOwnerCurrent(p,y),"recovery gate");a.ClientRecoveryBlocked=false;
  PlayerShotLeasePolicy.RetirePlayerShotPeer(p,a.peers[2]);Check(a.retired==4&&!PlayerShotLeasePolicy.PlayerShotOwnerCurrent(p,y),"current departure");
  a.playerShotSequence=uint.MaxValue;var packet=PlayerShotLeasePolicy.BuildPlayerShotHeader(p,Port.Shots,1,52,0xfffffffe);
  Check(packet.Length==76&&BitConverter.ToUInt32(packet,8)==1&&BitConverter.ToUInt32(packet,16)==3&&BitConverter.ToUInt32(packet,20)==0xfffffffe,"header");
  Check(PlayerShotLeasePolicy.IsCompletePlayerShotPacket(packet,false)&&!PlayerShotLeasePolicy.IsCompletePlayerShotPacket(packet,true),"type and size");
  var legacy=new byte[76];PlayerShotLeasePolicy.WritePlayerShotHeader(legacy,Port.Shots,1,p.Local,1,0xfffffffe,true);
  Check(Convert.ToBase64String(legacy)==Convert.ToBase64String(packet),"legacy bytes");
  a.sessionEpoch++;var stale=p.Local;Check(PlayerShotLeasePolicy.BuildPlayerShotEndsPacket(p,new List<uint>{5},stale)==null,"local rebound during build");
  Time.unscaledTime=4f;var ends=PlayerShotLeasePolicy.BuildPlayerShotEndsPacket(p,new List<uint>{42},p.Local);
  Check(ends.Length==28&&PlayerShotLeasePolicy.IsCompletePlayerShotPacket(ends,true)&&BitConverter.ToUInt32(ends,20)==4000&&BitConverter.ToUInt32(ends,24)==42,"ends");
  Time.unscaledTime=4.1f;Check(SourceClock.IsNewer(PlayerShotLeasePolicy.SourceMillisNow(),4000)&&SourceClock.IsNewer(1,uint.MaxValue)&&!SourceClock.IsNewer(uint.MaxValue,1),"monotonic wrapped source ticks");
  a.IsClient=false;a.peers[2].recoveryRequired=true;Check(!PlayerShotLeasePolicy.TryPlayerShotOwner(p,2,2,3,out y),"host recovery");
  a.peers[2].recoveryRequired=false;a.peers[2].transportRecoveryPending=true;Check(!PlayerShotLeasePolicy.TryPlayerShotOwner(p,2,2,3,out y),"transport");
 }
}}
'@
$fixture=$fixture.Replace('LEASE',(Member $hostNodes PlayerShotOwnerLease ClassDeclarationSyntax)).Replace('PORT',(Member $hostNodes PlayerShotLeasePort StructDeclarationSyntax)).Replace('CLOCK',(Member $hostNodes PlayerShotSourceClockCore ClassDeclarationSyntax))
$fixture=$fixture.Replace('WRITE',(Member $wire WriteUInt32 MethodDeclarationSyntax)).Replace('TO_MILLIS',(Member $motion ToMillis MethodDeclarationSyntax)).Replace('IS_NEWER',(Member $motion IsNewer MethodDeclarationSyntax))
$shape = Member (Nodes ([IO.File]::ReadAllText((Resolve-Path 'src/Networking/PlayerShotShapeWire.cs')))) PlayerShotShapeWire ClassDeclarationSyntax
$protocolNodes = Nodes ([IO.File]::ReadAllText((Resolve-Path 'src/Networking/EtgMultiplayerProtocol.cs')))
$protocol = @($protocolNodes | Where-Object { $_.GetType().Name -eq 'ClassDeclarationSyntax' -and $_.Identifier.ValueText -ceq 'WireProtocol' })
$pins = foreach ($name in 'Magic','Revision') {
    $field = @($protocol.Members | Where-Object { $name -cin $_.Declaration.Variables.Identifier.ValueText })
    if ($field.Count -ne 1) { throw "Missing WireProtocol.$name" }
    $field[0].ToString()
}
$product = 'namespace EtgMultiplayer { static class WireProtocol {' + ($pins -join [char]10) + [char]10 + '}' + $shape + '}'
Add-Type -TypeDefinition ($leaf+[Environment]::NewLine+$product+[Environment]::NewLine+$fixture) -CompilerOptions '/langversion:5'
[EtgMultiplayer.W1903Tests]::Run()
Write-Output 'W19-03 PASS: C#5 policy/native port projection; leases, native retirement order, 24B header + source at 20, clock wrap, optional defaults and diagnostics anchors.'
