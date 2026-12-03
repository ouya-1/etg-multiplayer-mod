using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

public partial class PickupObject
{
    private static int nextInstance;
    private readonly int instance = ++nextInstance;
    public readonly GameObject gameObject = new GameObject();
    public int PickupObjectId { get { return id; } }
    public string name { get { return GetType().Name; } }
    public int GetInstanceID() { return instance; }
}

namespace UnityEngine
{
    public static class Object
    {
        public static void Destroy(GameObject instance) { instance.SetActive(false); }
    }
}

public static class Debug { public static void Log(string text) { } }

public partial class DebrisObject
{
    private readonly PickupObject pickup;
    public bool HasBeenTriggered;
    public Action<DebrisObject> OnGrounded;
    public DebrisObject() { }
    public DebrisObject(PickupObject grounded)
    {
        pickup = grounded;
        Static = HasBeenTriggered = true;
        gameObject.SetActive(true);
    }
    public T GetComponentInChildren<T>() where T : class { return pickup as T; }
}

public partial class GameManager
{
    public bool IsFoyer, IsLoadingLevel;
}

public partial class GunInventory
{
    public void RemoveGunFromInventory(Gun gun) { AllGuns.Remove(gun); }
}

public partial class Gun
{
    private PlayerController m_owner { get { return CurrentOwner; } }
    private bool m_isPreppedForThrow;
    private float m_prepThrowTime;
    public DebrisObject landing;
    public bool wasInInventoryAtLaunch;
    public void Prepare(float elapsed) { m_prepThrowTime = elapsed; m_isPreppedForThrow = true; }
    private void UnprepGunForThrow() { m_isPreppedForThrow = false; }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ThrowGun()
    {
        wasInInventoryAtLaunch = m_owner.inventory.AllGuns.Contains(this);
        landing = new DebrisObject(this);
        EtgMultiplayer.EtgMultiplayerPlugin.ThrownGunGroundedPostfix(this, landing);
    }
}

public partial class PlayerItem
{
    public bool wasInInventoryAtDrop;
    public DebrisObject landing;
    public DebrisObject Drop(PlayerController player, float force)
    {
        wasInInventoryAtDrop = player.activeItems.Contains(this);
        landing = new DebrisObject(new PlayerItem { id = id });
        return landing;
    }
}

public sealed class PlayerStats
{
    public enum StatType { AdditionalItemCapacity }
    public float GetStatValue(StatType stat) { return 0; }
}

public partial class PlayerController
{
    private const int MAX_ITEMS_HELD = 1;
    private int maxActiveItemsHeld, activeLoopWatch;
    private readonly PlayerStats stats = new PlayerStats();

    private void WatchNativeActiveLoop()
    {
        if (activeLoopWatch > 0 && --activeLoopWatch == 0) throw new TimeoutException("Native inventory loop did not progress");
    }

    public bool ResizeInventoryForTest()
    {
        activeLoopWatch = 24;
        try { UpdateInventoryMaxItems(); return true; }
        catch (TimeoutException) { return false; }
        finally { activeLoopWatch = 0; }
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool spawningSharedPickup, pendingStartSeen;
        private float followLoadTimer = -1f;
        private object clientLoadingFloor;
        private long dropRejectedByGateTotal, dropGateLogCount, localDropsObserved, localDropLogCount;
        private long throwGunCalls, throwGunLogCount, thrownGroundedSeen, thrownGroundedLogCount;
        private bool RegisterNpcPersonalMimicDrop(PickupObject pickup) { return false; }
        private static bool IsOwnedOrNonGroundPickup(PickupObject pickup)
        {
            Gun gun = pickup as Gun;
            return gun != null && gun.CurrentOwner != null && gun.CurrentOwner.inventory.AllGuns.Contains(gun);
        }

        private static EtgMultiplayerPlugin WithEscrows(int count)
        {
            EtgMultiplayerPlugin client = New();
            for (int operation = 1; operation <= count; operation++) client.pendingDrops.Add(operation, new PendingDrop());
            client.nextDropId = count + 1;
            return client;
        }

        private static void NativeDropOrder()
        {
            Harmony hooks = new Harmony("fixture.pickup.native.order.2105");
            BindNativeDropOrder(hooks);
            foreach (int occupied in new[] { 256, 255 })
            {
                bool full = occupied == 256;
                EtgMultiplayerPlugin client = WithEscrows(occupied);
                PlayerController player = client.manager.PrimaryPlayer;
                Gun gun = new Gun { CurrentOwner = player, id = 15 };
                player.inventory.AllGuns.Add(gun);
                gun.Prepare(0.5f);
                Check(!gun.CeaseAttack() && player.inventory.AllGuns.Contains(gun) && gun.landing == null,
                    "short throw cancellation leaves inventory unchanged " + occupied);
                gun.Prepare(1.5f);
                Check(gun.CeaseAttack() && !player.inventory.AllGuns.Contains(gun) && gun.landing != null && !gun.wasInInventoryAtLaunch,
                    "native charged throw completes after inventory removal " + occupied);
                Check(gun.landing != null && gun.landing.gameObject.active == full && client.pendingDrops.Count == 256
                    && client.outbound.Count == (full ? 0 : 1), "throw landing only enters network escrow below capacity " + occupied);

                client = WithEscrows(occupied);
                player = client.manager.PrimaryPlayer;
                PlayerItem kept = new PlayerItem { id = 1 };
                PlayerItem forcedLast = new PlayerItem { id = 2 };
                PlayerItem forcedFirst = new PlayerItem { id = 3 };
                player.activeItems.Add(kept);
                player.activeItems.Add(forcedLast);
                player.activeItems.Add(forcedFirst);
                Check(player.ResizeInventoryForTest() && player.activeItems.Count == 1 && player.activeItems[0] == kept,
                    "native active capacity loop finishes and retains selected survivor " + occupied);
                Check(forcedFirst.landing != null && forcedLast.landing != null
                    && !forcedFirst.wasInInventoryAtDrop && !forcedLast.wasInInventoryAtDrop,
                    "forced actives finish native drops after inventory removal " + occupied);
                Check(forcedFirst.landing != null && forcedLast.landing != null
                    && forcedFirst.landing.gameObject.active == full && forcedLast.landing.gameObject.active
                    && client.outbound.Count == (full ? 0 : 1) && client.pendingDrops.Count == 256,
                    "forced loop still drops locally when capacity is crossed mid-loop " + occupied);
            }
            Console.WriteLine("PICKUP_2105_NATIVE_ORDER actualHarmony=true extractedNativeBranches=true unity=false");
        }
    }
}
