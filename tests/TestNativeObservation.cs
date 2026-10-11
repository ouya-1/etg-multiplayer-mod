using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    private string nativeActionKey;
    private Vector2 nativeActionCenter;
    private bool nativeDeparture;
    private bool nativeBoarded;
    private string nativeTraversalKey;
    private int nativeTraversalOrdinal;
    private string elevatorTraversalKey;
    private ElevatorDepartureController observedElevator;
    private readonly Dictionary<int, R1ShotWitness> nativeShots = new Dictionary<int, R1ShotWitness>();
    private readonly List<R1TransientVisual> transientVisuals = new List<R1TransientVisual>();
    private sealed class R1TransientVisual
    {
        public string key;
        public GameObject instance;
        public string resource;
        public bool latched;
    }

    private sealed class R1ShotWitness
    {
        public Projectile shot;
        public int gunId;
        public string action;
        public bool visible;
        public bool terminal;
        public int bounces;
        public readonly HashSet<int> hitBodies = new HashSet<int>();
        public readonly List<Vector2> trajectory = new List<Vector2>();
        public Action<Projectile, SpeculativeRigidbody, bool> onHit;
        public Action onBounce;
        public Action<Projectile> onDeath;
    }
    private void InstallR1NativeObservers(Harmony hooks)
    {
        foreach (string method in new[] { "DoPostProcessProjectile", "CustomPostProcessProjectile" })
            hooks.Patch(AccessTools.Method(typeof(PlayerController), method),
                postfix: new HarmonyMethod(typeof(FourPlayerScenario), "R1NativeShot"));
        hooks.Patch(AccessTools.Method(typeof(SilencerInstance), "TriggerSilencer"),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario), "R1NativeSilencer"),
            postfix: new HarmonyMethod(typeof(FourPlayerScenario), "R1NativeSilencerVisual"));
        hooks.Patch(AccessTools.Method(typeof(RoomHandler), "OnEntered"),
            postfix: new HarmonyMethod(typeof(FourPlayerScenario), "R1NativeRoomEntered"));
        hooks.Patch(AccessTools.Method(typeof(RoomHandler), "UnsealRoom"),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario), "R1NativeUnsealBefore"),
            postfix: new HarmonyMethod(typeof(FourPlayerScenario), "R1NativeUnseal"));
        hooks.Patch(AccessTools.Method(typeof(ElevatorDepartureController), "DoDeparture"),
            postfix: new HarmonyMethod(typeof(FourPlayerScenario), "R1NativeDeparture"));
        hooks.Patch(AccessTools.Method(typeof(ElevatorDepartureController), "TransitionToDepart"),
            postfix: new HarmonyMethod(typeof(FourPlayerScenario), "R1NativeDepartAnimation"));
        hooks.Patch(AccessTools.Method(typeof(ElevatorDepartureController), "OnElevatorTriggerEnter"),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario), "R1NativeBoarding"));
    }
    public static void R1NativeShot(Projectile p)
    {
        FourPlayerScenario s = activeScenario;
        if (s == null || s.r1CaseHooks == null || s.currentCaseKey == null || p == null
            || p.Owner != ScenarioOracle.Player() || s.nativeShots.ContainsKey(p.GetInstanceID())) return;
        if (s.nativeShots.Count >= 4096) throw new InvalidOperationException("R1 native shot witness capacity");
        R1ShotWitness w = new R1ShotWitness {
            shot = p, gunId = p.PossibleSourceGun != null ? p.PossibleSourceGun.PickupObjectId : -1,
            action = s.nativeActionKey ?? s.currentCaseKey };
        w.onHit = delegate(Projectile shot, SpeculativeRigidbody body, bool killed) {
            if (body != null) w.hitBodies.Add(body.GetInstanceID());
            s.observations.Observe(w.action, "native-hit", s.role,
                "gun=" + w.gunId + " body=" + (body != null ? body.GetInstanceID() : 0) + " killed=" + killed,
                Time.realtimeSinceStartup);
        };
        w.onBounce = delegate { w.bounces++; };
        w.onDeath = delegate(Projectile shot) { w.terminal = true; };
        p.OnHitEnemy += w.onHit;
        p.OnDestruction += w.onDeath;
        BounceProjModifier bounce = p.GetComponent<BounceProjModifier>();
        if (bounce != null) bounce.OnBounce += w.onBounce;
        s.nativeShots.Add(p.GetInstanceID(), w);
        s.OwnCaseObject(p.gameObject);
    }
    public static void R1NativeSilencer(Vector2 centerPoint, float maxRadius)
    {
        FourPlayerScenario s = activeScenario;
        if (s == null || s.nativeActionKey == null || (centerPoint - s.nativeActionCenter).sqrMagnitude > 0.1f) return;
        s.observations.Observe(s.nativeActionKey, "native-silencer", s.role,
            "center=" + centerPoint + " radius=" + maxRadius.ToString("R", CultureInfo.InvariantCulture),
            Time.realtimeSinceStartup);
    }
    public static void R1NativeSilencerVisual(Vector2 centerPoint, GameObject silencerVFX)
    {
        FourPlayerScenario s = activeScenario;
        if (s == null || s.nativeActionKey == null || silencerVFX == null
            || (centerPoint - s.nativeActionCenter).sqrMagnitude > 0.1f) return;
        foreach (GameObject obj in UnityEngine.Object.FindObjectsOfType<GameObject>())
        {
            if (obj.name != silencerVFX.name + "(Clone)" || ((Vector2)obj.transform.position - centerPoint).sqrMagnitude > 0.1f)
                continue;
            bool known = s.transientVisuals.Exists(delegate(R1TransientVisual v) { return v.instance == obj; });
            if (!known) s.transientVisuals.Add(new R1TransientVisual {
                key = s.nativeActionKey, instance = obj, resource = silencerVFX.name });
        }
    }
    private void SampleNativeTransientVisuals()
    {
        foreach (R1TransientVisual witness in transientVisuals)
        {
            if (witness.latched || witness.instance == null || !witness.instance.activeInHierarchy) continue;
            foreach (Renderer renderer in witness.instance.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.enabled || !renderer.gameObject.activeInHierarchy || renderer.sharedMaterial == null) continue;
                witness.latched = true;
                observations.Observe(witness.key, "native-blank-vfx", witness.instance.GetInstanceID().ToString(),
                    "resource=" + witness.resource + " renderer=" + ScenarioOracle.PathOf(renderer.transform)
                    + " shader=" + (renderer.sharedMaterial.shader != null ? renderer.sharedMaterial.shader.name : "<missing>"),
                    Time.realtimeSinceStartup);
                break;
            }
        }
    }
    public static void R1NativeRoomEntered(RoomHandler __instance, PlayerController p)
    {
        FourPlayerScenario s = activeScenario;
        if (s == null || s.currentCaseKey == null || p != ScenarioOracle.Player()) return;
        s.observations.Observe(s.nativeTraversalKey ?? s.currentCaseKey,
            s.nativeTraversalKey != null ? "native-room-entry" : "non-traversal-room-entry", __instance.GetRoomName(),
            "player=" + p.GetInstanceID() + " setupTeleports=" + s.setupTeleports, Time.realtimeSinceStartup);
    }
    public static void R1NativeUnsealBefore(RoomHandler __instance, out bool __state)
    {
        __state = __instance.IsSealed;
    }
    public static void R1NativeUnseal(RoomHandler __instance, bool __state)
    {
        FourPlayerScenario s = activeScenario;
        if (s == null || s.currentCaseKey == null || !__state || __instance.IsSealed) return;
        s.observations.Observe(s.currentCaseKey, "native-unseal", __instance.GetRoomName(),
            "sealedBefore=True sealedAfter=False", Time.realtimeSinceStartup);
    }
    public static void R1NativeBoarding(ElevatorDepartureController __instance,
        SpeculativeRigidbody otherSpecRigidbody, SpeculativeRigidbody sourceSpecRigidbody)
    {
        FourPlayerScenario s = activeScenario;
        PlayerController p = ScenarioOracle.Player();
        if (s == null || p == null || s.observedElevator != __instance || s.elevatorTraversalKey == null
            || otherSpecRigidbody != p.specRigidbody || sourceSpecRigidbody == null) return;
        s.observations.Observe(s.elevatorTraversalKey, "native-platform-collision", s.role,
            "body=" + p.specRigidbody.GetInstanceID() + " platform=" + sourceSpecRigidbody.GetInstanceID()
            + " nativeContainsFeet=" + sourceSpecRigidbody.ContainsPoint(p.SpriteBottomCenter.XY(), int.MaxValue, true),
            Time.realtimeSinceStartup);
    }
    public static void R1NativeDeparture(ElevatorDepartureController __instance)
    {
        FourPlayerScenario s = activeScenario;
        if (s == null || s.role != "A" || s.observedElevator != __instance || s.elevatorTraversalKey == null) return;
        Tribool arrived = (Tribool)AccessTools.Field(typeof(ElevatorDepartureController), "m_isArrived").GetValue(__instance);
        if (arrived != Tribool.Complete || !__instance.elevatorAnimator.IsPlaying(__instance.elevatorCloseAnimName)) return;
        s.observations.Observe(s.elevatorTraversalKey, "native-departure-close", s.role,
            "controller=" + __instance.GetInstanceID() + " clip=" + __instance.elevatorAnimator.CurrentClip.name,
            Time.realtimeSinceStartup);
    }
    public static void R1NativeDepartAnimation(ElevatorDepartureController __instance)
    {
        FourPlayerScenario s = activeScenario;
        if (s == null || s.role != "A" || s.observedElevator != __instance || s.elevatorTraversalKey == null
            || s.nativeDeparture || !__instance.elevatorAnimator.IsPlaying(__instance.elevatorDepartAnimName)
            || s.observations.Find(s.elevatorTraversalKey, "native-departure-close", s.role) == null) return;
        s.nativeDeparture = true;
        string facts = "controller=" + __instance.GetInstanceID() + " clip=" + __instance.elevatorAnimator.CurrentClip.name
            + " frame=" + __instance.elevatorAnimator.CurrentFrame + " platformActive=" + __instance.elevatorFloor.activeInHierarchy;
        s.observations.Observe(s.elevatorTraversalKey, "native-departure-animation", s.role, facts, Time.realtimeSinceStartup);
        WriteOnce(s.CaseFile("native-departure.txt"), s.currentCaseKey + "\n" + facts);
    }
    private void SampleNativeBoarding(PlayerController player)
    {
        if (nativeBoarded || observedElevator == null || elevatorTraversalKey == null || player == null
            || !observedElevator.elevatorFloor.activeInHierarchy) return;
        float radius = (float)AccessTools.Field(typeof(EtgMultiplayer.EtgMultiplayerPlugin), "ExitGateRadius").GetValue(null);
        Vector2 platform = observedElevator.spawnTransform.position;
        if ((player.CenterPosition - platform).sqrMagnitude > radius * radius || player.CurrentRoom != navigationTarget
            || setupTeleports != navigationSetupCount) return;
        nativeBoarded = true;
        SpeculativeRigidbody collider = observedElevator.elevatorFloor.GetComponent<SpeculativeRigidbody>();
        observations.Observe(elevatorTraversalKey, "native-gate-arrival", role,
            "body=" + player.specRigidbody.GetInstanceID() + " at=" + player.CenterPosition
            + " platform=" + platform + " gateRadius=" + radius + " walkedSeconds=" + nativeMoveSeconds
            + " feetInsideTrigger=" + (collider != null && collider.ContainsPoint(player.SpriteBottomCenter.XY(), int.MaxValue, true)),
            Time.realtimeSinceStartup);
    }
    private void SampleNativeShots()
    {
        foreach (R1ShotWitness w in nativeShots.Values)
        {
            if (w.shot == null) { w.terminal = true; continue; }
            w.visible |= ScenarioOracle.ProjectileBody(w.shot).Visible;
            if (w.trajectory.Count < 256) w.trajectory.Add(w.shot.transform.position);
        }
    }
    private void ReleaseNativeObservers()
    {
        foreach (R1ShotWitness w in nativeShots.Values)
        {
            if (w.shot == null) continue;
            w.shot.OnHitEnemy -= w.onHit;
            w.shot.OnDestruction -= w.onDeath;
            BounceProjModifier bounce = w.shot.GetComponent<BounceProjModifier>();
            if (bounce != null) bounce.OnBounce -= w.onBounce;
        }
        nativeShots.Clear();
        transientVisuals.Clear();
        nativeActionKey = null;
        nativeTraversalKey = elevatorTraversalKey = null;
        observedElevator = null;
        holdProjectileSnapshots = captureCoins = false;
        capturedCoinPackets.Clear();
        heldProjectilePackets.Clear();
    }
}
