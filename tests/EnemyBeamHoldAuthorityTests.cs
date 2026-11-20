using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    public static class Time
    {
        public static float unscaledTime, realtimeSinceStartup;
        public static int frameCount;
    }

    public partial class GameObject
    {
        public bool destroyed;
        public int forced;
    }

    public static class Object
    {
        public static void Destroy(GameObject target) { target.destroyed = true; target.forced++; }
    }

    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public float magnitude { get { return (float)Math.Sqrt(sqrMagnitude); } }
        public Vector2 normalized { get { return new Vector2(x / magnitude, y / magnitude); } }
        public float ToAngle() { return (float)(Math.Atan2(y, x) * 180 / Math.PI); }
        public static Vector2 operator -(Vector2 left, Vector2 right)
        { return new Vector2(left.x - right.x, left.y - right.y); }
    }
}

public static class BraveTime { public static float ScaledTimeSinceStartup; }
public static class BraveMathCollege
{
    public static float AbsAngleBetween(float left, float right)
    { float delta = Math.Abs(left - right) % 360; return Math.Min(delta, 360 - delta); }
}
public class Projectile { }
public class HealthHaver { public bool IsDead; }
public class BasicBeamController
{
    public GameObject gameObject;
    public int ceased;
    public void CeaseAttack() { ceased++; gameObject.destroyed = true; }
}
public class AIBeamShooter
{
    public bool IsFiringLaser;
    public Vector2 LaserFiringCenter;
}
public class AttackBehaviorBase { }
public class AttackBehaviorGroup : AttackBehaviorBase
{
    public class AttackGroupItem { public AttackBehaviorBase Behavior; }
    public List<AttackGroupItem> AttackBehaviors = new List<AttackGroupItem>();
}
public class MetalGearRatBeamsBehavior : AttackBehaviorBase
{
    public float firingTime = 6f;
    public List<AIBeamShooter> specificBeamShooters = new List<AIBeamShooter>();
}
public class BehaviorSpeculator
{
    public List<AttackBehaviorBase> AttackBehaviors = new List<AttackBehaviorBase>();
}
public partial class AIActor
{
    public HealthHaver healthHaver = new HealthHaver();
    public BehaviorSpeculator behaviors = new BehaviorSpeculator();
    public int behaviorReads;
    public BehaviorSpeculator behaviorSpeculator { get { behaviorReads++; return behaviors; } }
}

namespace EtgMultiplayer
{
    internal static class DateTime
    {
        internal struct Stamp { public long Ticks; }
        public static Stamp UtcNow;
    }

    public partial class EtgMultiplayerPlugin
    {
        __PRODUCT__

        private const float EnemySnapshotTimeout = 3f;
        private const bool EnemyBeamHoldDisabled = false;
        private bool IsClient = true;
#if !ROOT_WIRING
        private sealed class EnemyState
        {
            public string guid;
            public AIActor actor;
            public AIBeamShooter[] hostBeamHoldShooters;
            public bool beamHoldActive;
            public float lastPacket = -99f;
            public float lastPoseAt;
        }
#endif
        private sealed class Motion
        {
            public float speed;
            public float RecentSpeed() { return speed; }
        }
        private sealed class NetworkProjectile
        {
            public uint id;
            public int owner, kind, template;
            public Vector2 velocity, position;
            public Motion motion = new Motion();
        }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly Dictionary<int, EnemyBeamHold> enemyBeamHolds = new Dictionary<int, EnemyBeamHold>();
        private readonly List<int> enemyBeamHoldExpired = new List<int>();
        private readonly List<BasicBeamController> createdViews = new List<BasicBeamController>();
        private readonly List<string> messages = new List<string>();
        private float enemyBeamHoldEnrollTimer;
        private int drives, skips;
        private bool failCreate;
        private static int checks, failures;

        private static void SetClock(double seconds)
        {
            DateTime.UtcNow = new DateTime.Stamp { Ticks = 600000000000000000L + (long)Math.Round(seconds * 10000000) };
            Time.unscaledTime = 100f + (float)seconds;
            Time.realtimeSinceStartup = Time.unscaledTime;
            Time.frameCount++;
        }

        private static void Expect(string label, bool condition)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + label);
        }

        private static bool Observed(EnemyBeamHold hold)
        {
            FieldInfo field = typeof(EnemyBeamHold).GetField("authorityObserved");
            return field != null && (bool)field.GetValue(hold);
        }

        private bool CreateEnemyBeamView(EnemyBeamHold hold, int slotIndex)
        {
            if (failCreate) return false;
            EnemyBeamSlot slot = hold.slots[slotIndex];
            slot.go = new GameObject();
            slot.beam = new BasicBeamController { gameObject = slot.go };
            createdViews.Add(slot.beam);
            hold.created++;
            hold.createdSlots++;
            return true;
        }
        private void DriveEnemyBeamHold(EnemyBeamHold hold) { drives++; }
        private void TryEnrollEnemyBeamHolds() { }
        private static Vector2 EnemyBeamHoldBossCenter(EnemyBeamHold hold) { return Vector2.zero; }
        private static int CountEnemyBeamHoldRenderers(EnemyBeamHold hold) { return CountEnemyBeamHoldLive(hold); }
        private void LogEnemyBeamHold(string text) { messages.Add(text); }
        private void LogEnemyBeamHoldSkip(string reason, int id) { skips++; messages.Add(reason); }
        private void RejectEnemyBeamHold(EnemyBeamHold hold, string reason, NetworkProjectile state,
            float velocity, float recent, float distance) { messages.Add("reject " + reason); }

        private static EtgMultiplayerPlugin NewCase(bool active)
        {
            SetClock(0);
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            AIActor actor = new AIActor();
            EnemyBeamHold hold = new EnemyBeamHold { enemyId = 7, actor = actor, firingTime = 6f };
            hold.acceptedTemplates.Add(0);
            for (int slotIndex = 0; slotIndex < EnemyBeamHoldMaxViews; slotIndex++)
            {
                hold.shooters[slotIndex] = new AIBeamShooter();
                hold.slots[slotIndex] = new EnemyBeamSlot();
            }
            plugin.enemyBeamHolds[7] = hold;
            plugin.enemyStates[7] = new EnemyState { actor = actor, guid = EnemyBeamHoldGuid,
                beamHoldActive = active, lastPacket = Time.unscaledTime };
#if ROOT_WIRING
            plugin.enemyStates[7].replica = new NetworkEnemyReplica();
#endif
            return plugin;
        }

        private void Tip(uint id)
        {
            NoteRemoteProjectile(new NetworkProjectile { id = id, owner = 7, template = 0,
                position = new Vector2(10f, 0f), velocity = new Vector2(7f, 0f) }, new Projectile());
        }

        private static void LifetimeCases()
        {
            EtgMultiplayerPlugin plugin = NewCase(true);
            plugin.Tip(1);
            EnemyBeamHold hold = plugin.enemyBeamHolds[7];
            SetClock(20);
            plugin.enemyStates[7].lastPacket = Time.unscaledTime;
            plugin.enemyStates[7].lastPoseAt = 0f;
            plugin.AdvanceEnemyBeamHold(hold);
            Expect("fresh-authority-survives-UTC-hardcap", hold.armed && plugin.drives == 1 && hold.forced == 0);
            Expect("fresh-pending-arrival-observed-without-lastPoseAt", Observed(hold));
            SetClock(80);
            plugin.enemyStates[7].lastPacket = Time.unscaledTime;
            plugin.AdvanceEnemyBeamHold(hold);
            Expect("paused-scaled-clock-with-fresh-roots-stays-armed", hold.armed && plugin.drives == 2);
            plugin.enemyStates[7].beamHoldActive = false;
            plugin.AdvanceEnemyBeamHold(hold);
            Expect("false-after-legacy-hardcap-keeps-force-retirement", !hold.armed && hold.forced == 4);

            plugin = NewCase(true);
            plugin.Tip(1);
            hold = plugin.enemyBeamHolds[7];
            SetClock(20);
            plugin.enemyStates[7].lastPacket = Time.unscaledTime - 2.99f;
            plugin.AdvanceEnemyBeamHold(hold);
            Expect("freshness-just-inside-three-seconds-extends", hold.armed);
            plugin.enemyStates[7].lastPacket = Time.unscaledTime - 3f;
            plugin.AdvanceEnemyBeamHold(hold);
            Expect("freshness-exactly-three-seconds-restores-deadline", !hold.armed && hold.forced == 4);

            plugin = NewCase(true);
            plugin.Tip(1);
            hold = plugin.enemyBeamHolds[7];
            SetClock(20);
            plugin.enemyStates[7].lastPacket = Time.unscaledTime - 4f;
            plugin.enemyStates[7].lastPoseAt = Time.unscaledTime;
            plugin.AdvanceEnemyBeamHold(hold);
            Expect("recent-application-cannot-refresh-old-arrival", !hold.armed);

            plugin = NewCase(true);
            plugin.Tip(1);
            hold = plugin.enemyBeamHolds[7];
            SetClock(3);
            plugin.AdvanceEnemyBeamHold(hold);
            Expect("stale-before-legacy-deadline-does-not-cut-early", hold.armed);
            SetClock(5.8);
            plugin.AdvanceEnemyBeamHold(hold);
            Expect("stale-before-hardcap-uses-normal-CeaseAttack", !hold.armed && hold.ceased == 4 && hold.forced == 0);

            plugin = NewCase(false);
            plugin.Tip(1);
            hold = plugin.enemyBeamHolds[7];
            plugin.AdvanceEnemyBeamHold(hold);
            Expect("first-tip-before-authority-true-still-arms", hold.armed && hold.created == 4);
            SetClock(20);
            plugin.enemyStates[7].beamHoldActive = true;
            plugin.enemyStates[7].lastPacket = Time.unscaledTime;
            plugin.AdvanceEnemyBeamHold(hold);
            Expect("true-after-first-tip-can-extend-existing-hold", hold.armed);

            plugin = NewCase(true);
            plugin.Tip(1);
            hold = plugin.enemyBeamHolds[7];
            plugin.enemyStates.Remove(7);
            SetClock(20);
            plugin.AdvanceEnemyBeamHold(hold);
            Expect("missing-root-state-uses-legacy-retirement", !hold.armed);
        }

        private static void LateTipAndCleanupCases()
        {
            EtgMultiplayerPlugin plugin = NewCase(true);
            SetClock(25.0 / 60.0);
            plugin.Tip(1);
            EnemyBeamHold hold = plugin.enemyBeamHolds[7];
            plugin.AdvanceEnemyBeamHold(hold);
            SetClock(6.05);
            plugin.enemyStates[7].beamHoldActive = false;
            plugin.enemyStates[7].lastPacket = Time.unscaledTime;
            plugin.AdvanceEnemyBeamHold(hold);
            Expect("false-does-not-advance-legacy-End", hold.armed && hold.lastEndUtc == 0);
            SetClock(6.18);
            plugin.AdvanceEnemyBeamHold(hold);
            Expect("legacy-End-still-ceases-four-views", !hold.armed && hold.ceased == 4);
            SetClock(7.10);
            plugin.Tip(2);
            Expect("late-tip-counterexample-stays-rejected", !hold.armed && hold.epoch == 1 && plugin.skips == 1);
            SetClock(8);
            plugin.Tip(3);
            Expect("next-legacy-arm-remains-available", hold.armed && hold.epoch == 2);
            Expect("Arm-clears-authority-observation", !Observed(hold));
            plugin.enemyStates[7].beamHoldActive = true;
            plugin.enemyStates[7].lastPacket = Time.unscaledTime;
            plugin.AdvanceEnemyBeamHold(hold);
            Expect("new-round-can-observe-authority-again", Observed(hold));
            plugin.ClearEnemyBeamHolds();
            Expect("clear-retires-authority-extended-views", plugin.enemyBeamHolds.Count == 0 && !hold.armed);

            plugin = NewCase(true);
            plugin.Tip(1);
            hold = plugin.enemyBeamHolds[7];
            plugin.AdvanceEnemyBeamHold(hold);
            plugin.enemyStates.Remove(7);
            plugin.TickEnemyBeamHolds(0.01f);
            Expect("gone-retires-even-with-authority-true", !hold.armed && plugin.enemyBeamHolds.Count == 0);

            plugin = NewCase(true);
            plugin.failCreate = true;
            plugin.Tip(1);
            Expect("creation-failure-cannot-remain-armed", !plugin.enemyBeamHolds[7].armed);

            plugin = NewCase(true);
            plugin.NoteRemoteProjectile(new NetworkProjectile { id = 1, owner = 7, template = 0,
                position = new Vector2(10f, 0f), velocity = new Vector2(0f, 7f) }, new Projectile());
            Expect("authority-true-does-not-bypass-tip-signature", !plugin.enemyBeamHolds[7].armed);
        }

        private static void HostSamplingCases()
        {
            MethodInfo sampler = typeof(EtgMultiplayerPlugin).GetMethod("SampleEnemyBeamHoldActive",
                BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
            Expect("host-sampler-present", sampler != null);
            if (sampler == null) return;
            EtgMultiplayerPlugin plugin = NewCase(false);
            EnemyState state = plugin.enemyStates[7];
            MetalGearRatBeamsBehavior behavior = new MetalGearRatBeamsBehavior();
            for (int slotIndex = 0; slotIndex < 4; slotIndex++) behavior.specificBeamShooters.Add(new AIBeamShooter());
            AttackBehaviorGroup group = new AttackBehaviorGroup();
            group.AttackBehaviors.Add(new AttackBehaviorGroup.AttackGroupItem { Behavior = behavior });
            state.actor.behaviors.AttackBehaviors.Add(group);
            state.guid = "other-enemy";
            Expect("other-guid-does-not-scan-or-cache", !(bool)sampler.Invoke(plugin, new object[] { state })
                && state.actor.behaviorReads == 0 && state.hostBeamHoldShooters == null);
            state.guid = EnemyBeamHoldGuid;
            Expect("all-four-stopped-samples-false", !(bool)sampler.Invoke(plugin, new object[] { state }));
            Expect("host-caches-actual-behavior-shooters", state.hostBeamHoldShooters != null
                && state.hostBeamHoldShooters.Length == 4
                && ReferenceEquals(state.hostBeamHoldShooters[3], behavior.specificBeamShooters[3]));
            int readsAfterEnrollment = state.actor.behaviorReads;
            for (int slotIndex = 0; slotIndex < 4; slotIndex++)
            {
                behavior.specificBeamShooters[slotIndex].IsFiringLaser = true;
                Expect("host-any-active-slot-" + slotIndex, (bool)sampler.Invoke(plugin, new object[] { state }));
                behavior.specificBeamShooters[slotIndex].IsFiringLaser = false;
            }
            Expect("cached-shooters-read-live-stop", !(bool)sampler.Invoke(plugin, new object[] { state }));
            Expect("repeated-samples-do-not-rescan-behavior", state.actor.behaviorReads == readsAfterEnrollment);
        }

        private static void WireCases()
        {
            const int offset = 8;
            byte[] packet = new byte[offset + 28];
            EnemyGunPose authored = new EnemyGunPose { rotation = -1234, flags = EnemyGunPose.Present,
                heightTier = EnemyGunPose.GunHigh };
            authored.Write(packet, offset);
            EnemyGunPose decoded;
            bool undefined;
            Expect("legacy-gun-pose-remains-valid", EnemyGunPose.Read(packet, offset, out decoded, out undefined)
                && !undefined && decoded.rotation == authored.rotation);
            packet[offset + 22] = 1;
            authored.Write(packet, offset);
            Expect("beam-active-bit-coexists-with-gun-pose", EnemyGunPose.Read(packet, offset, out decoded, out undefined)
                && !undefined && decoded.rotation == authored.rotation && packet[offset + 22] == 1);
            for (int bit = 1; bit < 8; bit++)
            {
                packet[offset + 22] = (byte)(1 | (1 << bit));
                Expect("other-root-reserved-bit-rejected-" + bit,
                    !EnemyGunPose.Read(packet, offset, out decoded, out undefined) && undefined);
            }
            packet[offset + 22] = 1;
            packet[offset + 23] = 1;
            Expect("second-reserved-byte-stays-rejected",
                !EnemyGunPose.Read(packet, offset, out decoded, out undefined) && undefined);
            packet[offset + 23] = 0;
            authored.flags = EnemyGunPose.Pair;
            authored.left = (ushort)(45 | EnemyGunPose.Positioned | EnemyGunPose.InFront);
            authored.right = (ushort)(120 | EnemyGunPose.Positioned | EnemyGunPose.Behind);
            authored.Write(packet, offset);
            Expect("beam-active-bit-coexists-with-paired-hands", EnemyGunPose.Read(packet, offset, out decoded, out undefined)
                && !undefined && decoded.left == authored.left && decoded.right == authored.right);
            packet[offset + 18] = 200;
            Expect("beam-active-bit-does-not-loosen-gun-validation",
                !EnemyGunPose.Read(packet, offset, out decoded, out undefined));
        }

        public static int Main()
        {
            LifetimeCases();
            LateTipAndCleanupCases();
            HostSamplingCases();
            WireCases();
#if ROOT_WIRING
            RootWiringCases();
#endif
            Console.WriteLine("BEAM-AUTHORITY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
