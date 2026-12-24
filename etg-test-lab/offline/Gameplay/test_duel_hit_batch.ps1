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
    'RetireLocalDuelProjectileOnHit','StartOvertimeRound','EnterDuelPhaseFight'
$members = foreach ($tree in $index.Compilation.SyntaxTrees) {
    $tree.GetRoot().DescendantNodes() | Where-Object {
        $_.Parent.Identifier.ValueText -eq 'EtgMultiplayerPlugin' -and
        ($_.Identifier.ValueText -in $names -or $_.Declaration.Variables.Identifier.ValueText -cmatch
            '^(duelBatch.*|duelState|duelRemoteShotStates|duelBlankTerminatedShots|coopPastDuel(Active|LocalDead|LocalSpectator|AliveMask|Winner)|CoopPastDuel(TerminalWindowSeconds|HitboxHalf.*))$')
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
enum CoreDamageTypes { Normal }
enum DamageCategory { Normal }
static class Mathf { public static float Min(float first,float second) => Math.Min(first,second); }
static class Time { public static float realtimeSinceStartup; }
class GameManager {
    public static GameManager Instance = new GameManager(); public static bool HasInstance => true;
    public GameManager platformInterface; public void AchievementUnlock(Achievement value) {}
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
    bool TryGetDuelSlotPosition(int slot,out Vector2 center) { center = default(Vector2); return true; }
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
    void Exchange(bool reverse,bool rescue,bool blankDuringHit) {
        actor.rescue=rescue;
        if (blankDuringHit) actor.damaged=()=>duelBlankTerminatedShots.Add(PlayerShotKey(0,102));
        if (!reverse) teammateShots.Add(PlayerShotKey(1,101),new PlayerShot());
        Report(0,1,102); Report(0,1,102);
        if (reverse) Report(1,0,101,CoopPastDuelWire.AttackMelee);
        Tick(1);
        var hits=Hits;
        Check(hits.Length==2 && hits[0].Attacker==(reverse?0:1) && hits[1].Attacker==(reverse?1:0)
            && hits.All(hit=>hit.AliveMask==3 && hit.ConnectedMask==3) && hits[0].Sequence < hits[1].Sequence,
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
