using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public class GameObject { public string name; }
    public class Component
    {
        public Transform node;
        public Transform transform { get { return node; } }
        public GameObject gameObject { get { return node.go; } }
    }
    public class Transform : Component
    {
        public Transform parent { get; set; }
        public GameObject go = new GameObject();
        internal NetworkEnemyReplica marker;
        public Transform() { node = this; }
        public T GetComponent<T>() where T : class { return marker as T; }
    }
    public class MonoBehaviour : Component { public bool enabled; }
    public static class Object
    {
        public static GameObject destroyed;
        public static void Destroy(GameObject target) { destroyed = target; }
    }
}
public class BraveBehaviour : MonoBehaviour
{
    public new Transform transform { get { return node; } }
}
public class BossStatueDeathController : BraveBehaviour
{
    public int baseCleanups;
    public void BaseCleanup() { baseCleanups++; }
}
public class DraGunController : MonoBehaviour { public AIActor aiActor; }
public class MegalichIntroDoer : MonoBehaviour { public AIActor aiActor; }
public class tk2dSpriteAnimator : MonoBehaviour { }
public class Room { public RoomArea area; }
public class RoomArea { public object basePosition; }
public class Dungeon { public object data; }
public class GameManager { public static bool HasInstance; public static GameManager Instance; public Dungeon Dungeon; }
namespace EtgMultiplayer
{
    internal class ReplicaRootPlayback
    {
        public void Restore() { }
        public static bool TryGetDeltaTime(tk2dSpriteAnimator animator, out float time) { time = 0f; return false; }
    }
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private bool sessionStarted, hosting, IsClient, hostBossPitTilesBlocked;
        private object hostBossPitTilesRoom;
    }
}
public class AIActor : BraveBehaviour
{
    public Room ParentRoom;
    public int rewards, clears, showSteps, finalizations;
    public void Rewards()
    {
        if (EtgMultiplayerPlugin.ReplicaDeathAuthorityPrefix(this)) rewards++;
    }
    public void DeathShow()
    {
        showSteps++;
        if (EtgMultiplayerPlugin.ReplicaDeathAuthorityPrefix(this)) { Rewards(); clears++; }
        finalizations++;
    }
}
public static class EnemyReplicaLifecycleTests
{
    private static int checks, failures;
    private static void Check(bool value, string name)
    { checks++; if (!value) { failures++; Console.WriteLine("FAIL " + name); } }
    private static List<CodeInstruction> NativeInstructions()
    {
        return new List<CodeInstruction> {
            new CodeInstruction(OpCodes.Ldarg_0),
            new CodeInstruction(OpCodes.Call, AccessTools.PropertyGetter(typeof(BraveBehaviour), "transform")),
            new CodeInstruction(OpCodes.Callvirt, AccessTools.PropertyGetter(typeof(Transform), "parent")),
            new CodeInstruction(OpCodes.Callvirt, AccessTools.PropertyGetter(typeof(Component), "gameObject")),
            new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(UnityEngine.Object), "Destroy")),
            new CodeInstruction(OpCodes.Ldarg_0),
            new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(BossStatueDeathController), "BaseCleanup")),
            new CodeInstruction(OpCodes.Ret)
        };
    }
    private static Action<BossStatueDeathController> PatchedDestroy()
    {
        DynamicMethod method = new DynamicMethod("PatchedDestroy", typeof(void),
            new Type[] { typeof(BossStatueDeathController) }, typeof(EnemyReplicaLifecycleTests));
        ILGenerator il = method.GetILGenerator();
        foreach (CodeInstruction instruction in EtgMultiplayerPlugin.ReplicaStatueDestroyTranspiler(NativeInstructions()))
            if (instruction.operand == null) il.Emit(instruction.opcode);
            else il.Emit(instruction.opcode, (MethodInfo)instruction.operand);
        return (Action<BossStatueDeathController>)method.CreateDelegate(typeof(Action<BossStatueDeathController>));
    }
    public static int Main()
    {
        Transform root = new Transform();
        BossStatueDeathController statue = new BossStatueDeathController { node = root };
        DraGunController dragun = new DraGunController { node = root };
        Check(!EtgMultiplayerPlugin.IsNetworkEnemyReplica(statue), "ordinary actor is not replica");
        root.go.name = "EtgmEnemy_47";
        Check(!EtgMultiplayerPlugin.IsNetworkEnemyReplica(statue), "name does not grant ownership");
        Check(EtgMultiplayerPlugin.ReplicaDragunPitPrefix(dragun), "ordinary dragun pit operation retained");
        bool threw = false;
        try { EtgMultiplayerPlugin.ReplicaStatueDestroyTarget(statue); } catch (NullReferenceException) { threw = true; }
        Check(threw, "unowned missing parent still raises native failure");
        root.marker = new NetworkEnemyReplica { node = root, enabled = false };
        AIActor actor = new AIActor { node = root };
        actor.DeathShow(); actor.Rewards();
        Check(actor.rewards == 0 && actor.clears == 0, "replica cannot reward or clear floor");
        Check(actor.showSteps == 1 && actor.finalizations == 1, "replica retains show and health finalization");
        Check(EtgMultiplayerPlugin.IsNetworkEnemyReplica(statue), "disabled ownership marker retained");
        Check(!EtgMultiplayerPlugin.ReplicaDragunPitPrefix(dragun), "replica never owns pit flags");
        Check(EtgMultiplayerPlugin.ReplicaStatueDestroyTarget(statue) == null, "owned parentless statue has null destroy target");
        Transform child = new Transform { parent = root };
        Check(EtgMultiplayerPlugin.IsNetworkEnemyReplica(new DraGunController { node = child }), "nested replica ownership retained");
        Check(!EtgMultiplayerPlugin.ReplicaDeathAuthorityPrefix(new AIActor { node = child }), "nested replica cannot reward");
        Transform parent = new Transform();
        root.parent = parent;
        Check(EtgMultiplayerPlugin.ReplicaStatueDestroyTarget(statue) == parent.go, "existing parent cleanup preserved");
        root.parent = null;
        Action<BossStatueDeathController> destroy = PatchedDestroy();
        destroy(statue);
        Check(statue.baseCleanups == 1 && UnityEngine.Object.destroyed == null, "patched owned destroy retains base cleanup");
        root.marker = null; root.parent = parent;
        actor.DeathShow();
        Check(actor.rewards == 1 && actor.clears == 1 && actor.finalizations == 2, "ordinary death rewards and floor clearing retained");
        destroy(statue);
        Check(statue.baseCleanups == 2 && UnityEngine.Object.destroyed == parent.go, "patched native destroy retains parent and base cleanup");
        root.parent = null; threw = false;
        try { destroy(statue); } catch (NullReferenceException) { threw = true; }
        Check(threw && statue.baseCleanups == 2, "patched unowned failure not swallowed");
        List<CodeInstruction> missing = NativeInstructions(); missing.RemoveAt(2); threw = false;
        try { new List<CodeInstruction>(EtgMultiplayerPlugin.ReplicaStatueDestroyTranspiler(missing)); }
        catch (InvalidOperationException) { threw = true; }
        Check(threw, "unexpected native IL rejected");
        List<CodeInstruction> duplicate = NativeInstructions(); duplicate.AddRange(NativeInstructions()); threw = false;
        try { new List<CodeInstruction>(EtgMultiplayerPlugin.ReplicaStatueDestroyTranspiler(duplicate)); }
        catch (InvalidOperationException) { threw = true; }
        Check(threw, "duplicate native IL rejected");
        List<CodeInstruction> branched = NativeInstructions(); branched[2].labels.Add(default(Label)); threw = false;
        try { new List<CodeInstruction>(EtgMultiplayerPlugin.ReplicaStatueDestroyTranspiler(branched)); }
        catch (InvalidOperationException) { threw = true; }
        Check(threw, "interior branch rejected");
        Check(!EtgMultiplayerPlugin.IsNetworkEnemyReplica(null) && EtgMultiplayerPlugin.ReplicaDragunPitPrefix(null),
            "null owner retains native path");
        Check(EtgMultiplayerPlugin.ReplicaDeathAuthorityPrefix(null), "null death owner retains native failure path");
        Console.WriteLine("REPLICA-LIFECYCLE checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
