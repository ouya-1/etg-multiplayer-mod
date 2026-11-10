using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Dungeonator;
using EtgMultiplayer;
using UnityEngine;

// #617 Door Lord 原生双端：真门 Eye Fire / seal / phantom blocker 生命周期。
//
// 只读产品自己的 `doorLordScenes`（src/EtgMultiplayerDoorLordScene.cs:41）与
// `doorLordSequence`（:43）。两端都跑同一个量具：主机是生产者、客机是消费者，
// 用同一组字段名回答「有没有帧、门可见否、Eye 在不在播、blocker 有没有封/解」。
// 不调用原生方法、不改字段、不替产品做判断。
//
// w1 暴露的缺陷（与 Gunon R16 同族）：观察协程设 420s，夹具在 81.9s 就 teardown，
// 协程被杀、没写 verdict。改为每帧只累计读数，收尾统一在 finalize 回调里发布。
public sealed partial class RealPlayProbe
{
    private static readonly BossPresentationFixtureObservation DoorLordObservation =
        new BossPresentationFixtureObservation();

    private uint DoorLordSeqPeak;
    private int DoorLordScenesPeak = -1;
    private string DoorLordFirst = "-";
    private string DoorLordLast = "-";
    private int DoorLordKindMask;
    private int DoorLordFlagsMask;
    private int DoorLordMaxFlags;
    private int DoorLordAppliedSeen = -1;
    private int DoorLordAppliedGaps;
    private int DoorLordAppliedJump;
    private int DoorLordUnsealedSeen;
    private int DoorLordBlockerObjSeen;
    private int DoorLordEyeVisibleSeen;
    private int DoorLordDoorVisibleSeen;
    private int DoorLordEyeValidSeen;
    private int DoorLordEyeClipSeen = -1;

    private static void RegisterBossFixtureObserver()
    {
        RegisterBossPresentationFixture(new BossPresentationFixtureIdentity {
            testId = "boss-presentation-door-lord-room", issue = 617,
            bossGuid = "9189f46c47564ed588b9108965f975c9", targetFloor = 2,
            expectedRoom = "BossDoorMimicRoom01", observationSeconds = 420f
        },
        delegate(RealPlayProbe probe, RoomHandler room) { return probe.ObserveDoorLordPresentation(room); },
        DoorLordObservation,
        delegate(RealPlayProbe probe) { probe.DoorLordWriteVerdict(); });
    }

    private int DoorLordSceneCount()
    {
        IDictionary table = Field<IDictionary>("doorLordScenes");
        return table == null ? -1 : table.Count;
    }

    private uint DoorLordSequence()
    {
        return Field<uint>("doorLordSequence");
    }

    private static object DoorLordMember(object owner, string name)
    {
        if (owner == null) return null;
        FieldInfo field = owner.GetType().GetField(name,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        return field == null ? null : field.GetValue(owner);
    }

    private string DoorLordDump()
    {
        IDictionary table = Field<IDictionary>("doorLordScenes");
        if (table == null) return "no-table";
        List<string> rows = new List<string>();
        foreach (DictionaryEntry entry in table)
        {
            object scene = entry.Value;
            if (scene == null) continue;
            object boxed = DoorLordMember(scene, "frame");
            DoorLordSceneWire.Frame frame = boxed is DoorLordSceneWire.Frame
                ? (DoorLordSceneWire.Frame)boxed : new DoorLordSceneWire.Frame();
            rows.Add(entry.Key
                + ":kind=" + frame.kind + ":flags=" + frame.flags
                + ":ord=" + frame.ordinal + ":seq=" + frame.sequence
                + ":eyeClip=" + frame.eyeClip + ":eyeTime=" + frame.eyeTime.ToString("0.000", CultureInfo.InvariantCulture)
                + ":blockerVariant=" + frame.blockerVariant
                + ":hasFrame=" + DoorLordMember(scene, "hasFrame")
                + ":hasBlocker=" + DoorLordMember(scene, "hasBlockerFrame")
                + ":unsealed=" + DoorLordMember(scene, "blockerUnsealed")
                + ":introRunning=" + DoorLordMember(scene, "introRunning")
                + ":applied=" + DoorLordMember(scene, "appliedSequence")
                + ":door=" + (DoorLordMember(scene, "door") == null ? 0 : 1)
                + ":blockerObj=" + (DoorLordMember(scene, "blockerInstance") == null ? 0 : 1));
        }
        return rows.Count == 0 ? "none" : string.Join(" || ", rows.ToArray());
    }

    private void DoorLordSample()
    {
        uint seq = DoorLordSequence();
        int scenes = DoorLordSceneCount();
        if (seq > DoorLordSeqPeak) DoorLordSeqPeak = seq;
        if (scenes > DoorLordScenesPeak) DoorLordScenesPeak = scenes;
        IDictionary table = Field<IDictionary>("doorLordScenes");
        if (table == null) return;
        foreach (DictionaryEntry entry in table)
        {
            object scene = entry.Value;
            if (scene == null) continue;
            object boxed = DoorLordMember(scene, "frame");
            if (!(boxed is DoorLordSceneWire.Frame)) continue;
            DoorLordSceneWire.Frame frame = (DoorLordSceneWire.Frame)boxed;
            DoorLordKindMask |= 1 << frame.kind;
            // w2 后修正（独立核验指出）：maxFlags 是数值取大，带 bit 2/4 但数值更小的帧
            // （4/20/28）不会抬高它，所以它不能回答「这两位有没有出现过」。改成按位累积。
            DoorLordFlagsMask |= frame.flags;
            if (frame.flags > DoorLordMaxFlags) DoorLordMaxFlags = frame.flags;
            // 同一个问题还有第二面：scene.frame 会被后到的包覆盖，协程按帧采样会漏掉
            // 同一 Unity 帧内应用的多条包。用 appliedSequence 的跳变检出漏采次数，
            // 把「没采到」和「没发生」分开——否则 0 计数永远无法作证。
            object appliedObj = DoorLordMember(scene, "appliedSequence");
            if (appliedObj is uint)
            {
                uint applied = (uint)appliedObj;
                if (DoorLordAppliedSeen >= 0 && applied > (uint)DoorLordAppliedSeen)
                {
                    int jump = (int)(applied - (uint)DoorLordAppliedSeen);
                    if (jump > 1) DoorLordAppliedGaps++;
                    if (jump > DoorLordAppliedJump) DoorLordAppliedJump = jump;
                }
                DoorLordAppliedSeen = (int)applied;
            }
            if ((frame.flags & DoorLordSceneWire.FlagDoorVisible) != 0) DoorLordDoorVisibleSeen++;
            if ((frame.flags & DoorLordSceneWire.FlagEyeVisible) != 0) DoorLordEyeVisibleSeen++;
            if ((frame.flags & DoorLordSceneWire.FlagEyeValid) != 0) DoorLordEyeValidSeen++;
            if (DoorLordEyeClipSeen < 0 && frame.eyeClip >= 0) DoorLordEyeClipSeen = frame.eyeClip;
            if (DoorLordMember(scene, "blockerUnsealed") is bool && (bool)DoorLordMember(scene, "blockerUnsealed"))
                DoorLordUnsealedSeen++;
            if (DoorLordMember(scene, "blockerInstance") != null) DoorLordBlockerObjSeen++;
            DoorLordLast = DoorLordDump();
            if (DoorLordFirst == "-" && (seq > 0 || scenes > 0))
                DoorLordFirst = Time.realtimeSinceStartup.ToString("0.00", CultureInfo.InvariantCulture)
                    + "@seq=" + seq + ":scenes=" + scenes + ":" + DoorLordLast;
        }
    }

    private IEnumerator ObserveDoorLordPresentation(RoomHandler room)
    {
        float nextLog = Time.realtimeSinceStartup + 20f;
        while (BossFixtureProblem == null)
        {
            DoorLordSample();
            if (Time.realtimeSinceStartup >= nextLog)
            {
                nextLog = Time.realtimeSinceStartup + 20f;
                BossFixtureLogBoth("DOORLORD role=" + role + " seq=" + DoorLordSequence()
                    + " scenes=" + DoorLordSceneCount() + " dump=" + DoorLordDump());
            }
            yield return null;
        }
    }

    // finalize 回调：夹具 teardown 时一定会被调用，不受协程被杀影响。
    private void DoorLordWriteVerdict()
    {
        BossFixtureLogBoth("DOORLORD-VERDICT role=" + role
            + " firstSeen=" + DoorLordFirst + " seqPeak=" + DoorLordSeqPeak
            + " scenesPeak=" + DoorLordScenesPeak + " seq=" + DoorLordSequence()
            + " scenes=" + DoorLordSceneCount() + " kindMask=" + DoorLordKindMask
            + " flagsMask=" + DoorLordFlagsMask
            + " maxFlags=" + DoorLordMaxFlags
            + " doorVisible=" + DoorLordDoorVisibleSeen
            + " eyeVisible=" + DoorLordEyeVisibleSeen
            + " eyeValid=" + DoorLordEyeValidSeen
            + " eyeClipSeen=" + DoorLordEyeClipSeen
            + " appliedGaps=" + DoorLordAppliedGaps
            + " appliedJump=" + DoorLordAppliedJump
            + " unsealed=" + DoorLordUnsealedSeen
            + " blockerObj=" + DoorLordBlockerObjSeen
            + " last=" + DoorLordLast
            + " status=" + (DoorLordSeqPeak > 0 || DoorLordScenesPeak > 0
                ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "INCOMPLETE(no-door-lord-scene-activity)"));
    }

    internal void SampleDoorLordPresentation(RoomHandler room, string phase)
    {
        DoorLordSample();
        BossFixtureLogBoth("DOORLORD-PHASE role=" + role + " phase=" + phase
            + " seq=" + DoorLordSequence() + " scenes=" + DoorLordSceneCount()
            + " dump=" + DoorLordDump());
    }
}
