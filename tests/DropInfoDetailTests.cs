using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace UnityEngine
{
    public class Object { public int id; public int GetInstanceID() { return id; } }
    public class Component : Object
    {
        public EncounterTrackable trackable;
        public T GetComponent<T>() where T : class { return trackable as T; }
        public string name = "Test";
    }
    public struct Vector2 { public float x, y; public static Vector2 zero = new Vector2(); }
    public struct Rect { public float x, y, width, height; public Rect(float a, float b, float c, float d) { x = a; y = b; width = c; height = d; } }
    public struct Color { public float a; public Color(float r, float g, float b, float alpha) { a = alpha; } public Color(float r, float g, float b) { a = 1f; } public static Color white = new Color(1, 1, 1, 1); }
    public class GUIContent { public GUIContent(string text) { } }
    public class GUIStyle
    {
        public int fontSize = 11;
        public float lineHeight = 17;
        public Vector2 CalcSize(GUIContent content) { return new Vector2 { x = 100f }; }
        public float CalcHeight(GUIContent content, float width) { return lineHeight; }
    }
    public static class StringTableManager
{
    public static string GetItemsString(string key, int index) { return key; }
    public static Dictionary<string, string> SynergyNames = new Dictionary<string, string>();
    public static string GetSynergyString(string key, int index) { string text; return SynergyNames.TryGetValue(key, out text) ? text : ""; }
}
    public static class UiSkin
    {
        public static Color InkColor = Color.white;
        public static Color GoldColor = Color.white;
    }
    public enum TextAnchor { UpperLeft }
    public enum TextClipping { Overflow }
    public enum FontStyle { Normal }
    public enum ProjectileSequenceStyle { Random }
    public static class Mathf
    {
        public static float Max(float a, float b) { return Math.Max(a, b); }
        public static int CeilToInt(float value) { return (int)Math.Ceiling(value); }
        public static int Clamp(int n, int min, int max) { return Math.Min(max, Math.Max(min, n)); }
        public static float Sqrt(float value) { return (float)Math.Sqrt(value); }
        public static float Ceil(float value) { return (float)Math.Ceiling(value); }
    }
}
public enum KeyCode { F }
public enum GunClass { NONE, PISTOL, SHOTGUN, FULLAUTO, RIFLE, BEAM, POISON, FIRE, ICE, CHARM, EXPLOSIVE, SILLY, SHITTY, CHARGE }
public class DropInfoTextDocument
{
    public int version;
    public string title, qualityLabel, styleLabel, styleSeparator, cycleHint, ellipsis;
    public string ownerPendingShare, ownerMineShared, ownerSharedAnyone, ownerTeammate, ownerMine;
    public string[] qualityKeys = new string[0], qualityTexts = new string[0];
    public string[] styleKeys = new string[0], styleTexts = new string[0];
    public string[] labels = new string[0], classKeys = new string[0], classTexts = new string[0];
    public string[] currencyKeys = new string[0], currencyTexts = new string[0];
    public string[] noteKeys = new string[0], noteTexts = new string[0];
}
public class ProjectileData { public float damage, speed, range, force; }
public class ExplosionData { public bool doDamage; public float damage; }
public class ExplosiveModifier { public bool doExplosion; public ExplosionData explosionData; }
public class Projectile : Component
{
    public ProjectileData baseData;
    public float BossDamageMultiplier = 1f;
    public ExplosiveModifier explosive;
    public ExplosiveModifier GetComponent<T>() { return explosive; }}
public class ProjectileModule
{
    public enum ShootStyle { SemiAutomatic, Automatic, Beam, Charged, Burst }
    public class ChargeProjectile { public float ChargeTime; public Projectile Projectile; }
    public ShootStyle shootStyle;
    public float cooldownTime, burstCooldownTime = .2f, angleVariance;
    // Native `LongestChargeTime` is a computed property over chargeProjectiles (ProjectileModule.cs:180-192).
    public float LongestChargeTime
    {
        get
        {
            float longest = 0f;
            for (int i = 0; i < chargeProjectiles.Count; i++)
                if (chargeProjectiles[i] != null) longest = Math.Max(longest, chargeProjectiles[i].ChargeTime);
            return longest;
        }
    }
    public int numberOfShotsInClip = -1, burstShotCount = 3;
    public List<Projectile> projectiles = new List<Projectile>();
    public List<ChargeProjectile> chargeProjectiles = new List<ChargeProjectile>();
    public int GetModNumberOfShotsInClip(GameActor owner)
    {
        // Mirrors the native owner-null path: the raw field, defaulting to -1 (ProjectileModule.cs:203-222).
        return numberOfShotsInClip;
    }
    public float GetEstimatedShotsPerSecond(float reloadTime)
    {
        if (cooldownTime <= 0f) return 0f;
        float num = cooldownTime;
        if (shootStyle == ShootStyle.Burst && burstShotCount > 1 && burstCooldownTime > 0f)
            num = ((float)(burstShotCount - 1) * burstCooldownTime + cooldownTime) / (float)burstShotCount;
        if (numberOfShotsInClip > 0) num += reloadTime / (float)numberOfShotsInClip;
        return 1f / num;
    }
}
public class ProjectileVolleyData { public bool ModulesAreTiers; public List<ProjectileModule> projectiles = new List<ProjectileModule>(); }
public class Gun : PickupObject
{
    public ProjectileModule DefaultModule;
    public ProjectileVolleyData Volley;
    public float AdjustedReloadTime;
    public bool InfiniteAmmo;
    public PlayerController CurrentOwner;
    public int AdjustedMaxAmmo { get { return InfiniteAmmo ? int.MaxValue : maxAmmo; } }
    public int ClipCapacity { get { int n = DefaultModule.GetModNumberOfShotsInClip(CurrentOwner); return n > 0 ? n : AdjustedMaxAmmo; } }
    public GunClass gunClass;
    public ProjectileModule singleModule;
    public bool LocalInfiniteAmmo;
    public int maxAmmo = 120;
    public float reloadTime = 2f;
    public bool RequiresFundsToShoot;
}
public class PlayerStats
{
    public enum StatType { RateOfFire }
    public float Rate = 1f;
    public float GetStatValue(StatType type) { return Rate; }
}
public class Room { public Room GetAbsoluteRoom() { return this; } }
public class GameActor { }
public class PlayerController : GameActor
{
    public PlayerStats stats = new PlayerStats();
    public Room CurrentRoom = new Room();
    public Gun CurrentGun, CurrentSecondaryGun;
    public List<int> ActiveExtraSynergies = new List<int>();
}
public class GameManager
{
    public static bool HasInstance;
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer = new PlayerController();
    public PlayerController SecondaryPlayer = new PlayerController();
    public AdvancedSynergyDatabase SynergyManager;
    public bool IsPaused;
}
public class PickupObject : UnityEngine.Object
{
    public int PickupObjectId;
    public ItemQuality quality;
    public enum ItemQuality { COMMON = 0, D = 1, C = 2, B = 3, A = 4, S = 5, SPECIAL = -50, EXCLUDED = -100 }
    public int priceReads, price = 65;
    public int PurchasePrice { get { priceReads++; return price; } }
    public bool CanBeSold = true;
    public string EncounterNameOrDisplayName = "真空核心大炮";
    public string name = "Test";
    public EncounterTrackable trackable;
    public T GetComponent<T>() where T : class { return trackable as T; }
}
public static class PickupObjectDatabase
{
    public static Dictionary<int, PickupObject> Items = new Dictionary<int, PickupObject>();
    public static PickupObject GetById(int id) { PickupObject item; return Items.TryGetValue(id, out item) ? item : null; }
}
public class SynergyEntry
{
    public enum SynergyActivation { ACTIVE, DEMO, INACTIVE, ACTIVE_UNBOOSTED }
}
// Minimal shape of the native AdvancedSynergyEntry fields the panel reads.
public class AdvancedSynergyEntry
{
    public string NameKey;
    public SynergyEntry.SynergyActivation ActivationStatus;
    public List<int> MandatoryGunIDs = new List<int>();
    public List<int> MandatoryItemIDs = new List<int>();
    public List<int> OptionalGunIDs = new List<int>();
    public List<int> OptionalItemIDs = new List<int>();
    public bool ActiveWhenGunUnequipped;
    public bool RequiresAtLeastOneGunAndOneItem;
    public bool ContainsPickup(int id)
    {
        return MandatoryGunIDs.Contains(id) || MandatoryItemIDs.Contains(id)
            || OptionalGunIDs.Contains(id) || OptionalItemIDs.Contains(id);
    }
    // Mirrors the native equip gate used by PlayerStats (decompiled/AdvancedSynergyEntry.cs:39-62).
    public bool SynergyIsActive(PlayerController p, PlayerController p2)
    {
        if ((MandatoryGunIDs.Count > 0 || (RequiresAtLeastOneGunAndOneItem && OptionalGunIDs.Count > 0))
            && !ActiveWhenGunUnequipped)
        {
            if (p != null && p.CurrentGun != null && (MandatoryGunIDs.Contains(p.CurrentGun.PickupObjectId)
                || OptionalGunIDs.Contains(p.CurrentGun.PickupObjectId))) return true;
            if (p2 != null && p2.CurrentGun != null && (MandatoryGunIDs.Contains(p2.CurrentGun.PickupObjectId)
                || OptionalGunIDs.Contains(p2.CurrentGun.PickupObjectId))) return true;
            if (p != null && p.CurrentSecondaryGun != null && (MandatoryGunIDs.Contains(p.CurrentSecondaryGun.PickupObjectId)
                || OptionalGunIDs.Contains(p.CurrentSecondaryGun.PickupObjectId))) return true;
            if (p2 != null && p2.CurrentSecondaryGun != null && (MandatoryGunIDs.Contains(p2.CurrentSecondaryGun.PickupObjectId)
                || OptionalGunIDs.Contains(p2.CurrentSecondaryGun.PickupObjectId))) return true;
            return false;
        }
        return true;
    }
}
public class AdvancedSynergyDatabase { public AdvancedSynergyEntry[] synergies = new AdvancedSynergyEntry[0]; }
public class PlayerItem : PickupObject { public int numberOfUses = 1, roomCooldown = 1; public float timeCooldown, damageCooldown; }
public class PassiveItem : PickupObject { }
public class CurrencyPickup : PickupObject { }
public class KeyBulletPickup : PickupObject { }
public class HealthPickup : PickupObject { }
public class JournalEntry
{
    public static int ReloadDataSemaphore;
    public string GetNotificationPanelDescription() { return "等离子球"; }
    public string GetAmmonomiconFullEntry(bool infiniteAmmo, bool noSecretDamage) { return "舰对舰作战。完整图鉴"; }
}
public class EncounterTrackable { public JournalEntry journalData = new JournalEntry(); }
public class tk2dSpriteCollectionData { public int GetInstanceID() { return 1; } }
public class tk2dBaseSprite { public tk2dSpriteCollectionData Collection = new tk2dSpriteCollectionData(); public int spriteId; }
public class PickupHighlightCandidate { public PickupObject pickup; public tk2dBaseSprite sprite = new tk2dBaseSprite(); public float distanceSquared; public IPlayerInteractable native; }
public class NetPickup
{
    public Guid owner;
    public bool claimed, pendingClaim, pendingShare;
    public Room position = new Room();
}
class DropInfoRow { public string name = "", quality = "", type = "", stats = "", synergy = "", description = "", note = "", itemNote = "", shareHint = "", fullName = ""; public float statsHeight, descriptionHeight, synergyHeight, noteHeight, itemNoteHeight, typeHeight, layoutWidth = -1f, nameWidth = -1f; public int pickupId, spriteId; public PickupObject pickup; public tk2dSpriteCollectionData collection; public Color qualityColor; public float distance; }
public class ShopItemController : IPlayerInteractable
{
    public enum ShopCurrencyType { COINS, META_CURRENCY, KEYS, BLANKS }
    public int ModifiedPrice;
    public ShopCurrencyType CurrencyType;
}
public class ConfigEntry { public KeyCode Value = KeyCode.F; }
public interface IPlayerInteractable { }

class DropInfoDetailChecks
{
    int checks;
    // Mirrors the constants in src/EtgMultiplayerDropInfoDetails.cs (extracted methods reference them).
    const int DropInfoSynergyLineCap = 6;
    const int DropInfoSynergyNameCap = 3;
    Dictionary<int, NetPickup> netPickupsByObject = new Dictionary<int, NetPickup>();
    PickupObject selectedPickup;
    bool pickupHighlightManual;
    Guid participantId;
    ConfigEntry cfgShareKey = new ConfigEntry();
    static DropInfoTextDocument dropInfoTextBuiltin;
    DropInfoTextDocument current;
    NetPickup nearest;
    bool shareUsable = true;
    bool CanUsePickupSharing() { return shareUsable; }
    bool TryGetSelectedPickupHighlight(out PickupHighlightCandidate candidate)
    {
        candidate = new PickupHighlightCandidate { pickup = selectedPickup };
        return selectedPickup != null;
    }
    bool PickupPresentationActive(NetPickup entry) { return true; }
    NetPickup NearestPrivatePickup() { return nearest; }
    DropInfoTextDocument DropInfoTextCurrent() { return current ?? DropInfoTextBuiltin(); }
    string DropInfoTextPerSecond() { return DropInfoTextLabel(DropInfoLabel.PerSecond); }
    string DropInfoTextExplosion() { return DropInfoTextLabel(DropInfoLabel.Explosion); }
    string DropInfoTextQualityLabel() { return DropInfoTextOr(current != null ? current.qualityLabel : null, "品质"); }
    string DropInfoTextEllipsis() { return "…"; }
    string DropInfoTextTypeLabel() { return DropInfoTextLabel(DropInfoLabel.TypeLabel); }
    string DropInfoTextTypeGun() { return DropInfoTextLabel(DropInfoLabel.TypeGun); }
    string DropInfoTextTypeActive() { return DropInfoTextLabel(DropInfoLabel.TypeActive); }
    string DropInfoTextTypePassive() { return DropInfoTextLabel(DropInfoLabel.TypePassive); }
    string DropInfoTextTypePickup() { return DropInfoTextLabel(DropInfoLabel.TypePickup); }
    string DropInfoTextEstimated() { return DropInfoTextLabel(DropInfoLabel.Estimated); }
    string DropInfoTextDamage() { return DropInfoTextLabel(DropInfoLabel.Damage); }
    string DropInfoTextMagazine() { return DropInfoTextLabel(DropInfoLabel.Magazine); }
    string DropInfoTextReserveAmmo() { return DropInfoTextLabel(DropInfoLabel.ReserveAmmo); }
    string DropInfoTextReload() { return DropInfoTextLabel(DropInfoLabel.Reload); }
    string DropInfoTextFireInterval() { return DropInfoTextLabel(DropInfoLabel.FireInterval); }
    string DropInfoTextBurst() { return DropInfoTextLabel(DropInfoLabel.Burst); }
    string DropInfoTextBurstInterval() { return DropInfoTextLabel(DropInfoLabel.BurstInterval); }
    string DropInfoTextCharge() { return DropInfoTextLabel(DropInfoLabel.Charge); }
    string DropInfoTextProjectileSpeed() { return DropInfoTextLabel(DropInfoLabel.ProjectileSpeed); }
    string DropInfoTextRange() { return DropInfoTextLabel(DropInfoLabel.Range); }
    string DropInfoTextKnockback() { return DropInfoTextLabel(DropInfoLabel.Knockback); }
    string DropInfoTextSpread() { return DropInfoTextLabel(DropInfoLabel.Spread); }
    string DropInfoTextModules() { return DropInfoTextLabel(DropInfoLabel.Modules); }
    string DropInfoTextInfinite() { return DropInfoTextLabel(DropInfoLabel.Infinite); }
    string DropInfoTextPrice() { return DropInfoTextLabel(DropInfoLabel.Price); }
    string DropInfoTextSale() { return DropInfoTextLabel(DropInfoLabel.Sale); }
    string DropInfoTextUnsellable() { return DropInfoTextLabel(DropInfoLabel.Unsellable); }
    string DropInfoTextUses() { return DropInfoTextLabel(DropInfoLabel.Uses); }
    string DropInfoTextRoomCooldown() { return DropInfoTextLabel(DropInfoLabel.RoomCooldown); }
    string DropInfoTextTimeCooldown() { return DropInfoTextLabel(DropInfoLabel.TimeCooldown); }
    string DropInfoTextDamageCooldown() { return DropInfoTextLabel(DropInfoLabel.DamageCooldown); }
    string DropInfoTextGunSummary() { return DropInfoTextLabel(DropInfoLabel.GunSummary); }
    string DropInfoTextSynergy() { return DropInfoTextLabel(DropInfoLabel.Synergy); }
    string DropInfoTextSynergyAny() { return DropInfoTextLabel(DropInfoLabel.SynergyAny); }
    string DropInfoTextSynergyMore() { return DropInfoTextLabel(DropInfoLabel.SynergyMore); }
    string DropInfoTextSynergyActive() { return DropInfoTextLabel(DropInfoLabel.SynergyActive); }
    string DropInfoTextItemNote(int pickupId) { return ""; }
    string DropInfoTextGunClass(GunClass c) { return "类别 爆炸"; }
    string DropInfoTextCurrency(ShopItemController.ShopCurrencyType c) { return "金币"; }
    string DropInfoTextQuality(PickupObject.ItemQuality q) { return "B级"; }
    string DropInfoTextStyleOverride(ProjectileModule.ShootStyle style) { return "点射"; }
    string DropInfoTextStyleFallback(ProjectileModule.ShootStyle style) { return "点射"; }
    GUIStyle dropInfoNameStyle = new GUIStyle(), dropInfoSubStyle = new GUIStyle(), dropInfoHintStyle = new GUIStyle();
    // METHODS
