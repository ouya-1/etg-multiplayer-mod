using System;
using UnityEngine;
namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public static Vector2 operator /(Vector2 value, float divisor) { return value; }
    }
    public struct Quaternion { public static Quaternion identity; }
    public static class Random
    {
        public static int lastMin, lastMax;
        public static int Range(int min, int max) { lastMin = min; lastMax = max; return min; }
    }
    public class Object
    {
        public static GameObject Instantiate(GameObject source, Vector2 position, Quaternion rotation)
        {
            KeyBulletPickup key = source.pickup as KeyBulletPickup;
            if (key != null) return new KeyBulletPickup { IsRatKey = key.IsRatKey }.gameObject;
            HealthPickup original = (HealthPickup)source.pickup;
            return new HealthPickup { healAmount = original.healAmount, armorAmount = original.armorAmount }.gameObject;
        }
        public static void Destroy(GameObject value) { value.destroyed = true; }
    }
    public class GameObject
    {
        public PickupObject pickup;
        public bool destroyed, active;
        public T GetComponent<T>() where T : class { return pickup as T; }
        public void SetActive(bool value) { active = value; }
    }
}
public class Sprite
{
    public Vector2 WorldCenter;
    public static implicit operator bool(Sprite value) { return value != null; }
}
public class Debris
{
    public void ApplyVelocity(Vector2 value) { }
    public static implicit operator bool(Debris value) { return value != null; }
}
public class CollisionData { }
public class HealthHaver
{
    public float health = 6, maxHealth = 6;
    public bool IsDead;
    public PlayerController player;
    public float GetCurrentHealth() { return health; }
    public float GetMaxHealth() { return maxHealth; }
    public T GetComponent<T>() where T : class { return player as T; }
}
public class SpeculativeRigidbody
{
    public PlayerController player;
    public HealthHaver healthHaver;
    public Vector2 Velocity;
    public T GetComponent<T>() where T : class { return player as T; }
    public void RegisterTemporaryCollisionException(SpeculativeRigidbody other, float seconds) { }
}
public enum CustomSynergyType { COIN_KING_OF_HEARTS }
public class Gun { public bool CanGainAmmo, InfiniteAmmo; public int ammo, AdjustedMaxAmmo; }
public class PlayerConsumables { public int ResourcefulRatKeys, KeyBullets; }
public class PlayerController
{
    public readonly PlayerConsumables carriedConsumables = new PlayerConsumables();
    public readonly System.Collections.Generic.List<PickupObject> additionalItems = new System.Collections.Generic.List<PickupObject>();
    public bool IsGhost, HealthAndArmorSwapped, synergy;
    public HealthHaver healthHaver;
    public SpeculativeRigidbody specRigidbody;
    public Vector2 CenterPosition;
    public Gun CurrentGun;
    public PlayerController()
    {
        healthHaver = new HealthHaver { player = this };
        specRigidbody = new SpeculativeRigidbody { player = this, healthHaver = healthHaver };
    }
    public bool HasActiveBonusSynergy(CustomSynergyType type) { return synergy; }
}
public class PickupObject
{
    public GameObject gameObject;
    public Sprite sprite;
    public Debris debris;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public int nativePickups;
    public PickupObject() { gameObject = new GameObject { pickup = this }; }
    public virtual void Pickup(PlayerController player) { nativePickups++; UnityEngine.Object.Destroy(gameObject); }
}
public partial class HealthPickup : PickupObject
{
    public float healAmount = 1;
    public int armorAmount;
    private bool m_pickedUp;
    private void GetRidOfMinimapIcon() { }
    private void ToggleLabel(bool enabledValue) { }
}
public class KeyBulletPickup : PickupObject
{
    public bool IsRatKey, suppressed;
    public override void Pickup(PlayerController player)
    {
        if (suppressed) return;
        if (IsRatKey) player.carriedConsumables.ResourcefulRatKeys++;
        else player.carriedConsumables.KeyBullets++;
        base.Pickup(player);
    }
}
public class AmmoPickup : PickupObject { public bool pickedUp; }
public class SilencerItem : PickupObject { public bool ForceAsExtant; }
public class NPCCellKeyItem : PickupObject
{
    public bool IsBeingDestroyed, enabled;
    public void DropLogic() { throw new NotSupportedException("No jail key in heart conversion fixture"); }
}
public static class PickupObjectDatabase { public static PickupObject source; public static PickupObject GetById(int id) { return source; } }
public static class AkSoundEngine { public static int calls; public static void PostEvent(string name, GameObject value) { calls++; } }
public static class LootEngine
{
    public static int calls, amount;
    public static void SpawnCurrency(Vector2 position, int value) { calls++; amount = value; }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly PickupGrantAndIdentityCore pickupGrantAndIdentity = new PickupGrantAndIdentityCore();
        private bool applyingPickupGrant { get { return pickupGrantAndIdentity.IsApplyingGrant; } }
        private string notice;
        private string MenuText(string english, string chinese) { return chinese; }
        private void ShowLayoutNotice(string message, float duration) { notice = message; }
        private sealed class PickupState { public int pickupId; }
        private static byte EquipmentKind(PickupObject pickup) { return 4; }
        private void ApplyPickupState(PickupObject pickup, PickupState state, bool inventory) { }
        private void DestroyGroundPickup(PickupObject pickup) { UnityEngine.Object.Destroy(pickup.gameObject); }
        private static int checks, failures;
        private static void Check(bool pass, string name)
        {
            checks++; if (!pass) failures++;
            Console.WriteLine((pass ? "PASS " : "FAIL ") + name);
        }
        public static int Main()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            PlayerController player = new PlayerController { synergy = true };
            PlayerController guest = new PlayerController();
            PickupObjectDatabase.source = new KeyBulletPickup { IsRatKey = true };
            PickupState rat = new PickupState { pickupId = 727 };
            player.carriedConsumables.KeyBullets = 3;
            for (int n = 1; n <= 6; n++)
            {
                KeyBulletPickup key = new KeyBulletPickup { IsRatKey = true };
                Check(plugin.TryAcquireWorldConsumable(rat, key, player) && key.nativePickups == 1
                    && player.carriedConsumables.ResourcefulRatKeys == n && player.carriedConsumables.KeyBullets == 3
                    && plugin.notice.EndsWith(n.ToString()), "ground rat key " + n);
            }
            Check(plugin.TryAcquireWorldConsumable(rat, null, guest) && guest.carriedConsumables.ResourcefulRatKeys == 1
                && player.carriedConsumables.ResourcefulRatKeys == 6 && plugin.notice.EndsWith("1"), "personal reconstructed key");
            plugin.notice = null;
            KeyBulletPickup blocked = new KeyBulletPickup { IsRatKey = true, suppressed = true };
            Check(!plugin.TryAcquireWorldConsumable(rat, blocked, guest) && !blocked.gameObject.destroyed
                && plugin.notice == null && !plugin.applyingPickupGrant, "suppressed grant stays retryable");
            blocked.suppressed = false;
            Check(plugin.TryAcquireWorldConsumable(rat, blocked, guest) && guest.carriedConsumables.ResourcefulRatKeys == 2
                && plugin.notice.EndsWith("2"), "retry shows actual balance");
            foreach (float heal in new[] { 0.5f, 1f })
            {
                LootEngine.calls = 0;
                HealthPickup heart = new HealthPickup { healAmount = heal };
                Check(CanCollectWorldConsumable(heart, player), "full-health synergy is eligible " + heal);
                Check(plugin.TryAcquireWorldConsumable(new PickupState(), heart, player), "conversion acquires " + heal);
                Check(LootEngine.calls == 1 && LootEngine.amount == (heal < 1 ? 3 : 5)
                    && UnityEngine.Random.lastMax == (heal < 1 ? 7 : 12), "native half/full coin range " + heal);
                Check(heart.gameObject.destroyed && heart.nativePickups == 0 && !plugin.applyingPickupGrant,
                    "conversion consumes without healing and restores scope " + heal);
            }
            player.synergy = false;
            HealthPickup ordinary = new HealthPickup();
            Check(!CanCollectWorldConsumable(ordinary, player)
                && !plugin.TryAcquireWorldConsumable(new PickupState(), ordinary, player) && !ordinary.gameObject.destroyed,
                "full-health no-synergy heart remains");
            player.synergy = true; player.healthHaver.health = 4;
            LootEngine.calls = 0;
            HealthPickup healing = new HealthPickup();
            Check(plugin.TryAcquireWorldConsumable(new PickupState(), healing, player)
                && healing.nativePickups == 1 && LootEngine.calls == 0, "injured synergy still heals");
            player.healthHaver.health = 6;
            HealthPickup armor = new HealthPickup { armorAmount = 1 };
            Check(plugin.TryAcquireWorldConsumable(new PickupState(), armor, player)
                && armor.nativePickups == 1 && LootEngine.calls == 0, "armor does not turn to coins");
            player.HealthAndArmorSwapped = true;
            HealthPickup swapped = new HealthPickup();
            Check(plugin.TryAcquireWorldConsumable(new PickupState(), swapped, player)
                && swapped.nativePickups == 1 && LootEngine.calls == 0, "swapped heart remains armor");
            player.HealthAndArmorSwapped = false;
            PickupObjectDatabase.source = new HealthPickup { healAmount = 0.5f };
            Check(plugin.TryAcquireWorldConsumable(new PickupState(), null, player)
                && LootEngine.calls == 1 && LootEngine.amount == 3, "client-created outcome reuses native conversion");
            player.IsGhost = true;
            Check(!CanCollectWorldConsumable(new HealthPickup(), player), "ghost cannot convert");
            Console.WriteLine("HEART-COINS checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
