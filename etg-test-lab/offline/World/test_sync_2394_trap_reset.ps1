#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
function Resolve-EtgmSrc([string]$fileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Recurse -File -Force -Filter $fileName)
    if ($hits.Count -ne 1) { throw "Expected one $fileName under src, found $($hits.Count)" }
    $hits[0].FullName
}
function Read-Member([string]$file, [string]$signature) {
    $path = Resolve-EtgmSrc $file
    $item = Get-Item -LiteralPath $path
    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Unexpected link: $file" }
    $text = Get-Content -Raw -LiteralPath $path
    $result = [regex]::Matches($text, '(?ms)^        ' + [regex]::Escape($signature) + '[^\r\n]*\r?\n        \{.*?^        \}')
    if ($result.Count -ne 1) { throw "Expected exactly one $signature" }
    $result[0].Value
}
$gate = Read-Member 'EtgMultiplayerChallengePlaceables.cs' 'public static bool RoomChallengeTrapNearRoom('
$regular = Read-Member 'EtgMultiplayerEnvironmentNativeHooks.cs' 'private bool IsRegularBasicTrap('
$trapBridge = 'EtgMultiplayerProjectileTrapBridge.cs'
$suppression = Read-Member $trapBridge 'internal static bool TrapSuppressionAllowed('
$capture = Read-Member $trapBridge 'private void NoteProjectileTrapModuleSpawn('
$register = Read-Member $trapBridge 'private uint RegisterProjectileTrapModuleShots('

$req = 'EtgMultiplayerEnvironmentRequests.cs'
$ack = Read-Member $req 'private void ApplyModuleRevisionAck('
$current = Read-Member $req 'private static bool ModuleRequestIsCurrent('
$range = Read-Member $req 'private static bool ModuleBlankInRange('
$blankTrigger = Read-Member $req 'private static void TriggerModuleFromBlank('
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Reflection;

public class RoomHandler { public readonly List<RoomHandler> connectedRooms = new List<RoomHandler>(); }
public class GameManager { public bool LocalNear; public bool PlayerIsNearRoom(RoomHandler room) { return LocalNear; } }
public class Peer { public RoomHandler Room; }
public class BasicTrapController
{
    public enum TriggerMethod { SpecRigidbody, PlaceableFootprint, Timer, Script }
    protected enum State { Ready, Triggered, Active, Resetting }
    private State m_state;
    public TriggerMethod triggerMethod;
    public int Triggers;
    public int Phase { get { return (int)m_state; } }
    public void Trigger() { if (m_state == State.Ready) { m_state = State.Triggered; Triggers++; } }
    public void AdvanceFixtureState() { if (m_state != State.Ready) m_state = (State)(((int)m_state + 1) % 4); }
}
public class SilencerInstance {}
public struct Vector2 { public Vector2(float x, float y) {} }
public class ClientEnvironmentRequest { public int id; public byte[] packet; }
public class EnvironmentState { public int id; public byte kind; public uint revision; public Vector2 position; }
public class EnvironmentStore { public Dictionary<int,EnvironmentState> environmentStates = new Dictionary<int,EnvironmentState>(); }
public class PitTrapController : BasicTrapController {}
public class ProjectileTrapController : BasicTrapController {}
public class Body { public bool enabled = true; }
public class GameObject
{
    public string name = "module";
    public Projectile Shot;
    public bool Destroyed;
    public T GetComponent<T>() where T : class { return Shot as T; }
}
public class Projectile
{
    public GameObject gameObject = new GameObject();
    public Body specRigidbody = new Body();
    public ProjectileTrapController TrapOwner;
    public Projectile() { gameObject.Shot = this; }
}
namespace UnityEngine
{
    public static class Object
    {
        public static void Destroy(GameObject target)
        {
            if (target.Shot.specRigidbody.enabled) throw new Exception("local collision still enabled");
            target.Destroyed = true;
        }
    }
}
public static class Time { public const float unscaledTime = 10f; }
public class ShotState
{
    public ShotState captureLedger { get { return this; } }
    public bool TrapShotStale;
    public void EndTrapShot() { TrapShotStale = true; }
    public List<Projectile> trapModuleShotSpawns = new List<Projectile>();
    public List<GameObject> trapModuleShotPrefabs = new List<GameObject>();
    public List<uint> trapModuleShotHashes = new List<uint>();
    public Dictionary<Projectile,uint> hostProjectileIds = new Dictionary<Projectile,uint>();
    public float trapAuthoritySeenAt;
    public int hostTrapShots, hostTrapModuleShots, clientTrapSuppressSkipped, clientTrapSuppressed, clientTrapReplicas;
}

public class EtgMultiplayerPlugin
{
    private static EtgMultiplayerPlugin Instance;
    private static readonly FieldInfo ChallengeTrapPhase =
        typeof(BasicTrapController).GetField("m_state", BindingFlags.NonPublic | BindingFlags.Instance);
    private bool sessionStarted;
    private bool IsClient;
    private readonly Dictionary<BasicTrapController, object> challengeFlameTraps = new Dictionary<BasicTrapController, object>();
    private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
    private RoomHandler ResolveRemoteRoom(Peer peer) { return peer.Room; }
$regular
$gate
$suppression
$capture
$register
    private const byte EnvironmentAckApplied=1, EnvironmentTrapRequest=3, EnvironmentTrap=6;
    private EnvironmentStore environmentState = new EnvironmentStore();
    private int cleared;
    private void ClearPendingEnvironmentReplay(int id) { cleared++; }
    private bool TransportReady=true, HasManualPeer=true;
    private static BasicTrapController moduleBlankTarget;
    private static SilencerInstance activeHandleSilenceInstance;
    private static HashSet<SilencerInstance> relayedModuleBlanks = new HashSet<SilencerInstance>();
$ack
$current
$range
$blankTrigger
    private const int TrapOwnerFamily = 65535;
    private const float TrapAuthorityWindowSeconds = .8f;
    private bool hosting;
    private ShotState projectilesState = new ShotState();
    private Projectile template, published;
    private uint TrapBulletResourceHash(GameObject prefab) { return 17; }
    private Projectile LookupTrapBulletPrefab(uint hash) { return template; }
    private bool EnsureTrapBulletIndex() { return false; }
    private void TrapAuthorityLog(string key, string message) {}
    private void RegisterHostProjectile(Projectile shot, int owner, int kind, ushort resource, byte module, byte variant)
    {
        Check(published == null && shot.TrapOwner != null && owner == 65535 && resource == 17, "host publishes once after binding");
        published = shot;
        projectilesState.hostProjectileIds.Add(shot, 1);
    }
    private void Fire(ProjectileTrapController trap, bool resolved, bool recentBank, bool suppress, ProjectileTrapController replay = null, uint hash = 0)
    {
        projectilesState = new ShotState { trapAuthoritySeenAt = recentBank ? Time.unscaledTime : 0 };
        var prefab = new Projectile();
        template = resolved ? prefab : null;
        var shot = new Projectile();
        NoteProjectileTrapModuleSpawn(prefab.gameObject, shot.gameObject);
        shot.TrapOwner = trap;
        RegisterProjectileTrapModuleShots(replay, hash);
        Check(shot.gameObject.Destroyed == suppress && shot.specRigidbody.enabled != suppress, "timer authority or local fallback");
        Check(published == (hosting ? shot : null) && projectilesState.clientTrapSuppressed == (suppress ? 1 : 0), "one owner");
    }
    private static void Check(bool pass, string name) { if (!pass) throw new Exception(name); }
    public static void Run()
    {
        Instance = new EtgMultiplayerPlugin { sessionStarted = true };
        var game = new GameManager();
        var room = new RoomHandler();
        for (int client = 0; client < 2; ++client)
        {
            Instance.IsClient = client != 0;
            var pit = new PitTrapController();
            Check(!RoomChallengeTrapNearRoom(game, room, pit), "distant Ready");
            pit.Trigger();
            for (int phase = 1; phase <= 3; ++phase)
            {
                Check(RoomChallengeTrapNearRoom(game, room, pit), "distant in-progress " + phase);
                Check(RoomChallengeTrapNearRoom(game, room, pit) && pit.Phase == phase, "repeat is read-only");
                pit.Trigger();
                Check(pit.Triggers == 1, "busy duplicate trigger");
                pit.AdvanceFixtureState();
            }
            Check(pit.Phase == 0 && !RoomChallengeTrapNearRoom(game, room, pit), "stops ticking at Ready");
            game.LocalNear = true;
            Check(RoomChallengeTrapNearRoom(game, room, pit), "locally near Ready");
            game.LocalNear = false;
            var timer = new BasicTrapController { triggerMethod = BasicTrapController.TriggerMethod.Timer };
            Check(!RoomChallengeTrapNearRoom(game, room, timer), "distant Ready timer");
            timer.Trigger();
            Check(RoomChallengeTrapNearRoom(game, room, timer) == Instance.IsClient, "preserve old busy timer roles");
            var projectile = new ProjectileTrapController();
            projectile.Trigger();
            Check(!RoomChallengeTrapNearRoom(game, room, projectile), "distant projectile");
            var challenge = new BasicTrapController();
            challenge.Trigger();
            Instance.challengeFlameTraps.Add(challenge, null);
            Check(!RoomChallengeTrapNearRoom(game, room, challenge), "distant challenge trap");
            RoomHandler adjacent = new RoomHandler();
            adjacent.connectedRooms.Add(room);
            Instance.remotePlayers.Add(1, new Peer { Room = adjacent });
            Check(RoomChallengeTrapNearRoom(game, room, projectile) == !Instance.IsClient, "preserve host remote adjacency");
            projectile.triggerMethod = BasicTrapController.TriggerMethod.Timer;
            Check(RoomChallengeTrapNearRoom(game, room, projectile) == !Instance.IsClient, "remote timer advances on host");
            Instance.remotePlayers.Clear();
        }
        // Drop host revision 7; first request receives a reliable cursor, not a replay.
        var p = Instance;
        var request = new ClientEnvironmentRequest { id=9, packet=new byte[40] };
        request.packet[24]=EnvironmentTrapRequest; request.packet[25]=EnvironmentTrap; request.packet[27]=1;
        var ack = new byte[40]; ack[6]=EnvironmentAckApplied;
        BitConverter.GetBytes(9).CopyTo(ack,12); BitConverter.GetBytes(7u).CopyTo(ack,32);
        var hostTrap=new ProjectileTrapController();
        if (ModuleRequestIsCurrent(7,request.packet)) hostTrap.Trigger(); else p.ApplyModuleRevisionAck(request,ack);
        Check(p.environmentState.environmentStates[9].revision==7 && hostTrap.Triggers==0, "lost EL state: correction without shot");
        BitConverter.GetBytes(p.environmentState.environmentStates[9].revision).CopyTo(request.packet,32);
        if (ModuleRequestIsCurrent(7,request.packet)) hostTrap.Trigger();
        Check(hostTrap.Triggers==1, "next request accepted once");
        p.environmentState.environmentStates[9].revision=8; p.ApplyModuleRevisionAck(request,ack);
        Check(p.environmentState.environmentStates[9].revision==8 && p.cleared==0, "late correction cannot clear newer replay");
        var blankTrap=new ProjectileTrapController();
        activeHandleSilenceInstance=new SilencerInstance(); relayedModuleBlanks.Add(activeHandleSilenceInstance);
        Check(ModuleBlankInRange(true,400f) && !ModuleBlankInRange(false,400f) && ModuleBlankInRange(false,64f)
            && !ModuleBlankInRange(true,625f), "20-unit blank, 8-unit contact, strict native radius");
        p.IsClient=true; TriggerModuleFromBlank(blankTrap); Check(blankTrap.Triggers==0,"no competing client transaction");
        p.IsClient=false; TriggerModuleFromBlank(blankTrap); Check(blankTrap.Triggers==1,"one host blank trigger");
        activeHandleSilenceInstance=null; p.IsClient=true;
        var independent=new ProjectileTrapController(); TriggerModuleFromBlank(independent);
        Check(independent.Triggers==1 && moduleBlankTarget==null,"non-relayed blank retains trigger and unwinds scope");
        var timed = new ProjectileTrapController { triggerMethod = BasicTrapController.TriggerMethod.Timer };
        new EtgMultiplayerPlugin().Fire(timed, true, false, false);
        new EtgMultiplayerPlugin { sessionStarted = true, hosting = true }.Fire(timed, true, false, false);
        var receiver = new EtgMultiplayerPlugin { sessionStarted = true, IsClient = true };
        receiver.Fire(timed, true, false, true);
        receiver.Fire(timed, false, false, false);
        receiver.Fire(timed, false, true, false);
        var contact = new ProjectileTrapController { triggerMethod = BasicTrapController.TriggerMethod.SpecRigidbody };
        receiver.Fire(contact, true, false, false);
        receiver.Fire(contact, true, true, false);
        receiver.Fire(contact, true, false, true, contact, 17);
        receiver.Fire(contact, true, true, false, timed, 17);
        receiver.Fire(contact, true, true, false, contact, 0);
        receiver.Fire(contact, false, false, false, contact, 17);
        receiver.Fire(contact, false, true, false);
        Check(!TrapSuppressionAllowed(false, true) && !TrapSuppressionAllowed(true, false)
            && TrapSuppressionAllowed(true, true), "bank requires both authority and prefab");
    }
}
"@
[EtgMultiplayerPlugin]::Run()
'PASS: distant trap reset, remote timer activation, host module publication, client suppression and local fallback.'
