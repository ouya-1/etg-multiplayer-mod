using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using EtgMultiplayer;
using UnityEngine;

// #938：环境是边界桩，Accept / Handle / Clear 及 wire 方法由 runner 原文抽取。
// 不执行 Unity、动画、0xCE 权杖专线或实机；对象标记仅检查 clear 不取得原生子物体的所有权。
namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static void Destroy(Object value) { if (value != null) value.destroyed = true; }
    }
    public sealed class GameObject : Object { }
    public sealed class Transform : Object
    {
        public readonly GameObject gameObject = new GameObject();
        public Transform parent;
    }
    public static class Time { public static float unscaledTime; }
}
public sealed class AIActor
{
    public readonly Transform transform = new Transform();
}
public sealed class tk2dSpriteAnimator
{
    public readonly Transform transform = new Transform();
}
public sealed class tk2dBaseSprite
{
    public readonly GameObject gameObject = new GameObject();
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool IsClient { get { return true; } }
        private const byte ProtocolRevision = WireProtocol.Revision;

        // 修前尚无 Clear 方法时仍能编译；缺方法返回 false，后续状态断言照常失败。
        private bool TryClearForTest()
        {
            MethodInfo method = typeof(EtgMultiplayerPlugin).GetMethod("ClearEnemySubPartsState",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (method == null) return false;
            method.Invoke(this, null);
            return true;
        }

        private static EnemySubPartsWire.Record Record(ushort id, byte part, uint seq)
        {
            return new EnemySubPartsWire.Record { id = id, part = part, seq = seq,
                flags = EnemySubPartsWire.FlagSpritePresent | EnemySubPartsWire.FlagVisible,
                clipKey = 17u, frame = 3, spriteId = 9, x = -16, y = 32, angle = -8,
                scaleX = 1000, scaleY = 1200 };
        }

        public void TestToadieAdmission()
        {
            Time.unscaledTime = 13f;
            EnemySubPartsWire.Record first = Record(0, EnemySubPartsWire.PartToadieScepter, 1u);
            AcceptToadieScepterRecord(first);
            PendingSubPart pending;
            bool found = toadieScepterPending.TryGetValue(0, out pending);
            EnemySubPartsStateTests.Check(found && pending.seq == 1u,
                "zero-id-seq1-enters-pending");
            EnemySubPartsStateTests.Check(enemySubPartsInvalid == 0,
                "zero-id-is-not-invalid");
            EnemySubPartsStateTests.Check(found && pending.flags == first.flags
                && pending.clipKey == first.clipKey && pending.frame == first.frame
                && pending.spriteId == first.spriteId && pending.x == first.x && pending.y == first.y
                && pending.angle == first.angle && pending.scaleX == first.scaleX
                && pending.scaleY == first.scaleY && pending.until == 13f + EnemySubPartsPendingSeconds,
                "zero-id-copies-real-record-to-pending");
            long stale = enemySubPartsStaleSeq;
            AcceptToadieScepterRecord(first);
            EnemySubPartsStateTests.Check(enemySubPartsStaleSeq == stale + 1
                && toadieScepterPending.TryGetValue(0, out pending) && pending.seq == 1u,
                "zero-id-duplicate-pending-seq-rejected");
            AcceptToadieScepterRecord(Record(0, EnemySubPartsWire.PartToadieScepter, 3u));
            stale = enemySubPartsStaleSeq;
            AcceptToadieScepterRecord(Record(0, EnemySubPartsWire.PartToadieScepter, 2u));
            EnemySubPartsStateTests.Check(enemySubPartsStaleSeq == stale + 1
                && toadieScepterPending.TryGetValue(0, out pending) && pending.seq == 3u,
                "zero-id-older-pending-seq-rejected");
            toadieScepterPending.Clear();
            toadieScepterAppliedSeq[0] = 5u;
            stale = enemySubPartsStaleSeq;
            AcceptToadieScepterRecord(Record(0, EnemySubPartsWire.PartToadieScepter, 5u));
            AcceptToadieScepterRecord(Record(0, EnemySubPartsWire.PartToadieScepter, 4u));
            EnemySubPartsStateTests.Check(enemySubPartsStaleSeq == stale + 2
                && toadieScepterPending.Count == 0, "zero-id-duplicate-and-older-applied-seq-rejected");
            AcceptToadieScepterRecord(Record(0, EnemySubPartsWire.PartToadieScepter, 6u));
            EnemySubPartsStateTests.Check(toadieScepterPending.TryGetValue(0, out pending)
                && pending.seq == 6u, "zero-id-newer-than-applied-accepted");
            long invalid = enemySubPartsInvalid;
            AcceptToadieScepterRecord(Record(0, EnemySubPartsWire.PartToadieScepter, 0u));
            AcceptToadieScepterRecord(Record(1, EnemySubPartsWire.PartToadieScepter, 0u));
            EnemySubPartsStateTests.Check(enemySubPartsInvalid == invalid + 2
                && !toadieScepterPending.ContainsKey(1)
                && toadieScepterPending.TryGetValue(0, out pending) && pending.seq == 6u,
                "seq0-still-invalid-for-zero-and-nonzero-id");
            AcceptToadieScepterRecord(Record(UInt16.MaxValue, EnemySubPartsWire.PartToadieScepter, 1u));
            EnemySubPartsStateTests.Check(toadieScepterPending.TryGetValue(UInt16.MaxValue, out pending)
                && pending.seq == 1u, "ushort-max-id-remains-legal");
            EnemySubPartsStateTests.Check(TryClearForTest(), "zero-id-new-floor-clear-available");
            AcceptToadieScepterRecord(first);
            EnemySubPartsStateTests.Check(toadieScepterPending.TryGetValue(0, out pending)
                && pending.seq == 1u && !toadieScepterAppliedSeq.ContainsKey(0),
                "zero-id-new-floor-restarts-at-seq1");
        }

        public void TestClearState()
        {
            AIActor actor = new AIActor();
            SubPartView body = new SubPartView { actor = actor,
                vfx = new Transform { parent = actor.transform }, shadow = new Transform { parent = actor.transform },
                vfxAnimator = new tk2dSpriteAnimator(), vfxSprite = new tk2dBaseSprite(),
                shadowSprite = new tk2dBaseSprite(), vfxSeq = 21u, shadowSeq = 22u };
            Transform deathDropParent = new Transform();
            ToadieScepterView attached = new ToadieScepterView { actor = actor,
                scepter = new Transform { parent = actor.transform }, animator = new tk2dSpriteAnimator(),
                sprite = new tk2dBaseSprite(), seq = 23u, lastSeenAt = 11f };
            ToadieScepterView detached = new ToadieScepterView { actor = actor,
                scepter = new Transform { parent = deathDropParent }, animator = new tk2dSpriteAnimator(),
                sprite = new tk2dBaseSprite(), seq = 24u, lastSeenAt = 12f, stopped = true };
            enemySubPartViews[7] = body;
            enemySubPartsPending[14L] = new PendingSubPart { seq = 25u, until = 30f };
            enemySubPartsPending[15L] = new PendingSubPart { seq = 26u, until = 30f };
            enemySubPartsAppliedSeq[14L] = 21u;
            enemySubPartsAppliedSeq[15L] = 22u;
            toadieScepterViews[7] = attached;
            toadieScepterViews[8] = detached;
            toadieScepterPending[7] = new PendingSubPart { seq = 27u, until = 30f };
            toadieScepterAppliedSeq[7] = 23u;
            enemySubPartsBatch.Add(Record(7, EnemySubPartsWire.PartVfx, 28u));
            enemySubPartsQueued = 1;
            enemySubPartsScratchIds.Add(7);
            enemySubPartsScratchKeys.Add(14L);
            enemySubPartsScratchKeysToadie.Add(8);
            enemySubPartsLastSample = 2f;
            enemySubPartsPendingTimer = 3f;
            enemySubPartsLogTimer = 4f;
            enemySubPartsInvalid = 5;
            enemySubPartsStaleSeq = 6;
            EnemySubPartsStateTests.Check(TryClearForTest(), "clear-method-exists");
            EnemySubPartsStateTests.Check(enemySubPartViews.Count == 0, "clear-vfx-shadow-views");
            EnemySubPartsStateTests.Check(enemySubPartsPending.Count == 0, "clear-vfx-shadow-pending");
            EnemySubPartsStateTests.Check(enemySubPartsAppliedSeq.Count == 0, "clear-vfx-shadow-applied-seq");
            EnemySubPartsStateTests.Check(toadieScepterViews.Count == 0, "clear-toadie-views");
            EnemySubPartsStateTests.Check(toadieScepterPending.Count == 0, "clear-toadie-pending");
            EnemySubPartsStateTests.Check(toadieScepterAppliedSeq.Count == 0, "clear-toadie-applied-seq");
            EnemySubPartsStateTests.Check(enemySubPartsBatch.Count == 0, "clear-outgoing-batch");
            EnemySubPartsStateTests.Check(enemySubPartsQueued == 0, "clear-outgoing-queued");
            EnemySubPartsStateTests.Check(enemySubPartsScratchIds.Count == 0
                && enemySubPartsScratchKeys.Count == 0 && enemySubPartsScratchKeysToadie.Count == 0,
                "clear-working-key-lists");
            EnemySubPartsStateTests.Check(enemySubPartsLastSample == 0f
                && enemySubPartsPendingTimer == 0f && enemySubPartsLogTimer == 0f, "clear-floor-timers");
            EnemySubPartsStateTests.Check(enemySubPartsInvalid == 5 && enemySubPartsStaleSeq == 6,
                "clear-preserves-diagnostic-history");
            EnemySubPartsStateTests.Check(!body.vfx.destroyed && !body.vfx.gameObject.destroyed
                && !body.shadow.destroyed && !body.shadow.gameObject.destroyed
                && !body.vfxSprite.gameObject.destroyed && !body.shadowSprite.gameObject.destroyed
                && body.vfx.parent == actor.transform && body.shadow.parent == actor.transform,
                "clear-does-not-destroy-or-reparent-native-vfx-shadow");
            EnemySubPartsStateTests.Check(!attached.scepter.destroyed && !attached.scepter.gameObject.destroyed
                && !attached.sprite.gameObject.destroyed && attached.scepter.parent == actor.transform,
                "clear-does-not-destroy-or-reparent-attached-scepter");
            EnemySubPartsStateTests.Check(!detached.scepter.destroyed && !detached.scepter.gameObject.destroyed
                && !detached.sprite.gameObject.destroyed && detached.scepter.parent == deathDropParent,
                "clear-leaves-0xce-owned-detached-scepter");
            bool again = TryClearForTest();
            EnemySubPartsStateTests.Check(again && enemySubPartViews.Count == 0
                && enemySubPartsPending.Count == 0 && enemySubPartsAppliedSeq.Count == 0
                && toadieScepterViews.Count == 0 && toadieScepterPending.Count == 0
                && toadieScepterAppliedSeq.Count == 0 && enemySubPartsBatch.Count == 0
                && enemySubPartsQueued == 0, "empty-clear-can-repeat");
        }

        public void TestNextFloorToadie()
        {
            // 用非零 id 独立暴露跨层旧序号，不让 id0 缺陷遮掉 clear 缺陷。
            toadieScepterViews[7] = new ToadieScepterView { seq = 80u, stopped = true };
            toadieScepterAppliedSeq[7] = 80u;
            toadieScepterPending[7] = new PendingSubPart { seq = 81u };
            AcceptToadieScepterRecord(Record(7, EnemySubPartsWire.PartToadieScepter, 1u));
            EnemySubPartsStateTests.Check(enemySubPartsStaleSeq == 1
                && toadieScepterPending[7].seq == 81u, "same-floor-old-toadie-seq-rejected");
            EnemySubPartsStateTests.Check(TryClearForTest(), "new-floor-toadie-clear-available");
            AcceptToadieScepterRecord(Record(7, EnemySubPartsWire.PartToadieScepter, 1u));
            PendingSubPart pending;
            EnemySubPartsStateTests.Check(toadieScepterPending.TryGetValue(7, out pending)
                && pending.seq == 1u, "new-floor-toadie-same-id-seq1");
            long stale = enemySubPartsStaleSeq;
            AcceptToadieScepterRecord(Record(7, EnemySubPartsWire.PartToadieScepter, 1u));
            EnemySubPartsStateTests.Check(enemySubPartsStaleSeq == stale + 1,
                "new-floor-toadie-duplicate-seq1-rejected");
            AcceptToadieScepterRecord(Record(7, EnemySubPartsWire.PartToadieScepter, 2u));
            EnemySubPartsStateTests.Check(toadieScepterPending.TryGetValue(7, out pending)
                && pending.seq == 2u, "new-floor-toadie-seq2-accepted");
        }

        public void TestNextFloorVfxShadow()
        {
            enemySubPartViews[9] = new SubPartView { vfxSeq = 80u, shadowSeq = 80u };
            enemySubPartsAppliedSeq[18L] = 80u;
            enemySubPartsAppliedSeq[19L] = 80u;
            enemySubPartsPending[18L] = new PendingSubPart { seq = 81u };
            enemySubPartsPending[19L] = new PendingSubPart { seq = 81u };
            List<EnemySubPartsWire.Record> records = new List<EnemySubPartsWire.Record>();
            records.Add(Record(9, EnemySubPartsWire.PartVfx, 1u));
            records.Add(Record(9, EnemySubPartsWire.PartShadow, 1u));
            byte[] packet = EnemySubPartsWire.Build(ProtocolRevision, records, 0, records.Count);
            HandleEnemySubParts(packet);
            EnemySubPartsStateTests.Check(enemySubPartsStaleSeq == 2
                && enemySubPartsPending[18L].seq == 81u && enemySubPartsPending[19L].seq == 81u,
                "same-floor-old-vfx-shadow-seq-rejected");
            EnemySubPartsStateTests.Check(TryClearForTest(), "new-floor-vfx-shadow-clear-available");
            HandleEnemySubParts(packet);
            PendingSubPart pending;
            EnemySubPartsStateTests.Check(enemySubPartsPending.TryGetValue(18L, out pending)
                && pending.seq == 1u, "new-floor-vfx-same-id-seq1");
            EnemySubPartsStateTests.Check(enemySubPartsPending.TryGetValue(19L, out pending)
                && pending.seq == 1u, "new-floor-shadow-same-id-seq1");
            long stale = enemySubPartsStaleSeq;
            HandleEnemySubParts(packet);
            EnemySubPartsStateTests.Check(enemySubPartsStaleSeq == stale + 2,
                "new-floor-vfx-shadow-duplicate-seq1-rejected");
        }
    }
}

internal static class EnemySubPartsStateTests
{
    private static int checks, failures;
    internal static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) failures++;
        Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
    }

    public static int Main(string[] arguments)
    {
        new EtgMultiplayerPlugin().TestToadieAdmission();
        new EtgMultiplayerPlugin().TestClearState();
        new EtgMultiplayerPlugin().TestNextFloorToadie();
        new EtgMultiplayerPlugin().TestNextFloorVfxShadow();
        string clearEnemies = File.ReadAllText(arguments[0]);
        MatchCollection calls = Regex.Matches(clearEnemies,
            @"(?m)^            ClearEnemySubPartsState\(\);\r?$");
        int child = clearEnemies.IndexOf("            ClearEnemyChildAnimator();", StringComparison.Ordinal);
        int deathDrop = clearEnemies.IndexOf("            ClearEnemyDeathDrop();", StringComparison.Ordinal);
        Check(calls.Count == 1 && child >= 0 && deathDrop > child
            && calls[0].Index > child && calls[0].Index < deathDrop,
            "STATIC-clear-enemies-calls-subparts-at-existing-cleanup-point");
        Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures + " native=not-run window=not-used");
        return failures == 0 ? 0 : 1;
    }
}
