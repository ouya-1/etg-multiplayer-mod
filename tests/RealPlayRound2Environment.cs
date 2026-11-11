// Fault injection is probe-only. Native Break callbacks, UDP requests, host admission,
// terminal publication and client replay execute the production code in real Unity.
using System;
using System.Collections;
using System.IO;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private int round2EnvironmentId, round2NativeBreaks, round2EnvironmentReplays;
    private byte round2EnvironmentKind;
    private Component round2EnvironmentTarget;
    private bool round2PrepareTerminal, round2SuppressPublish, round2HoldEnvironmentSends, round2HoldTerminal;
    private int round2TerminalPackets;

    private void SetField(string name, object value)
    { AccessTools.Field(typeof(EtgMultiplayerPlugin), name).SetValue(mod, value); }

    private static bool Round2TargetPacket(byte[] packet)
    { return instance != null && instance.round2EnvironmentId > 0 && packet != null && packet.Length == 40
        && BitConverter.ToInt32(packet, 8) == instance.round2EnvironmentId; }

    public static bool Round2SuppressBreakPublish(Component __0)
    { return instance == null || !instance.round2SuppressPublish || __0 != instance.round2EnvironmentTarget; }

    public static bool Round2EnvironmentSendTick()
    { return instance == null || !instance.round2HoldEnvironmentSends; }

    public static bool Round2EnvironmentReceive(byte[] __0)
    {
        if (!Round2TargetPacket(__0)) return true;
        instance.round2TerminalPackets++;
        instance.Log("R2-ENV-WIRE id=" + instance.round2EnvironmentId + " revision="
            + BitConverter.ToUInt32(__0, 12) + " status=" + __0[24] + " dropped=" + instance.round2HoldTerminal);
        return !instance.round2HoldTerminal;
    }

    public static void Round2EnvironmentReplay(byte[] __0)
    { if (Round2TargetPacket(__0)) instance.round2EnvironmentReplays++; }

    public static void Round2PrepareNativeTerminal(byte[] __0)
    {
        RealPlayProbe p = instance;
        if (!Round2TargetPacket(__0) || !p.round2PrepareTerminal) return;
        p.round2PrepareTerminal = false;
        p.round2SuppressPublish = true;
        try { p.BreakRound2Target(); }
        finally { p.round2SuppressPublish = false; }
        p.Check(p.Round2TargetBroken() && p.round2NativeBreaks == 1,
            "R2 host native object broke exactly once before terminal admission");
        p.Field<IDictionary>("environmentStates").Remove(p.round2EnvironmentId);
        p.Field<IDictionary>("environmentIndex")[p.round2EnvironmentId] = p.round2EnvironmentTarget;
        p.Check(!p.Field<IDictionary>("environmentStates").Contains(p.round2EnvironmentId),
            "R2 fault injection leaves native broken index without ledger");
    }

    private void BreakRound2Target()
    {
        if (round2EnvironmentKind == 1) ((MinorBreakable)round2EnvironmentTarget).Break();
        else ((MajorBreakable)round2EnvironmentTarget).Break(Vector2.zero);
    }

    private bool Round2TargetBroken()
    {
        return round2EnvironmentTarget == null || (round2EnvironmentKind == 1
            ? ((MinorBreakable)round2EnvironmentTarget).IsBroken : ((MajorBreakable)round2EnvironmentTarget).IsDestroyed);
    }

    private Component[] Round2EnvironmentCandidates(byte kind)
    {
        return kind == 1 ? (Component[])StaticReferenceManager.AllMinorBreakables.ToArray()
            : (Component[])StaticReferenceManager.AllMajorBreakables.ToArray();
    }

    private int Round2PendingRequests()
    {
        int count = 0;
        foreach (DictionaryEntry entry in Field<IDictionary>("pendingEnvironmentRequests"))
            if (Member<int>(entry.Value, "id") == round2EnvironmentId) count++;
        return count;
    }

    private int Round2QueuedRequests()
    {
        int count = 0;
        foreach (byte[] packet in Field<IList>("pendingEnvironmentSends"))
            if (Round2TargetPacket(packet)) count++;
        return count;
    }

    private int round2MajorDamageEvents, round2TrapTriggers;
    private BasicTrapController round2TrapTarget;

    public static void Round2ObserveTrapState(BasicTrapController __instance, object __0)
    {
        if (instance != null && __instance == instance.round2TrapTarget && Convert.ToInt32(__0) == 1)
        {
            instance.round2TrapTriggers++;
            instance.Log("R2-TRAP-NATIVE triggered=" + instance.round2TrapTriggers);
        }
    }

    private IEnumerator Round2LiveMajorChecks()
    {
        const byte kind = 2;
        MajorBreakable target = null;
        round2EnvironmentId = 0;
        round2MajorDamageEvents = 0;
        string selection = Path.Combine(root, "round2-live-major.txt");
        if (role == "A")
        {
            foreach (MajorBreakable candidate in StaticReferenceManager.AllMajorBreakables.ToArray())
            {
                if (candidate == null || !candidate.enabled || !candidate.gameObject.activeInHierarchy
                    || candidate.IsDestroyed || candidate.IsSecretDoor || candidate.OnlyExplosions
                    || candidate.TemporarilyInvulnerable || candidate.DamageReduction != 0f
                    || candidate.MinHitPointsFromNonExplosions != 0f || candidate.HitPoints <= 10f) continue;
                int id = (int)Call("EnvironmentId", kind, candidate);
                if (id <= 0 || (round2EnvironmentId != 0 && id >= round2EnvironmentId)) continue;
                target = candidate;
                round2EnvironmentId = id;
            }
            Check(target != null, "R2 live Major native candidate with ordinary damage rules");
            File.WriteAllText(selection, round2EnvironmentId.ToString());
        }
        yield return Wait("R2 live Major selection", delegate { return File.Exists(selection); }, 10f);
        if (role != "A")
        {
            round2EnvironmentId = int.Parse(File.ReadAllText(selection));
            foreach (MajorBreakable candidate in StaticReferenceManager.AllMajorBreakables.ToArray())
                if (candidate != null && (int)Call("EnvironmentId", kind, candidate) == round2EnvironmentId)
                { target = candidate; break; }
        }
        Check(target != null && !target.IsDestroyed && target.enabled, "R2 same live Major on every end");
        float initialHp = target.HitPoints;
        target.OnDamaged += delegate(float damage) { round2MajorDamageEvents++; };
        Log("R2-LIVE-MAJOR id=" + round2EnvironmentId + " name=" + target.name + " initialHp=" + initialHp);
        yield return Barrier("round2-live-major-ready");
        uint revision = 0;
        for (int hit = 1; hit <= 2; hit++)
        {
            if (role == "B") target.ApplyDamage(1f, Vector2.zero, false);
            float expected = initialHp - hit;
            yield return Wait("R2 live Major native HP hit=" + hit, delegate {
                return target != null && Mathf.Abs(target.HitPoints - expected) < 0.001f;
            }, 8f);
            object state = Field<IDictionary>("environmentStates")[round2EnvironmentId];
            Check(!target.IsDestroyed && state != null && !Member<bool>(state, "destroyed")
                && Member<uint>(state, "revision") > revision, "R2 live Major hit advances HP revision without terminal state");
            revision = Member<uint>(state, "revision");
            if (role == "B") yield return Wait("R2 live Major request acknowledged", delegate {
                return Round2PendingRequests() == 0 && Round2QueuedRequests() == 0;
            }, 8f);
            yield return Barrier("round2-live-major-hit-" + hit);
        }
        if (role == "A") Check(round2MajorDamageEvents == 2, "R2 two requests cause exactly two native Major damage events");
        Log("R2-LIVE-MAJOR finalHp=" + target.HitPoints + " revision=" + revision + " nativeDamageEvents=" + round2MajorDamageEvents);
        round2EnvironmentId = 0;
    }

    private bool Round2TrapReady()
    { return round2TrapTarget != null && Convert.ToInt32(Member<object>(round2TrapTarget, "m_state")) == 0
        && Member<float>(round2TrapTarget, "m_disabledTimer") <= 0f; }

    private GameObject round2TrapFixture;

    private static bool Round2RepeatableTrap(BasicTrapController candidate)
    {
        float cycle = candidate.triggerDelay + candidate.activeTime + candidate.resetDelay;
        return candidate.GetType() == typeof(BasicTrapController) && candidate.enabled
            && candidate.triggerMethod != BasicTrapController.TriggerMethod.Timer && cycle > 0f && cycle <= 15f;
    }

    private IEnumerator PrepareRound2TrapFixture()
    {
        string plan = Path.Combine(root, "round2-trap-fixture.txt");
        if (role == "A")
        {
            bool sceneTrap = false;
            foreach (BasicTrapController candidate in UnityEngine.Object.FindObjectsOfType<BasicTrapController>())
                if (Round2RepeatableTrap(candidate)) sceneTrap = true;
            if (sceneTrap) File.WriteAllText(plan, "scene");
            else
            {
                BasicTrapController prefab = null;
                foreach (BasicTrapController candidate in Resources.FindObjectsOfTypeAll<BasicTrapController>())
                {
                    Log("R2-TRAP-ASSET name=" + candidate.name + " scene=" + candidate.gameObject.scene.IsValid()
                        + " method=" + candidate.triggerMethod + " type=" + candidate.GetType().Name);
                    if (candidate.gameObject.scene.IsValid() || !Round2RepeatableTrap(candidate)) continue;
                    if (prefab == null || string.CompareOrdinal(candidate.name, prefab.name) < 0) prefab = candidate;
                }
                Check(prefab != null, "R2 loaded native trap prefab available for isolated placement");
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                IntVector2? cell = player.CurrentRoom.GetNearestAvailableCell(player.CenterPosition + Vector2.up * 4f,
                    new IntVector2(Math.Max(1, prefab.placeableWidth), Math.Max(1, prefab.placeableHeight)), Dungeonator.CellTypes.FLOOR);
                Check(cell.HasValue, "R2 native trap fixture floor cell available");
                File.WriteAllText(plan, prefab.name + "\t" + cell.Value.x + "\t" + cell.Value.y);
            }
        }
        yield return Wait("R2 native trap fixture plan", delegate { return File.Exists(plan); }, 10f);
        string[] parts = File.ReadAllText(plan).Split('\t');
        if (parts[0] == "scene") yield break;
        BasicTrapController chosen = null;
        foreach (BasicTrapController candidate in Resources.FindObjectsOfTypeAll<BasicTrapController>())
            if (!candidate.gameObject.scene.IsValid() && candidate.name == parts[0] && Round2RepeatableTrap(candidate))
            { chosen = candidate; break; }
        Check(chosen != null, "R2 same native trap asset resolves on every end");
        Vector3 position = new Vector3(int.Parse(parts[1]), int.Parse(parts[2]), 0f);
        round2TrapFixture = (GameObject)UnityEngine.Object.Instantiate(chosen.gameObject, position, Quaternion.identity);
        round2TrapFixture.name = "Round2NativeTrap";
        round2TrapFixture.SetActive(true);
        BasicTrapController trap = round2TrapFixture.GetComponent<BasicTrapController>();
        trap.ConfigureOnPlacement(((Vector2)position).GetAbsoluteRoom());
        Log("R2-TRAP-FIXTURE asset=" + chosen.name + " position=" + position
            + " nativeTimings=" + trap.triggerDelay + "/" + trap.activeTime + "/" + trap.resetDelay
            + " (test placement; no state/timer overrides)");
        yield return null;
        yield return Barrier("round2-trap-fixture-created");
    }

    private IEnumerator Round2TrapChecks()
    {
        yield return PrepareRound2TrapFixture();
        const byte kind = 6;
        round2EnvironmentId = round2TrapTriggers = 0;
        string selection = Path.Combine(root, "round2-trap.txt");
        if (role == "A")
        {
            foreach (BasicTrapController candidate in UnityEngine.Object.FindObjectsOfType<BasicTrapController>())
            {
                float cycle = candidate.triggerDelay + candidate.activeTime + candidate.resetDelay;
                Log("R2-TRAP-CANDIDATE " + candidate.name + " type=" + candidate.GetType().Name + " enabled="
                    + candidate.enabled + " method=" + candidate.triggerMethod + " cycle=" + cycle);
                if (candidate.GetType() != typeof(BasicTrapController) || !candidate.enabled
                    || !candidate.gameObject.activeInHierarchy || candidate.triggerMethod == BasicTrapController.TriggerMethod.Timer
                    || cycle <= 0f || cycle > 15f) continue;
                int id = (int)Call("EnvironmentId", kind, candidate);
                if (id <= 0 || (round2EnvironmentId != 0 && id >= round2EnvironmentId)) continue;
                round2TrapTarget = candidate;
                round2EnvironmentId = id;
            }
            Check(round2TrapTarget != null, "R2 native rearmable non-timer trap candidate");
            File.WriteAllText(selection, round2EnvironmentId.ToString());
        }
        yield return Wait("R2 trap selection", delegate { return File.Exists(selection); }, 10f);
        if (role != "A")
        {
            round2EnvironmentId = int.Parse(File.ReadAllText(selection));
            foreach (BasicTrapController candidate in UnityEngine.Object.FindObjectsOfType<BasicTrapController>())
                if ((int)Call("EnvironmentId", kind, candidate) == round2EnvironmentId)
                { round2TrapTarget = candidate; break; }
        }
        Check(round2TrapTarget != null, "R2 same native trap on every end");
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        Vector2 returnPosition = player.transform.position;
        bool vulnerable = player.healthHaver.IsVulnerable;
        tableTesting = true;
        player.healthHaver.IsVulnerable = false;
        Log("R2-TRAP-ISOLATION temporary player invulnerability and nearby warp; not trap damage acceptance");
        player.WarpToPoint((Vector2)round2TrapTarget.transform.position + Vector2.right * 3f, false, true);
        yield return new WaitForSeconds(1f);
        if (role == "A") yield return Wait("R2 actual remote trap proximity", delegate {
            foreach (DictionaryEntry entry in Field<IDictionary>("remotePlayers"))
                if (Member<bool>(entry.Value, "hasPos") && ((Vector2)Member<Vector3>(entry.Value, "netPos")
                    - (Vector2)round2TrapTarget.transform.position).sqrMagnitude <= 64f) return true;
            return false;
        }, 8f);
        Harmony observation = new Harmony("com.local.etg.realplay.round2.trap." + role);
        observation.Patch(AccessTools.PropertySetter(typeof(BasicTrapController), "state"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "Round2ObserveTrapState"));
        int baseline = round2TrapTriggers;
        uint revision = 0;
        for (int trigger = 1; trigger <= 2; trigger++)
        {
            yield return Wait("R2 trap naturally rearms trigger=" + trigger, Round2TrapReady, 20f);
            yield return Barrier("round2-trap-ready-" + trigger);
            if (role == "B") round2TrapTarget.Trigger();
            int expected = baseline + trigger;
            yield return Wait("R2 native trap trigger replicated=" + trigger, delegate {
                return round2TrapTriggers >= expected;
            }, 8f);
            yield return Wait("R2 trap authority revision=" + trigger, delegate {
                object state = Field<IDictionary>("environmentStates")[round2EnvironmentId];
                return state != null && Member<uint>(state, "revision") > revision;
            }, 8f);
            revision = Member<uint>(Field<IDictionary>("environmentStates")[round2EnvironmentId], "revision");
            if (role == "B") yield return Wait("R2 repeatable trap request acknowledged", delegate {
                return Round2PendingRequests() == 0 && Round2QueuedRequests() == 0;
            }, 8f);
            yield return Barrier("round2-trap-triggered-" + trigger);
        }
        Check(round2TrapTriggers == baseline + 2, "R2 trap repeats twice through native cooldown without duplicate activation");
        Log("R2-TRAP finalRevision=" + revision + " nativeTriggers=" + (round2TrapTriggers - baseline));
        observation.UnpatchSelf();
        player.WarpToPoint(returnPosition, false, true);
        tableTesting = false;
        player.healthHaver.IsVulnerable = vulnerable;
        round2EnvironmentId = 0;
        round2TrapTarget = null;
        if (round2TrapFixture != null) UnityEngine.Object.Destroy(round2TrapFixture);
        yield return Barrier("round2-trap-complete");
    }

    private IEnumerator Round2EnvironmentChecks()
    {
        yield return Round2LiveMajorChecks();
        yield return Round2TrapChecks();
        Harmony fault = new Harmony("com.local.etg.realplay.round2.environment." + role);
        Type product = typeof(EtgMultiplayerPlugin), probe = typeof(RealPlayProbe);
        fault.Patch(AccessTools.Method(product, "PublishBreakable"), prefix: new HarmonyMethod(probe, "Round2SuppressBreakPublish"));
        fault.Patch(AccessTools.Method(product, "HandleEnvironmentRequest"), prefix: new HarmonyMethod(probe, "Round2PrepareNativeTerminal"));
        fault.Patch(AccessTools.Method(product, "TickEnvironmentSends"), prefix: new HarmonyMethod(probe, "Round2EnvironmentSendTick"));
        fault.Patch(AccessTools.Method(product, "HandleEnvironmentState"), prefix: new HarmonyMethod(probe, "Round2EnvironmentReceive"));
        fault.Patch(AccessTools.Method(product, "TryReplayEnvironmentState"), prefix: new HarmonyMethod(probe, "Round2EnvironmentReplay"));
        foreach (byte kind in new byte[] { 1, 2 })
        {
            round2EnvironmentKind = kind;
            round2NativeBreaks = round2EnvironmentReplays = round2TerminalPackets = 0;
            round2EnvironmentId = 0;
            round2EnvironmentTarget = null;
            string selection = Path.Combine(root, "round2-environment-" + kind + ".txt");
            if (role == "A")
            {
                foreach (Component candidate in Round2EnvironmentCandidates(kind))
                {
                    if (candidate == null) continue;
                    if (kind == 2) Log("R2-MAJOR-CANDIDATE " + candidate.name + " active=" + candidate.gameObject.activeInHierarchy
                        + " enabled=" + ((MajorBreakable)candidate).enabled + " destroyed=" + ((MajorBreakable)candidate).IsDestroyed
                        + " secret=" + ((MajorBreakable)candidate).IsSecretDoor
                        + " table=" + (candidate.GetComponentInParent<FlippableCover>() != null));
                    if (!candidate.gameObject.activeInHierarchy) continue;
                    MinorBreakable minor = candidate as MinorBreakable;
                    MajorBreakable major = candidate as MajorBreakable;
                    if (minor != null && (minor.IsBroken || !minor.enabled || minor.IsDecorativeOnly
                        || minor.explodesOnBreak || minor.goopsOnBreak || minor.OnlyBrokenByCode)) continue;
                    if (major != null && (major.IsDestroyed || !major.enabled || major.IsSecretDoor
                        || major.SpawnItemOnBreak)) continue;
                    int id = (int)Call("EnvironmentId", kind, candidate);
                    if (id <= 0 || (round2EnvironmentId != 0 && id >= round2EnvironmentId)) continue;
                    round2EnvironmentId = id;
                    round2EnvironmentTarget = candidate;
                }
                Check(round2EnvironmentTarget != null, "R2 native environment candidate kind=" + kind);
                File.WriteAllText(selection, round2EnvironmentId.ToString());
            }
            yield return Wait("R2 environment selection kind=" + kind, delegate { return File.Exists(selection); }, 10f);
            if (role != "A")
            {
                round2EnvironmentId = int.Parse(File.ReadAllText(selection));
                foreach (Component candidate in Round2EnvironmentCandidates(kind))
                    if (candidate != null && (int)Call("EnvironmentId", kind, candidate) == round2EnvironmentId)
                    { round2EnvironmentTarget = candidate; break; }
            }
            Check(round2EnvironmentTarget != null && !Round2TargetBroken(), "R2 same live native environment id=" + round2EnvironmentId);
            Log("R2-ENV-TARGET kind=" + kind + " id=" + round2EnvironmentId + " name=" + round2EnvironmentTarget.name
                + " position=" + round2EnvironmentTarget.transform.position);
            if (kind == 1) ((MinorBreakable)round2EnvironmentTarget).OnBreak += delegate { round2NativeBreaks++; };
            else ((MajorBreakable)round2EnvironmentTarget).OnBreak += delegate { round2NativeBreaks++; };
            Field<IDictionary>("environmentStates").Remove(round2EnvironmentId);
            round2PrepareTerminal = role == "A";
            round2HoldTerminal = round2HoldEnvironmentSends = role == "B";
            yield return Barrier("round2-env-ready-" + kind);
            if (role == "B")
            {
                SetField("environmentSendTokens", 1f);
                SetField("environmentSendTokenAt", Time.unscaledTime);
                BreakRound2Target();
                Check(Round2PendingRequests() == 1 && !Round2TargetBroken(), "R2 client native break requested without local destruction");
                byte[] sent = null;
                foreach (DictionaryEntry entry in Field<IDictionary>("pendingEnvironmentRequests"))
                    if (Member<int>(entry.Value, "id") == round2EnvironmentId) sent = Member<byte[]>(entry.Value, "packet");
                for (int i = 0; i < 4; i++)
                {
                    SetField("environmentSendTokens", 0f);
                    SetField("environmentSendTokenAt", Time.unscaledTime);
                    BreakRound2Target();
                }
                Check(Round2QueuedRequests() == 4, "R2 four real native callbacks are queued behind pacer");
                yield return Wait("R2 terminal ACK with state deliberately lost", delegate {
                    return round2TerminalPackets > 0 && Round2PendingRequests() == 0;
                }, 8f);
                Check(!Round2TargetBroken() && round2NativeBreaks == 0 && Round2QueuedRequests() == 4,
                    "R2 lost state cannot be mistaken for native convergence");
                round2HoldTerminal = false;
                Call("SendWorldPacket", sent, Field<PeerHandle>("manualPeer"));
                yield return Wait("R2 resent terminal converges native object", delegate {
                    return Round2TargetBroken() && Round2PendingRequests() == 0 && Round2QueuedRequests() == 0;
                }, 8f);
                object state = Field<IDictionary>("environmentStates")[round2EnvironmentId];
                Check(state != null && Member<uint>(state, "revision") == 1 && round2NativeBreaks == 1 && round2EnvironmentReplays == 1,
                    "R2 synthesized revision one causes exactly one native Break replay kind=" + kind);
                // Model work already delayed past confirmation, then request a genuine same-revision UDP reply.
                uint duplicateTxn = Field<uint>("environmentRequestCounter") + 1;
                SetField("environmentRequestCounter", duplicateTxn);
                byte[] delayed = (byte[])Call("BuildEnvironmentRequestPacket", round2EnvironmentId, kind, 1f,
                    Member<Vector2>(state, "position"), duplicateTxn, Vector2.zero, false, false, false);
                Call("RegisterEnvironmentRequest", delayed, round2EnvironmentId, duplicateTxn, Time.unscaledTime);
                Field<IList>("pendingEnvironmentSends").Add(delayed);
                Call("SendWorldPacket", delayed, Field<PeerHandle>("manualPeer"));
                yield return Wait("R2 duplicate terminal drains delayed work", delegate {
                    return Round2PendingRequests() == 0 && Round2QueuedRequests() == 0;
                }, 8f);
                Check(round2NativeBreaks == 1 && round2EnvironmentReplays == 1
                    && Member<uint>(Field<IDictionary>("environmentStates")[round2EnvironmentId], "revision") == 1,
                    "R2 duplicate terminal clears work without second native replay or revision increment");
                round2HoldEnvironmentSends = false;
                Call("DispatchEnvironmentRequest", delayed, round2EnvironmentId, duplicateTxn);
                yield return new WaitForSeconds(0.3f);
                Check(Round2PendingRequests() == 0 && Round2QueuedRequests() == 0,
                    "R2 post-terminal dispatch does not resurrect requests");
            }
            yield return Barrier("round2-env-done-" + kind);
            if (role == "A")
            {
                object state = Field<IDictionary>("environmentStates")[round2EnvironmentId];
                Check(round2NativeBreaks == 1 && state != null && Member<uint>(state, "revision") == 1,
                    "R2 host terminal synthesis and retransmission preserve native once and revision one");
            }
            round2EnvironmentId = 0;
        }
        round2HoldTerminal = round2HoldEnvironmentSends = round2PrepareTerminal = false;
        yield return Barrier("round2-environment-complete");
    }
}
