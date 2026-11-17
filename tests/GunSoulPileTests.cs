using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

public class PickupObject
{
    private static int nextId;
    private readonly int instanceId = ++nextId;
    public string name = "fixture-pickup";
    public int PickupObjectId = 489;
    public int GetInstanceID() { return instanceId; }
}
public class PassiveItem : PickupObject { }
public class PlayerItem : PickupObject { }
public class Gun : PickupObject { }
public class HealthPickup : PickupObject { }
public class AmmoPickup : PickupObject { }
public class KeyBulletPickup : PickupObject { }
public class CurrencyPickup : PickupObject { }
public class SilencerItem : PickupObject { }
public class NPCCellKeyItem : PickupObject { }

public class DebrisObject
{
    public PickupObject pickup;
    public bool Static;
    public bool HasBeenTriggered;
    public int subscriptions;
    private Action grounded;
    public event Action OnGrounded
    {
        add { subscriptions++; grounded += value; }
        remove { subscriptions--; grounded -= value; }
    }
    public void RaiseGrounded() { if (grounded != null) grounded(); }
    public T GetComponentInChildren<T>() where T : class { return pickup as T; }
}

public class GameManager
{
    public static GameManager Instance = new GameManager();
    public bool IsFoyer;
    public bool IsLoadingLevel;
}

public class PlayerController
{
    public bool staticDrop;
    public bool throwOnDrop;
    public int dropAttempts;
    public int nativeDropCalls;
    public DebrisObject lastDrop;
    public DebrisObject DropPassiveItem(PassiveItem item)
    {
        dropAttempts++;
        if (!EtgMultiplayer.EtgMultiplayerPlugin.EquipmentDropAllowedPrefix(item)) return null;
        nativeDropCalls++;
        if (throwOnDrop) throw new InvalidOperationException("fixture-native-drop");
        lastDrop = new DebrisObject { pickup = item, Static = staticDrop, HasBeenTriggered = staticDrop };
        EtgMultiplayer.EtgMultiplayerPlugin.EquipmentDroppedPostfix(lastDrop);
        return lastDrop;
    }
    public void UnrelatedCall() { }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static class ArkController { public static bool IsResettingPlayers { get { return false; } } }
        private bool RegisterNpcPersonalMimicDrop(PickupObject pickup) { return false; }
        public static EtgMultiplayerPlugin Instance;
        public bool sessionStarted;
        private bool localDowned;
        private bool settlementPending;
        private bool settlementFinalized;
        private bool CheckpointLocalBlocked;
        private bool ClientRecoveryBlocked;
        private bool shareKeyConsumed;
        private bool spawningSharedPickup;
        private bool IsClient;
        private bool pendingStartSeen;
        private float followLoadTimer = -1f;
        private string clientLoadingFloor;
        private uint sessionEpoch = 1;
        private int myFloor = 1;
        private int hostFloorCounter = 1;
        private int dropRejectedByGateTotal;
        private int dropGateLogCount;
        private int localDropsObserved;
        private int localDropLogCount;
        private readonly Dictionary<int, object> netPickupsByObject = new Dictionary<int, object>();
        private bool recoveryAllowed = true;
        private int captureCalls;
        private int recoveryCalls;
        private int groundedCalls;
        private static bool ReadShareKey(bool unused) { return false; }
        private object PrivatePickupToShare() { return null; }
        private static object CapturePickupState(PickupObject pickup)
        {
            Instance.captureCalls++;
            return new object();
        }
        private bool PersistClientRecovery() { recoveryCalls++; return recoveryAllowed; }
        private void GroundedLocalDrop(int instanceId, LocalDrop drop) { groundedCalls++; }
        private void TraceNpcRewardOrigin(PickupObject pickup, string reason, DebrisObject debris) { }
        private void LogBoth(string message) { }
        private static int checks;
        private static int failures;
        private static void Check(bool accepted, string label)
        {
            checks++;
            if (!accepted) { failures++; Console.WriteLine("FAIL " + label); }
        }

        public static int Main()
        {
            foreach (bool client in new[] { false, true })
            foreach (bool staticDrop in new[] { false, true })
            {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                Instance = plugin;
                plugin.sessionStarted = true;
                plugin.IsClient = client;
                plugin.localDowned = true;
                plugin.settlementPending = true;
                plugin.settlementFinalized = true;
                plugin.CheckpointLocalBlocked = true;
                plugin.ClientRecoveryBlocked = true;
                plugin.recoveryAllowed = false;
                PassiveItem item = new PassiveItem();
                PlayerController player = new PlayerController { staticDrop = staticDrop };
                DebrisObject result = DropGunSoulIntoPile(player, item);
                string variant = (client ? "client" : "host") + (staticDrop ? "/static" : "/airborne");
                Check(result != null && ReferenceEquals(result, player.lastDrop)
                    && ReferenceEquals(result.pickup, item) && player.nativeDropCalls == 1,
                    "private original drop survives ordinary gates " + variant);
                Check(plugin.pendingLocalDrops.Count == 0 && plugin.localDropsObserved == 0
                    && plugin.groundedCalls == 0, "private drop never enters public observation " + variant);
                Check(result == null || result.subscriptions == 0, "private drop has no public grounded callback " + variant);
                if (result != null) result.RaiseGrounded();
                Check(plugin.groundedCalls == 0 && plugin.pendingLocalDrops.Count == 0,
                    "private later landing stays private " + variant);
                Check(plugin.captureCalls == 0 && plugin.recoveryCalls == 0,
                    "private transfer skips public recovery transaction " + variant);
                Check(!plugin.droppingGunSoulIntoPile, "private scope clears after return " + variant);
                Check(player.DropPassiveItem(item) == null && player.nativeDropCalls == 1,
                    "ordinary downed drop still denied " + variant);
                plugin.localDowned = plugin.settlementPending = plugin.settlementFinalized = false;
                plugin.CheckpointLocalBlocked = plugin.ClientRecoveryBlocked = false;
                plugin.recoveryAllowed = true;
                DebrisObject ordinary = player.DropPassiveItem(item);
                Check(ordinary != null && ReferenceEquals(ordinary.pickup, item)
                    && plugin.pendingLocalDrops.Count == 1 && plugin.localDropsObserved == 1,
                    "ordinary F drop remains public " + variant);
                if (ordinary != null && !staticDrop) ordinary.RaiseGrounded();
                Check(plugin.groundedCalls == 1 && plugin.captureCalls == 1 && plugin.recoveryCalls == 1,
                    "ordinary F drop still uses recovery and grounded path " + variant);
            }
            Instance = new EtgMultiplayerPlugin { sessionStarted = true, localDowned = true };
            PlayerController throwingPlayer = new PlayerController { throwOnDrop = true };
            bool exceptionVisible = false;
            try { DropGunSoulIntoPile(throwingPlayer, new PassiveItem()); }
            catch (InvalidOperationException error) { exceptionVisible = error.Message == "fixture-native-drop"; }
            Check(exceptionVisible && throwingPlayer.nativeDropCalls == 1, "native drop exception remains visible");
            Check(!Instance.droppingGunSoulIntoPile, "private scope clears after exception");
            throwingPlayer.throwOnDrop = false;
            Check(throwingPlayer.DropPassiveItem(new PassiveItem()) == null,
                "ordinary gate restored after exception");
            Instance.localDowned = false;
            Instance.recoveryAllowed = false;
            Check(throwingPlayer.DropPassiveItem(new PassiveItem()) == null && Instance.recoveryCalls == 1,
                "ordinary failed recovery still retains equipment");
            Instance = new EtgMultiplayerPlugin();
            PlayerController offline = new PlayerController();
            Check(DropGunSoulIntoPile(offline, new PassiveItem()) != null && offline.nativeDropCalls == 1
                && !Instance.droppingGunSoulIntoPile && Instance.pendingLocalDrops.Count == 0,
                "non-session native passthrough");
            Instance = null;
            Check(DropGunSoulIntoPile(offline, new PassiveItem()) != null && offline.nativeDropCalls == 2,
                "missing-plugin native passthrough");

            MethodInfo drop = typeof(PlayerController).GetMethod("DropPassiveItem", new[] { typeof(PassiveItem) });
            MethodInfo unrelated = typeof(PlayerController).GetMethod("UnrelatedCall");
            Label label = new DynamicMethod("GunSoulPileLabel", typeof(void), Type.EmptyTypes).GetILGenerator().DefineLabel();
            CodeInstruction target = new CodeInstruction(OpCodes.Callvirt, drop);
            target.labels.Add(label);
            target.blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginExceptionBlock));
            CodeInstruction other = new CodeInstruction(OpCodes.Call, unrelated);
            CodeInstruction[] original = { new CodeInstruction(OpCodes.Nop), target, other, new CodeInstruction(OpCodes.Ret) };
            CodeInstruction[] rewritten = GunSoulPileTranspiler(original).ToArray();
            Check(rewritten.Length == original.Length && rewritten[1].opcode == OpCodes.Call
                && Equals(rewritten[1].operand, typeof(EtgMultiplayerPlugin).GetMethod("DropGunSoulIntoPile")),
                "only drop call targets adapter");
            Check(rewritten[0].opcode == OpCodes.Nop && rewritten[2].opcode == other.opcode
                && Equals(rewritten[2].operand, unrelated) && rewritten[3].opcode == OpCodes.Ret,
                "unrelated IL remains unchanged");
            Check(!ReferenceEquals(target, rewritten[1]) && target.opcode == OpCodes.Callvirt && Equals(target.operand, drop),
                "transpiler leaves original instruction untouched");
            Check(rewritten[1].labels.Count == 1 && rewritten[1].labels[0].Equals(label)
                && rewritten[1].blocks.Count == 1 && rewritten[1].blocks[0].blockType == ExceptionBlockType.BeginExceptionBlock,
                "real Harmony preserves labels and exception blocks");
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures + " nativeUnityExecution=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
