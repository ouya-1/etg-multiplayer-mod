using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dungeonator { }
namespace UnityEngine
{
    public struct Vector2 { public static Vector2 zero { get { return new Vector2(); } } }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x=horizontal; y=vertical; z=depth; }
        public static Vector3 zero { get { return new Vector3(); } }
        public object GetAbsoluteRoom() { return null; }
    }
    public static class Time { public static float unscaledTime; }
    public sealed class Transform { public Vector3 position; }
}
public sealed class HealthHaver
{
    public float CursedMaximum, Armor=1;
    public bool PreventAllDamage=true;
    public float GetCurrentHealth() { return 2; }
    public float GetMaxHealth() { return 3; }
}
public sealed class SpeculativeRigidbody { public Vector2 Velocity; }
public sealed class Gun
{
    public bool IsPreppedForThrow;
    public object CurrentOwner;
    public void CeaseAttack(bool suppress) { throw new NotSupportedException(); }
}
public sealed class PlayerController
{
    public readonly Transform transform=new Transform();
    public readonly HealthHaver healthHaver=new HealthHaver();
    public readonly SpeculativeRigidbody specRigidbody=new SpeculativeRigidbody();
    public Gun CurrentGun;
    public bool inputLocked;
    public bool IsDarkSoulsHollow, IsFalling;
    public int moves;
    public int GetInstanceID() { return 7; }
    public void Reinitialize() { moves++; }
    public void ForceChangeRoom(object room) { }
    public void SetInputOverride(string name) { inputLocked=true; }
    public void ClearInputOverride(string name) { inputLocked=false; }
}
public sealed class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance!=null; } }
    public bool IsLoadingLevel;
    public PlayerController PrimaryPlayer=new PlayerController();
    public MainCameraController MainCameraController=new MainCameraController();
}
public sealed class MainCameraController { public void ForceToPlayerPosition(PlayerController player) { } }
public sealed class Pixelator
{
    public static readonly Pixelator Instance=new Pixelator();
    public void FadeToBlack(float duration,bool reverse) { }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const uint Magic=0x4D475445;
        private const byte ProtocolRevision=255,LifePhaseRecovering=5;
        private bool IsClient=true,sessionStarted=true,clientRecoveryRequired,clientHostResumeRequired;
        private byte mySlot=1;
        private int myFloor=3,manualPeer;
        private readonly Guid participantId=Guid.NewGuid();
        private bool localGunSoulWaiting=true,localDowned=true,localCloneWaiting=true,localHeroEligible=true;
        private int localGunSoulCursedMaximum;
        private byte localLifePhase;
        private float localRecoveryStart,vitalsSendTimer=1;
        private uint gunSoulPersonalSequence=4,gunSoulWorldHistoryApplied=6,gunSoulWorldOnlineStartSequence=4;
        private bool gunSoulWorldRecovering=true,gunSoulWorldRecoveryReady=true,gunSoulWorldOnlineResultApplied;
        private bool gunSoulOnlineRevivalFailed;
        private float gunSoulWorldRequestAt;
        private GunSoulRecovery gunSoulOnlineRevival;
        private GunSoulRecoveryRevival gunSoulRecoveryRevival;
        private PlayerController coopProtectedPlayer;
        private int coopProtectedPlayerId;
        private bool recoverySavedPreventDamage=true,coopSavedPreventDamage;
        private const string RecoveryInput="recovery";
        private PlayerController recoveryProtectedPlayer;
        private long recoveryCeaseSkipped,recoveryCeaseFailures;
        private bool DebugModeEnabled,DebugGodModeSelected;
        private readonly HashSet<PlayerController> godModePlayers=new HashSet<PlayerController>();
        private uint localBonfireSequence;
        private byte[] pendingGunSoulBonfire;
        private object gunSoulWorldPendingLive;
        private GunSoulResetWire.Frame gunSoulWorldEnd;
        private GunSoulResetPlan gunSoulReset;
        private int persists;
        private sealed class GunSoulResetPlan
        {
            public GunSoulResetWire.Frame frame;
            public readonly Dictionary<int,byte> receipts=new Dictionary<int,byte>();
        }
        private readonly object currentFloorDescriptor=new object();
        private uint drillRoomAppliedSequence;
        private readonly List<GunSoulResetWire.Frame> gunSoulRecoveryResults=new List<GunSoulResetWire.Frame>();
        private readonly List<byte[]> sent=new List<byte[]>();
        private bool helperReady;
        private int helperCalls,ghostApplications,corpseReleases;
        private readonly PlayerVitals localVitals=new PlayerVitals();
        private sealed class PlayerVitals
        {
            public int deaths=2;
            public uint sequence=3;
            public float health, maximum=6, armor;
            public byte flags=61;
        }
        private sealed class GunSoulRecovery
        {
            public bool waiting,hollow;
            public int pendingCursedMaximum;
            public float cursedMaximum;
            public uint personalSequence;
        }
        private sealed class GunSoulRecoveryRevival { public bool failed; }
        private static class GunSoulResetWire
        {
            public const byte AckMessage=0xF1;
            public sealed class Frame
            {
                public uint sequence;
                public Guid participant;
                public int deaths;
                public byte members=2;
                public byte phase;
                public short cellX,cellY;
            }
        }
        private uint? GunSoulWorldRecoveryTopologyCut { get { return null; } }
        private void TickGunSoulWorldRecovery(bool personalReady,bool topologyReady) { }
        private bool NativeFloorReady(object descriptor) { return true; }
        private void LogBoth(string message) { throw new NotSupportedException(message); }
        private void HandleGunSoulWorldRequest(byte[] packet,int slot) { throw new NotSupportedException(); }
        private void PersistClientRecovery() { persists++; }
        private void ReleaseGhostCorpse(int slot) { corpseReleases++; }
        private void SendWorldPacket(byte[] packet,int target) { sent.Add((byte[])packet.Clone()); }
        private void ApplyCoopDowningNative(PlayerController player,Action validate) { ghostApplications++; }
        private bool PrepareGunSoulRecoveryRevival(GunSoulRecovery saved,int deaths,int floor,uint sequence,
            Vector3 position,out uint applied)
        {
            helperCalls++;applied=0;
            if(!helperReady)return false;
            GameManager.Instance.PrimaryPlayer.transform.position=position;
            gunSoulPersonalSequence=sequence;applied=sequence;
            return true;
        }
        private static int checks,failures,cases;
        private static void Check(bool condition,string name)
        {
            checks++;
            if(!condition)failures++;
            Console.WriteLine((condition?"PASS ":"FAIL ")+name);
        }
        private static EtgMultiplayerPlugin Fixture()
        {
            GameManager.Instance=new GameManager();
            EtgMultiplayerPlugin plugin=new EtgMultiplayerPlugin();
            plugin.coopProtectedPlayer=GameManager.Instance.PrimaryPlayer;plugin.coopProtectedPlayerId=7;
            Time.unscaledTime=1;
            return plugin;
        }
        private static GunSoulResetWire.Frame Result(uint sequence,Guid owner,short horizontal,short vertical)
        { return new GunSoulResetWire.Frame {sequence=sequence,participant=owner,deaths=2,cellX=horizontal,cellY=vertical}; }
        private static bool At(PlayerController player,float horizontal,float vertical)
        { return player.transform.position.x==horizontal&&player.transform.position.y==vertical&&player.transform.position.z==-.1f; }
        private static void RunCases()
        {
            cases++;
            EtgMultiplayerPlugin waiting=Fixture();
            waiting.gunSoulWorldRecoveryReady=false;waiting.TickGunSoulOnlineRecovery();
            Check(waiting.sent.Count==0&&!waiting.gunSoulWorldOnlineResultApplied,"incomplete world never acknowledges");
            waiting.gunSoulWorldRecoveryReady=true;waiting.TickGunSoulOnlineRecovery();
            Check(waiting.localGunSoulWaiting&&waiting.localDowned&&waiting.helperCalls==0
                &&waiting.gunSoulWorldOnlineResultApplied&&waiting.sent.Count==1,
                "unselected waiting player completes world recovery without resurrection");

            cases++;
            EtgMultiplayerPlugin other=Fixture();
            other.gunSoulRecoveryResults.Add(Result(6,Guid.NewGuid(),30,31));other.TickGunSoulOnlineRecovery();
            Check(other.localGunSoulWaiting&&other.localDowned&&other.helperCalls==0&&other.sent.Count==1
                &&other.ghostApplications==1&&At(GameManager.Instance.PrimaryPlayer,30.5f,31.5f),
                "other selected player result moves waiting ghost and allows ACK");

            cases++;
            EtgMultiplayerPlugin own=Fixture();
            own.gunSoulRecoveryResults.Add(Result(5,own.participantId,10,11));own.TickGunSoulOnlineRecovery();
            Check(own.localGunSoulWaiting&&own.localDowned&&own.gunSoulPersonalSequence==4
                &&own.sent.Count==0&&!own.gunSoulWorldOnlineResultApplied,"pending helper cannot commit or ACK");
            own.helperReady=true;own.TickGunSoulOnlineRecovery();
            Check(own.gunSoulPersonalSequence==5&&At(GameManager.Instance.PrimaryPlayer,10.5f,11.5f)
                &&own.sent.Count==1&&own.sent[0][5]==3,"completed helper commits personal result and phase3");
            Check(!own.localDowned&&!own.localGunSoulWaiting&&!own.localCloneWaiting&&!own.localHeroEligible
                &&own.coopProtectedPlayer==null&&own.coopProtectedPlayerId==0&&own.corpseReleases==1
                &&own.localVitals.sequence==4&&own.vitalsSendTimer==0&&own.localLifePhase==LifePhaseRecovering
                &&!own.recoverySavedPreventDamage,"completed revival retires ghost ownership and protection snapshot");
            Check(own.localVitals.health==2&&own.localVitals.maximum==3&&own.localVitals.armor==1
                &&own.localVitals.flags==0,"completed revival publishes native vitals without dead eligibility flags");
            PlayerController revived=GameManager.Instance.PrimaryPlayer;
            Check(revived.inputLocked&&revived.healthHaver.PreventAllDamage&&own.gunSoulWorldRecovering,
                "local completion keeps real input and damage protection until phase3 acknowledgement");
            byte[] staleReceipt=(byte[])own.sent[0].Clone();staleReceipt[8]--;
            own.HandleGunSoulAck(staleReceipt,1);
            Check(own.gunSoulWorldRecovering&&revived.inputLocked&&own.persists==0,
                "stale phase3 receipt cannot release recovery protection");
            own.HandleGunSoulAck(own.sent[0],1);
            Check(!own.gunSoulWorldRecovering&&!revived.inputLocked&&!revived.healthHaver.PreventAllDamage
                &&own.persists==1,"matching phase3 receipt releases original damage and input protection");
            own.HandleGunSoulAck(own.sent[0],1);
            Check(own.persists==1,"duplicate phase3 receipt does not publish again");

            cases++;
            EtgMultiplayerPlugin afterOwn=Fixture();
            afterOwn.gunSoulRecoveryResults.Add(Result(5,afterOwn.participantId,10,11));
            afterOwn.gunSoulRecoveryResults.Add(Result(6,Guid.NewGuid(),40,41));afterOwn.helperReady=true;
            GameManager.Instance.PrimaryPlayer.IsFalling=true;
            afterOwn.TickGunSoulOnlineRecovery();
            Check(At(GameManager.Instance.PrimaryPlayer,40.5f,41.5f)&&afterOwn.gunSoulWorldOnlineStartSequence==6,
                "later result in own completion tick determines final position");
            Check(!afterOwn.localDowned&&afterOwn.ghostApplications==0&&afterOwn.localVitals.flags==2,
                "completed own revival is not made ghost by later result");
            int moves=GameManager.Instance.PrimaryPlayer.moves,calls=afterOwn.helperCalls;
            afterOwn.TickGunSoulOnlineRecovery();
            Check(GameManager.Instance.PrimaryPlayer.moves==moves&&afterOwn.helperCalls==calls
                &&afterOwn.corpseReleases==1,"repeated tick resends ACK without replaying personal effects");

            cases++;
            EtgMultiplayerPlugin failed=Fixture();
            failed.gunSoulRecoveryResults.Add(Result(5,failed.participantId,10,11));
            failed.gunSoulRecoveryRevival=new GunSoulRecoveryRevival {failed=true};
            failed.TickGunSoulOnlineRecovery();failed.TickGunSoulOnlineRecovery();
            Check(failed.localDowned&&failed.localGunSoulWaiting&&failed.gunSoulOnlineRevivalFailed
                &&failed.sent.Count==0&&!failed.gunSoulWorldOnlineResultApplied,"failed revival remains blocked without ACK");

            cases++;
            EtgMultiplayerPlugin clearedWaiting=Fixture();
            clearedWaiting.localGunSoulWaiting=false;
            clearedWaiting.gunSoulRecoveryResults.Add(Result(5,clearedWaiting.participantId,10,11));
            clearedWaiting.helperReady=true;clearedWaiting.TickGunSoulOnlineRecovery();
            Check(clearedWaiting.helperCalls==1&&clearedWaiting.gunSoulPersonalSequence==5
                &&!clearedWaiting.localDowned&&clearedWaiting.sent.Count==1,
                "unconsumed own result revives even after local waiting was cleared");

            cases++;
            EtgMultiplayerPlugin protectedBeforeDeath=Fixture();protectedBeforeDeath.coopSavedPreventDamage=true;
            protectedBeforeDeath.gunSoulRecoveryResults.Add(Result(5,protectedBeforeDeath.participantId,10,11));
            protectedBeforeDeath.helperReady=true;protectedBeforeDeath.TickGunSoulOnlineRecovery();
            protectedBeforeDeath.HandleGunSoulAck(protectedBeforeDeath.sent[0],1);
            Check(GameManager.Instance.PrimaryPlayer.healthHaver.PreventAllDamage
                &&!GameManager.Instance.PrimaryPlayer.inputLocked,"phase3 preserves pre-death damage protection");

            cases++;
            EtgMultiplayerPlugin checkpoint=Fixture();checkpoint.clientHostResumeRequired=true;
            checkpoint.TickGunSoulOnlineRecovery();
            Check(checkpoint.helperCalls==0&&checkpoint.sent.Count==0,"host checkpoint does not enter online recovery");
        }
        public static int Main()
        {
            try { RunCases(); }
            catch(Exception error) { failures++;Console.WriteLine("FAIL harness: "+error); }
            Console.WriteLine("SUMMARY cases="+cases+" checks="+checks+" failures="+failures+" nativeUnityExecution=false");
            return failures==0?0:1;
        }
    }
}
