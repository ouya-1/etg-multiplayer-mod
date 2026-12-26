#requires -Version 7.0
param([string]$SourceRoot = (Join-Path $PSScriptRoot '../../..'))
$ErrorActionPreference = 'Stop'
. (Join-Path $SourceRoot 'tools/test_input_index.ps1')
$coop = Join-Path $SourceRoot 'src/Gameplay/ItemsAndOther/Coop'
$net = Join-Path $SourceRoot 'src/Networking'
$index = New-TestInputIndex -SourceFiles @(
    (Join-Path $coop 'EtgMultiplayerCoopPastDuel.cs'),
    (Join-Path $SourceRoot 'src/Gameplay/Combat/EtgMultiplayerPlayerShots.cs'))
$names = 'DuelPendingHit','DuelRemoteShotState','CoopPastDuelState','TickHostCoopPastFight',
    'RefreshHostAliveMaskFromVitals','ApplyAuthoritativeDuelHit','CoopPastDuelClaimsDeath',
    'ScanIncomingDuelTeammateShots','PlayerShotKey','DuelHitDedupeKey','HandleCoopPastDuelUplink',
    'HandleCoopPastDuel','BroadcastHostCoopPastDuelState','ApplyLocalDuelDamage',
    'RetireLocalDuelProjectileOnHit','StartOvertimeRound','EnterDuelPhaseFight',
    'UpdateDuelCamera','PickNextSpectatorTarget'
$members = foreach ($tree in $index.Compilation.SyntaxTrees) {
    $tree.GetRoot().DescendantNodes() | Where-Object {
        $_.Parent.Identifier.ValueText -eq 'EtgMultiplayerPlugin' -and
        ($_.Identifier.ValueText -in $names -or $_.Declaration.Variables.Identifier.ValueText -cmatch
            '^(duelBatch.*|duelState|duelRemoteShotStates|duelBlankTerminatedShots|coopPastDuel(Active|LocalDead|LocalSpectator|AliveMask|Winner|CameraManual)|CoopPastDuel(TerminalWindowSeconds|HitboxHalf.*))$')
    } | ForEach-Object ToString
}
$units = foreach ($file in (Join-Path $coop 'EtgMultiplayerCoopPastDuelRules.cs'),
    (Join-Path $net 'EtgMultiplayerCoopPastDuelWire.cs'),(Join-Path $net 'EtgMultiplayerPacketSlice.cs')) {
    "namespace BatchTest { $(Get-Content -Raw $file) }"
}
$code = @'
using System;
using System.Collections.Generic;
using System.Linq;
namespace BatchTest.EtgMultiplayer {
static class WireProtocol { public const uint Magic = 0x4D475445; }
namespace UnityEngine { static class Object { public static T FindObjectOfType<T>() => default(T); } }
struct Vector2 {
    public float x,y;
    public Vector2(float horizontal,float vertical) { x=horizontal; y=vertical; }
    public static Vector2 operator -(Vector2 left, Vector2 right) => new Vector2(left.x-right.x,left.y-right.y);
    public float sqrMagnitude => x*x+y*y;
    public Vector2 normalized => this;
    public static Vector2 right => new Vector2(1,0);
}
enum Achievement { DIE_IN_PAST }
enum KeyCode { Tab }
static class Input {
    public static bool GetKeyDown(KeyCode key) => false;
    public static bool GetMouseButtonDown(int button) => false;
}
struct Vector3 {
    public float x,y,z;
    public Vector3(float x,float y,float z) { this.x=x; this.y=y; this.z=z; }
}
class CameraController {
    public CameraController transform => this;
    public Vector3 position, OverridePosition;
    public void SetManualControl(bool manual,bool lerp) {}
}
enum CoreDamageTypes { Normal }
enum DamageCategory { Normal }
static class Mathf { public static float Min(float first,float second) => Math.Min(first,second); }
static class Time { public static float realtimeSinceStartup; }
class GameManager {
    public static GameManager Instance = new GameManager(); public static bool HasInstance => true;
    public GameManager platformInterface; public void AchievementUnlock(Achievement value) {}
    public CameraController MainCameraController = new CameraController();
    public PlayerController PrimaryPlayer;
}
class PlayerController {
    public PlayerController healthHaver => this;
    public bool IsDead => health <= 0;
    public bool IsVulnerable = true, IsDodgeRolling, rescue;
    public float health = .5f;
    public Action death, damaged;
    public void ApplyDamage(float amount,Vector2 dir,string source,CoreDamageTypes types,DamageCategory category,bool flag,object extra,bool last) {
        health -= amount;
        if (rescue && IsDead) health = .5f;
        if (IsDead) death();
        damaged?.Invoke();
    }
}
class PlayerVitals { public byte flags; public float health,armor; }
class CoopPastController {}
class DuelLockedParticipant {}
class DuelTrackedProjectile {}
class Peer { public int assignedSlot; }
class PierceProjModifier {
    public enum BeastModeStatus { NONE, BEAST_MODE_LEVEL_ONE }
    public BeastModeStatus BeastModeLevel; public bool preventPenetrationOfActors; public int penetration;
}
class Projectile {
    public Projectile gameObject => this; public Projectile BulletScriptSettings => this;
    public bool activeInHierarchy = true, surviveRigidbodyCollisions;
    public T GetComponent<T>() => default(T);
    public void DieInAir(bool suppress,bool actors,bool children,bool early) { activeInHierarchy = false; }
}
class PlayerShot {
    public uint id; public Vector2 WorldCenter; public bool activeSelf = true;
    public PlayerShot visual => this; public PlayerShot gameObject => this; public PlayerShot frame => this;
    public void SetActive(bool active) { activeSelf = active; }
}
public class Duel {
    const int MaxPeers = 3; const byte ProtocolRevision = 255;
    bool hosting => !IsClient; bool IsClient => mySlot != 0; int mySlot;
    readonly PlayerController actor = new PlayerController();
    readonly Dictionary<int,PlayerVitals> playerVitals = new Dictionary<int,PlayerVitals>();
    readonly Dictionary<ulong,PlayerShot> teammateShots = new Dictionary<ulong,PlayerShot>();
    readonly Dictionary<Projectile,PlayerShot> localPlayerShots = new Dictionary<Projectile,PlayerShot>();
    readonly List<byte[]> packets = new List<byte[]>();
    readonly Projectile outgoing = new Projectile(); int remoteHurt;
    bool CoopSlotConnected(int slot) => (duelState.coopPastDuelConnectedMask & (1 << slot)) != 0;
    bool CoopPastDuelActive() => coopPastDuelActive;
    bool IsCoopPastScene() => true;
    int CoopPastLocalSlot() => mySlot;
    bool TryGetDuelSlotPosition(int slot,out Vector2 center) { center = new Vector2(slot,0); return slot>=0; }
    void BroadcastWorldPacket(byte[] data) { Decode(data); packets.Add(data); }
    void EnterLocalDuelSpectator(PlayerController player) { coopPastDuelLocalSpectator=true; }
    void TriggerRemoteHurtPresentation(int slot) { remoteHurt++; }
    void EnterDuelPhaseOutro(int winner) { coopPastDuelWinner=winner; }
    void ResetLocalPlayerForOvertime(PlayerController player) { player.health = .5f; }
    void RestoreLocalDuelPlayerPresentation(PlayerController player) { coopPastDuelLocalSpectator=coopPastDuelLocalDead=false; }
    void ClearDuelDialogueBox() {} void SetCoopPastDuelInputLock(PlayerController player,bool locked) {}
    void ReleaseCoopPastDuelCamera() {} void LogBoth(string message) {}
    void TriggerCoopPastFinalSettlement() { throw new Exception("unexpected abort"); }
    void SendClientDuelAttackUplink(DuelPendingHit hit) { throw new Exception(); }
    void ClearCoopPastDuel() { throw new Exception(); }
    void BeginCoopPastDuel(CoopPastController controller) { throw new Exception(); }
    void PlaceLocalPlayerAtSafeDuelSpawn(byte mask) { throw new Exception(); }
    void TryHostAdvanceDialogue(int sender,byte phase,byte step) { throw new Exception(); }
    void ShowDuelDialogueLine(bool intro,byte step,int speaker) { throw new Exception(); }
    void AlignCoopLivesAfterDuelExit() { throw new Exception(); }
    __MEMBERS__
    Duel(int slot=0) {
        mySlot=slot; coopPastDuelActive=true; coopPastDuelAliveMask=3;
        duelState.coopPastDuelPhase=CoopPastDuelWire.PhaseFight; duelState.coopPastDuelRound=1;
        duelState.coopPastDuelParticipantMask=duelState.coopPastDuelConnectedMask=3;
        actor.death = () => Check(CoopPastDuelClaimsDeath(actor),"death not claimed");
        localPlayerShots[outgoing] = new PlayerShot { id=slot==0 ? 102u : 101u };
    }
    static void Check(bool ok,string message) { if(!ok) throw new Exception(message); }
    static CoopPastDuelWire.Packet Decode(byte[] data) {
        CoopPastDuelWire.Packet packet;
        Check(CoopPastDuelWire.TryRead(data,ProtocolRevision,out packet),"invalid broadcast"); return packet;
    }
    void Report(int attacker,int target,uint shot,byte kind=0,int sender=1) {
        HandleCoopPastDuelUplink(CoopPastDuelWire.BuildAttack(1,1,attacker,target,shot,.5f,0,1,0,0,0,kind,0,ProtocolRevision),
            new Peer { assignedSlot=sender });
    }
    void Tick(float now) { GameManager.Instance.PrimaryPlayer=actor; Time.realtimeSinceStartup=now; TickHostCoopPastFight(now); }
    CoopPastDuelWire.Packet[] Hits => packets.Select(Decode).Where(packet=>packet.Kind==CoopPastDuelWire.KindHit).ToArray();
    void Exchange(bool reverse,bool rescue,bool blankDuringHit,bool priorElimination=false) {
        if (priorElimination) {
            // P3's earlier death arrives just before P1 and P2 trade lethal hits.
            duelState.coopPastDuelParticipantMask = duelState.coopPastDuelConnectedMask = coopPastDuelAliveMask = 7;
            playerVitals[2] = new PlayerVitals {flags=1};
        }
        actor.rescue=rescue;
        if (blankDuringHit) actor.damaged=()=>duelBlankTerminatedShots.Add(PlayerShotKey(0,102));
        if (!reverse) teammateShots.Add(PlayerShotKey(1,101),new PlayerShot());
        Report(0,1,102); Report(0,1,102);
        if (reverse) Report(1,0,101,CoopPastDuelWire.AttackMelee);
        Tick(1);
        var hits=Hits;
        Check(hits.Length==2 && hits[0].Attacker==(reverse?0:1) && hits[1].Attacker==(reverse?1:0)
            && hits.All(hit=>hit.AliveMask==3 && hit.ConnectedMask==(priorElimination?7:3)) && hits[0].Sequence < hits[1].Sequence,
            "decoded="+string.Join(",",hits.Select(hit=>hit.Attacker+"->"+hit.Target))+" consumed="+duelState.duelConsumedHits.Count+" retired="+!outgoing.activeInHierarchy+" fx="+remoteHurt);
        Check(!outgoing.activeInHierarchy && remoteHurt==1 && duelState.duelConsumedHits.Count==2 && coopPastDuelAliveMask==(rescue?3:2),"host effects");
        var client=new Duel(1); GameManager.Instance.PrimaryPlayer=client.actor;
        foreach(var data in packets) { client.HandleCoopPastDuel(data); client.HandleCoopPastDuel(data); }
        Check(client.coopPastDuelLocalDead && client.actor.IsDead && client.remoteHurt==1 && client.outgoing.activeInHierarchy==reverse,"client damage/retirement");
        playerVitals[1]=new PlayerVitals {health=client.actor.health,flags=(byte)(client.coopPastDuelLocalDead?1:0)};
        Report(0,1,103); Report(1,0,104,CoopPastDuelWire.AttackMelee);
        Tick(1.1f);
        Check(Hits.Length==2 && duelState.duelConsumedHits.Count==2 && coopPastDuelAliveMask==(rescue?1:0),"dead attacker/target next batch");
        Tick(1.39f); Check(duelState.coopPastDuelRound==1 && coopPastDuelWinner==-1,"early terminal");
        Tick(1.6f);
        if (rescue) Check(coopPastDuelWinner==0 && duelState.coopPastDuelRound==1,"rescue should win");
        else Check(duelState.coopPastDuelRound==2 && coopPastDuelAliveMask==3 && duelState.coopPastDuelOvertimeMask==3
            && duelState.duelConsumedHits.Count==0 && !coopPastDuelLocalDead,"double KO overtime");
    }
    void RemoteFinalists(int firstReport, bool split) {
        // P1 was eliminated earlier. Both remaining clients report a projectile hitting themselves.
        duelState.coopPastDuelParticipantMask = duelState.coopPastDuelConnectedMask = 7;
        coopPastDuelAliveMask = 6;
        coopPastDuelLocalDead = coopPastDuelLocalSpectator = true;
        actor.health = 0;
        Report(2,1,201,sender:1);
        Report(1,2,101,sender:2);
        Tick(1f);
        Check(Hits.Length == 2 && Hits.All(hit => hit.AliveMask == 6), "missing remote exchange");

        var finalists = new[] {new Duel(1), new Duel(2)};
        var reports = new Dictionary<int,PlayerVitals>();
        foreach (var client in finalists) {
            GameManager.Instance.PrimaryPlayer = client.actor;
            foreach (var data in packets) client.HandleCoopPastDuel(data);
            Check(client.actor.IsDead && client.coopPastDuelLocalDead, "remote survived the hit");
            reports[client.mySlot] = new PlayerVitals {health=client.actor.health, flags=1};
        }
        playerVitals[firstReport] = reports[firstReport];
        if (split) Tick(1.1f);
        int secondReport = 3 - firstReport;
        playerVitals[secondReport] = reports[secondReport];
        Tick(split ? 1.25f : 1.1f);
        Tick(1.49f);
        Check(duelState.coopPastDuelRound == 1 && coopPastDuelWinner == -1, "early decision");
        Tick(1.51f);
        var state = Decode(packets.Last());
        Check(coopPastDuelWinner == -1 && state.Round == 2 && state.OvertimeMask == 6
            && state.AliveMask == 6 && state.SpectatorMask == 1 && coopPastDuelLocalSpectator,
            "winner=" + coopPastDuelWinner + " round=" + state.Round + " overtime=" + state.OvertimeMask);
        foreach (var client in finalists) {
            GameManager.Instance.PrimaryPlayer = client.actor;
            client.HandleCoopPastDuel(packets.Last());
            Check(!client.actor.IsDead && !client.coopPastDuelLocalSpectator, "finalist not back in combat");
        }
    }
    void SpectatorAfterElimination(int eliminated, bool beforeTick=false) {
        // P4 is following the player who dies. Two others keep fighting.
        duelState.coopPastDuelParticipantMask = duelState.coopPastDuelConnectedMask = 15;
        coopPastDuelAliveMask = 7;
        var observer = new Duel(3);
        observer.coopPastDuelLocalDead = observer.coopPastDuelLocalSpectator = true;
        observer.duelState.coopPastDuelSpectateTarget = eliminated;
        BroadcastHostCoopPastDuelState(true);
        if (beforeTick) {
            GameManager.Instance.PrimaryPlayer = actor;
            ApplyLocalDuelDamage(.5f,Vector2.right,CoreDamageTypes.Normal);
        }
        else if (eliminated == 0) teammateShots.Add(PlayerShotKey(1,101),new PlayerShot());
        else Report(0,1,102);
        Tick(1f);
        if (!beforeTick) Check(Hits.Length == 1 && Hits[0].Target == eliminated, "missing lethal hit");
        if (eliminated == 1) {
            var victim = new Duel(1);
            GameManager.Instance.PrimaryPlayer = victim.actor;
            foreach (var data in packets) victim.HandleCoopPastDuel(data);
            Check(victim.actor.IsDead, "remote victim still alive");
            playerVitals[1] = new PlayerVitals {health=victim.actor.health, flags=1};
        }
        Tick(1.1f);
        BroadcastHostCoopPastDuelState(false);
        GameManager.Instance.PrimaryPlayer = observer.actor;
        foreach (var data in packets) observer.HandleCoopPastDuel(data);
        foreach (var data in packets.AsEnumerable().Reverse()) observer.HandleCoopPastDuel(data);
        observer.UpdateDuelCamera();
        float focus = GameManager.Instance.MainCameraController.OverridePosition.x;
        Check(observer.coopPastDuelAliveMask == (7 & ~(1 << eliminated)) && observer.remoteHurt == (beforeTick ? 0 : 1)
            && observer.coopPastDuelCameraManual && focus == eliminated + 1,
            "observer alive=" + observer.coopPastDuelAliveMask + " camera slot=" + focus);
    }
    void Invalid() {
        duelBlankTerminatedShots.Add(PlayerShotKey(0,100)); Report(0,1,100); Report(0,1,102,0,2);
        duelState.duelQueuedClientHits.Add(new DuelPendingHit { Attacker=0,Target=1,ShotId=102,Damage=float.NaN });
        Tick(1);
        Check(Hits.Length==0 && outgoing.activeInHierarchy && duelState.duelConsumedHits.Count==0 && remoteHurt==0,"rejected hit committed");
        Report(0,1,102); Tick(2); Report(0,1,102); Tick(3);
        Check(Hits.Length==1 && remoteHurt==1 && !outgoing.activeInHierarchy,"valid retry or replay");
    }
    void Disconnect() {
        Report(0,1,102); Report(1,0,101,CoopPastDuelWire.AttackMelee); duelState.coopPastDuelConnectedMask=1;
        Tick(1); Tick(1.5f);
        Check(Hits.Length==0 && duelState.duelConsumedHits.Count==0 && outgoing.activeInHierarchy && !actor.IsDead && coopPastDuelWinner==0,"departed seat committed");
    }
    void DisconnectOnHit() {
        actor.health=1.5f;
        actor.damaged=()=>duelState.coopPastDuelConnectedMask=1;
        teammateShots.Add(PlayerShotKey(1,101),new PlayerShot()); Report(0,1,102);
        Tick(1);
        Check(Hits.Length==2 && Hits.All(hit=>hit.AliveMask==3 && hit.ConnectedMask==3)
            && !outgoing.activeInHierarchy && remoteHurt==1,"lost frozen exchange on disconnect");
        Report(1,0,103,CoopPastDuelWire.AttackMelee); Report(0,1,104);
        Tick(1.1f); Tick(1.6f);
        Check(Hits.Length==2 && actor.health==1 && coopPastDuelAliveMask==1 && coopPastDuelWinner==0,"stale connection reused");
    }
    void Miss() {
        var distant=new PlayerShot {WorldCenter=new Vector2(5,5)};
        teammateShots.Add(PlayerShotKey(1,101),distant);
        Tick(1);
        Check(Hits.Length==0 && outgoing.activeInHierarchy && !actor.IsDead && duelState.duelConsumedHits.Count==0,"miss produced effects");
        actor.IsDodgeRolling=true; distant.WorldCenter=default(Vector2); Tick(1.1f);
        Check(Hits.Length==0 && outgoing.activeInHierarchy && !actor.IsDead,"roll counted as hit");
        actor.IsDodgeRolling=false; Report(0,1,103); Tick(1.2f);
        Check(Hits.Length==2 && actor.IsDead && remoteHurt==1 && outgoing.activeInHierarchy,"retired unrelated shot 102");
    }
    public static void Run() {
        var failures=new List<string>();
        foreach (var test in new Dictionary<string,Action> {
            {"mutual",()=>new Duel().Exchange(false,false,false)}, {"reverse",()=>new Duel().Exchange(true,false,false)},
            {"rescue",()=>new Duel().Exchange(false,true,false)}, {"late blank",()=>new Duel().Exchange(false,false,true)},
            {"P2 reports first",()=>new Duel().RemoteFinalists(1,true)},
            {"P3 reports first",()=>new Duel().RemoteFinalists(2,true)},
            {"both reports together",()=>new Duel().RemoteFinalists(1,false)},
            {"prior elimination before final exchange",()=>new Duel().Exchange(false,false,false,true)},
            {"spectator after host death",()=>new Duel().SpectatorAfterElimination(0)},
            {"host death between ticks",()=>new Duel().SpectatorAfterElimination(0,true)},
            {"spectator after client death",()=>new Duel().SpectatorAfterElimination(1)},
            {"invalid/retry/replay",()=>new Duel().Invalid()}, {"disconnect",()=>new Duel().Disconnect()},
            {"disconnect during hit",()=>new Duel().DisconnectOnHit()}, {"miss/roll/unrelated shot",()=>new Duel().Miss()} }) {
            try { test.Value(); Console.WriteLine("PASS "+test.Key); }
            catch(Exception failure) { failures.Add(test.Key+": "+failure.Message); }
        }
        if(failures.Count!=0) throw new Exception(string.Join("; ",failures));
    }
}
}
'@
Add-Type -TypeDefinition ($code.Replace('__MEMBERS__',($members -join "`n")) + "`n" + ($units -join "`n")) -CompilerOptions '/nowarn:0649'
[BatchTest.EtgMultiplayer.Duel]::Run()
