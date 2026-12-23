// Controlled native destruction after a durable floor-entry checkpoint, without recovery setters.
using System;
using System.Collections;
using System.IO;
using Dungeonator;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private bool HostRestartWorldMutation { get { return Arg("-etgm-host-restart-world-mutation") == "true"; } }
    private MinorBreakable hostRestartWorldTarget;
    private int hostRestartWorldBreakCalls;

    [Serializable]
    private sealed class HostRestartWorldObject
    {
        public string checkpoint, checkpointSha256, name, room;
        public uint epoch, layout;
        public int id;
        public float x, y;
    }

    [Serializable]
    private sealed class HostRestartWorldEvidence
    {
        public string status, role, scope, participant, process, wire, checkpoint, checkpointSha256;
        public bool nativeUnityExecution, controlledNativeBreak, present, broken, inputReady;
        public int pid, playerId, dungeonId, targetId, targetInstance, nativeBreakCalls, floor;
        public uint epoch, layout;
    }

    private void InstallHostRestartWorldProbe(Harmony observation)
    {
        if (!HostRestartWorldMutation) return;
        if (!HostRestartMode) throw new InvalidOperationException("Host world recovery requires HostRestart.");
        observation.Patch(AccessTools.Method(typeof(MinorBreakable), "Break", Type.EmptyTypes),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveHostRestartWorldBreak"));
        observation.Patch(AccessTools.Method(typeof(MinorBreakable), "Break", new Type[] { typeof(Vector2) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveHostRestartWorldBreak"));
    }

    public static void ObserveHostRestartWorldBreak(MinorBreakable __instance)
    {
        RealPlayProbe p = instance;
        if (p != null && p.HostRestartWorldMutation && ReferenceEquals(__instance, p.hostRestartWorldTarget))
            p.hostRestartWorldBreakCalls++;
    }

    private MinorBreakable FindHostRestartWorldObject(int id)
    {
        MinorBreakable found = null;
        foreach (MinorBreakable item in StaticReferenceManager.AllMinorBreakables)
        {
            if (item == null || Convert.ToInt32(Call("EnvironmentId", (byte)1, item)) != id) continue;
            Check(found == null, "HOST-WORLD exact environment identity is unique in the native scene");
            found = item;
        }
        return found;
    }

    private HostRestartWorldEvidence CaptureHostRestartWorld(string status, HostRestartWorldObject target)
    {
        MinorBreakable item = FindHostRestartWorldObject(target.id);
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        return new HostRestartWorldEvidence {
            status = status, role = role, scope = "native-host-restart-post-checkpoint-world-reset",
            participant = Field<Guid>("participantId").ToString("N"),
            process = Field<Guid>("connectionProcessId").ToString("N"),
            wire = Field<Guid>("wireSessionId").ToString("N"),
            checkpoint = target.checkpoint, checkpointSha256 = target.checkpointSha256,
            pid = System.Diagnostics.Process.GetCurrentProcess().Id, playerId = player.GetInstanceID(),
            dungeonId = GameManager.Instance.Dungeon.GetInstanceID(), targetId = target.id,
            targetInstance = item == null ? 0 : item.GetInstanceID(), nativeBreakCalls = hostRestartWorldBreakCalls,
            floor = HostRestartFloor(), epoch = Field<uint>("sessionEpoch"), layout = Convert.ToUInt32(Call("LocalLayoutHash")),
            nativeUnityExecution = true, controlledNativeBreak = true, present = item != null,
            broken = item != null && item.IsBroken, inputReady = !player.IsInputOverridden
        };
    }

    private IEnumerator PrepareHostRestartWorld()
    {
        if (!HostRestartWorldMutation) yield break;
        string targetPath = Path.Combine(root, "host-restart-world-target.json");
        if (role == "A")
        {
            object checkpoint = null;
            yield return Wait("durable floor-entry checkpoint before native world mutation", delegate {
                string path = Field<string>("hostCheckpointPath");
                if (!File.Exists(path)) return false;
                byte[] bytes = (byte[])Call("ReadRecoveryFile", path, (byte)1);
                checkpoint = bytes == null ? null : Call("DecodeHostCheckpoint", bytes);
                return checkpoint != null && Member<uint>(checkpoint, "epoch") == Field<uint>("sessionEpoch")
                    && Member<uint>(checkpoint, "layout") == Convert.ToUInt32(Call("LocalLayoutHash"))
                    && Member<int>(Member<object>(checkpoint, "floor"), "generation") == 2
                    && Member<IDictionary>(checkpoint, "players").Count == 2;
            }, 30f);
            MinorBreakable chosen = null;
            int chosenId = int.MaxValue;
            foreach (MinorBreakable item in StaticReferenceManager.AllMinorBreakables)
            {
                if (item == null || item.IsBroken || !item.gameObject.activeInHierarchy
                    || item.GetComponent<KickableObject>() != null
                    || Vector2.Distance(item.transform.position, GameManager.Instance.PrimaryPlayer.transform.position) < 8f)
                    continue;
                RoomHandler room = GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(item.transform.position.IntXY());
                if (room == null || !GameManager.Instance.Dungeon.data.rooms.Contains(room)) continue;
                int id = Convert.ToInt32(Call("EnvironmentId", (byte)1, item));
                if (id > 0 && id < chosenId) { chosen = item; chosenId = id; }
            }
            Check(chosen != null, "HOST-WORLD has an intact authored native breakable away from the player");
            string frozen = Path.Combine(root, "host-restart-world-checkpoint.bin");
            File.Copy(Field<string>("hostCheckpointPath"), frozen, false);
            HostRestartWorldObject target = new HostRestartWorldObject {
                checkpoint = Member<Guid>(checkpoint, "id").ToString("N"), checkpointSha256 = HostRestartHash(frozen),
                epoch = Field<uint>("sessionEpoch"), layout = Convert.ToUInt32(Call("LocalLayoutHash")),
                id = chosenId, name = chosen.name, x = chosen.transform.position.x, y = chosen.transform.position.y,
                room = GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(chosen.transform.position.IntXY()).GetRoomName()
            };
            File.WriteAllText(targetPath, JsonUtility.ToJson(target, true));
        }
        yield return Wait("host-selected authored world object", delegate { return File.Exists(targetPath); }, 30f);
        HostRestartWorldObject selected = JsonUtility.FromJson<HostRestartWorldObject>(File.ReadAllText(targetPath));
        hostRestartWorldTarget = FindHostRestartWorldObject(selected.id);
        Check(hostRestartWorldTarget != null && !hostRestartWorldTarget.IsBroken
            && hostRestartWorldTarget.name == selected.name
            && Vector2.Distance(hostRestartWorldTarget.transform.position, new Vector2(selected.x, selected.y)) < 0.001f,
            "HOST-WORLD both native scenes initially contain the exact intact object");
        File.WriteAllText(Path.Combine(output, "host-restart-world-intact.json"),
            JsonUtility.ToJson(CaptureHostRestartWorld("INTACT", selected), true));
        yield return Barrier("host-world-target-intact");
        if (role == "A") hostRestartWorldTarget.Break(Vector2.right);
        yield return Wait("host native break reaches the exact client scene object", delegate {
            return hostRestartWorldTarget == null && FindHostRestartWorldObject(selected.id) == null;
        }, 15f);
        HostRestartWorldEvidence mutated = CaptureHostRestartWorld("MUTATED", selected);
        File.WriteAllText(Path.Combine(output, "host-restart-world-before.json"), JsonUtility.ToJson(mutated, true));
        Check(hostRestartWorldBreakCalls >= 1 && !mutated.present && mutated.targetInstance == 0
            && HostRestartHash(Path.Combine(root, "host-restart-world-checkpoint.bin")) == selected.checkpointSha256,
            "HOST-WORLD native destruction occurred after the frozen floor-entry checkpoint");
        yield return Barrier("host-world-target-destroyed");
    }

    private IEnumerator CheckHostRestartWorldRestored()
    {
        if (!HostRestartWorldMutation) yield break;
        HostRestartWorldObject target = JsonUtility.FromJson<HostRestartWorldObject>(
            File.ReadAllText(Path.Combine(root, "host-restart-world-target.json")));
        HostRestartWorldEvidence restored = CaptureHostRestartWorld("OBSERVED", target);
        string path = Path.Combine(output, "host-restart-world-restored.json");
        File.WriteAllText(path, JsonUtility.ToJson(restored, true));
        Check(restored.present && !restored.broken && restored.targetInstance != 0
            && restored.inputReady && restored.epoch != target.epoch && restored.layout == target.layout,
            "HOST-WORLD restored native world contains the checkpoint-entry object on both peers");
        restored.status = "PASS";
        File.WriteAllText(path, JsonUtility.ToJson(restored, true));
        yield return Barrier("host-world-target-restored");
    }
}
