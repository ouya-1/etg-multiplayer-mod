using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using EtgMultiplayer;

// Only game/transport endpoints are fixtures. The runner extracts the real status
// Tick/Send/Reset and form Read/Tick/Flush/Handle/Apply/Clear methods from -SourceDirectory.
public struct Color {
    public float r, g, b, a;
    public Color(float r, float g, float b, float a) { this.r=r; this.g=g; this.b=b; this.a=a; }
}
public static class Time { public static float unscaledTime; }
public static class BraveTime { public static float DeltaTime; }
public static class Mathf {
    public static float Abs(float value) { return Math.Abs(value); }
    public static int RoundToInt(float value) { return (int)Math.Round(value); }
    public static int Clamp(int value, int low, int high) { return Math.Max(low, Math.Min(high, value)); }
    public static float Clamp01(float value) { return value < 0 ? 0 : value > 1 ? 1 : value; }
    public static float Min(float left, float right) { return Math.Min(left, right); }
}
public sealed class HealthHaver { public bool IsDead; }
public struct Vector3 {
    public float x, y, z;
    public Vector2 XY() { return new Vector2 { x=x, y=y }; }
}
public struct Vector2 {
    public float x, y;
    public Vector3 ToVector3ZUp(float z) { return new Vector3 { x=x, y=y, z=z }; }
    public Vector2 Quantize(float step) { return new Vector2 { x=(float)Math.Round(x/step)*step, y=(float)Math.Round(y/step)*step }; }
    public static implicit operator Vector3(Vector2 value) { return value.ToVector3ZUp(0); }
}
public sealed class Transform { public Vector3 position; }
public sealed class Sprite : tk2dBaseSprite { public Vector2 WorldTopCenter; }
public sealed class Renderer { public bool enabled; public Material material = new Material(), sharedMaterial = new Material(); }
public class tk2dBaseSprite {
    public Transform transform = new Transform();
    public Renderer renderer = new Renderer();
    public bool usesOverrideMaterial;
    public Color color;
    public void UpdateZDepth() { }
}
public sealed class GameActorEffect { public bool PlaysVFXOnActor; }
public sealed class PixelCollider { public Vector2 UnitBottomCenter, UnitTopCenter; public bool Enabled; }
public sealed class Material {
    public bool HasProperty(string property) { return true; }
    public float GetFloat(string property) { return 0f; }
    public void SetFloat(string property, float value) { }
    public void SetColor(string property, Color value) { }
    public void EnableKeyword(string keyword) { }
    public void DisableKeyword(string keyword) { }
}
public sealed class GameObject {
    public Transform transform = new Transform();
    public object Component;
    public T GetComponent<T>() where T : class { return Component as T; }
}
public sealed class SpecRigidbody {
    public bool CollideWithOthers = true;
    public PixelCollider HitboxPixelCollider;
    public List<PixelCollider> PixelColliders = new List<PixelCollider>();
}
public sealed class DisplacedImageController { private AIActor m_host; public float Fade; }
public sealed class AIActor {
    private static int nextInstanceId;
    private readonly int instanceId = ++nextInstanceId;
    public GameObject gameObject = new GameObject();
    public Transform transform { get { return gameObject.transform; } }
    public Sprite sprite = new Sprite();
    public Renderer renderer = new Renderer();
    public GameObject ShadowObject = new GameObject();
    public HealthHaver healthHaver = new HealthHaver();
    public BehaviorSpeculator behaviorSpeculator = new BehaviorSpeculator();
    public SpecRigidbody specRigidbody = new SpecRigidbody();
    public string EnemyGuid = "fixture-keybullet";
    public bool IsGone;
    public byte flags;
    public Color tint = new Color(1, 1, 1, 0);
    public byte appliedFormState;
    public bool procedurallyOutlined;
    public int GetInstanceID() { return instanceId; }
    public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    public void SetOutlines(bool value) { }
}
public sealed class tk2dSprite : tk2dBaseSprite { }
public static class SpriteOutlineManager {
    public static bool HasOutline(tk2dBaseSprite sprite) { return false; }
    public static Material GetOutlineMaterial(tk2dBaseSprite sprite) { return new Material(); }
}
public sealed class BehaviorSpeculator {
    public IList OverrideBehaviors = new ArrayList(), TargetBehaviors = new ArrayList();
    public IList MovementBehaviors = new ArrayList(), AttackBehaviors = new ArrayList(), OtherBehaviors = new ArrayList();
}
public sealed class AttackBehaviorGroup {
    public sealed class AttackGroupItem { public object Behavior; }
    public IList AttackBehaviors = new ArrayList();
}
public sealed class BloodbulonController { private int m_state; private bool m_isTransitioning; }
public sealed class TBulonController { private int m_state; }
public sealed class ShelletonRespawnController { private int m_state; }
public sealed class GripMasterController { private bool m_isEnemy; }
public sealed class TransformBehavior { private int m_state; }
public sealed class KeybulletFleeBehavior {
    private int m_state;
    public KeybulletFleeBehavior(int state) { m_state=state; }
    public void SetState(int state) { m_state=state; }
}
public sealed class WizardSpinShootBehavior {
    private enum SpinShootState { None, Spawn, Prefire, Fire }
    private SpinShootState m_state;
    private bool m_isCharmed;
}
public static class AccessTools {
    public static FieldInfo Field(Type owner, string name) {
        return owner.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
    }
}

public partial class EtgMultiplayerPlugin {
    private void TrackClientGunjurerSpin(int id, EnemyState state) { }
    private sealed class EnemyState { public AIActor actor, formActor; public object formSource; public byte formAdapter; public string guid; public bool displacerImage; public byte wizardSpinPhase; public bool wizardSpinCharmed; }
    private sealed class EnemyStatusVfx {
        public GameObject stunVfx;
        public tk2dBaseSprite debuffVfx = null;
        public readonly List<GameObject> objects = new List<GameObject>();
        public readonly List<string> identifiers = new List<string>();
    }
    private bool sessionStarted = true, hosting, enemyStatusActive;
    private bool verboseLogs;
    private bool IsClient { get { return !hosting; } }
    private const byte ProtocolRevision = 94;
    // Fixture fields also let the unmodified accepted sender compile before refresh clocks exist.
    private float enemyStatusTimer, enemyStatusPendingTimer, enemyStatusRefreshTimer;
    private float enemyFormNextAt, enemyFormRefreshAt;
    private long enemyStatusSent, enemyStatusChanges, enemyStatusLogged;
    private long enemyFormSent, enemyFormReceived, enemyFormApplied, enemyFormUnknown, enemyFormInvalid;
    private int enemyFormLogLines, enemyFormTraceLines;
    private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
    private readonly Dictionary<int, EnemyStatusSample> enemyStatusLastSent = new Dictionary<int, EnemyStatusSample>();
    private readonly Dictionary<int, PendingEnemyStatus> enemyStatusPending = new Dictionary<int, PendingEnemyStatus>();
    private readonly Dictionary<int, EnemyFlashState> enemyFlashByEntity = new Dictionary<int, EnemyFlashState>();
    private sealed class EnemyFlashState { public byte seq; public float elapsed = -1f; }
    private static void RestoreEnemyFlash(AIActor actor, EnemyFlashState flash) { }
    private readonly Dictionary<int, uint> enemyStatusSequenceSeen = new Dictionary<int, uint>();
    private uint enemyStatusSequence;
    private readonly Dictionary<int, byte> enemyFlashSeqSeen = new Dictionary<int, byte>();
    private readonly Dictionary<int, EnemyStatusVfx> enemyStatusVfxByEntity = new Dictionary<int, EnemyStatusVfx>();
    private readonly List<int> enemyStatusVfxScratch = new List<int>();
    private readonly List<EnemyFormWire.Record> enemyFormBatch = new List<EnemyFormWire.Record>();
    private readonly Dictionary<int, EnemyFormWire.Record> enemyFormLastSent = new Dictionary<int, EnemyFormWire.Record>();
    private readonly Dictionary<int, byte> enemyFormSeqSeen = new Dictionary<int, byte>();
    private readonly List<int> enemyFormScratchIds = new List<int>();
    private readonly HashSet<int> enemyFormSkipped = new HashSet<int>();
    private readonly Dictionary<int, Material> enemyFormDisplacerOutlineMaterials = new Dictionary<int, Material>();
    private readonly List<byte[]> attempted = new List<byte[]>();
    private EtgMultiplayerPlugin peer;
    private bool dropNext, failNext;
    private bool BroadcastWorldPacket(byte[] data) {
        attempted.Add((byte[])data.Clone());
        if (failNext) { failNext=false; return false; }
        if (dropNext) { dropNext=false; return true; }
        if (peer != null) {
            if (data[4] == EnemyFormWire.Message) peer.HandleEnemyForm(data);
            else peer.DeliverStatusEndpoint(data);
        }
        return true;
    }
    // Status receive/material/Flash are deliberately not part of this sender regression.
    private void DeliverStatusEndpoint(byte[] data) {
        for (int i=0; i<data[6]; i++) {
            int offset=8+i*EnemyStatusRecordSize;
            EnemyState state;
            if (!enemyStates.TryGetValue(BitConverter.ToUInt16(data, offset), out state)) continue;
            state.actor.flags=data[offset+2];
            state.actor.tint=new Color(data[offset+3]/255f, data[offset+4]/255f, data[offset+5]/255f, data[offset+6]/255f);
        }
    }
    private static void ReadEnemyStatus(AIActor actor, out byte flags, out Color tint) { flags=actor.flags; tint=actor.tint; }
    private byte FlashSeqOf(int id, out int collider) { collider = -1; EnemyFlashState flash; return enemyFlashByEntity.TryGetValue(id, out flash) ? flash.seq : (byte)0; }
    private void TickEnemyFlash(float dt) { }
    private void TickPendingEnemyStatus(float dt) { }
    private void TickBurningSparks(float dt) { }
    private static GameActorEffect StatusEffectFor(string identifier) { return null; }
    private void DropEnemyStatusVfx(int id) { enemyStatusVfxByEntity.Remove(id); }
    private void ApplyKeybulletFade(AIActor actor, byte adapter, byte state) { actor.appliedFormState=state; }
    private static bool EnemyFormTraceAll() { return false; }
    private void EnemyFormTrace(string message) { }
    private static string EnemyFormGuid(AIActor actor) { return actor.EnemyGuid; }
    private static string EnemyFormSkipReason(AIActor actor) { return "fixture-no-adapter"; }
    private static uint EnemyFormClock() { return 0; }
    private void LogBoth(string message) { }

    private static int checks, failures;
    private static void Check(bool value, string label) {
        checks++;
        if (!value) { failures++; Console.WriteLine("FAIL " + label); }
    }
    private static AIActor Keybullet(int formState) {
        AIActor actor = new AIActor();
        actor.behaviorSpeculator.MovementBehaviors.Add(new KeybulletFleeBehavior(formState));
        return actor;
    }
    private static void FormTick(EtgMultiplayerPlugin host, float now) { Time.unscaledTime=now; host.TickEnemyForm(); }
    private static void StatusStability() {
        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting=true };
        host.enemyStates[1] = new EnemyState { actor=new AIActor { flags=1, tint=new Color(.3f, 1, .4f, 1) } };
        host.enemyFlashByEntity[1]=new EnemyFlashState { seq=7 };
        host.TickEnemyStatus(.125f);
        Check(host.attempted.Count==1, "status change emits at the first sample");
        for (int i=0; i<6; i++) host.TickEnemyStatus(.125f);
        Check(host.attempted.Count==1, "stable status is quiet before the one-second deadline");
        host.TickEnemyStatus(.125f);
        Check(host.attempted.Count==2, "stable status refreshes at the one-second deadline");
        if (host.attempted.Count>=2) {
            byte[] first=host.attempted[0], refresh=host.attempted[1];
            Check(refresh[10]==first[10] && refresh[11]==first[11] && refresh[12]==first[12]
                && refresh[13]==first[13] && refresh[14]==first[14] && refresh[15]==7,
                "status refresh carries the complete current state and existing flash sequence");
        }
        Check(host.enemyStatusChanges==1, "status heartbeat is not counted as a new change");
        host.TickEnemyStatus(.125f);
        Check(host.attempted.Count==2, "status refresh clock restarts after the deadline");
    }
    private static void StatusLostClear() {
        EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
        AIActor mirror = new AIActor(); client.enemyStates[1]=new EnemyState { actor=mirror };
        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting=true, peer=client };
        AIActor actor = new AIActor { flags=1, tint=new Color(.3f, 1, .4f, 1) };
        host.enemyStates[1]=new EnemyState { actor=actor };
        host.TickEnemyStatus(.125f);
        Check(mirror.flags==1 && mirror.tint.a==1, "initial poison snapshot reaches status endpoint");
        host.dropNext=true; actor.flags=0; actor.tint=new Color(1, 1, 1, 0);
        host.TickEnemyStatus(.125f);
        Check(host.attempted.Count==2 && host.attempted[1][10]==0 && mirror.flags==1,
            "lost poison clear was emitted immediately but did not reach endpoint");
        for (int i=0; i<5; i++) host.TickEnemyStatus(.125f);
        Check(host.attempted.Count==2 && mirror.flags==1, "lost clear does not cause per-sample retries");
        host.TickEnemyStatus(.125f);
        Check(host.attempted.Count==3 && mirror.flags==0 && mirror.tint.a==0,
            "lost poison clear converges from the next full status refresh");
        Check(host.enemyStatusChanges==2, "recovering poison clear preserves true change count");
    }
    private static void StatusSendFailure() {
        EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
        AIActor mirror = new AIActor(); client.enemyStates[1]=new EnemyState { actor=mirror };
        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting=true, peer=client, failNext=true };
        host.enemyStates[1]=new EnemyState { actor=new AIActor { flags=1 } };
        host.TickEnemyStatus(.125f);
        Check(host.attempted.Count==1 && mirror.flags==0, "status sender failure consumes initial attempt");
        for (int i=0; i<6; i++) host.TickEnemyStatus(.125f);
        Check(host.attempted.Count==1, "failed status send is not retried each sample");
        host.TickEnemyStatus(.125f);
        Check(host.attempted.Count==2 && mirror.flags==1, "failed status send recovers on the next refresh");
    }
    private static void StatusResetClock() {
        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting=true };
        host.enemyStates[1]=new EnemyState { actor=new AIActor() };
        for (int i=0; i<5; i++) host.TickEnemyStatus(.125f);
        host.ResetEnemyStatusState();
        host.TickEnemyStatus(.125f);
        for (int i=0; i<3; i++) host.TickEnemyStatus(.125f);
        Check(host.attempted.Count==2, "status reset clears the previous refresh deadline");
    }
    private static void SnapshotIds(EtgMultiplayerPlugin host, bool form, int expected, string label) {
        HashSet<int> ids = new HashSet<int>();
        bool valid=true, unique=true;
        foreach (byte[] data in host.attempted) {
            int count=form ? data[5] : data[6];
            valid &= data.Length<=WireProtocol.MaxInnerPayload;
            valid &= form ? count<=64 && EnemyFormWire.Valid(data, ProtocolRevision) : AcceptsStatusShape(data);
            for (int i=0; i<count; i++) unique &= ids.Add(BitConverter.ToUInt16(data, 8+i*(form ? 8 : EnemyStatusRecordSize)));
        }
        Check(valid && unique && ids.Count==expected, label);
    }
    private static void StatusRefreshCapacity() {
        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting=true };
        for (int id=0; id<300; id++) host.enemyStates[id]=new EnemyState { actor=new AIActor() };
        host.TickEnemyStatus(.125f); host.attempted.Clear();
        host.TickEnemyStatus(.875f);
        SnapshotIds(host, false, 300, "full status refresh retains 60-record gate and datagram budget");
        Check(host.enemyStatusChanges==300, "large status refresh does not inflate changes");
    }
    private static void FormStability() {
        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting=true };
        AIActor actor=Keybullet(3);
        host.enemyStates[1]=new EnemyState { actor=actor };
        FormTick(host, 10);
        Check(host.attempted.Count==1 && host.attempted[0][11]==3, "real form sampler emits Keybullet state three immediately");
        FormTick(host, 10.125f); FormTick(host, 10.875f);
        Check(host.attempted.Count==1, "stable form is quiet before the one-second deadline");
        FormTick(host, 11);
        Check(host.attempted.Count==2, "stable form refreshes at the one-second deadline");
        if (host.attempted.Count>=2)
            Check(host.attempted[1][10]==EnemyFormWire.AdapterKeybullet && host.attempted[1][11]==3
                && host.attempted[1][12]==EnemyFormWire.FlagTransitioning && host.attempted[1][13]==1,
                "form heartbeat preserves current adapter state flags and sequence");
        actor.behaviorSpeculator.MovementBehaviors.Clear();
        actor.EnemyGuid = "45192ff6d6cb43ed8f1a874ab6bef316";
        host.enemyStates[1].guid=actor.EnemyGuid;
        FormTick(host, 11.125f);
        Check(host.attempted.Count==3, "switching into Displacer form refreshes before the old deadline");
        if (host.attempted.Count>=3)
            Check(host.attempted[2][10]==EnemyFormWire.AdapterDisplacer
                && host.attempted[2][13]==2, "adapter transition advances the shared entity sequence");
        FormTick(host, 11.25f);
        Check(host.attempted.Count==3, "form refresh clock restarts after the deadline");
    }
    private static void FormLostTransition() {
        EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
        AIActor mirror=Keybullet(0); client.enemyStates[1]=new EnemyState { actor=mirror };
        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting=true, peer=client };
        AIActor actor=Keybullet(0); host.enemyStates[1]=new EnemyState { actor=actor };
        FormTick(host, 20);
        ((KeybulletFleeBehavior)actor.behaviorSpeculator.MovementBehaviors[0]).SetState(3);
        actor.IsGone=true; host.dropNext=true;
        FormTick(host, 20.125f);
        Check(host.attempted.Count==2 && host.attempted[1][11]==3 && client.enemyFormApplied==1,
            "lost Keybullet transition was emitted immediately but not applied");
        Check(host.attempted.Count==2 && host.attempted[1][13]!=host.attempted[0][13],
            "form state change advances its entity sequence");
        FormTick(host, 20.875f);
        Check(host.attempted.Count==2 && !mirror.IsGone, "lost form transition does not cause per-sample retries");
        FormTick(host, 21);
        Check(host.attempted.Count==3 && client.enemyFormApplied==2 && mirror.IsGone && mirror.appliedFormState==3,
            "lost Keybullet transition converges through real form Handle and Apply on refresh");
        if (host.attempted.Count>=3)
            Check(host.attempted[2][13]==host.attempted[1][13], "form transition refresh is not a second sequence event");
    }
    private static void FormBeforeEntity() {
        EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting=true, peer=client };
        AIActor actor=Keybullet(3); actor.IsGone=true;
        host.enemyStates[1]=new EnemyState { actor=actor };
        FormTick(host, 30);
        Check(client.enemyFormUnknown==1 && client.enemyFormApplied==0, "form before entity is discarded by the existing receiver");
        AIActor mirror=Keybullet(0); client.enemyStates[1]=new EnemyState { actor=mirror };
        FormTick(host, 30.875f);
        Check(client.enemyFormApplied==0, "form before entity awaits the scheduled refresh without new pending storage");
        FormTick(host, 31);
        Check(client.enemyFormUnknown==1 && client.enemyFormApplied==1 && mirror.IsGone && mirror.appliedFormState==3,
            "form before entity recovers from the subsequent full refresh");
    }
    private static void FormSendFailure() {
        EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
        client.enemyStates[1]=new EnemyState { actor=Keybullet(0) };
        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting=true, peer=client, failNext=true };
        host.enemyStates[1]=new EnemyState { actor=Keybullet(3) };
        FormTick(host, 40); FormTick(host, 40.875f);
        Check(host.attempted.Count==1 && client.enemyFormApplied==0, "failed form send is not retried each sample");
        FormTick(host, 41);
        Check(host.attempted.Count==2 && client.enemyFormApplied==1
            && client.enemyStates[1].actor.appliedFormState==3, "failed form send recovers on the next refresh");
    }
    private static void FormResetClock() {
        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting=true };
        host.enemyStates[1]=new EnemyState { actor=Keybullet(3) };
        FormTick(host, 50); host.ClearEnemyForm(); FormTick(host, 50.5f); FormTick(host, 51);
        Check(host.attempted.Count==2, "form clear discards the previous refresh deadline");
    }
    private static void FormRefreshCapacity() {
        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting=true };
        for (int id=0; id<300; id++) host.enemyStates[id]=new EnemyState { actor=Keybullet(3) };
        for (int i=0; i<5; i++) FormTick(host, 60+i*.125f);
        host.attempted.Clear(); FormTick(host, 61);
        SnapshotIds(host, true, 300, "full form refresh covers all entities without starving beyond the 64-record batch");
    }
    public static int Main() {
        StatusStability(); StatusLostClear(); StatusSendFailure(); StatusResetClock(); StatusRefreshCapacity();
        FormStability(); FormLostTransition(); FormBeforeEntity(); FormSendFailure(); FormResetClock(); FormRefreshCapacity();
        Console.WriteLine("checks=" + checks + " failures=" + failures);
        return failures==0 ? 0 : 1;
    }
}
