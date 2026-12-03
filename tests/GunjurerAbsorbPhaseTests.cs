using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using EtgMultiplayer;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float xValue, float yValue) { x = xValue; y = yValue; }
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float xValue, float yValue, float zValue) { x = xValue; y = yValue; z = zValue; }
        public static explicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }

    public sealed class Transform { public Vector3 position; }
    public sealed class Material { }
    public static class Time { public static float unscaledTime; }

    public sealed class GameObject
    {
        public bool activeInHierarchy = true;
        public object component;
        public int componentLookups;
        public Transform transform = new Transform();
        public T GetComponent<T>() where T : class { componentLookups++; return component as T; }
    }
}

namespace HarmonyLib
{
    public static class AccessTools
    {
        public static FieldInfo Field(Type owner, string name)
        {
            return owner.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        }
    }
}

public sealed class BloodbulonController { public int m_state; public bool m_isTransitioning; }
public sealed class TBulonController { public int m_state; }
public sealed class ShelletonRespawnController { public int m_state; }
public sealed class GripMasterController { public bool m_isEnemy; }
public sealed class TransformBehavior { public int m_state; }
public sealed class KeybulletFleeBehavior { public int m_state; }

public sealed class BehaviorSpeculator
{
    public IList OverrideBehaviors = new ArrayList(), TargetBehaviors = new ArrayList();
    public IList MovementBehaviors = new ArrayList(), AttackBehaviors = new ArrayList(), OtherBehaviors = new ArrayList();
}

public sealed class AttackBehaviorGroup
{
    public sealed class AttackGroupItem { public object Behavior; }
    public IList AttackBehaviors = new ArrayList();
}

public sealed class WizardSpinShootBehavior
{
    private enum SpinShootState { None, Spawn, Prefire, Fire }
    private SpinShootState m_state;
    private bool m_isCharmed;
    public Transform ShootPoint = new Transform { position = new Vector3(10f, 20f, 0f) };
    public float BulletCircleRadius = 2.5f;
    public byte Phase { get { return (byte)m_state; } set { m_state = (SpinShootState)value; } }
    public bool IsCharmed { get { return m_isCharmed; } set { m_isCharmed = value; } }
}

public sealed class PixelCollider { public bool Enabled; }
public sealed class SpeculativeRigidbody
{
    public List<PixelCollider> PixelColliders = new List<PixelCollider>();
    public bool CollideWithOthers = true;
    public Vector2 UnitCenter;
}

public sealed class HealthHaver { public bool IsDead; }
public sealed class AIAnimator
{
    public bool CastPlaying;
    public bool IsPlaying(string clip) { return clip == "cast" && CastPlaying; }
}

public sealed class AIActor
{
    public GameObject gameObject = new GameObject();
    public Transform transform { get { return gameObject.transform; } }
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public HealthHaver healthHaver = new HealthHaver();
    public BehaviorSpeculator behaviorSpeculator = new BehaviorSpeculator();
    public AIAnimator aiAnimator = new AIAnimator();
    public bool IsGone;
    public string EnemyGuid = "fixture-wizard";
}

public sealed class PlayerController { public bool IsGhost; }
public sealed class Projectile
{
    public GameObject gameObject = new GameObject();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public object Owner, Shooter;
    public bool CanBeCaught = true;
    public int DeathCalls;
    public void DieInAir(bool suppressInAirEffects, bool allowActorSpawns, bool allowProjectileSpawns, bool killedEarly)
    {
        DeathCalls++;
        gameObject.activeInHierarchy = false;
    }
}

public static class StaticReferenceManager
{
    public static readonly List<Projectile> AllProjectiles = new List<Projectile>();
}

public sealed class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return Instance != null; } }
    public bool IsLoadingLevel, IsPaused;
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool verboseLogs;
        private sealed class EnemyState
        {
            public AIActor actor;
            public AIActor formActor;
            public byte formAdapter;
            public object formSource;
            public string guid = "fixture-wizard";
            public bool displacerImage;
            public byte wizardSpinPhase;
            public bool wizardSpinCharmed;
            public int floor = 1;
        }

        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly List<byte[]> packets = new List<byte[]>();
        private bool hosting, sessionStarted = true;
        private bool IsClient { get { return !hosting; } }
        private int myFloor = 1;
        private const byte ProtocolRevision = 255;
        private static int checks, failures;

        private bool BroadcastWorldPacket(byte[] packet) { packets.Add(packet); return true; }
        private static bool IsNetworkGhost(PlayerController player) { return player.IsGhost; }
        private static bool EnemyFormTraceAll() { return false; }
        private static string EnemyFormGuid(AIActor actor) { return actor.EnemyGuid; }
        private static string EnemyFormSkipReason(AIActor actor) { return "fixture-no-adapter"; }
        private static uint EnemyFormClock() { return 1u; }
        private void EnemyFormTrace(string line) { }
        private void LogBoth(string line) { }
        private static void ReadDisplacerVisual(AIActor actor, out byte state, out byte flags, out byte shadowAlpha)
        {
            state = flags = shadowAlpha = 0;
        }
        private void ApplyDisplacerVisual(AIActor actor, EnemyFormWire.Record record) { }
        private void ApplyKeybulletFade(AIActor actor, byte adapter, byte state) { }

        private static void Check(bool passed, string message)
        {
            checks++;
            if (!passed) { failures++; Console.WriteLine("FAIL " + message); }
        }

        private static AIActor WizardActor(WizardSpinShootBehavior wizard, bool grouped)
        {
            AIActor actor = new AIActor();
            if (!grouped) actor.behaviorSpeculator.AttackBehaviors.Add(wizard);
            else
            {
                AttackBehaviorGroup inner = new AttackBehaviorGroup();
                inner.AttackBehaviors.Add(new AttackBehaviorGroup.AttackGroupItem { Behavior = wizard });
                AttackBehaviorGroup outer = new AttackBehaviorGroup();
                outer.AttackBehaviors.Add(new AttackBehaviorGroup.AttackGroupItem { Behavior = inner });
                actor.behaviorSpeculator.AttackBehaviors.Add(outer);
            }
            return actor;
        }

        private static Projectile Shot(object owner, float x, float y)
        {
            Projectile shot = new Projectile { Owner = owner, Shooter = owner };
            shot.specRigidbody.UnitCenter = new Vector2(x, y);
            StaticReferenceManager.AllProjectiles.Clear();
            StaticReferenceManager.AllProjectiles.Add(shot);
            return shot;
        }

        private void Deliver(ushort id, byte phase, byte sequence)
        {
            EnemyFormWire.Record record = new EnemyFormWire.Record {
                id = id, adapter = EnemyFormWire.AdapterWizardSpin, state = phase, seq = sequence
            };
            HandleEnemyForm(EnemyFormWire.Build(ProtocolRevision, new[] { record }, 0, 1));
        }

        private static void HostToClientPhases(bool grouped, bool charmed)
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting = true };
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
            WizardSpinShootBehavior hostWizard = new WizardSpinShootBehavior { IsCharmed = charmed };
            WizardSpinShootBehavior clientWizard = new WizardSpinShootBehavior { Phase = 3 };
            AIActor hostActor = WizardActor(hostWizard, grouped);
            AIActor clientActor = WizardActor(clientWizard, grouped);
            host.enemyStates[1] = new EnemyState { actor = hostActor };
            client.enemyStates[1] = new EnemyState { actor = clientActor };
            PlayerController owner = new PlayerController();

            for (byte phase = 0; phase <= 3; phase++)
            {
                hostWizard.Phase = phase;
                clientActor.aiAnimator.CastPlaying = phase == 0 || phase == 3;
                Time.unscaledTime = 10f + phase;
                host.TickEnemyForm();
                Check(host.packets.Count == phase + 1, "host emits phase " + phase + " grouped=" + grouped);
                byte[] packet = host.packets[host.packets.Count - 1];
                EnemyFormWire.Record decoded;
                Check(EnemyFormWire.Valid(packet, ProtocolRevision)
                    && EnemyFormWire.TryRead(packet, 0, out decoded)
                    && decoded.adapter == EnemyFormWire.AdapterWizardSpin && decoded.state == phase
                    && ((decoded.flags & EnemyFormWire.FlagWizardCharmed) != 0) == charmed,
                    "real sender and wire preserve phase " + phase);
                Check(hostWizard.Phase == phase, "host sampling preserves native state " + phase);
                client.HandleEnemyForm(packet);
                Check(client.enemyStates[1].wizardSpinPhase == phase, "receiver saves host phase " + phase);
                Check(client.enemyStates[1].wizardSpinCharmed == charmed,
                    "receiver saves actual host charm for phase " + phase);
                Projectile shot = Shot(owner, 12f, 20f);
                client.TickClientGunjurerBulletAbsorb();
                Check(shot.DeathCalls == (!charmed && (phase == 1 || phase == 2) ? 1 : 0),
                    "host phase decides absorb regardless of cast or client state: " + phase);
                Check(clientWizard.Phase == 3 && Object.ReferenceEquals(shot.Owner, owner)
                    && Object.ReferenceEquals(shot.Shooter, owner), "client leaves native state and ownership unchanged");
            }
        }

        private static void ReceivedPhaseLifetime()
        {
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
            AIActor actor = WizardActor(new WizardSpinShootBehavior(), true);
            client.enemyStates[1] = new EnemyState { actor = actor };
            PlayerController owner = new PlayerController();
            Projectile shot = Shot(owner, 12f, 20f);
            client.TickClientGunjurerBulletAbsorb();
            Check(shot.DeathCalls == 0, "no host phase does not absorb");
            client.Deliver(1, 2, 20);
            client.Deliver(1, 3, 19);
            client.TickClientGunjurerBulletAbsorb();
            Check(shot.DeathCalls == 1, "stale Fire cannot erase accepted Prefire");
            client.Deliver(1, 3, 21);
            client.Deliver(1, 1, 20);
            shot = Shot(owner, 12f, 20f);
            client.TickClientGunjurerBulletAbsorb();
            Check(shot.DeathCalls == 0, "stale Spawn cannot restart after Fire");
            client.Deliver(1, 4, 22);
            Check(client.enemyStates[1].wizardSpinPhase == 3, "unknown wizard state is not applied");
            client.Deliver(1, 2, 22);
            Check(client.enemyStates[1].wizardSpinPhase == 2, "unknown state did not consume sequence");
            client.ClearEnemyForm();
            client.clientGunjurerSpins.Clear();
            client.enemyStates.Clear();
            client.enemyStates[1] = new EnemyState { actor = actor };
            shot = Shot(owner, 12f, 20f);
            client.TickClientGunjurerBulletAbsorb();
            Check(client.enemyStates[1].wizardSpinPhase == 0 && shot.DeathCalls == 0, "floor clear starts a new inactive phase");
            client.Deliver(1, 1, 255);
            client.Deliver(1, 3, 1);
            client.Deliver(1, 2, 255);
            Check(client.enemyStates[1].wizardSpinPhase == 3, "sequence wraps without restoring stale Prefire");

            AIActor other = WizardActor(new WizardSpinShootBehavior(), true);
            client.enemyStates[2] = new EnemyState { actor = other };
            client.Deliver(2, 2, 1);
            Check(client.enemyStates[1].wizardSpinPhase == 3 && client.enemyStates[2].wizardSpinPhase == 2,
                "actors keep independent phases");
            client.enemyStates.Remove(2);
            client.clientGunjurerSpins.Remove(2);
            shot = Shot(owner, 12f, 20f);
            client.TickClientGunjurerBulletAbsorb();
            Check(shot.DeathCalls == 0, "retired actor cannot absorb through saved phase");
            client.enemyStates[2] = new EnemyState { actor = other };
            client.TickClientGunjurerBulletAbsorb();
            Check(client.enemyStates[2].wizardSpinPhase == 0 && shot.DeathCalls == 0,
                "same-floor pooled actor registration does not inherit retired phase");
        }

        private static void WizardSamplerPriority()
        {
            WizardSpinShootBehavior wizard = new WizardSpinShootBehavior { Phase = 2 };
            AIActor actor = WizardActor(wizard, true);
            actor.gameObject.component = new TBulonController { m_state = 1 };
            actor.behaviorSpeculator.MovementBehaviors.Add(new KeybulletFleeBehavior { m_state = 3 });
            EnemyState enemy = new EnemyState { actor = actor };
            byte adapter, phase, flags;
            Check(ReadEnemyForm(enemy, out adapter, out phase, out flags)
                && adapter == EnemyFormWire.AdapterWizardSpin && phase == 2,
                "wizard phase is not shadowed by earlier controller or movement adapters");
            enemy.actor = new AIActor();
            enemy.actor.gameObject.component = new TBulonController { m_state = 1 };
            enemy.actor.behaviorSpeculator.MovementBehaviors.Add(new KeybulletFleeBehavior { m_state = 3 });
            Check(ReadEnemyForm(enemy, out adapter, out phase, out flags)
                && adapter == EnemyFormWire.AdapterTBulon && phase == 1,
                "replacement actor keeps existing controller precedence");
            enemy.actor = new AIActor();
            enemy.actor.behaviorSpeculator.MovementBehaviors.Add(new KeybulletFleeBehavior { m_state = 3 });
            Check(ReadEnemyForm(enemy, out adapter, out phase, out flags)
                && adapter == EnemyFormWire.AdapterKeybullet && phase == 3,
                "next replacement actor resolves its own movement adapter");
            enemy.actor = new AIActor();
            Check(!ReadEnemyForm(enemy, out adapter, out phase, out flags) && adapter == EnemyFormWire.AdapterNone,
                "ordinary replacement clears the old adapter");
            int lookups = enemy.actor.gameObject.componentLookups;
            Check(lookups > 0 && !ReadEnemyForm(enemy, out adapter, out phase, out flags)
                && enemy.actor.gameObject.componentLookups == lookups, "ordinary actor reuses the negative lookup");
            enemy.actor = actor;
            Check(ReadEnemyForm(enemy, out adapter, out phase, out flags) && adapter == EnemyFormWire.AdapterWizardSpin,
                "actor replacement invalidates the negative lookup");
        }

        private static void CharmChangesWithinPhase()
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting = true };
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
            WizardSpinShootBehavior wizard = new WizardSpinShootBehavior { Phase = 2 };
            host.enemyStates[1] = new EnemyState { actor = WizardActor(wizard, true) };
            AIActor actor = WizardActor(new WizardSpinShootBehavior(), true);
            client.enemyStates[1] = new EnemyState { actor = actor };
            PlayerController owner = new PlayerController();
            Time.unscaledTime = 30f;
            host.TickEnemyForm();
            client.HandleEnemyForm(host.packets[0]);
            Projectile shot = Shot(owner, 12f, 20f);
            client.TickClientGunjurerBulletAbsorb();
            Check(shot.DeathCalls == 1, "uncharmed Prefire absorbs before charm changes");
            wizard.IsCharmed = true;
            Time.unscaledTime = 30.2f;
            host.TickEnemyForm();
            Check(host.packets.Count == 2 && host.packets[1][EnemyFormWire.HeaderSize + 5] == 2,
                "charm-only change emits a newer phase record without waiting for refresh");
            client.HandleEnemyForm(host.packets[1]);
            shot = Shot(owner, 12f, 20f);
            client.TickClientGunjurerBulletAbsorb();
            Check(shot.DeathCalls == 0 && client.enemyStates[1].wizardSpinCharmed,
                "charmed Prefire preserves the local player shot");
            client.HandleEnemyForm(host.packets[0]);
            client.TickClientGunjurerBulletAbsorb();
            Check(shot.DeathCalls == 0 && client.enemyStates[1].wizardSpinCharmed,
                "stale uncharmed packet cannot restore local swallowing");
            wizard.IsCharmed = false;
            Time.unscaledTime = 30.4f;
            host.TickEnemyForm();
            client.HandleEnemyForm(host.packets[2]);
            client.TickClientGunjurerBulletAbsorb();
            Check(shot.DeathCalls == 1 && !client.enemyStates[1].wizardSpinCharmed,
                "current uncharmed phase resumes absorbing local player shots");
        }

        private static void AbsorbEligibility()
        {
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
            AIActor actor = WizardActor(new WizardSpinShootBehavior(), true);
            client.enemyStates[1] = new EnemyState { actor = actor };
            client.Deliver(1, 2, 1);
            PlayerController owner = new PlayerController();
            Projectile shot = Shot(owner, 13f, 20f);
            client.TickClientGunjurerBulletAbsorb();
            Check(shot.DeathCalls == 0, "outside authored shoot-point radius survives");
            shot = Shot(owner, 12.75f, 20f);
            client.TickClientGunjurerBulletAbsorb();
            Check(shot.DeathCalls == 1, "existing radius tolerance is preserved");
            shot = Shot(owner, 12f, 20f);
            shot.CanBeCaught = false;
            client.TickClientGunjurerBulletAbsorb();
            Check(shot.DeathCalls == 0, "uncatchable local shot survives");
            shot = Shot(new PlayerController { IsGhost = true }, 12f, 20f);
            client.TickClientGunjurerBulletAbsorb();
            Check(shot.DeathCalls == 0, "ghost-owned shot survives");
            shot = Shot(actor, 12f, 20f);
            client.TickClientGunjurerBulletAbsorb();
            Check(shot.DeathCalls == 0, "enemy-owned projectile is not locally retired");
            shot = Shot(owner, 12f, 20f);
            client.enemyStates[1].floor = 2;
            client.TickClientGunjurerBulletAbsorb();
            Check(shot.DeathCalls == 0, "other-floor wizard cannot absorb");
            client.enemyStates[1].floor = 1;
            actor.healthHaver.IsDead = true;
            client.TickClientGunjurerBulletAbsorb();
            Check(shot.DeathCalls == 0, "dead wizard cannot absorb");
            actor.healthHaver.IsDead = false;
            GameManager.Instance.IsPaused = true;
            client.TickClientGunjurerBulletAbsorb();
            Check(shot.DeathCalls == 0, "pause preserves local shot");
            GameManager.Instance.IsPaused = false;
            client.hosting = true;
            client.TickClientGunjurerBulletAbsorb();
            Check(shot.DeathCalls == 0, "host does not run client absorb path");
        }

        public static int RunGunjurerAbsorbPhaseTests()
        {
            HostToClientPhases(false, false);
            HostToClientPhases(true, false);
            HostToClientPhases(false, true);
            HostToClientPhases(true, true);
            ReceivedPhaseLifetime();
            WizardSamplerPriority();
            CharmChangesWithinPhase();
            AbsorbEligibility();
            Console.WriteLine("Gunjurer absorb phase: " + checks + " checks, " + failures + " failures.");
            return failures == 0 ? 0 : 1;
        }
    }
}

public static class GunjurerAbsorbPhaseTestsRunner
{
    public static int Main() { return EtgMultiplayerPlugin.RunGunjurerAbsorbPhaseTests(); }
}
