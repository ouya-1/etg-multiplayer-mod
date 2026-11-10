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
public sealed partial class RealPlayProbe
{
    private static readonly BossPresentationFixtureObservation DoorLordObservation =
        new BossPresentationFixtureObservation();

    private static void RegisterBossFixtureObserver()
    {
        RegisterBossPresentationFixture(new BossPresentationFixtureIdentity {
            testId = "boss-presentation-door-lord-room", issue = 617,
            bossGuid = "9189f46c47564ed588b9108965f975c9", targetFloor = 2,
            expectedRoom = "BossDoorMimicRoom01", observationSeconds = 420f
        },
        delegate(RealPlayProbe probe, RoomHandler room) { return probe.ObserveDoorLordPresentation(room); },
        DoorLordObservation);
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

    private IEnumerator ObserveDoorLordPresentation(RoomHandler room)
    {
        float until = Time.realtimeSinceStartup + 420f;
        uint seqPeak = 0;
        int scenesPeak = -1;
        string firstSeen = "-";
        string lastDump = "-";
        float nextLog = Time.realtimeSinceStartup + 20f;
        while (Time.realtimeSinceStartup < until && BossFixtureProblem == null)
        {
            uint seq = DoorLordSequence();
            int scenes = DoorLordSceneCount();
            if (seq > seqPeak) seqPeak = seq;
            if (scenes > scenesPeak) scenesPeak = scenes;
            if (firstSeen == "-" && (seq > 0 || scenes > 0))
                firstSeen = Time.realtimeSinceStartup.ToString("0.00", CultureInfo.InvariantCulture)
                    + "@seq=" + seq + ":scenes=" + scenes + ":" + DoorLordDump();
            if (scenes > 0) lastDump = DoorLordDump();
            if (Time.realtimeSinceStartup >= nextLog)
            {
                nextLog = Time.realtimeSinceStartup + 20f;
                BossFixtureLogBoth("DOORLORD role=" + role + " seq=" + seq + " scenes=" + scenes
                    + " dump=" + DoorLordDump());
            }
            yield return null;
        }
        BossFixtureLogBoth("DOORLORD-VERDICT role=" + role
            + " firstSeen=" + firstSeen + " seqPeak=" + seqPeak + " scenesPeak=" + scenesPeak
            + " seq=" + DoorLordSequence() + " scenes=" + DoorLordSceneCount()
            + " last=" + lastDump
            + " status=" + (seqPeak > 0 || scenesPeak > 0
                ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "INCOMPLETE(no-door-lord-scene-activity)"));
    }

    internal void SampleDoorLordPresentation(RoomHandler room, string phase)
    {
        BossFixtureLogBoth("DOORLORD-PHASE role=" + role + " phase=" + phase
            + " seq=" + DoorLordSequence() + " scenes=" + DoorLordSceneCount()
            + " dump=" + DoorLordDump());
    }
}
