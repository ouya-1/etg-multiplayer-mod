# W20-12: actual producer and the native-facing private entry points, C# 5 in memory only.
$ErrorActionPreference = 'Stop'
$root = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$opt = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Tree([string]$text, [string]$path) {
    $t = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text, $opt, $path)
    $errors = @($t.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw "C# 5 syntax: $errors" }
    $t
}
function Source([string]$path) { Tree ([IO.File]::ReadAllText((Join-Path $root $path))) $path }
function Body($tree, [string]$name) {
    $type = @($tree.GetRoot().Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($type.Count -ne 1) { throw "Missing or ambiguous type $name" }
    $type[0]
}
function Pieces($type, [string[]]$names) {
    $seen = @{}
    foreach ($member in $type.Members) {
        $keys = if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) { $member.Declaration.Variables.Identifier.ValueText } else { $member.Identifier.ValueText }
        $match = @($keys | Where-Object { $_ -cin $names })
        if ($match.Count -gt 0) {
            foreach ($key in $match) { $seen[$key] = $true }
            $member.ToString()
        }
    }
    foreach ($n in $names) { if (-not $seen.ContainsKey($n)) { throw "Missing actual $($type.Identifier).$n" } }
}
$weapons = 'src/Gameplay/ItemsAndOther/Weapons'
$flow = Source "$weapons/EtgMultiplayerPlayerShotProduction.cs"
$oldHost = Source "$weapons/EtgMultiplayerWeapons.cs"
if (($flow.GetRoot().Members[0].Members.Identifier.ValueText -join ',') -cne 'PlayerShotProductionFlow' -or
    (Body $flow PlayerShotProductionFlow).Modifiers.ToString() -cne 'internal sealed') { throw 'Not the standalone production flow' }
if (($oldHost.GetRoot().Usings | ForEach-Object ToString) -join ',' -cne
    'using System;,using System.Collections;,using System.Collections.Generic;,using System.Globalization;,using System.Net;,using System.Text;,using Dungeonator;,using HarmonyLib;,using UnityEngine;') { throw 'Weapons host import context changed' }
if (($flow.GetRoot().Usings | ForEach-Object ToString) -join ',' -cne 'using System;,using System.Collections.Generic;,using UnityEngine;') { throw 'Production file import context changed' }
# Compile every bridge as written, including the original members used by reflection.
$hostType = Body $oldHost EtgMultiplayerPlugin
$tail = $false
$bridge = @(foreach ($member in $hostType.Members) {
    if ($tail) { $member.ToString() }
    elseif ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and 'LifeOrbGunId' -cin $member.Declaration.Variables.Identifier.ValueText) { $tail = $true }
})
if (!$tail -or !$bridge.Count) { throw 'Production bridges absent' }
# No new direct holder beside the original pool/index/gate; their allocations retain that order.
$direct = @($hostType.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
    'static' -cnotin $_.Modifiers.ValueText -and 'const' -cnotin $_.Modifiers.ValueText })
$init = @($direct | ForEach-Object { $_.Declaration.Variables } | Where-Object Initializer | ForEach-Object { $_.Identifier.ValueText })
$names = @($init | Where-Object { $_ -cin @('productionPool','playerShotProduction','shotCapture') })
if (($names -join ',') -cne 'productionPool,playerShotProduction,shotCapture') { throw "Changed producer initialization order: $names" }
$mutableStatic = @((Body $flow PlayerShotProductionFlow).Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
    'static' -cin $_.Modifiers.ValueText -and 'const' -cnotin $_.Modifiers.ValueText })
if ($mutableStatic.Count) { throw 'Producer stores cross-instance state' }
$native = Body (Source 'src/Gameplay/Combat/EtgMultiplayerPlayerShots.cs') EtgMultiplayerPlugin
$lease = Body (Source "$weapons/EtgMultiplayerBigShotgun.cs") EtgMultiplayerPlugin
$nativeMembers = Pieces $native @(
    'RelayPlayerShotPacket','ValidatePlayerShotFrames','MsgPlayerShots','MsgPlayerShotEnds','PlayerShotRecordSize','PlayerShotTerminalReplay','PlayerShotDerivedVisual','PlayerShotReplayWindow',
    'TeammateShotCapacity','EndedShotsPerSlotCapacity','SlotEndedShots','endedTeammateShotsBySlot','CreateEndedTeammateShotsBySlot',
    'MarkTeammateShotEnded','IsTeammateShotEnded','ClearEndedTeammateShotsForSlot','localPlayerShots','pendingPlayerShotReplays','pendingPlayerShotEnds','playerShotLifecycleCounters','PlayerShot',
    'PlayerShotSendDecision','PlayerShotSendState','ShotSendReasons','shotSendReasons','shotSpriteOnly','LinearShotModel',
    'PlayerShotModelKeepaliveSeconds','PlayerShotModelWarmupSeconds','PlayerShotModelWarmupCount','PlayerShotModelAngleThreshold',
    'PlayerShotModelMinCorrection','PlayerShotModelVelocityAbsolute','PlayerShotModelVelocityFraction',
    'PlayerShotModelMaxBounceReanchors','PlayerShotModelMinBounceReanchorInterval',
    'DecidePlayerShotSend','ClassifyShotDecision','PlayerShotAppearanceChanged','PlayerShotModelColorKey',
    'PlayerShotCorrectionThreshold','PlayerShotVelocityChanged','ShotVelocityDeltaExceeded','PlayerShotAngleDelta',
    'ResetTeammateShot','PlayerShotKey','BuildPlayerShotPacket','CaptureLocalPlayerShot','CapturePlayerShotNative','PlayerShotCaptureCurrent',
    'ForgetLocalPlayerShot','PlayerShotOwnerChanging','playerShotFramesSent','playerShotReplayFramesSent','playerShotModelCreated','playerShotModelScanTicks'
)
$leaseMembers = Pieces $lease @('PlayerShotHeaderSize','PlayerShotSourceOffset','PlayerShotOwnerLease','playerShotOwners','playerShotLifetime',
    'playerShotSourceClock','localPlayerShotOwner','PlayerShotSourceClockCore','ShotLeasePort','PlayerShotLeasePort','PlayerShotPeer',
    'PlayerShotOwnerContextCurrent','PlayerShotOwnerCurrent','PrepareLocalPlayerShotOwner','BuildPlayerShotHeader','WritePlayerShotHeader',
    'IsCompletePlayerShotPacket','BuildPlayerShotEndsPacket','SourceMillisNow')
$parts = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
$parts.Add($flow)
$parts.Add((Source 'src/Networking/PlayerShotShapeWire.cs'))
$wireFields = Pieces (Body (Source 'src/Networking/EtgMultiplayerProtocol.cs') WireProtocol) @('Magic','Revision','DatagramBudget','EnvelopeSize','MaxInnerPayload')
$parts.Add((Tree ('namespace EtgMultiplayer { public static partial class WireProtocol {' + ($wireFields -join [char]10) + [char]10 + '} }') 'ShotWirePins.cs'))
$parts.Add((Source "$weapons/EtgMultiplayerPlayerShotLease.cs"))
$parts.Add((Source 'src/Networking/EtgMultiplayerProjectileWire.cs'))
$parts.Add((Source 'src/Networking/EtgMultiplayerCompatShotShellWire.cs'))
$parts.Add((Source 'src/Gameplay/Combat/EtgMultiplayerPlayerShotLifecycleCountersCore.cs'))
$parts.Add((Source 'src/Presentation/EtgMultiplayerAuthoredAudioDelivery.cs'))
$audioMembers = Pieces (Body (Source 'src/Presentation/EtgMultiplayerAuthoredAudioPlayerImpactCapture.cs') EtgMultiplayerPlugin) @(
    'ProjectileAudioBorrow','projectileAudioBorrows','projectileAudioPendingPool','ProjectileAudioBirth','ProjectileAudioReservedWire')
$history = Pieces (Body (Source "src/World/EtgMultiplayerWorld.cs") EtgMultiplayerPlugin) @("NegotiatedMarker77Source")
$members = @($history) + @($bridge) + @($nativeMembers) + @($leaseMembers) + @($audioMembers)
$parts.Add((Tree ("using System;`nusing System.Collections.Generic;`nusing UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + ($members -join "`n") + "`n} }") 'ProductionBridgesAndCapture.cs'))
$fixture = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine {
    public struct Vector2 { public Vector2(float a,float b){x=a;y=b;} public float x,y; public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 one { get { return new Vector2 { x=1,y=1 }; } } public float sqrMagnitude { get { return x*x+y*y; } } }
    public struct Vector3 { public Vector3(float a,float b,float c){x=a;y=b;z=c;} public float x,y,z; public static Vector3 zero { get { return new Vector3(); } }
        public float sqrMagnitude { get { return x*x+y*y+z*z; } } }
    public struct Color32 { public byte r,g,b,a; }
    public class Transform { public Vector3 position; }
    public class GameObject { public bool activeInHierarchy = true; }
    public static class Mathf { public static float Abs(float n) { return Math.Abs(n); } }
    public static class Time { public static float unscaledTime = 1f; }
}
public class GameActor { }
public class PlayerController : GameActor { }
public class GameManager { public static GameManager Instance = new GameManager(); public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer = new PlayerController(); public bool IsLoadingLevel; }
public class BeamController { }
public class Projectile { public GameActor Owner; public GameObject gameObject = new GameObject(); public Transform transform = new Transform();
    public bool invalid; public T GetComponent<T>() where T:class { return null; } }
public class tk2dBaseSprite { public object Collection = new object(); public Transform transform = new Transform(); }
public class tk2dSprite : tk2dBaseSprite { }
public class tk2dTiledSprite : tk2dBaseSprite { }
public enum CoreDamageTypes { None }
public static class StaticReferenceManager { public static readonly List<Projectile> AllProjectiles = new List<Projectile>(); }

namespace EtgMultiplayer {
    public struct PeerHandle : IEquatable<PeerHandle> {
        public bool IsValid {get{return id!=0;}} private readonly int id; public PeerHandle(int n) {id=n;}
        public bool Equals(PeerHandle other) { return id==other.id; }
        public override int GetHashCode() {return id;}
        public override bool Equals(object other) { return other is PeerHandle && Equals((PeerHandle)other); }
    }
    public enum SendResult { Sent, WouldBlock, NotConnected, Failed }
    public static partial class WireProtocol { public const byte ScopeFloor=2; }
    // Transport seam: capture precisely the inner payload and the declared length, not a Steam or envelope test.
    public static class EnvelopeCodec {
        public static int Rented, Returned, Length; public static ushort Floor; public static Guid Session; public static uint Epoch, Binding;
        public static byte[] RentForSend(byte[] packet,int length,byte scope,ushort floor,uint epoch,Guid session,uint binding) {
            if(scope!=WireProtocol.ScopeFloor) throw new Exception("scope");
            Rented++;Length=length; Floor=floor; Epoch=epoch; Session=session; Binding=binding; return packet;
        }
        public static void ReturnAfterSend(byte[] packet) {Returned++;}
    }
    internal static class SourceClock { internal static uint ToMillis(float t) { return (uint)Math.Round(t*1000.0); }
        internal static float ToSeconds(uint ms) {return ms*0.001f;} }
    internal static class AllocA1Pilot { internal const int PlayerShotWireBit=16; internal static bool Legacy(int bit){return false;} }
    public struct ProjectileMotionHistory { }
    public struct SourceSampleClock { public void Reset() {} }
    public class ReplaySpriteMesh { public void Reset() {} }
    public class PlayerShotAfterImage { }

    public partial class EtgMultiplayerPlugin {
        internal const int MaxPeers=3; private const float ProjectileSnapshotInterval=0.05f;
        private const ushort NoRemoteGun=65535; private const int CloneShotSource820=int.MinValue;
        private const uint Magic=0x4D475445; private const byte ProtocolRevision=255;
        private static EtgMultiplayerPlugin Instance;
        private static class PlayerShotModel { internal static bool Legacy=true, Diag=false; }
        internal class NetworkProjectile {
            public Projectile projectile; public uint id,sequence,sourceMillis; public int owner,clockCalibration,silenceFrame;
            public CoreDamageTypes damageTypes; public float damage,angle,lastPacket,createdAt,receivedAt,silence;
            public byte kind,module,variant,flags; public ushort template,spriteId; public Vector3 position; public Vector2 velocity,scale;
        }
        internal sealed class Peer { public PeerHandle handle; public Guid participantId; public uint originBinding,connectionGeneration;
            public Guid marker77Wire;public PeerHandle marker77Handle;public uint marker77Binding, marker77Generation,highestPlayerShotId; public int assignedSlot; public bool associatedMeshes; public bool playerShotShell=true,recoveryRequired,transportRecoveryPending; }
        private bool sessionStarted=true,gameOverRequested,settlementFinalized,hosting=true,IsClient,ClientRecoveryBlocked,TransportReady=true,verboseLogs;
        private int myFloor=1,mySlot,hostFloorCounter=1; private uint hostBinding=7,sessionEpoch=1,currentEnvelopeBinding,playerShotSequence;
        private PeerHandle manualPeer; private Guid wireSessionId=Guid.NewGuid(),participantId=Guid.NewGuid();
        private readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
        private readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
        private readonly Dictionary<PeerHandle,Peer> pendingTransportRecovery=new Dictionary<PeerHandle,Peer>();
        private class WorldMaps { internal readonly Dictionary<Projectile,uint> hostProjectileIds=new Dictionary<Projectile,uint>(),
            remoteProjectileIds=new Dictionary<Projectile,uint>(); }
        private readonly WorldMaps projectilesState=new WorldMaps();
        private sealed class FixtureMap { public object ShadowGun(int id){return null;} }
        private FixtureMap pickupWireMap;
        private readonly Dictionary<Projectile,int> firedShotSources=new Dictionary<Projectile,int>();
        private long playerShotForeignOwner,playerShotBeamSkipped,playerShotNotReady,playerShotUnresolved,playerShotTiledCaptured;
        private int dropped,physicalSends,creditEnds; private uint lastId; private int lastCount,lastLength,lastType,maxFrameRows; private PeerHandle lastPeer; private uint lastSeq,lastMillis;
        private Action onSend; private byte[] currentPayload; private bool capturePayload;
        // Product relay and frame validator; the presentation seam has no Unity draw/clock.
        private class TeamEntryWire{internal static readonly bool AssociationTransportReady=true;}
        private uint localOriginBinding;private long shotFrameRejected;
        private ushort FromWireGunId(int id){return (ushort)id;}
        private bool TryPlayerShotOwner(byte[] b,out PlayerShotOwnerLease l){return playerShotOwners.TryGetValue(b[5],out l)&&l.binding==BitConverter.ToUInt32(b,16);}
        private bool HandlePlayerShotEnds(byte[] b,out PlayerShotProductionEntry.AdmittedRows r){throw new Exception("unexpected End");}
        private bool HandlePlayerShots(byte[] b,out PlayerShotProductionEntry.AdmittedRows r,bool marker){
            uint missing;r=new PlayerShotProductionEntry.AdmittedRows{receivedAt=Time.unscaledTime};
            if(!ValidatePlayerShotFrames(b,b[5],out missing,marker))return false;
            for(int i=0;i<b[6];i++)r.Set(i);return true;}
        private uint LocalOriginBinding(){return hostBinding;}
        private bool RemoteIdentityAdmitted(int slot,uint b,Peer peer){return b!=0 && peer.originBinding==b;}
        private Peer FindPeerBySlot(int slot){ Peer p;return remotePlayers.TryGetValue(slot,out p)?p:null; }
        private void RetirePlayerShotOwner(int slot,PlayerShotOwnerLease owner){playerShotOwners.Remove(slot);}
        private bool LocalVitalsReady(){return true;}
        private void LogBoth(string s){} private void ShotDropLog(string c,string s){dropped++;}
        private bool TakeShotDropLog(){return true;} private void WriteShotDropLog(string c,string s){dropped++;}
        // No Wwise posts are made in this visual lifecycle fixture. Real lookup/birth must short-circuit.
        struct AudioOrigin { internal object lease; }
        private AudioOrigin CaptureAuthoredAudioOrigin(){throw new InvalidOperationException("unexpected audio-origin lookup");}
        private void ProjectileAudioQueue(ProjectileAudioBorrow b, AuthoredAudioDeliveryWire.Frame f){throw new InvalidOperationException("unexpected audio delivery");}
        private void ApplyPlayerShotRange(Projectile proj){} private bool ShadowDrawsPlayerShot(PlayerController actor,Projectile proj){return false;}
        private void TrackCoopPastDuelShadowProjectile(Projectile proj){}
        private static tk2dBaseSprite PlayerShotSprite(Projectile proj){return null;}
        private NetworkProjectile DescribePlayerShot(Projectile proj){return null;} private void NoteUnknownPlayerShotBody(Projectile proj){}
        private int PlayerShotSourceId(Projectile proj){return -1;}
        private static void ReadLocalPlayerShot(PlayerShot shot){shot.frame.position=shot.frame.projectile.transform.position;
            shot.fallbackEligible=p16SoleArt && shot.fallbackFormat;shot.frame.scale=Vector2.one;shot.frame.flags=(byte)(p16SoleArt?0:1);shot.height=shot.frame.projectile.invalid?float.NaN:0f;}
        private static bool IsFinite(float x){return !float.IsInfinity(x)&&!float.IsNaN(x);}
        private void WatchProjectile(Projectile proj){} private void ShotMakeLog(bool origin,NetworkProjectile frame){}
        private void ChallengeFriendlyFireVisualEnded(ulong key){creditEnds++;}
        private Projectile ResolvePlayerShotPrefab(NetworkProjectile frame){return null;}
        private bool PlayerShotModelEligible(NetworkProjectile frame,Projectile prefab,Projectile src){return false;}
        private static bool PlayerShotHasBounceModifier(Projectile proj){return false;}
        private static float PlayerShotNonModelInterval(int count){return ProjectileSnapshotInterval;}
        private SendResult TrySendTo(byte[] packet,PeerHandle peer) {
            if(capturePayload){currentPayload=new byte[EnvelopeCodec.Length];Array.Copy(packet,currentPayload,currentPayload.Length);}
            physicalSends++;lastType=packet[4];lastCount=packet[6];lastLength=EnvelopeCodec.Length;
            lastPeer=peer;lastSeq=BitConverter.ToUInt32(packet,8);lastMillis=BitConverter.ToUInt32(packet,20);
            if(lastType==MsgPlayerShots)maxFrameRows=Math.Max(maxFrameRows,lastCount&127);
            if (lastCount>0) lastId=BitConverter.ToUInt32(packet,PlayerShotHeaderSize);
            Action callback=onSend;if(callback!=null){onSend=null;callback();}return SendResult.Sent;
        }

        private static int checks;
        private static void Check(bool ok,string what){if(!ok)throw new InvalidOperationException(what);checks++;}
        private Projectile Make(bool invalid){return new Projectile { Owner=GameManager.Instance.PrimaryPlayer,invalid=invalid };}
        private Peer Join(int slot){var p=new Peer {handle=new PeerHandle(100+slot),assignedSlot=slot,originBinding=(uint)(19+slot),connectionGeneration=1,participantId=Guid.NewGuid()};
            peers[p.handle]=p;remotePlayers[slot]=p;return p;}
        private void Step(){Time.unscaledTime+=0.06f;TickPlayerShotProduction(0.06f);}
        private void PoolRestored(string name){
            Check(productionPool.freeProduction.Count==PlayerShotProductionCapacity && productionPool.freeLocalShots.Count==PlayerShotLocalCapacity,name+" capacities");
            Check(productionPool.productionReserved==0 && productionPool.reservedLocals==0 && productionPool.detachedEntries==0 && productionPool.detachedLocals==0,name+" pins");
        }
        private static void CaptureAndNamespace(){
            var h=new EtgMultiplayerPlugin();var other=new EtgMultiplayerPlugin();
            Projectile invalid=h.Make(true);h.CaptureLocalPlayerShot(invalid);
            Check(h.playerShotProductionInvalidFrames==1 && !h.playerShotCaptureActive,"failed frame releases capture gate");
            Check(h.playerShotProduction.Count==0 && h.localPlayerShots.Count==0 && h.dropped==0,"failed frame was not published");
            h.PoolRestored("failed capture");
            Check(h.playerShotLifecycleCounters.CurrentId==1,"failed capture consumed only its allocated id");
            Check(other.playerShotLifecycleCounters.CurrentId==0 && other.productionPool.freeProduction.Count==0 && other.playerShotProductionInvalidFrames==0,"other instance isolated");

            h.playerShotLifecycleCounters.ResumeRecoveredId(uint.MaxValue-1);
            Projectile final=h.Make(false);h.CaptureLocalPlayerShot(final);
            PlayerShotProductionEntry entry; Check(h.playerShotProduction.TryGetValue(PlayerShotKey(0,uint.MaxValue),out entry),"last legal id published");
            var ticket=entry.Ticket;var native=entry.local;
            Check(ticket.Matches(h) && !ticket.Matches(other) && ReferenceEquals(h.localPlayerShots[final],native),"original typed map and occupied lease");
            Check(native.productionLease==ticket.lease && entry.pins==0,"published construction pin released");
            h.CaptureLocalPlayerShot(h.Make(false));
            Check(h.playerShotLifecycleCounters.CurrentId==uint.MaxValue && h.playerShotIdExhausted==1 && h.playerShotProduction.Count==1,"no zero-id wrap");
            h.ClearPlayerShotProduction();h.PoolRestored("clear at max");
            Check(!ticket.Matches(h) && h.playerShotLifecycleCounters.CurrentId==uint.MaxValue,"visual clear retains namespace and invalidates old ticket");
            h.CaptureLocalPlayerShot(h.Make(false));Check(h.playerShotIdExhausted==2 && h.playerShotProduction.Count==0,"same namespace stays exhausted");
            var old=h.playerShotProductionContext;h.wireSessionId=Guid.NewGuid();h.sessionEpoch++;h.playerShotLifetime=new object();
            Projectile next=h.Make(false);h.CaptureLocalPlayerShot(next);
            Check(h.localPlayerShots[next].frame.id==1 && h.playerShotProduction.Count==1,"replacement session begins at one");
            Check(!ReferenceEquals(old,h.playerShotProductionContext) && !h.PlayerShotProductionContextCurrent(old),"old snapshot invalid");
            Check(!ticket.Matches(h) && h.localPlayerShots[next].productionLease!=ticket.lease,"reused object rejects retired ticket");
        }
        private static void RecipientAndEnds(){
            var h=new EtgMultiplayerPlugin();Peer first=h.Join(1);Projectile shot=h.Make(false);h.CaptureLocalPlayerShot(shot);
            PlayerShotProductionEntry entry=h.playerShotProduction[1];
            Check(entry.TargetCount==1 && !entry.GetTarget(0).birthSent,"installed original destination");
            var route=entry.GetTarget(0).destination;
            h.onSend=delegate { h.Join(1); };h.Step();
            Check(h.physicalSends==1 && h.playerShotFramesSent==1 && h.lastType==0x77 && h.lastLength==76 && h.lastCount==1 && h.lastId==1,"one real frame encoding before callback");
            Check(!entry.GetTarget(0).birthSent && !h.PlayerShotTargetIdentityCurrent(route),"no credit to replaced destination after synchronous send");
            h.Step();Check(h.physicalSends==1 && entry.GetTarget(0).retired && h.remotePlayers[1]!=first,"stale destination cannot flush");
            var valid=new EtgMultiplayerPlugin();Peer peer=valid.Join(1);Projectile active=valid.Make(false);valid.CaptureLocalPlayerShot(active);valid.Step();
            var e=valid.playerShotProduction[1];Check(e.GetTarget(0).birthSent,"live route credited");
            valid.ForgetLocalPlayerShot(active);var v=e.version;
            valid.ForgetLocalPlayerShot(active);Check(e.ended && e.version==v && valid.creditEnds==1 && valid.pendingPlayerShotReplays.Count==1,"duplicate native end is idempotent");
            Time.unscaledTime+=1f;valid.Step();
            Check(valid.playerShotProduction.Count==0 && valid.lastType==0x78 && valid.lastCount==1 && valid.lastLength==28 && valid.lastId==1,"one retirement id, 24+4 bytes");
            Check(EnvelopeCodec.Session==valid.wireSessionId && EnvelopeCodec.Epoch==valid.sessionEpoch && EnvelopeCodec.Binding==valid.hostBinding && EnvelopeCodec.Floor==1,"end keeps owner scope");
            valid.PoolRestored("end");
            // Two independently admitted retries for the same id must be acknowledged by a single wire row.
            var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var q=typeof(PlayerShotProductionFlow).GetMethod("QueuePlayerShotEnd",flags);
            var flush=typeof(PlayerShotProductionFlow).GetMethod("FlushPlayerShotEnds",flags);
            Check(q!=null && flush!=null,"queue path present");
            var dest=valid.CapturePlayerShotTarget(peer);var port=new PlayerShotProductionPort(valid);
            valid.ClearPlayerShotProduction();valid.Step();
            object[] args={port,dest,valid.localPlayerShotOwner,null,93u,0u,0u,false};
            q.Invoke(valid.ShotProduction,args);q.Invoke(valid.ShotProduction,args);
            int before=valid.physicalSends;long ids=valid.playerShotEndsSent;
            flush.Invoke(valid.ShotProduction,new object[]{port,1,false,0,0});
            Check(valid.physicalSends==before+1 && valid.playerShotEndsSent==ids+1 && valid.lastCount==1 && valid.lastId==93 && valid.lastLength==28,"same id deduplicated per route");
            flush.Invoke(valid.ShotProduction,new object[]{port,1,false,0,0});
            Check(valid.physicalSends==before+1,"both queued rows paced after one send");
            Check(EnvelopeCodec.Returned==EnvelopeCodec.Rented,"all rented payloads returned");
        }
        private static void RelayAndBudget(){
            var h=new EtgMultiplayerPlugin();var src=h.Join(1);var dst=h.Join(2);h.Step();
            var from=h.CapturePlayerShotTarget(src);var owner=new PlayerShotOwnerLease{owner=src,lifetime=h.playerShotLifetime,session=h.wireSessionId,
                epoch=h.sessionEpoch,floor=h.hostFloorCounter,slot=1,binding=src.originBinding};h.playerShotOwners[1]=owner;
            var rows=new PlayerShotProductionEntry.AdmittedRows{receivedAt=Time.unscaledTime};
            byte[] pose=new byte[PlayerShotHeaderSize+PlayerShotRecordSize];WritePlayerShotHeader(pose,MsgPlayerShots,1,owner,41,511);
            ProjectileWire.WriteUInt32(pose,PlayerShotHeaderSize,321);pose[PlayerShotHeaderSize+8]=1;
            h.EnqueuePlayerShotRelay(pose,owner,from,false,rows);
            Check(h.playerShotProduction.Count==0,"unadmitted relay row not reserved");
            rows.Set(0);h.EnqueuePlayerShotRelay(pose,owner,from,false,rows);
            var e=h.playerShotProduction[PlayerShotKey(1,321)];
            Check(e.local==null && e.TargetCount==1 && e.GetTarget(0).peer==dst && e.hasRecord,"relay owns record, excludes origin");
            ulong v=e.version;h.EnqueuePlayerShotRelay(pose,owner,from,false,rows);Check(v==e.version && h.playerShotProduction.Count==1,"no re-admission for duplicate source sequence");
            h.Step();Check(h.lastPeer.Equals(dst.handle)&&h.lastSeq==41&&h.lastMillis==511&&h.lastId==321&&e.GetTarget(0).birthSent,"source pose timestamp and sequence preserved");
            byte[] end=new byte[PlayerShotHeaderSize+4];WritePlayerShotHeader(end,MsgPlayerShotEnds,1,owner,42,620);ProjectileWire.WriteUInt32(end,PlayerShotHeaderSize,321);
            h.EnqueuePlayerShotRelay(end,owner,from,true,rows);h.Step();
            Check(h.lastPeer.Equals(dst.handle)&&h.lastType==MsgPlayerShotEnds&&h.lastSeq==42&&h.lastMillis==620&&h.lastLength==28,"relay end preserves original source header");
            Check(h.playerShotProduction.Count==0 && h.playerShotRelayCounts[1]==0,"relay capacity returned to its owner seat");
            h.MarkTeammateShotEnded(1,321);h.EnqueuePlayerShotRelay(pose,owner,from,false,rows);
            Check(h.playerShotProduction.Count==0 && h.IsTeammateShotEnded(1,321),"ended id is not revived by a late pose");
            h.ClearEndedTeammateShotsForSlot(1);h.EnqueuePlayerShotRelay(pose,owner,from,false,rows);
            Check(h.playerShotProduction.Count==1 && h.playerShotRelayCounts[1]==1,"explicit slot reset opens its seat");
            h.ClearEndedTeammateShotsForSlot(1);
            Check(h.playerShotProduction.Count==0 && h.playerShotRelayCounts[1]==0,"external slot walker removes its canonical entry");
            h.Join(1);h.EnqueuePlayerShotRelay(pose,owner,from,false,rows);
            Check(h.playerShotProduction.Count==0,"superseded source cannot publish");
            var crowd=new EtgMultiplayerPlugin();crowd.Join(1);crowd.Join(2);crowd.Join(3);
            for(int i=0;i<130;i++)crowd.CaptureLocalPlayerShot(crowd.Make(false));
            Check(crowd.playerShotProduction.Count==128&&crowd.playerShotProductionDeferred==2,"capture tick caps at 128");
            crowd.Step();Check(crowd.playerShotProduction.Count==130,"deferred captures drained by next tick");
            Check(crowd.physicalSends==12&&crowd.maxFrameRows==20,"three peers share twelve sends; no batch above twenty rows");
        }
        private static void InvalidCaptures(EtgMultiplayerPlugin h,Projectile proj,int count){
            for(int i=0;i<count;i++){Time.unscaledTime+=0.06f;h.CaptureLocalPlayerShot(proj);}
        }
        private static void Recycle(EtgMultiplayerPlugin h,int rounds){
            for(int i=0;i<rounds;i++){var entry=h.productionPool.Reserve((uint)i+1u,true);var t=entry.Ticket;
                if(entry.local==null||entry.local.productionLease!=t.lease)throw new InvalidOperationException("wrong occupancy");
                h.productionPool.AbortReserved(t);h.productionPool.Unpin(t);}
        }
        public static string RunW2012(){
            CaptureAndNamespace();RecipientAndEnds();RelayAndBudget();
            var h=new EtgMultiplayerPlugin();h.productionPool.Warm();Recycle(h,8192);
            long before=GC.GetAllocatedBytesForCurrentThread(); Recycle(h,32768);long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
            Check(bytes==0,"warm reserve/abort/unpin allocated "+bytes);h.PoolRestored("warm");
            Check(typeof(EtgMultiplayerPlugin).GetField("playerShotProduction",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(h) is IDictionary,"reflected original production field");
            Check(typeof(EtgMultiplayerPlugin).GetField("playerShotProductionExpired",BindingFlags.Instance|BindingFlags.NonPublic).FieldType==typeof(long),"reflected expiry field");
            var bad=h.Make(true);InvalidCaptures(h,bad,8192);long invalid=h.playerShotProductionInvalidFrames;
            before=GC.GetAllocatedBytesForCurrentThread();InvalidCaptures(h,bad,16384);long captureBytes=GC.GetAllocatedBytesForCurrentThread()-before;
            Check(captureBytes==0 && h.playerShotProductionInvalidFrames-invalid==16384 && h.playerShotProduction.Count==0,"warm full failed capture "+captureBytes+" B");
            h.PoolRestored("failed warm captures");
            return "W20-12 C#5 PASS: "+checks+"/"+checks+"; warm 32768 reserve/abort/unpin="+bytes+" B; 16384 full failed captures="+captureBytes+" B; frames=76 B; single end=28 B";
        }
    }
}
'@
# Real session members inside the same W20 instance as the frozen producer/relay.
$ip=Body (Source 'src/Session/EtgMultiplayerIdentity.cs') ParticipantIdentityFlow
$se=Body (Source 'src/Session/EtgMultiplayerSession.cs') EtgMultiplayerPlugin
$ct=Body (Source 'src/Networking/EtgMultiplayerChallengeRoomTransport.cs') EtgMultiplayerPlugin
$ids=[IO.File]::ReadAllText((Join-Path $root 'src/Session/EtgMultiplayerIdentity.cs'))
function Slice14($s,$a,$b){$i=$s.IndexOf($a);$j=$s.IndexOf($b,$i);if($i -lt 0 -or $j -le $i){throw "missing $a"};$s.Substring($i,$j-$i)}
$b=(Pieces $ip @('BuildSlotAssignment','ApplyMeshRosterPolicy') ) -join [char]10
$b=$b.Replace('EtgMultiplayerPlugin.ParticipantIdentityPort','EtgMultiplayerPlugin').Replace('port.MsgSlotAssign','MsgSlotAssign')
$send=Pieces $ct @('SendTo')
$session=(Pieces $se @('StampSessionOffer','TryAdmitSlotAssignment','AdmittedMeshAssignment','associatedMeshOfferAttempt','HelloBoundVisualPages','BoundSessionLayoutMask','retiredAssignmentWires','disabledMeshAssignmentWire','disabledMeshAssignmentBinding')) -join [char]10
$apply=Slice14 ((Pieces $se @('ApplyAdmittedSlot')) -join '') 'connection.associatedMeshes = AdmittedMeshAssignment(data);' 'connection.checkpointDeflate ='
$hostOffer14=Slice14 $ids 'peer.associatedMeshes = TeamEntryWire.AssociationTransportReady' 'peer.playerShotShell ='
$hello=Slice14 $ids 'byte[] packet = new byte[ContentManifest.HelloSize' 'port.SendTo(packet, port.manualPeer);'
$team=([IO.File]::ReadAllText((Join-Path $root 'src/Networking/EtgMultiplayerTeamEntryWire.cs')))
if($env:ETGM_ASSOC_CANDIDATE_READY -eq '1'){$team=$team.Replace('AssociationTransportReady = false','AssociationTransportReady = true')}
$parts.Add((Tree $team 'P14Team.cs'))
$parts.Add((Source 'src/Gameplay/ItemsAndOther/Runtime/EtgMultiplayerCompatCatalogHello.cs'))
$fixture14=$fixture.Replace('private class TeamEntryWire{internal static readonly bool AssociationTransportReady=true;}','').Replace('Sent, WouldBlock, NotConnected, Failed','Sent, WouldBlock, NotConnected, Failed, BufferConsumed').Replace('public bool associatedMeshes;', 'public bool associatedMeshes,checkpointDeflate,hostResumeRequired,stablePoof;').Replace('class FixtureMap {','class FixtureMap {public ulong CatalogStamp=71,LayoutStamp=94;').Replace('private FixtureMap pickupWireMap;', 'private FixtureMap pickupWireMap=new FixtureMap();').Replace('return hostBinding;}','return IsClient?localOriginBinding:hostBinding;}').Replace('if(capturePayload){currentPayload=', 'if(packet[4]==MsgSlotAssign || packet[4]==MsgHello){StampSessionOffer(packet);if(!dropAssignment)lastHandshake=(byte[])packet.Clone();return dropAssignment?SendResult.WouldBlock:SendResult.Sent;} if(capturePayload){currentPayload=')
$fixture14=$fixture14.Replace('public const byte ScopeFloor=2;','public const byte ScopeFloor=2;public const int CompatibilityRevision=414;')
$parts.Add((Tree $fixture14 'W2012Fixture.cs'))
$body14=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Assoc77RoundTripFixture.cs'))
$body14=$body14.Replace('/*SRC_BUILDER*/',$b).Replace('/*SRC_SEND*/',($send -join [char]10)).Replace('/*SRC_SESSION*/',$session).Replace('/*SRC_APPLY*/',$apply).Replace('/*SRC_HOST*/',$hostOffer14).Replace('/*SRC_HELLO*/',$hello)
$mesh16 = Body (Source 'src/Presentation/EtgMultiplayerPlayerMeshes.cs') EtgMultiplayerPlugin
$local16 = @($mesh16.Members | Where-Object { $_.Identifier.ValueText -ceq 'LocalPlayerMesh' })[0]
$body14=$body14.Replace('/*FREEZE16*/',((Pieces $local16 @('formatFrozen','associatedShot','associatedLease','FreezeTrailFormat')) -join [Environment]::NewLine))
$parts.Add((Tree $body14 'Assoc77RoundTrip.cs'))
$refs = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach ($path in ([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES') -split [IO.Path]::PathSeparator)) {
    if ($path) { $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path)) }
}
$co = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release)
$comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('W2012_' + [guid]::NewGuid().ToString('N'), $parts, $refs, $co)
$stream = [IO.MemoryStream]::new()
try {
    $emit = $comp.Emit($stream)
    if (!$emit.Success) { throw (($emit.Diagnostics | Where-Object Severity -eq Error | ForEach-Object ToString) -join [Environment]::NewLine) }
    $dll = [Reflection.Assembly]::Load($stream.ToArray())
    $entry=if($env:ETGM_ASSOC_P10_ONLY -eq '1'){'P10Only'}else{'RunW2012'}
    $dll.GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true).GetMethod($entry).Invoke($null,@())
} finally { $stream.Dispose() }
