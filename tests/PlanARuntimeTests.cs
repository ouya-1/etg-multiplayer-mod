using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Reflection;
using Dungeonator;
using EtgMultiplayer;
using UnityEngine;

// Batch A acceptance tests from docs/host-stutter-sync-plan-v2.md section 11.1:
// the parts that are pure logic and can run without a live four-player session.
public sealed partial class RuntimeSmokeTests
{
    private static object CallStatic(Type type, string name, params object[] args)
    {
        MethodInfo method = type.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);
        if (method == null) throw new MissingMethodException(type.Name + "." + name);
        return method.Invoke(null, args);
    }

    // 11.1 "环境请求始终无响应": the total deadline is anchored to the first
    // send, so retrying at 0.35s intervals never pushes the 5s expiry out.
    private void TestEnvironmentRequestDeadline()
    {
        Type plugin = typeof(EtgMultiplayerPlugin);
        object wait = CallStatic(plugin, "ClassifyEnvironmentRequest", 0.1f, 0f, 0.35f);
        object resend = CallStatic(plugin, "ClassifyEnvironmentRequest", 0.4f, 0f, 0.35f);
        Check((int)wait == 0, "an environment request inside the retry interval keeps waiting");
        Check((int)resend == 1, "an environment request past the retry interval is resent");

        // Simulate a host that never answers: every resend moves nextRetryAt,
        // but the decision is still driven by firstSentAt and must expire at 5s.
        const float first = 100f;
        float nextRetry = first + 0.35f;
        int resends = 0;
        float now = first;
        object last = 0;
        while (now < first + 20f)
        {
            last = CallStatic(plugin, "ClassifyEnvironmentRequest", now, first, nextRetry);
            if ((int)last == 1) { resends++; nextRetry = now + 0.35f; }
            if ((int)last == 2) break;
            now += 0.016f;
        }
        Check((int)last == 2, "an unanswered environment request eventually fails instead of retrying forever");
        Check(now - first >= 5f && now - first < 5.2f,
            "the failure lands at the 5s total timeout, not later (t=" + (now - first).ToString("0.00") + "s)");
        Check(resends >= 10, "retries actually happened before the failure (n=" + resends + ")");
    }

    // 11.1 "敌人请求回复'已死亡'": the compensation delete must use the same
    // 3-byte-per-record format the receiver validates, and a legacy 2-byte
    // packet must be rejected outright instead of half-decoded.
    private void TestEnemyRemovalWireFormat()
    {
        Type plugin = typeof(EtgMultiplayerPlugin);
        List<int> ids = new List<int> { 61003, 61004, 61005 };
        byte[] built = (byte[])Invoke("BuildEnemyRemovalPacket", ids, 0, 3, new List<int> { 61004 });
        Check(built.Length == 8 + 3 * 3, "the removal builder emits 3 bytes per entity (len=" + built.Length + ")");
        Check(built[6] == 3 && BitConverter.ToUInt16(built, 8) == 61003
            && built[10] == 0 && BitConverter.ToUInt16(built, 11) == 61004 && built[13] == 1,
            "each removal record carries its id plus the boss death-show flag");
        Check((bool)CallStatic(plugin, "IsCompletePacket", built),
            "a 3-byte-record removal passes the real receive validator");

        byte[] legacy = Packet(0x11, 8 + 2 * 3);
        legacy[6] = 3;
        Put(legacy, 8, BitConverter.GetBytes((ushort)61003));
        Put(legacy, 10, BitConverter.GetBytes((ushort)61004));
        Put(legacy, 12, BitConverter.GetBytes((ushort)61005));
        Check(!(bool)CallStatic(plugin, "IsCompletePacket", legacy),
            "a legacy 2-byte-record removal is rejected, not partially applied");
    }

    // 11.1 "全流量都是世界信封": a world envelope is not automatically urgent.
    // Only replaceable state and lifecycle events may jump the budget; bulk
    // payloads wrapped in the same envelope stay inside it.
    private void TestWorldEnvelopeBudgetClass()
    {
        Type plugin = typeof(EtgMultiplayerPlugin);
        Check((bool)CallStatic(plugin, "IsBudgetExemptDatagram", WorldEnvelope(Packet(0x10, 20), 1, 1)),
            "an enemy snapshot envelope may jump the budget");
        Check((bool)CallStatic(plugin, "IsBudgetExemptDatagram", WorldEnvelope(EnemyRemoval(61010), 1, 1)),
            "a removal envelope may jump the budget so terminal state is never delayed");
        Check((bool)CallStatic(plugin, "IsBudgetExemptDatagram", WorldEnvelope(Packet(0x13, 40), 1, 1)),
            "a spawn envelope may jump the budget so birth dependencies are never delayed");
        Check(!(bool)CallStatic(plugin, "IsBudgetExemptDatagram", WorldEnvelope(Packet(0x22, 60), 1, 1)),
            "a bulk envelope (run stats) stays inside the shared budget");
        Check(!(bool)CallStatic(plugin, "IsBudgetExemptDatagram", WorldEnvelope(Packet(0x7D, 40), 1, 1)),
            "an environment request envelope stays inside the shared budget");
        Check(!(bool)CallStatic(plugin, "IsBudgetExemptDatagram", WorldEnvelope(Packet(0x79, 40), 1, 1)),
            "a player mesh envelope stays inside the shared budget");
        Check(!(bool)CallStatic(plugin, "IsBudgetExemptDatagram", new byte[3]),
            "a truncated datagram is not treated as urgent");
        Check(!(bool)CallStatic(plugin, "IsBudgetExemptDatagram",
            WorldEnvelope(new byte[] { 0x4D, 0x47, 0x54, 0x45 }, 1, 1)),
            "a truncated inner envelope is not treated as urgent");
    }

    // 11.1 "移除先到、出生/快照后到": a removed entity must not be revived by a
    // late spawn or pose, and the missing ledger must stop asking for it.
    private void TestRemovalStopsResurrection()
    {
        const ushort id = 61111;
        object oldSession = GetModField("sessionStarted");
        object oldFloor = GetModField("myFloor");
        try
        {
            Invoke("ClearEnemies");
            Spawn(id);
            Check(States().Contains((int)id), "fixture enemy exists before the removal");
            Receive(EnemyRemoval(id));
            Check(!States().Contains((int)id), "REMOVE drops the local replica");

            Receive(EnemyDefinition(id));
            Check(!States().Contains((int)id), "a spawn arriving after REMOVE does not resurrect the entity");

            Receive(EnemyPose(id, 4f, 5f));
            Check(!States().Contains((int)id), "a pose snapshot arriving after REMOVE does not resurrect the entity");

            object missing = typeof(EtgMultiplayerPlugin)
                .GetField("missingEnemyIds", Hidden).GetValue(mod);
            MethodInfo contains = missing.GetType().GetMethod("Contains");
            Check(!(bool)contains.Invoke(missing, new object[] { (int)id }),
                "the missing-ID ledger is cleared so the client stops requesting it");
        }
        finally
        {
            Invoke("ClearEnemies");
            SetField(mod, "sessionStarted", oldSession);
            SetField(mod, "myFloor", oldFloor);
        }
    }

    // 8.3: a repeat lookup for the same live object must be served from the
    // index, not by scanning every breakable in the scene again.
    private void TestEnvironmentIndexReuse()
    {
        MinorBreakable pot = null;
        foreach (MinorBreakable candidate in UnityEngine.Object.FindObjectsOfType<MinorBreakable>())
        {
            if (candidate != null && candidate.enabled && !candidate.IsBroken) { pot = candidate; break; }
        }
        if (pot == null)
        {
            Check(true, "no intact MinorBreakable fixture in this scene; index reuse not exercised");
            return;
        }
        IDictionary index = (IDictionary)GetModField("environmentIndex");
        IDictionary missing = (IDictionary)GetModField("environmentIndexMissingUntil");
        index.Clear();
        missing.Clear();
        int id = (int)CallStatic(typeof(EtgMultiplayerPlugin), "EnvironmentId", (byte)1, pot);
        Vector2 position = pot.transform.position;
        long before = (long)GetModField("environmentIndexScans");
        object first = Invoke("FindEnvironmentObject", id, (byte)1, position);
        long afterFirst = (long)GetModField("environmentIndexScans");
        object second = Invoke("FindEnvironmentObject", id, (byte)1, position);
        long afterSecond = (long)GetModField("environmentIndexScans");
        Check(first == pot, "the first environment lookup finds the live object");
        Check(afterFirst == before + 1, "the first environment lookup performs exactly one scene scan");
        Check(second == pot, "the second environment lookup returns the same object");
        Check(afterSecond == afterFirst, "the second environment lookup is served from the index without a rescan");

        // A stale entry (object reused or replaced) must be detected and
        // re-resolved, not returned blindly.
        index.Clear();
        missing.Clear();
        MinorBreakable other = null;
        foreach (MinorBreakable candidate in UnityEngine.Object.FindObjectsOfType<MinorBreakable>())
        {
            if (candidate != null && candidate != pot) { other = candidate; break; }
        }
        if (other == null)
        {
            Check(true, "no second breakable fixture to model a stale index entry");
            return;
        }
        index[id] = other;
        object resolved = Invoke("FindEnvironmentObject", id, (byte)1, position);
        Check(resolved == pot, "a stale index entry is rejected and the live object is re-resolved");
        Check(object.ReferenceEquals(index[id], pot), "the stale index entry is replaced by the correct object");
    }

    // 8.4: the profiler must attribute cost by internal type and separate
    // packets from entity records, merges, sends, spawns and log writes.
    private void TestProfilerAttribution()
    {
        Type plugin = typeof(EtgMultiplayerPlugin);
        Invoke("Reset");
        Check((long)GetModField("profileSends") == 0 && (long)GetModField("profileLogs") == 0,
            "the profiler window starts from a clean slate");
        for (int i = 0; i < 200; i++) Invoke("ProfileQueueDepth", i);
        long average = (long)GetModField("profileQueueDepthTotal") / 200;
        object p95 = Invoke("ProfileQueueQuantile", 0.95);
        Check(average == 99, "the queue depth average is computed from recorded samples");
        Check((int)p95 >= 176 && (int)p95 <= 191,
            "the queue p95 comes from the bounded histogram (p95=" + p95 + ")");
        Invoke("ProfileSend", 1200);
        Invoke("ProfileSend", 300);
        Check((long)GetModField("profileSends") == 2 && (long)GetModField("profileSendBytes") == 1500,
            "send accounting reports datagram count and bytes separately");
        Invoke("ProfileMergedSample");
        Invoke("ProfileSpawn");
        Invoke("ProfileLookup");
        Check((long)GetModField("profileMerged") == 1 && (long)GetModField("profileSpawns") == 1
            && (long)GetModField("profileLookups") == 1,
            "merged-sample, spawn and lookup attribution counters are wired");
        Invoke("Reset");
        Check((long)GetModField("profileMerged") == 0 && (long)GetModField("profileSends") == 0
            && (long)GetModField("profileQueueSamples") == 0,
            "a profiler reset clears the per-window counters");
    }

    // 8.3 "终态快速回复": when the host no longer has the requested object but
    // its ledger says the object is already broken, it must answer with that
    // terminal state.  The client acknowledges any authoritative state for the
    // object and drops its retry entry immediately.
    private void TestEnvironmentTerminalAcknowledgesRequest()
    {
        object oldPeer = GetModField("manualPeer");
        object oldSession = GetModField("sessionStarted");
        object oldEpoch = GetModField("sessionEpoch");
        IDictionary pending = (IDictionary)GetModField("pendingEnvironmentRequests");
        IDictionary states = (IDictionary)GetModField("environmentStates");
        try
        {
            pending.Clear();
            states.Clear();
            SetField(mod, "manualPeer", new IPEndPoint(IPAddress.Loopback, 18177));
            SetField(mod, "sessionStarted", true);
            SetField(mod, "sessionEpoch", (uint)0);

            byte protocol = (byte)typeof(EtgMultiplayerPlugin)
                .GetField("ProtocolRevision", Hidden | BindingFlags.Static)
                .GetValue(null);
            const int id = 515151;
            Vector2 position = new Vector2(12f, 34f);
            Invoke("QueueEnvironmentRequestForTest", id, (byte)1, 100f, position);
            Check(pending.Count == 1, "fixture environment request is pending before the answer");

            byte[] answer = Packet(0x7D, 40);
            answer[5] = 1;
            answer[7] = protocol;
            Put(answer, 8, BitConverter.GetBytes(id));
            Put(answer, 12, BitConverter.GetBytes(1u));
            Put(answer, 16, BitConverter.GetBytes(position.x));
            Put(answer, 20, BitConverter.GetBytes(position.y));
            answer[24] = 1;  // EnvironmentBroken: the host's terminal answer
            answer[25] = 1;  // EnvironmentMinor
            Receive(answer);

            Check(pending.Count == 0,
                "an authoritative terminal state clears the client's pending environment request");
            Check(states.Contains(id), "the terminal state is recorded locally for later replays");
        }
        finally
        {
            pending.Clear();
            states.Clear();
            SetField(mod, "manualPeer", oldPeer);
            SetField(mod, "sessionStarted", oldSession);
            SetField(mod, "sessionEpoch", oldEpoch);
        }
    }

    // 11.1 "同实体乱序及 sequence 回绕" for the projectile path, which already
    // carries per-entity sequence numbers: an older sample must not overwrite
    // a newer one, and a wrapped-around newer sample must still be accepted.
    private void TestProjectileSequenceOrdering()
    {
        Type plugin = typeof(EtgMultiplayerPlugin);
        MethodInfo newer = plugin.GetMethod("IsProjectileSampleNewer", BindingFlags.Static | BindingFlags.NonPublic);
        Check(newer != null, "projectile ordering has a pure comparison seam");
        if (newer == null) return;
        Check(!(bool)newer.Invoke(null, new object[] { (uint)10, (uint)11 }),
            "an older projectile sequence does not overwrite a newer sample");
        Check((bool)newer.Invoke(null, new object[] { (uint)11, (uint)10 }),
            "a newer projectile sequence replaces an older sample");
        Check((bool)newer.Invoke(null, new object[] { (uint)1, uint.MaxValue }),
            "a sequence that wrapped past uint.MaxValue is still accepted as newer");
    }
}
