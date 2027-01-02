# W20-10. Compile the two complete production files in their own lexical scopes.
# No game assemblies, transport, filesystem outputs, or other test invocations.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$I = 'src/Gameplay/ItemsAndOther/Items/'
$T = 'src/Gameplay/ItemsAndOther/Traversal/'
$C = 'src/Gameplay/Combat/'
$N = 'src/Networking/'
$S = 'src/Session/'
$W = 'src/World/'
function Source([string]$rel) { [IO.File]::ReadAllText((Join-Path $root $rel)) }
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::new([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$roots = @{}
function Tree([string]$rel) {
    if (!$roots.ContainsKey($rel)) { $roots[$rel] = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Source $rel),$options).GetRoot() }
    $roots[$rel]
}
function Node([string]$rel, [string]$owner, [string]$name, [string]$parameterTypes='') {
    $hit = @(foreach ($type in (Tree $rel).DescendantNodes()) {
        if ($type -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -or $type.Identifier.ValueText -cne $owner) { continue }
        foreach ($m in $type.Members) {
            if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                if (@($m.Declaration.Variables | ForEach-Object { $_.Identifier.ValueText }) -ccontains $name) { $m }
            } elseif ($m.Identifier.ValueText -ceq $name) {
                if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax] -and $m.ExplicitInterfaceSpecifier) { continue }
                if ($parameterTypes) {
                    if ($m -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or $m.ExplicitInterfaceSpecifier) { continue }
                    $signature = ($m.ParameterList.Parameters | ForEach-Object { $_.Type.ToString() }) -join ','
                    if ($signature -cne $parameterTypes) { continue }
                }
                $m
            }
        }
    })
    if ($hit.Count -ne 1) { throw "Expected one production declaration for $owner.$name in $rel; found $($hit.Count)" }
    $hit[0]
}
function Pick([string]$rel,[string]$names,[string]$owner='EtgMultiplayerPlugin') {
    foreach ($name in $names.Split(' ')) { (Node $rel $owner $name).ToString() }
}
# Keep real access, parameter types, modifiers, names and optional arguments at native/service boundaries.
function Double([string]$rel,[string]$name,[string]$body='throw new NotSupportedException();',[string]$owner='EtgMultiplayerPlugin',[string]$parameterTypes='') {
    $m = Node $rel $owner $name $parameterTypes
    $m.ToString().Substring(0,$m.Body.SpanStart-$m.SpanStart).TrimEnd() + ' { ' + $body + ' }'
}
$entry = $I+'EtgMultiplayerActiveEffectWorld.cs'
$hostFile = $I+'EtgMultiplayerActiveEffects.cs'
$imports = 'System,System.Collections,System.Collections.Generic,System.Collections.ObjectModel,Dungeonator,System.Net,System.Reflection,System.Runtime.InteropServices,HarmonyLib,UnityEngine'
foreach ($file in @($entry,$hostFile)) {
    $tree = Tree $file
    if (($tree.Usings | ForEach-Object { $_.Name.ToString() }) -join ',' -cne $imports -or @($tree.Usings | Where-Object Alias).Count) { throw "Import context drift: $file" }
}
$flow = @((Tree $entry).DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] })
if ($flow.Count -ne 1 -or $flow[0].Identifier.ValueText -cne 'ActiveItemWorldFlow' -or $flow[0].Modifiers.ToString() -cne 'internal sealed') { throw 'Exit not standalone/sealed' }
if (@($flow[0].Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] }).Count) { throw 'Flow has independent state' }
$peers = $S+'EtgMultiplayerModNetworkHeartbeat.cs'
$session = $S+'EtgMultiplayerSessionAuthorityAccess.cs'
$items = $I+'EtgMultiplayerItemSustainedTxns.cs'
$proto = $N+'EtgMultiplayerActiveEffectProtocol.cs'
# The protocol ticket in this wave preserves the nested identities in Feedback.
# Always bind the real declarations, whether this test is run alone or after that ticket.
$feedback = $I+'EtgMultiplayerActiveEffectFeedback.cs'
$lifted = (Source $proto) -match 'class ActiveItemProtocolFlow\b'
$protocolHost = if ($lifted) { $feedback } else { $proto }
$tele = $T+'EtgMultiplayerTeleporterPrototype.cs'
$env = $W+'EtgMultiplayerEnvironment.cs'
$requests = $W+'EtgMultiplayerEnvironmentRequests.cs'
$envState = $W+'EtgMultiplayerEnvironmentState.cs'
$trail = 'src/Gameplay/ItemsAndOther/Goop/EtgMultiplayerTrailsGoopCollisionFx.cs'
$mechanisms = 'src/Gameplay/ItemsAndOther/Environment/'
$corpse = 'src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerCorpses.cs'
$corpseHost = 'src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerNativeCorpseCapture.cs'
$combat = $C+'EtgMultiplayerCombat.cs'
$proj = $C+'EtgMultiplayerProjectiles.cs'
$floorCleanup = (Node ($C+'EtgMultiplayerModEnemyLifecycle.cs') EtgMultiplayerPlugin ClearEnemies).Body.Statements |
    Where-Object { $_.Expression.Expression.Identifier.ValueText -in 'ClearActiveItemState','ClearCheeseWheelLeaseState' }
$connectionCleanup = (Node ($S+'EtgMultiplayerSession.cs') EtgMultiplayerPlugin DiscardConnectionWork).Body.Statements |
    ForEach-Object { $_.Block.Statements } | Where-Object { [string]$_.Expression -in 'DiscardHostEnvironmentQueue(connection)','connection.environmentLedger.Clear()','connection.environmentInFlight = 0' }
$actual = @(
    Pick $session 'sessionAuthority sessionStarted hosting hostFloorCounter mySlot sessionEpoch'
    Pick $peers 'IsClient connectionGenerationCounter'
    Pick ($S+'EtgMultiplayerSession.cs') 'remotePlayers'
    Pick $items 'ActiveItemAnswer AuthorityValues AuthorityPeerView AuthorityPeers AuthorityState AuthorityIsClient AuthorityHosting AuthoritySessionStarted AuthoritySessionEpoch AuthorityPendingTeleporterResult AuthorityLogBoth AuthorityBuildActiveItemUsedPacket AuthorityIsFinite AuthorityReadActiveItem AuthorityTryCoopPosition AuthorityRetireCheeseWheelSlot AuthorityClearFlash RetireActiveItemAnswersForRebind'
    Pick $protocolHost 'PendingActiveItemRequest PendingActiveUseBatch BuildActiveItemUsedPacket'
    if ($lifted) { Pick $feedback 'PutActiveItemFields ActiveItemProtocolLimits' }
    Pick $tele 'TeleporterSynergy TeleporterRoom TeleporterNone TeleporterEye TeleporterNextFloor TeleporterSewer TeleporterCathedral TeleporterFlash TeleporterDestinationMask TeleporterHalfCooldown TeleporterPrototypeResultLatchCore teleporterResultLatch pendingTeleporterResult teleporterFlashApplied TeleporterUse teleporterUses teleporterApplyingUse'
    Pick ($I+'EtgMultiplayerActiveShield.cs') 'ActiveItemShieldWindow ActiveItemRequestFlagsShieldEnded activeItemLocalShields'
    Pick ($I+'EtgMultiplayerActiveEffectFeedback.cs') 'DamageCreditDiagnostic DeliverOrbHit'
    Pick 'src/Gameplay/ItemsAndOther/Coop/EtgMultiplayerFriendshipCookie.cs' 'ActiveProfileRevive'
    Pick $corpseHost 'CorpsePositionScale QuantiseCorpsePosition QuantiseCorpseDirection'
    Pick $env 'EnvironmentTableSpawn EnvironmentAckUnknown environmentState EnvironmentPacketSize EnvironmentTrapRequest EnvironmentTrap EnvironmentFlipDirectionOffset EnvironmentRequestTotalTimeout EnvironmentAckApplied EnvironmentAckBusy MsgEnvironmentAck MsgEnvironmentState EnvironmentLedgerRetryable EnvironmentAppliedReceipt EnvironmentMinor EnvironmentChest EnvironmentDamaged EnvironmentFlipRequest EnvironmentMajor PendingEnvironmentRequest HostEnvironmentQueue PendingHostRequestCapacity PendingHostRequestPerConnection HostEnvironmentRequestsPerFrame TrapIndexRefreshSeconds trapIndexRefreshAt EnvironmentReplaysPerFrame'
    Pick $requests 'BuildEnvironmentTrapRequestPacket HandleEnvironmentRequest TickHostEnvironmentRequests HostEnvironmentQueueFor DiscardHostEnvironmentQueue TryApplyQueuedEnvironmentTrapRequest SendEnvironmentAck EnvironmentReplayEpisodeExhausted'
    Pick $env 'EnvironmentReplayMaxAttempts EnvironmentReplayAttemptWindowSeconds EnvironmentReplayDrainPerFrame'
    Pick $trail 'CheeseWheelEatEnemyTrapAction ApplyCheeseWheelEatEnemyTrapPrefix TryExecuteHostCheeseEat IsActorEligibleForCheeseEat'
    Pick $combat 'effectAttributionState applyingEffectAttributionSlot BeginEffectAttributionScope EndEffectAttributionScope'
    Pick ($C+'EtgMultiplayerModEnemyLifecycle.cs') enemyStates
    Pick ($mechanisms+'EtgMultiplayerCursePots.cs') EnvironmentCursePot
    Pick ($mechanisms+'EtgMultiplayerFireplace.cs') FireplacePositionWaitSeconds
    Pick 'src/Gameplay/ItemsAndOther/Loot/EtgMultiplayerTruthChest.cs' EnvironmentTruthChestUnsealed
    Pick 'src/Gameplay/ItemsAndOther/Weapons/EtgMultiplayerBigShotgun.cs' BigShotgunEnvironmentKind
    Pick 'src/Gameplay/ItemsAndOther/Weapons/EtgMultiplayerBlanks.cs' environmentAttribution
    Pick $combat 'StatsBytes combatHitScope IsFinite PendingEnemyHit HitTicket'
    Pick ($W+'EtgMultiplayerWorldLoot.cs') EnvironmentRoomClearDrop
    Double ($W+'EtgMultiplayerWorldLoot.cs') HandleRoomClearDrop
    Pick ($W+'EtgMultiplayerChestPreview.cs') EnvironmentChestPreview
    Double ($W+'EtgMultiplayerChestPreview.cs') HandleChestPreviewRequest
    Pick $proj 'projectilesState'
    Pick ($T+'EtgMultiplayerDrillParticipants.cs') 'drillRequest'
    Pick 'src/Runtime/EtgMultiplayerMod.cs' 'Magic MaxPeers Instance'
    Pick ($I+'EtgMultiplayerActiveEffectNativeHooks.cs') 'ActiveItemRoomObjectPrefix RoomObjectPlacementPoint'
    Pick ($S+'EtgMultiplayerSessionAuthorityAccess.cs') 'ProtocolRevision'
    Double 'src/Diagnostics/EtgMultiplayerPerfSwitches.cs' LogBoth 'logs.Add(msg);'
    Double $protocolHost SendActiveItemRequest 'sentRequests++;'
    Double $protocolHost ActiveItemWireId 'return localId;'
    Double $protocolHost ReadActiveItem 'return dbItem;'
    Double ($W+'EtgMultiplayerWorld.cs') BroadcastWorldPacket 'broadcasts.Add(packet); return true;' -parameterTypes 'byte[]'
    Double ($W+'EtgMultiplayerWorld.cs') SendWorldPacket 'answers.Add(packet); targets.Add(target);' -parameterTypes 'byte[],PeerHandle'
    Double 'src/Gameplay/ItemsAndOther/Coop/EtgMultiplayerFriendshipCookie.cs' ExecuteCookieRevival
    Double ($T+'EtgMultiplayerDrillParticipants.cs') StartRequestedDrill 'drillCalls++; drillTemplate=template; drillChest=chest; drillSlot=combatHitScope.CaptureEffect().Slot;'
    Double ($T+'EtgMultiplayerDrillRooms.cs') InstallDrillRoomHooks
    Double ($I+'EtgMultiplayerActiveShield.cs') ApplyActiveItemShieldWindow
    Double ($T+'EtgMultiplayerTeleporterEye.cs') CreateTeleporterEyeRoom
    Double $tele TeleporterRemoteTelefrag
    Double $tele PlayRemoteTeleporterEffect
    Double $tele EnterRemoteTeleporterEye
    Double ($W+'EtgMultiplayerEnvironmentReplayViews.cs') SpawnFoldingTableAuthoritative
    Double ($W+'EtgMultiplayerEnvironmentIdentityIndex.cs') TableId
    Double ($S+'EtgMultiplayerLifecycle.cs') TryCoopPosition 'position = seatPosition; return true;'
    Double $session RemoteIdentityAdmitted 'return admitted && player.originBinding == binding;'
    Double ($C+'EtgMultiplayerProjectileNativeCapture.cs') RetireHostProjectileAfterNativeDeath 'projectilesState.hostProjectiles.Remove(id);'
    Double $requests ApplyEnvironmentTrapRequest 'if (ApplyCheeseWheelEatEnemyTrapPrefix(this,id,slot,txn,source,position,direction)) throw new NotSupportedException();'
    foreach ($method in 'HandleTerminalReceipt','ReplyEnvironmentTerminalState','ApplyEnvironmentRequest','ApplyHangingInteractionRequest') { Double $requests $method }
    Double ($W+'EtgMultiplayerKickable.cs') ApplyKickableRequest
    Double ($W+'EtgMultiplayerNpcBlockner.cs') ApplyNpcBlocknerRequest
    Double ($C+'EtgMultiplayerRatTrapdoor.cs') ApplyRatTrapdoorRequest
    Double ($mechanisms+'EtgMultiplayerFireplace.cs') ApplyFireplaceRequest
    Double ($mechanisms+'EtgMultiplayerTorch.cs') ApplyTorchRequest
    Double ($mechanisms+'EtgMultiplayerDemonFaceWater.cs') ApplyDemonFaceWaterRequest
    Double 'src/Gameplay/ItemsAndOther/Loot/EtgMultiplayerTruthChest.cs' ApplyTruthChestRequest
    Double 'src/Gameplay/ItemsAndOther/Weapons/EtgMultiplayerBigShotgun.cs' ApplyBigShotgunRequest
    Double 'src/Gameplay/ItemsAndOther/Weapons/EtgMultiplayerBigShotgun.cs' CurrentBigShotgunOwner
    Double 'src/Gameplay/ItemsAndOther/Goop/EtgMultiplayerGoopFriendly.cs' RunWithFriendlyGoopAuthor 'action();'
    Double ($T+'EtgMultiplayerCrestConversation.cs') EscapeWorldReset 'room.resets++; if (room.afterReset != null) room.afterReset();' -parameterTypes 'Dungeonator.RoomHandler,PlayerController.EscapeSealedRoomStyle'
    Double ($T+'EtgMultiplayerCrestConversation.cs') EscapeWorldProjectiles 'room.sweeps++; return room.projectiles.AsReadOnly();' -parameterTypes 'Dungeonator.RoomHandler,PlayerController.EscapeSealedRoomStyle'
    Double ($W+'EtgMultiplayerRoomDamageControlSummons.cs') PrepareActiveRoomEffect
    Double $items ClearActiveItemSlotReceipts
)
$protocolPiece=''
$protocolNames=''
if ($lifted) {
    $protocolNames = @"
        internal static class PacketValidationValues { $(Pick $feedback IsFinite PacketValidationValues) }
"@
    $protocolPiece = @"
$((Tree $proto).Usings.ToString())
namespace EtgMultiplayer { internal sealed class ActiveItemProtocolFlow {
$(Pick $proto 'EncodeLineAim ResolveLineAim Capture Begin Supersede Settle BuildActiveItemUsedPacket' ActiveItemProtocolFlow)
$(Double $proto ActiveItemWireId 'return localId;' ActiveItemProtocolFlow)
}}
"@
}
$authority = $I+'EtgMultiplayerActiveEffectAuthority.cs'
$authorityPeerAlias = @((Tree $authority).Usings | Where-Object { $_.Alias.Name.Identifier.ValueText -ceq 'Peer' })
if ($authorityPeerAlias.Count -ne 1) { throw 'Missing or ambiguous production authority Peer alias' }
$projection = @"
using System; using System.Collections; using System.Collections.Generic; using System.Collections.ObjectModel;
using System.Net; using System.Runtime.InteropServices; using Dungeonator; using HarmonyLib; using UnityEngine;
$($authorityPeerAlias[0].ToString())
namespace EtgMultiplayer {
 public partial class EtgMultiplayerPlugin {
 $($actual -join [Environment]::NewLine)
 internal sealed class KillSynergyCollision {}
 private void ClearEnemies() { $($floorCleanup -join [Environment]::NewLine) }
 private void DiscardConnectionWork(Peer connection) { $($connectionCleanup -join [Environment]::NewLine) }
 $protocolNames
 private bool HasManualPeer, clientRecoveryRequired, admitted = true;
 private readonly Dictionary<PeerHandle,Peer> peers = new Dictionary<PeerHandle,Peer>();
 private Vector2 seatPosition; private PlayerItem dbItem; private int sentRequests;
 private int drillCalls, drillSlot; private PaydayDrillItem drillTemplate; private Chest drillChest;
 private List<string> logs = new List<string>(); private List<PeerHandle> targets = new List<PeerHandle>();
 private List<byte[]> broadcasts = new List<byte[]>(), answers = new List<byte[]>();
 public void StartCoroutine(IEnumerator routine) { routine.MoveNext(); }
 internal sealed class Peer {
 $(Pick $peers 'assignedSlot originBinding incarnationId environmentLedger handle participantId connectionGeneration environmentInFlight hasPos netPos floor' Peer)
 }
 private sealed class EnemyState { $(Pick ($C+'EtgMultiplayerModEnemyLifecycle.cs') 'actor floor' EnemyState) }
 internal sealed partial class NetworkProjectile { $(Pick $proj 'projectile' NetworkProjectile) }
 }
 internal sealed class CorpseReplication {
 $(Pick $corpse 'QuantiseCorpsePosition QuantiseCorpseDirection' CorpseReplication)
 }
 internal static class ActiveItemAuthorityFlow {
 $(Pick $authority 'TryPeerBySlot ClearActiveItemSlotReceipts ClearActiveItemNextAllowedForSlot RetireActiveItemAnswersForRebind' ActiveItemAuthorityFlow)
 }
 internal static class ProjectileWire { $(Pick ($N+'EtgMultiplayerProjectileWire.cs') 'FloatBits WriteUInt32 WriteSingle' ProjectileWire) }
 internal static class MasteryHiddenFloorRules { $(Pick ($T+'EtgMultiplayerMasteryHiddenFloorRules.cs') 'CanCheeseWheelEatEnemy IsCheeseWheelEatEnemyTrapRequest' MasteryHiddenFloorRules) }
 internal static class HangingInteractionPolicy { $(Pick ($mechanisms+'EtgMultiplayerHangingInteraction.cs') RequestStatus HangingInteractionPolicy) }
 internal sealed class ParticipantIdentityFlow { $(Pick ($S+'EtgMultiplayerIdentity.cs') 'ProtocolRevision' ParticipantIdentityFlow) }
 public static class WireProtocol { $(Pick ($N+'EtgMultiplayerProtocol.cs') 'Revision Magic MaxPeers' WireProtocol) }
 public struct PeerHandle : IEquatable<PeerHandle> {
 public int id; public bool IsValid { get { return id != 0; } } public bool Equals(PeerHandle other) { return id == other.id; }
 public override bool Equals(object o) { return o is PeerHandle && Equals((PeerHandle)o); }
 public override int GetHashCode() { return id; }
 }
 internal sealed class EtgMultiplayerProjectilesState {
 $(Pick ($C+'EtgMultiplayerProjectilesState.cs') 'hostProjectiles' EtgMultiplayerProjectilesState)
 }
 $((Tree $envState).DescendantNodes().Where({ $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EnvironmentReplayQueueCore' })[0].ToString())
 internal sealed class EtgMultiplayerEnvironmentState {
 $(Pick $envState 'chestIdAliases resolvingEnvironmentTrap replayQueue pendingHostEnvironmentRequests pendingHostEnvironmentCount pendingHostEnvironmentCursor environmentRequestsDeferred environmentRequestDuplicates environmentAcksSent environmentQueueRejects environmentTerminalAtAdmission environmentRequestsStale' EtgMultiplayerEnvironmentState)
 $(Pick $envState 'pendingEnvironmentReplayAttempts pendingEnvironmentReplayFirstAt' EtgMultiplayerEnvironmentState)
 internal void ForgetTerminalPeer(EtgMultiplayerPlugin.Peer peer) {}
 }
}
"@
$game = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Dungeonator;
namespace HarmonyLib {
 public sealed class Harmony { public void Patch(MethodInfo m, HarmonyMethod prefix=null, HarmonyMethod postfix=null, HarmonyMethod transpiler=null, HarmonyMethod finalizer=null) {} }
 public sealed class HarmonyMethod { public HarmonyMethod(MethodInfo m) {} public HarmonyMethod(Type t,string n) {} }
 public static class AccessTools {
  public static MethodInfo Method(Type t,string n,Type[] p=null) { return t.GetMethod(n,BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance|BindingFlags.Static); }
  public static MethodInfo PropertySetter(Type t,string n) {return null;} public static MethodInfo EnumeratorMoveNext(MethodInfo m) {return null;}
 }
}
namespace UnityEngine {
 public class Object {
  public string name;
  public static T Instantiate<T>(T o,Vector3 p,Quaternion r) where T:Object {return o;} public static void Destroy(Object o) {}
 }
 public class Component : Object {
  public GameObject gameObject = new GameObject(); public Transform transform { get { return gameObject.transform; } }
  public T GetComponent<T>() where T:class {return gameObject.GetComponent<T>();}
 }
 public class GameObject : Object {
  public Transform transform = new Transform(); public Dictionary<Type,object> parts=new Dictionary<Type,object>();
  public T GetComponent<T>() where T:class { object o; return parts.TryGetValue(typeof(T),out o) ? (T)o : null; }
  public T GetComponentInChildren<T>(bool include) where T:class {return GetComponent<T>();}
 }
 public class Transform {
  public Vector3 position;
  public Transform parent;
  public object children;
  public T[] GetComponentsInChildren<T>(bool include) { return children as T[] ?? new T[0]; }
 }
 public struct Quaternion {public static Quaternion identity;}
 public struct Vector2 {
  public float x,y; public Vector2(float x,float y){this.x=x;this.y=y;} public static Vector2 zero;
  public float sqrMagnitude {get{return x*x+y*y;}} public float magnitude {get{return (float)Math.Sqrt(sqrMagnitude);}}
  public Vector2 normalized { get { return this / magnitude; } }
  public static Vector2 operator +(Vector2 a,Vector2 b){return new Vector2(a.x+b.x,a.y+b.y);}
  public static Vector2 operator -(Vector2 a,Vector2 b){return new Vector2(a.x-b.x,a.y-b.y);}
  public static Vector2 operator *(Vector2 a,float b){return new Vector2(a.x*b,a.y*b);}
  public static Vector2 operator /(Vector2 a,float b){return new Vector2(a.x/b,a.y/b);}
  public static bool operator ==(Vector2 a,Vector2 b){return a.x==b.x && a.y==b.y;}
  public static bool operator !=(Vector2 a,Vector2 b){return !(a==b);} public override bool Equals(object b){return b is Vector2 && this==(Vector2)b;}
  public override int GetHashCode(){return x.GetHashCode()^y.GetHashCode();}
  public static implicit operator Vector3(Vector2 v){return new Vector3(v.x,v.y,0);}
  public IntVector2 ToIntVector2(){return new IntVector2((int)x,(int)y);}
 }
 public struct Vector3 {
  public static Vector3 zero { get { return new Vector3(); } }
  public float x,y,z; public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;}
  public static implicit operator Vector2(Vector3 v){return new Vector2(v.x,v.y);}
  public Vector2 XY() { return new Vector2(x,y); }
  public IntVector2 IntXY(){return new IntVector2((int)x,(int)y);}
  public RoomHandler GetAbsoluteRoom(){return GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(IntXY());}
 }
 public static class Mathf {public static int RoundToInt(float v){return (int)Math.Round(v);} public static int Clamp(int v,int lo,int hi){return Math.Min(hi,Math.Max(lo,v));}}
 public static class Time {public static int frameCount; public static float unscaledTime;}
}
public struct IntVector2 {
 public int x,y; public IntVector2(int x,int y){this.x=x;this.y=y;} public Vector2 ToCenterVector2(){return new Vector2(x+.5f,y+.5f);}
}
namespace Dungeonator {
 public class Dungeon {public DungeonData data=new DungeonData(); public TileIndices tileIndices=new TileIndices();}
 public class DungeonData {
  public List<RoomHandler> rooms=new List<RoomHandler>(); public RoomHandler Entrance;
  public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 p){foreach(RoomHandler r in rooms) if(r!=null && r.area!=null && r.area.basePosition.x==p.x && r.area.basePosition.y==p.y)return r; return null;}
 }
 public class TileIndices {public GlobalDungeonData.ValidTilesets tilesetId;}
 public class RoomHandler {
  public class Area {public IntVector2 basePosition; public string PrototypeRoomName; public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory;}
  public enum ActiveEnemyType {RoomClear} public Area area=new Area(); public bool CompletelyPreventLeaving,IsSecretRoom,IsWildWestEntrance,EverHadEnemies,hasEnemies;
  public int resets,sweeps; public Action afterReset; public List<Projectile> projectiles=new List<Projectile>();
  public Transform hierarchyParent; public SecretManager secretRoomManager;
  public bool HasActiveEnemies(ActiveEnemyType t){return hasEnemies;}
  public int upstreamUnlocks;
  public void EnsureUpstreamLocksUnlocked(){upstreamUnlocks++;}
  public AIActor GetNearestEnemy(Vector2 c,out float d){d=0;return null;} public IntVector2 GetCenteredVisibleClearSpot(int x,int y){return area.basePosition;}
 }
 public class SecretManager {public List<SecretDoor> doorObjects=new List<SecretDoor>();} public class SecretDoor {public void BreakOpen(){}}
}
public class PrototypeDungeonRoom {public enum RoomCategory {NORMAL,BOSS}}
public class GlobalDungeonData {public enum ValidTilesets {NORMAL,RATGEON,HELLGEON}}
public class GameManager {public static GameManager Instance; public static bool HasInstance {get{return Instance!=null;}} public Dungeon Dungeon=new Dungeon(); public PlayerController PrimaryPlayer;}
public class PunchoutGunController : Component {}
public class PlayerController : Component {
 public Vector2 CenterPosition;
 public Vector3 unadjustedAimPoint;
 public int effectCount;
 public GameObject lastEffect;
 public Vector3 effectOffset;
 public GameObject PlayEffectOnActor(GameObject effect, Vector3 offset) {
  effectCount++;
  lastEffect = effect;
  effectOffset = offset;
  return effect;
 }
 public RoomHandler previousRoom;
 private RoomHandler GetPreviousRoom(RoomHandler current) { return previousRoom; }
 public enum EscapeSealedRoomStyle {TELEPORTER,ESCAPE_SPIN}
 public string ActorName; public RoomHandler CurrentRoom; public bool IsGhost; public HealthHaver healthHaver=new HealthHaver(); public PlayerStats stats=new PlayerStats();
 public List<StatModifier> ownerlessStatModifiers=new List<StatModifier>();
 public SpeculativeRigidbody specRigidbody=new SpeculativeRigidbody();
 public KnockbackDoer knockbackDoer=new KnockbackDoer();
 public int teleports; public void TeleportToPoint(Vector2 p,bool fx){teleports++;} public void EscapeRoom(EscapeSealedRoomStyle s,bool fx,RoomHandler r){teleports++;}
}
public class PlayerStats {public enum StatType {Health} public void RecalculateStats(PlayerController p){}}
public class StatModifier {public enum ModifyMethod {ADDITIVE} public float amount; public ModifyMethod modifyType; public PlayerStats.StatType statToBoost;}
public class HealthHaver {public bool IsAlive=true,IsDead,IsVulnerable=true,IsBoss,IsSubboss; public float healed; public void ApplyHealing(float amount){healed+=amount;}}
public class PlayerItem : Component {public PlayerController LastOwner; public int PickupObjectId,numberOfUses,CurrentRoomCooldown; public float CurrentTimeCooldown,CurrentDamageCooldown; public bool consumable; public void DidDamage(PlayerController p,float f){}}
public class EmptyBottleItem:PlayerItem {} public class WandOfWonderItem:PlayerItem {} public class PaydayDrillItem:PlayerItem {} public class TeleporterPrototypeItem:PlayerItem {} public class EscapeRopeItem:PlayerItem {}
public class HealPlayerItem:PlayerItem {public GameObject healVFX; public float healingAmount; public bool HealsBothPlayers,HasHealingSynergy,DoesRevive,ProvidesTemporaryDamageBuff,IsOrange;}
public class TargetedAttackPlayerItem:PlayerItem {public ExplosionData strikeExplosionData; public object goopDefinition; public float goopRadius; public bool doesGoop;}
public class DirectionalAttackActiveItem:PlayerItem {public bool doesGoop; public object goopDefinition; public float startDistance,attackLength,barrageRadius;}
public class AffectEnemiesInRadiusItem:PlayerItem {} public class RadialSlowItem:AffectEnemiesInRadiusItem {public float EffectRadius,EffectTime;}
public class ActiveShieldItem:PlayerItem {public float MaxShieldTime;} public class CheeseWheelItem:PlayerItem {public float duration;}
public class SpawnObjectPlayerItem:PlayerItem {public bool IsCigarettes,IsKageBunshinItem,SpawnRadialCopies,HasOverrideSynergyItem,RequireEnemiesInRoom; public string enemyGuidToSpawn;public GameObject objectToSpawn;public float tossForce;}
public class FoldingTableItem:PlayerItem {public GameObject TableToSpawn;} public class CorpseExplodeActiveItem:PlayerItem {public ExplosionData CorpseExplosionData; public GameObject ShieldForCrisisStoneSynergy;}
public class ExplosionData {public GameObject effect;public float damage;}
public class AIActor:Component {
 public string EnemyGuid; public Vector2 CenterPosition; public HealthHaver healthHaver=new HealthHaver();
 public bool IsNormalEnemy=true,IsGone,IsHarmlessEnemy,CanTargetPlayers=true;
 public GungeonFlags FlagToSetOnDeath; public object CompanionOwner; public Action erase; public bool silent;
 public void EraseFromExistenceWithRewards(bool muted){silent=muted;erase();}
}
public class CompanionController {}
public class KeyBulletManController {public int rewards; public void ForceHandleRewards(){rewards++;}}
public static class EnemyDatabase {public static AIActor GetOrLoadByGuid(string id){return null;}}
public class tk2dBaseSprite:Component {public Vector2 WorldCenter;}
public class Projectile:Component {public bool collidesWithPlayer,collidesWithEnemies; public int deaths; public SpeculativeRigidbody specRigidbody;
 public void SetOwnerSafe(PlayerController p,string n){} public void SetNewShooter(SpeculativeRigidbody b){} public void DieInAir(){deaths++;}
}
public class SpeculativeRigidbody { public Vector2 Velocity; public bool CollideWithTileMap; public void AddCollisionLayerIgnoreOverride(int n){} }
public class KnockbackDoer {
 public int calls;
 public float seconds;
 public void TriggerTemporaryKnockbackInvulnerability(float duration) { calls++; seconds=duration; }
}
public enum CollisionLayer {EnemyBulletBlocker} public static class CollisionMask { public static int LayerToMask(CollisionLayer l){return 0;} }
public class AIBulletBank {public GameObject CreateProjectileFromBank(Vector3 pos,float dir,string name){return null;}}
public static class BraveMathCollege {public static float Atan2Degrees(Vector2 dir){return 0;}}
public static class BraveTime {public static float ScaledTimeSinceStartup;}
public static class Exploder {public static int count; public static void Explode(Vector3 pos,ExplosionData data,Vector2 dir,Action done=null,bool ignore=false){count++;}}
public static class SpawnManager {public static int fx;public static void Despawn(GameObject o){}public static void SpawnVFX(GameObject o,Vector3 p,Quaternion q){fx++;}}
public static class StaticReferenceManager {public static List<GameObject> AllCorpses=new List<GameObject>();}
public class DeadlyDeadlyGoopManager {public static DeadlyDeadlyGoopManager GetGoopManagerForGoopType(object d){return new DeadlyDeadlyGoopManager();}
 public void TimedAddGoopCircle(Vector2 p,float radius,float t){} public void TimedAddGoopLine(Vector2 a,Vector2 b,float radius,float t){}
}
public class PortableTurretController {public float maxDuration;} public class FlippableCover:Component {} public class BaseShopController:Component {}
public enum GungeonFlags {ITEMSPECIFIC_YELLOW_CHAMBER,BOSSKILLED_DEMONWALL} public class GameStatsManager {public static GameStatsManager Instance=new GameStatsManager(); public void SetFlag(GungeonFlags g,bool b){}}
public static class AkSoundEngine {
 public static int calls;
 public static string lastEvent;
 public static GameObject lastTarget;
 public static void PostEvent(string name, GameObject target) {
  calls++;
  lastEvent = name;
  lastTarget = target;
 }
}
public class RadialSlowInterface {} public class InstantlyDamageAllProjectile {} public class LifeOrbGunModifier {} public class Chest {}
'@
$checks = @'
using System; using System.Collections; using System.Collections.Generic; using Dungeonator; using UnityEngine;
namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {
 private static int checks;
 private static void Check(bool ok,string label) { if (!ok) throw new InvalidOperationException(label); checks++; }
 private static EtgMultiplayerPlugin Fixture(bool client,uint epoch) {
  EtgMultiplayerPlugin p=new EtgMultiplayerPlugin(); p.HasManualPeer=client; p.sessionAuthority.InstallEpoch(epoch);
  if(client){p.sessionAuthority.AssignSlot(1);p.sessionAuthority.PublishSessionStart();} else p.sessionAuthority.RestoreHost();
  p.sessionAuthority.PublishHostFloor(4); return p;
 }
 private static RoomHandler Room(int x,int y) {
  RoomHandler r=new RoomHandler(); r.area.basePosition=new IntVector2(x,y); GameManager.Instance.Dungeon.data.rooms.Add(r); return r;
 }
 private static GameObject Corpse(RoomHandler r,Vector2 center) {
  GameObject go=new GameObject(); go.transform.position=new Vector2(r.area.basePosition.x,r.area.basePosition.y);
  go.parts[typeof(tk2dBaseSprite)]=new tk2dBaseSprite{WorldCenter=center}; return go;
 }
 private Peer Seat(Guid incarnation,uint binding) {
  Peer owner=new Peer{assignedSlot=1,incarnationId=incarnation,originBinding=binding}; peers[new PeerHandle{id=1}]=owner;
  remotePlayers[1]=new Peer{originBinding=binding}; activeEffectsState.activeItemAnswerIncarnation[1]=incarnation; return owner;
 }
 private bool Execute(PlayerItem item,byte profile,uint ordinal,Vector2 origin) {
  byte detail=0; bool applied; ExecuteAuthoritativeActiveProfile(1,item.PickupObjectId,item,profile,origin,origin,ordinal,0,null,ref detail,out applied); return applied;
 }
 public static int RunW2010() {
  checks=0;
  GameManager.Instance=new GameManager{PrimaryPlayer=new PlayerController()}; PlayerController local=GameManager.Instance.PrimaryPlayer;
  EtgMultiplayerPlugin a=Fixture(false,5), b=Fixture(true,5), other=Fixture(false,6);
  Check(!ReferenceEquals(a.activeEffectsState,other.activeEffectsState),"distinct owners");
  FoldingTableItem table = new FoldingTableItem { LastOwner = local, TableToSpawn = new GameObject() };
  Instance = a;
  Check(ActiveItemRoomObjectPrefix(table,local),"host keeps native table use");
  Instance = Fixture(true,5);
  Check(ActiveItemRoomObjectPrefix(table,new PlayerController()),"other user keeps native table use");
  Check(ActiveItemRoomObjectPrefix(new FoldingTableItem { LastOwner = local },local),"missing table prefab keeps native use");
  Check(a.sentRequests == 0 && Instance.sentRequests == 0 && AkSoundEngine.calls == 0,
      "native table paths have no extra request or sound");
  local.unadjustedAimPoint = new Vector3(3,0,0);
  Check(!ActiveItemRoomObjectPrefix(table,local),"client replaces native table use");
  Check(Instance.sentRequests == 1 && Instance.activeEffectsState.activeItemPending.Count == 1
      && Instance.activeEffectsState.activeItemPending[0].profile == ActiveProfileRoomObject
      && Instance.activeEffectsState.activeItemPending[0].point == new Vector2(1,0),"single aimed table request");
  Check(AkSoundEngine.calls == 1 && AkSoundEngine.lastEvent == "Play_ITM_Folding_Table_Use_01"
      && AkSoundEngine.lastTarget == table.gameObject,"client plays folding table use once on the item");
  Instance = null;
  HealPlayerItem heal=new HealPlayerItem{healingAmount=2f,HealsBothPlayers=true,IsOrange=true,PickupObjectId=12,LastOwner=local};
  Check(a.LocalOwnerForActiveItem(heal)==null && b.LocalOwnerForActiveItem(heal)==local,"only local client intercepts use");
  heal.LastOwner=new PlayerController(); Check(b.LocalOwnerForActiveItem(heal)==null,"reject non-primary owner"); heal.LastOwner=local;
  Check(b.IsManagedActiveProfile(heal,ActiveProfileHeal),"plain managed heal"); heal.HasHealingSynergy=true;
  Check(!b.IsManagedActiveProfile(heal,ActiveProfileHeal),"synergy heal not managed"); heal.HasHealingSynergy=false;
  heal.healVFX = new GameObject();
  Check(b.ApplyHealOnThisProcess(heal,1,8) && b.ApplyHealOnThisProcess(heal,1,8),"duplicate heal acknowledged");
  Check(local.effectCount == 1 && local.lastEffect == heal.healVFX && local.effectOffset.x == 0f
      && local.effectOffset.y == 0f && local.effectOffset.z == 0f, "shared heal plays item effect exactly once on local body");
  Check(local.healthHaver.healed==2 && local.ownerlessStatModifiers.Count==1 && b.activeEffectsState.activeItemHealApplied==1,"ordinary heal and orange once");
  Check(a.ApplyHealOnThisProcess(heal,1,8) && local.healthHaver.healed==4 && local.ownerlessStatModifiers.Count==1,"separate process, initiator-only orange");
  Check(local.effectCount == 2, "other process plays its own heal effect");
  HealthHaver live=local.healthHaver; local.healthHaver=null;
  Check(!b.ApplyHealOnThisProcess(heal,1,9),"unloaded body retryable"); local.healthHaver=live;
  Check(local.effectCount == 2, "unloaded body waits for retry");
  Check(b.ApplyHealOnThisProcess(heal,1,9) && live.healed==6 && local.effectCount == 3,"ready retry");
  local.IsGhost=true; Check(b.ApplyHealOnThisProcess(heal,1,10),"ghost terminal"); local.IsGhost=false;
  Check(b.ApplyHealOnThisProcess(heal,1,10) && live.healed==6,"ghost not paid later");
  Check(local.effectCount == 3, "ghost never plays the skipped heal effect");
  heal.healVFX = null;
  Check(b.ApplyHealOnThisProcess(heal,1,11) && live.healed == 8 && local.effectCount == 3,
      "heal without a prefab still restores health");
  RoomHandler entrance=Room(1,1), from=Room(3,4), to=Room(7,8);
  GameManager.Instance.Dungeon.data.Entrance=entrance;
  Vector2 origin=new Vector2(3,4), dest=new Vector2(7,8), missing=new Vector2(99,99);
  EscapeRopeItem rope=new EscapeRopeItem();
  Check(!a.Execute(rope,ActiveProfileEscapeRope,1,origin) && a.activeEffectsState.activeItemRopeAccepted==0,"rope rejects missing route");
  Check(a.ResolveRopeDestination(null,from)==null && a.ResolveRopeDestination(GameManager.Instance,null)==null,"invalid rope input");
  from.CompletelyPreventLeaving=true; Check(a.RopeRefusalReason(from)!=null,"locked rope"); from.CompletelyPreventLeaving=false;
  GameManager.Instance.Dungeon.tileIndices.tilesetId=GlobalDungeonData.ValidTilesets.RATGEON; Check(a.RopeRefusalReason(from)!=null,"rat floor refusal");
  GameManager.Instance.Dungeon.tileIndices.tilesetId=GlobalDungeonData.ValidTilesets.HELLGEON;
  from.area.PrototypeRoomCategory=PrototypeDungeonRoom.RoomCategory.BOSS; Check(a.RopeRefusalReason(from)!=null,"hell boss refused");
  from.area.PrototypeRoomCategory=PrototypeDungeonRoom.RoomCategory.NORMAL; GameManager.Instance.Dungeon.tileIndices.tilesetId=GlobalDungeonData.ValidTilesets.NORMAL;
  from.IsWildWestEntrance=true;Check(a.RopeRefusalReason(from)!=null,"west entrance refused");from.IsWildWestEntrance=false;
  Check(a.RopeRefusalReason(from)==null && a.ResolveRopeDestination(GameManager.Instance,from)==entrance,"open route, entrance fallback");
  a.activeEffectsState.activeUseLedger.PrepareRope(from,entrance);
  Check(a.Execute(rope,ActiveProfileEscapeRope,2,origin) && entrance.upstreamUnlocks==0,"rope entrance fallback keeps locks");
  local.previousRoom=to;
  RoomHandler previous=a.ResolveRopeDestination(GameManager.Instance,from);
  a.activeEffectsState.activeUseLedger.PrepareRope(from,previous);
  Check(previous==to && a.Execute(rope,ActiveProfileEscapeRope,3,origin) && to.upstreamUnlocks==0,"rope previous room keeps locks");
  BaseShopController shop=new BaseShopController();
  shop.transform.position=dest;
  entrance.hierarchyParent=new Transform{parent=new Transform{children=new[]{shop}}};
  RoomHandler selected=a.ResolveRopeDestination(GameManager.Instance,from);
  Check(selected==to && to.upstreamUnlocks==0,"resolving a shop alone does not unlock it");
  a.activeEffectsState.activeUseLedger.PrepareRope(from,selected);
  Check(a.Execute(rope,ActiveProfileEscapeRope,4,origin) && to.upstreamUnlocks==1 && from.upstreamUnlocks==0,
      "accepted rope unlocks only the explicit shop destination");
  Check(!a.Execute(rope,ActiveProfileEscapeRope,5,origin) && to.upstreamUnlocks==1,"missing route cannot reuse a shop unlock");
  local.specRigidbody.Velocity=new Vector2(3f,-2f);
  Check(!b.ApplyEscapeRopeOnThisProcess(missing,1,7) && b.activeEffectsState.activeItemRopeAppliedKeys.Count==0,"no receipt for invalid room");
  Check(a.ApplyEscapeRopeOnThisProcess(dest,1,7) && local.teleports==0,"host never moves client body");
  Check(b.ApplyEscapeRopeOnThisProcess(dest,2,7) && local.teleports==0,"another client's rope never moves this body");
  Check(local.specRigidbody.Velocity.x==3f && local.specRigidbody.Velocity.y==-2f && local.knockbackDoer.calls==0,
      "invalid and non-owner rope results leave motion and knockback alone");
  Check(b.ApplyEscapeRopeOnThisProcess(dest,1,7) && local.teleports==1,"owner teleports once on retry");
  Check(local.specRigidbody.Velocity.sqrMagnitude==0f,"rope clears owner velocity");
  Check(local.knockbackDoer.calls==1 && local.knockbackDoer.seconds==1f,"rope protects owner from knockback for one second");
  local.specRigidbody.Velocity=new Vector2(-1f,4f);
  Check(b.ApplyEscapeRopeOnThisProcess(dest,1,7) && local.teleports==1 && local.knockbackDoer.calls==1
      && local.specRigidbody.Velocity.x==-1f && local.specRigidbody.Velocity.y==4f,"replay preserves new movement and does not renew protection");
  Guid id=Guid.NewGuid(); Peer owner=a.Seat(id,11); Time.unscaledTime=10; a.seatPosition=origin;
  IEnumerator stale=a.HostRopeWorldHalf(from,to,1,11); Check(stale.MoveNext(),"waiting on departure");
  owner.originBinding=12; a.seatPosition=dest; Check(!stale.MoveNext() && from.resets==0 && from.sweeps==0,"old binding after wait");
  owner.originBinding=11; a.seatPosition=origin; stale=a.HostRopeWorldHalf(from,to,1,12); Check(stale.MoveNext(),"waiting before epoch change");
  a.sessionAuthority.InstallEpoch(6); a.seatPosition=dest; Check(!stale.MoveNext() && from.resets==0,"epoch invalidates wait");a.sessionAuthority.InstallEpoch(5);
  a.seatPosition=origin;stale=a.HostRopeWorldHalf(from,to,1,13);Check(stale.MoveNext(),"waiting before generation change");
  a.activeEffectsState.activeItemAnswerGeneration++; a.seatPosition=dest;Check(!stale.MoveNext() && from.resets==0,"world generation invalidates wait");
  a.seatPosition=origin;stale=a.HostRopeWorldHalf(from,to,1,14);Check(stale.MoveNext(),"wait before timeout");
  Time.unscaledTime=16;a.seatPosition=dest;Check(!stale.MoveNext() && from.resets==0,"arrival at expiry is too late");
  a.seatPosition=dest; from.afterReset=delegate{a.remotePlayers[1].originBinding=22;};
  Projectile bullet=new Projectile();from.projectiles.Add(bullet);
  Check(!a.HostRopeWorldHalf(from,to,1,15).MoveNext() && from.resets==1 && from.sweeps==0 && bullet.deaths==0,"owner changed inside reset callback");
  from.afterReset=null;a.remotePlayers[1].originBinding=11;
  Check(!a.HostRopeWorldHalf(from,to,1,16).MoveNext() && from.resets==2 && from.sweeps==1 && bullet.deaths==1 && a.activeEffectsState.activeItemRopeWorldHalves==1,"current arrival clears once");
  PeerHandle source=new PeerHandle{id=1}; CheeseWheelItem cheese=new CheeseWheelItem{PickupObjectId=51,duration=2};
  CheckCheeseTransactions(cheese);
  CheckEnvironmentScheduling();
  var drill = new PaydayDrillItem(); var chest = new Chest();
  a.drillRequest.SelectChest(chest);
  other.drillRequest.SelectChest(new Chest());
  Check(a.Execute(drill,ActiveProfileDrill,28,origin) && a.drillCalls==1 && a.drillSlot==1 && a.drillTemplate==drill
      && a.drillChest==chest && a.combatHitScope.CaptureEffect().Slot==-1 && other.drillCalls==0,"drill uses selected chest in owner scope");
  Time.unscaledTime=20;
  Check(a.Execute(cheese,ActiveProfileCheeseWheel,29,origin),"cheese start");
  Check(a.HasActiveHostCheeseLease(1) && !other.HasActiveHostCheeseLease(1),"lease isolation");
  float expires=a.activeEffectsState.cheeseWheelLeases[1].expiresAt; Time.unscaledTime=expires;
  Check(a.HasActiveHostCheeseLease(1),"lease inclusive boundary");Time.unscaledTime=expires+.001f;Check(!a.HasActiveHostCheeseLease(1),"lease expiry");
  Time.unscaledTime=30;
  Check(a.HandleActiveItemCheeseEndRequest(1,source,cheese,33,ActiveProfileCheeseWheel,ActiveItemRequestFlagsCheeseEnded,origin),"cheese end handled");
  byte[] end=a.answers[a.answers.Count-1];
  Check(end.Length==28 && end[4]==0x5E && end[5]==1 && end[25]==1 && end[26]==0x40 && BitConverter.ToUInt32(end,12)==33u,"real end reply layout");
  Check(!a.HasActiveHostCheeseLease(1) && a.Execute(cheese,ActiveProfileCheeseWheel,33,origin) && !a.HasActiveHostCheeseLease(1),"end beating start stays terminal");
  Check(a.Execute(cheese,ActiveProfileCheeseWheel,34,origin) && a.HasActiveHostCheeseLease(1),"higher ordinal reopens");
  b.activeEffectsState.activeItemPending.Add(new PendingActiveItemRequest{itemId=51,ordinal=33,profile=ActiveProfileCheeseWheel,flags=0});
  b.activeEffectsState.activeItemPending.Add(new PendingActiveItemRequest{itemId=51,ordinal=33,profile=ActiveProfileCheeseWheel,flags=0x40});
  Check(b.HandleActiveItemCheeseEndResult(end,51,33,ActiveProfileCheeseWheel) && b.activeEffectsState.activeItemPending.Count==1 && b.activeEffectsState.activeItemPending[0].flags==0,"end retires control only");
  Check(other.Execute(cheese,ActiveProfileCheeseWheel,8,origin),"second host lease"); a.ClearCheeseWheelLeaseState();
  Check(!a.HasActiveHostCheeseLease(1) && other.HasActiveHostCheeseLease(1),"reset affects one host"); other.RetireCheeseWheelSlot(1);
  Check(!other.HasActiveHostCheeseLease(1),"seat retired");
  SpawnObjectPlayerItem spawn=new SpawnObjectPlayerItem{PickupObjectId=200};
  Check(!a.Execute(spawn,ActiveProfileSummon,40,origin),"summon without room or prefab refused");
  GameObject prefab=new GameObject{name="turret"};prefab.parts[typeof(AIActor)]=new AIActor{EnemyGuid="native"};
  prefab.parts[typeof(PortableTurretController)]=new PortableTurretController{maxDuration=9}; spawn.objectToSpawn=prefab;
  Check(a.IsManagedActiveProfile(spawn,ActiveProfileSummon),"actor summon managed");
  a.activeEffectsState.activeUseLedger.PrepareSummon(prefab,from);
  Check(a.Execute(spawn,ActiveProfileSummon,41,origin) && a.activeEffectsState.summonedEntities.Count==1 && a.activeEffectsState.pendingSummonRoom==null,"single registered summon");
  SummonedEntity record=a.activeEffectsState.summonedEntities[0];
  Check(record.entity==prefab && record.slot==1 && record.floor==4 && record.ordinal==41 && record.guid=="native" && record.lifetime==9,"summon ledger fields");
  a.TickSummonedEntities();Check(a.activeEffectsState.activeItemSummonLive==1 && b.activeEffectsState.summonedEntities.Count==0,"live authority summon only");
  a.sessionAuthority.PublishHostFloor(5);a.TickSummonedEntities();Check(a.activeEffectsState.summonedEntities.Count==0 && a.activeEffectsState.activeItemSummonFloorDrops==1,"old floor removed");
  CorpseExplodeActiveItem blast=new CorpseExplodeActiveItem{PickupObjectId=403,CorpseExplosionData=new ExplosionData{effect=new GameObject()}};
  GameObject target=Corpse(from,new Vector2(3.4f,-1.2f)), survivor=Corpse(to,dest), noSprite=new GameObject();
  noSprite.transform.position=origin;StaticReferenceManager.AllCorpses.Add(survivor);StaticReferenceManager.AllCorpses.Add(target);StaticReferenceManager.AllCorpses.Add(noSprite);
  Check(!a.Execute(blast,ActiveProfileCorpseBlast,42,missing) && StaticReferenceManager.AllCorpses.Count==3 && Exploder.count==0,"invalid corpse room makes no change");
  Check(a.Execute(blast,ActiveProfileCorpseBlast,43,origin) && Exploder.count==1 && a.broadcasts.Count==1,"authority explosion once");
  Check(StaticReferenceManager.AllCorpses.Count==2 && StaticReferenceManager.AllCorpses[0]==survivor && StaticReferenceManager.AllCorpses[1]==noSprite,"ordered untouched survivors");
  Check(!a.Execute(blast,ActiveProfileCorpseBlast,44,origin) && Exploder.count==1 && a.broadcasts.Count==1,"consumed corpse not executed twice");
  byte[] fx=a.broadcasts[0];
  Check(fx.Length==24 && BitConverter.ToUInt32(fx,0)==WireProtocol.Magic && fx[4]==0x8A && fx[6]==1 && fx[7]==WireProtocol.Revision && BitConverter.ToInt32(fx,8)==403,"FX header");
  Check(BitConverter.ToInt16(fx,12)==34 && BitConverter.ToInt16(fx,14)==-12 && BitConverter.ToUInt32(fx,16)==0 && BitConverter.ToUInt32(fx,20)==0,"native signed positions and reserved bytes");
  b.dbItem=blast;b.HandleCorpseBlastFx(fx);Check(SpawnManager.fx==1 && Exploder.count==1 && b.activeEffectsState.corpseBlastFxPlayed==1,"client FX cannot replay damage");
  b.HandleCorpseBlastFx(new byte[8]);Check(SpawnManager.fx==1 && b.activeEffectsState.corpseBlastFxInvalid==1,"empty FX rejected");
  a.activeEffectsState.activeItemShieldUntil[1]=new ActiveItemShieldWindow{ordinal=45,until=5}; BraveTime.ScaledTimeSinceStartup=4;a.seatPosition=dest;
  Projectile hostile=new Projectile{collidesWithPlayer=true},friendly=new Projectile{collidesWithEnemies=true}; hostile.transform.position=dest;friendly.transform.position=dest;
  a.projectilesState.hostProjectiles[1]=new NetworkProjectile{projectile=hostile};a.projectilesState.hostProjectiles[2]=new NetworkProjectile{projectile=friendly};
  a.TickActiveItemShieldBlock();Check(!a.projectilesState.hostProjectiles.ContainsKey(1) && a.projectilesState.hostProjectiles.ContainsKey(2) && a.activeEffectsState.activeItemShieldBlocked==1,"shield skips reflected projectile");
  b.ClearActiveItemState(); Check(b.activeEffectsState.activeItemHealAppliedKeys.Count==0 && a.activeEffectsState.activeItemHealAppliedKeys.Count==1,"world teardown leaves independent session alone");
  return checks;
 }
}}
'@
$trees=[Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
foreach ($rel in @($entry,$hostFile,($N+'ActiveItemWire.cs'),($I+'EtgMultiplayerActiveEffectsState.cs'),($I+'EtgMultiplayerActiveEffectRetirementRules.cs'),($I+'EtgMultiplayerActiveUseLedgerCore.cs'),($I+'EtgMultiplayerActiveItemResendTraceCore.cs'),($C+'EtgMultiplayerCombatHitScopeCore.cs'),($S+'EtgMultiplayerSessionAuthorityCore.cs'),(($T+'EtgMultiplayerDrillRequestCore.cs')),'src/Gameplay/ItemsAndOther/Economy/EtgMultiplayerTransactionLedger.cs')) {
    $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Source $rel),$options,$rel))
}
$wireUnits = foreach ($unit in 'PacketSlice','CrestWire','CrestOfferingWire','FireplaceWire','KickableWire','NpcBlocknerWire','RatMazeWire','RatTrapdoorWire','TorchWire','DemonFaceWaterWire') {
    $N+'EtgMultiplayer'+$unit+'.cs'
}
foreach ($rel in $wireUnits + @(($C+'EtgMultiplayerEffectAttributionState.cs'),($mechanisms+'EtgMultiplayerEnvironmentAttributionCore.cs'),'etg-test-lab/offline/Gameplay/CheeseEatTransactionTests.cs')) {
    $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Source $rel),$options,$rel))
}
foreach ($s in @($projection,$game,$checks,$protocolPiece)) { $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$options)) }
$refs=[Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach ($a in @([object].Assembly,[Collections.Generic.List[int]].Assembly,[Collections.ObjectModel.ReadOnlyCollection[int]].Assembly,[Net.IPAddress].Assembly,[Reflection.Assembly]::Load('System.Runtime'),[Reflection.Assembly]::Load('System.Collections')) | Sort-Object FullName -Unique) {
    $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($a.Location))
}
$opts=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$compiler=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('WorldW2010',$trees,$refs,$opts)
$buffer=[IO.MemoryStream]::new()
try {
    $emit=$compiler.Emit($buffer)
    if (!$emit.Success) { throw (($emit.Diagnostics | Where-Object Severity -eq Error | ForEach-Object ToString) -join [Environment]::NewLine) }
    $asm=[Reflection.Assembly]::Load($buffer.ToArray())
    $result=$asm.GetType('EtgMultiplayer.EtgMultiplayerPlugin').GetMethod('RunW2010').Invoke($null,$null)
    Write-Output "W20-10: $result runtime checks passed; both production files and real state compiled under C# 5 (in-memory, offline)."
} finally { $buffer.Dispose() }
