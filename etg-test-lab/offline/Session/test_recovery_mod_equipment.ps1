#requires -Version 7.0
param([string]$SourceRoot = (Join-Path $PSScriptRoot '../../..'))
$ErrorActionPreference = 'Stop'
. (Join-Path $SourceRoot 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceFiles (Join-Path $SourceRoot 'src/Session/EtgMultiplayerRecoveryState.cs')
$names = 'RecoveryEquipment','RecoveryInventory','CaptureRecoveryEquipment','CaptureRecoveryInventory',
    'ResolveRecoveryPassive','RecoveryItemField','RecoveryEffectValue','ReplacedItemListeners',
    'ExcludeRecoveryCompanionModifiers','ExcludeRecoveryGunModifiers',
    'ExcludeRecoveryModifier','ExcludeRecoveryActiveModifiers','RequireRecovery','RecoveryItemMounted','MountRecoveryItem',
    'RecoveryPluginAssembly','RecoveryPluginComponent','ExcludeRecoveryPlayerModifiers','TransferRecoveryGunGrowth','MountRecoveryGun'
$plugin = $index.Compilation.SyntaxTrees[0].GetRoot().DescendantNodes() | Where-Object {
    $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
    $_.Parent.Identifier.ValueText -eq 'EtgMultiplayerPlugin'
}
$members = $plugin | Where-Object {
    $_.Identifier.ValueText -in $names -or $_.Declaration.Variables.Identifier.ValueText -in
        'recoveryActiveItems','recoveryTemporaryModifiers','PlatinumProgress','PlatinumDamage','PlatinumRate','PlatinumRebuild'
} | ForEach-Object ToString
$drops = New-TestInputIndex -SourceFiles (Join-Path $SourceRoot 'src/Gameplay/ItemsAndOther/Loot/EtgMultiplayerPickups.cs')
$prefix = $drops.Compilation.SyntaxTrees[0].GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EquipmentDropAllowedPrefix'
}
$apply = $plugin | Where-Object { $_.Identifier.ValueText -ceq 'ApplyRecoveryInventory' }
$initial = $apply.Body.Statements | Where-Object { [string]$_.Declaration.Type -ceq 'PickupObject[]' }
$native = $apply.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TryStatementSyntax] }
$swap = foreach ($statement in $native.Block.Statements) {
    if ([string]$statement.Expression.Left -ceq 'player.ownerlessStatModifiers') { break }
    $statement.ToString()
}
$mount = $native.Block.Statements | Where-Object {
    [string]$_.Expression.Left -ceq 'recoveryActiveItems' -or
    [string]$_.Declaration.Type -ceq 'Gun[]' -or
    [string]$_.Expression.Expression -ceq 'player.stats.RecalculateStats' -or
    ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForStatementSyntax] -and $_.ToString() -match 'MountRecovery(Item|Gun)\(')
}
$finish = $native.Finally.Block.Statements[0].Finally.Block.Statements | Where-Object {
    [string]$_.Expression.Left -ceq 'recoveryActiveItems'
}
$code = @"
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using EtgMultiplayerPlugin = RecoveryEquipmentProbe;
using BankerItems;
using GungeonCOTL.passive_items;
using GunRev;
using LichItems;
using LOLItems.passive_items;
using TF2Stuff;
using UnityEngine;
namespace UnityEngine {
    static class Object { public static void Destroy(object instance) {} }
    class Component {
        public Component attached;
        public Component GetComponent(Type type) { return type.IsInstanceOfType(attached) ? attached : null; }
    }
}
namespace BepInEx {
    class PluginInfo { public object Instance; public PluginInfo Metadata { get { return this; } } public Version Version; }
    namespace Bootstrap { static class Chainloader { public static Dictionary<string, PluginInfo> PluginInfos = new Dictionary<string, PluginInfo>(); } }
}
class PickupObject : Component {
    public bool PreventSaveSerialization;
    public object gameObject;
    public List<object> nativeExtra = new List<object>();
    public virtual void Pickup(PlayerController player) {}
}
class PassiveItem : PickupObject {
    public bool SpentAtPickup;
    public PlayerController Owner;
    public override void Pickup(PlayerController player) { Owner = player; player.passiveItems.Add(this); }
    public void Drop(PlayerController player) { throw new Exception("unexpected passive drop"); }
}
class CompanionItem : PassiveItem { public GameObject ExtantCompanion; }
class PlatinumBulletsItem : PassiveItem {
    private void UpdateContributions() { throw new Exception("Non-platinum passive entered native growth path"); }
    void HandlePostProcessBeam(BeamController beam) {}
    void HandlePostProcessBeamTick(BeamController beam, SpeculativeRigidbody body, float duration) {}
    void HandleGunChanged(Gun previous, Gun current, bool newGun) {}
    void HandleEnemyKilled(PlayerController player, HealthHaver enemy) { enemy.Add("platinum"); }
    public override void Pickup(PlayerController player) {
        base.Pickup(player);
        player.OnKilledEnemyContext += HandleEnemyKilled;
    }
}
namespace GunRev {
    class EnergyCell : PassiveItem {
        public class EnergyModuleCompanionBehaviour : Component {
            protected PlayerController Owner;
            protected bool m_ModifiedStats;
            protected StatModifier fireSpeedMod = new StatModifier { statToBoost = 1, modifyType = 1, amount = 2f };
            protected StatModifier reloadSpeedMod = new StatModifier { statToBoost = 10, modifyType = 1, amount = .5f };
            public void Bind(PlayerController owner) { Owner = owner; }
            public void Charge() {
                m_ModifiedStats = true;
                Owner.ownerlessStatModifiers.AddRange(new[] { fireSpeedMod, reloadSpeedMod });
            }
            public void Discharge() {
                if (!m_ModifiedStats) throw new Exception("companion charge mutated");
                m_ModifiedStats = false;
                Owner.ownerlessStatModifiers.Remove(fireSpeedMod);
                Owner.ownerlessStatModifiers.Remove(reloadSpeedMod);
            }
        }
        public class MoxModuleCompanionBehaviour : EnergyModuleCompanionBehaviour {}
    }
    class GunAffixBehaviour : Component {
        public class Affix { public List<StatModifier> StatModifiers; }
        public List<Affix> CurrentAffixes = new List<Affix>();
        public PlayerController player;
        private bool StatsApplied;
        public void SetEquipped(bool equipped) {
            if (StatsApplied == equipped) throw new Exception("gun equip state mutated");
            StatsApplied = equipped;
            foreach (var affix in CurrentAffixes) {
                if (affix.StatModifiers == null) continue;
                foreach (var modifier in affix.StatModifiers) {
                    if (equipped) player.ownerlessStatModifiers.Add(modifier);
                    else player.ownerlessStatModifiers.Remove(modifier);
                }
            }
        }
    }
}
namespace LccMod {
    class Chunkan : PassiveItem {
        private bool effectsApplied;
        public override void Pickup(PlayerController player) {
            base.Pickup(player);
            SpentAtPickup = effectsApplied;
            if (effectsApplied) return;
            effectsApplied = true;
            new PassiveItem().Pickup(player);
            player.Armor += 2;
        }
    }
}
namespace DimensionHopper {
    class Goggles : PassiveItem {
        public StatModifier Coolness;
        public void Recalculate(float curse) {
            Owner.ownerlessStatModifiers.Remove(Coolness);
            Coolness = new StatModifier { statToBoost = 4, amount = 1.5f * curse };
            Owner.ownerlessStatModifiers.Add(Coolness);
        }
    }
}
namespace GungeonCOTL.passive_items {
    class DoctrineOfSin : PassiveItem {
        public bool ChestSpawned;
        public override void Pickup(PlayerController player) { base.Pickup(player); SpentAtPickup = ChestSpawned; }
    }
    class CrownUpgradeResurrection : PassiveItem {
        private bool hasRevived;
        public void Consume() { hasRevived = true; }
        public override void Pickup(PlayerController player) { base.Pickup(player); SpentAtPickup = hasRevived; }
    }
}
namespace BankerItems {
    class BankerItem : PassiveItem {
        public bool gaveMoney;
        public StatModifier mod;
        public override void Pickup(PlayerController player) {
            SpentAtPickup = gaveMoney;
            if (mod == null) mod = new StatModifier { statToBoost = 3 };
            player.ownerlessStatModifiers.Add(mod);
            base.Pickup(player);
        }
        public void LateUpdate() {
            if (Owner != null && !gaveMoney) { Owner.Currency += 120; gaveMoney = true; }
        }
        public void DisableEffect() { Owner.ownerlessStatModifiers.Remove(mod); }
    }
}
namespace LOLItems.passive_items {
    class GuardianAngel : PassiveItem {
        private bool hasRevived;
        public bool subscribed;
        public override void Pickup(PlayerController player) {
            SpentAtPickup = hasRevived;
            base.Pickup(player);
            subscribed = true;
        }
        public bool Rebirth() {
            if (!subscribed || hasRevived || Owner == null) return false;
            hasRevived = true;
            subscribed = false;
            return true;
        }
    }
}
class OtherPassive : PassiveItem {
    private int m_sequentialKills;
    public int Kills { get { return m_sequentialKills; } }
    public bool gaveMoney, hasRevived;
    public StatModifier mod;
    public override void Pickup(PlayerController player) { base.Pickup(player); SpentAtPickup = gaveMoney || hasRevived; }
}
namespace Minstrel {
    class Neumetronome : PassiveItem {
        private int m_sequentialKills;
        public int AtPickup;
        public int Kills { get { return m_sequentialKills; } }
        public void Kill() { m_sequentialKills++; }
        public void Break() { m_sequentialKills=0; }
        public override void Pickup(PlayerController player) { AtPickup=Kills; base.Pickup(player); }
    }
}
class Gun : PickupObject {
    public ProjectileVolleyData mountedVolley, modifiedVolley;
    public void CeaseAttack(bool force) {}
    public List<int> DuctTapeMergedGunIDs;
    public PlayerController CurrentOwner;
    public List<object> deserialized;
    public void MidGameDeserialize(List<object> data) { deserialized=data; }
}
class PickupObjectDatabase { public static Gun GetById(int id) { return new Gun(); } }
class DuctTapeItem { public static void DuctTapeGuns(Gun from,Gun to) { throw new Exception("unexpected merge"); } }
namespace ReturnUnusedCharacters.Characters.Lamey.Items {
    class DotZipCarbine : Component {
        public float stats=1f;
        private StatModifier ammoMod,clipMod;
        public void Attach(PlayerController owner) {
            ammoMod=new StatModifier { statToBoost=9,amount=stats };
            clipMod=new StatModifier { statToBoost=16,amount=stats };
            owner.ownerlessStatModifiers.Add(ammoMod);
            owner.ownerlessStatModifiers.Add(clipMod);
        }
        public void Grow() { stats+=0.0005f; ammoMod.amount=clipMod.amount=stats; }
        public void Drop(PlayerController owner) {
            owner.ownerlessStatModifiers.Remove(ammoMod);
            owner.ownerlessStatModifiers.Remove(clipMod);
        }
    }
}
class HellRage {
    public class HellRageOnCombat : Component {
        private PlayerController _owner;
        private bool _buffActive;
        private StatModifier _damageMod;
        public void Bind(PlayerController owner,StatModifier buff,bool active) { _owner=owner; _damageMod=buff; _buffActive=active; }
    }
}
static class ArkController { public static bool IsResettingPlayers; }
class PlayerItem : PickupObject {
    public int m_cachedNumberOfUses;
    public PlayerController LastOwner;
    public void OnPreDrop(PlayerController player) { throw new Exception("unexpected active drop"); }
}
class EstusFlaskItem : PlayerItem { public int RemainingDrinks; }
class RatPackItem : PlayerItem { public int ContainedBullets; }
class FoldingTableItem : PlayerItem { }
class HealthHaver : List<string> {}
class Projectile : List<string> {}
class ProjectileVolleyData : List<string> { public bool automatic; }
class PlayerStats {
    public event Action<ProjectileVolleyData> AdditionalVolleyModifiers;
    public void RecalculateStats(PlayerController player, bool heal, bool clamp) {
        foreach (var gun in player.AllGuns) {
            var volley = new ProjectileVolleyData();
            AdditionalVolleyModifiers?.Invoke(volley);
            gun.modifiedVolley = volley;
        }
    }
}
class VolleyPassive : PassiveItem {
    public string label;
    public override void Pickup(PlayerController player) {
        base.Pickup(player);
        player.stats.AdditionalVolleyModifiers += Modify;
    }
    public void Modify(ProjectileVolleyData volley) { volley.Add(label); volley.automatic = true; }
    public void DisableEffect() { Owner.stats.AdditionalVolleyModifiers -= Modify; }
}
class ShotPassive : PassiveItem {
    public string label;
    public override void Pickup(PlayerController player) {
        player.PostProcessProjectile += Process;
        base.Pickup(player);
    }
    public void Process(Projectile shot, float chance) { shot.Add(label); }
}
class DamagePassive : PassiveItem {
    public string label;
    public override bool Equals(object other) { return other is DamagePassive; }
    public override int GetHashCode() { return 1; }
    public override void Pickup(PlayerController player) {
        base.Pickup(player);
        player.OnAnyEnemyReceivedDamage += Dead;
        player.OnKilledEnemyContext += Kill;
        player.OnRoomClearEvent += Clear;
    }
    public void Kill(PlayerController player, HealthHaver hit) { hit.Add(label); }
    public void Clear(PlayerController player) { player.clears.Add(label); }
    public void Dead(float amount, bool fatal, HealthHaver target) { if (fatal) target.Add(label); }
    public void Other(float amount, bool fatal, HealthHaver target) { target.Add("other method"); }
}
class DamageActive : PlayerItem {
    public string label;
    public void Kill(PlayerController player, HealthHaver hit) { hit.Add(label); }
    public void Clear(PlayerController player) { player.clears.Add(label); }
    public void Modify(ProjectileVolleyData volley) { volley.Add(label); }
    public void Process(Projectile shot, float chance) { shot.Add(label); }
    public static int bosses;
    public override bool Equals(object other) { return other is DamageActive; }
    public override int GetHashCode() { return 1; }
    public override void Pickup(PlayerController player) {
        LastOwner = player;
        if (player.equip != null) player.equip(this);
        player.activeItems.Add(this);
        player.OnAnyEnemyReceivedDamage -= KilledBoss;
        player.OnAnyEnemyReceivedDamage += KilledBoss;
        player.OnKilledEnemyContext += Kill;
        player.OnRoomClearEvent += Clear;
    }
    public void KilledBoss(float amount, bool fatal, HealthHaver target) {
        if (fatal) { bosses++; target.Add(label); }
    }
}
namespace TF2Stuff {
    class Bonk_Soda : PlayerItem {
        private bool isCurrentlyActive;
        private StatModifier rollDamage = new StatModifier { statToBoost = 21, amount = 50 };
        private StatModifier speed = new StatModifier { modifyType = 1, amount = 1.6f };
        public void StartEffect(PlayerController player) {
            LastOwner = player;
            isCurrentlyActive = true;
            player.ownerlessStatModifiers.Add(rollDamage);
            player.ownerlessStatModifiers.Add(speed);
        }
        public void EndEffect() {
            if (!isCurrentlyActive) throw new Exception("soda activity mutated");
            LastOwner.ownerlessStatModifiers.Remove(rollDamage);
            LastOwner.ownerlessStatModifiers.Remove(speed);
            isCurrentlyActive = false;
        }
    }
    class Buffalo_Steak : PlayerItem {
        public bool isActive;
        private StatModifier speed = new StatModifier { modifyType = 1, amount = 1.4f };
        private StatModifier firerate = new StatModifier { statToBoost = 1, modifyType = 1, amount = 1.5f };
        private StatModifier damage = new StatModifier { statToBoost = 5, modifyType = 1, amount = 2 };
        private StatModifier reloadspeed = new StatModifier { statToBoost = 10, modifyType = 1, amount = .5f };
        public void StartEffect(PlayerController player) {
            LastOwner = player;
            isActive = true;
            player.ownerlessStatModifiers.AddRange(new[] { speed, firerate, damage, reloadspeed });
        }
        public void EndEffect() {
            if (!isActive) throw new Exception("steak activity mutated");
            foreach (var field in new[] { speed, firerate, damage, reloadspeed }) LastOwner.ownerlessStatModifiers.Remove(field);
            isActive = false;
        }
    }
}
class OtherActive : PlayerItem {
    public bool isActive = true;
    private StatModifier speed = new StatModifier { amount = 1.4f, modifyType = 1 };
    public StatModifier Bonus { get { return speed; } }
}
class GameObject {
    public Component component;
    public Component GetComponent(Type type) { return type.IsInstanceOfType(component) ? component : null; }
}
namespace LichItems {
    class LichsBookItem : PlayerItem {
        private GameObject m_instanceBook;
        public void Place(LichsBook zone) { m_instanceBook = new GameObject { component = zone }; }
    }
    class LichsBook : Component {
        private readonly Dictionary<PlayerController,StatModifier> statModifiers = new Dictionary<PlayerController,StatModifier>();
        public void Enter(PlayerController player, StatModifier bonus) { statModifiers.Add(player, bonus); }
        public void Exit(PlayerController player) { statModifiers.Remove(player); }
    }
}
class Bloodthirst {}
class BeamController {} class SpeculativeRigidbody {}
class StatModifier { public int statToBoost, modifyType; public bool ignoredForSaveData, isMeatBunBuff; public float amount; }
class PlayerController : Component {
    public PlayerStats stats = new PlayerStats();
    public Action<PlayerItem> equip;
    public Action<float, bool, HealthHaver> OnAnyEnemyReceivedDamage, beforeClear;
    public event Action<Projectile, float> PostProcessProjectile;
    public Action<BeamController> PostProcessBeam;
    public Action<BeamController,SpeculativeRigidbody,float> PostProcessBeamTick;
    public Action<Gun,Gun,bool> GunChanged;
    public event Action<PlayerController,HealthHaver> OnKilledEnemyContext;
    public event Action<PlayerController> OnRoomClearEvent;
    public readonly List<string> clears = new List<string>();
    public void CheckEvents(string expected) {
        var hit = new HealthHaver();
        clears.Clear();
        OnKilledEnemyContext?.Invoke(this, hit);
        OnRoomClearEvent?.Invoke(this);
        if (string.Join(",", hit) != expected || string.Join(",", clears) != expected)
            throw new Exception("kill=" + string.Join(",", hit) + "; clear=" + string.Join(",", clears) + "; expected=" + expected);
    }
    public string Fire() {
        var shot = new Projectile();
        PostProcessProjectile?.Invoke(shot, 1f);
        return string.Join(",", shot);
    }
    public void DestroyAllGuns() { AllGuns = new List<Gun>(); }
    public void RemoveAllPassiveItems() { beforeClear = OnAnyEnemyReceivedDamage; passiveItems.Clear(); }
    public void RemoveAllActiveItems() { activeItems.Clear(); }
    public PlayerController inventory, healthHaver, carriedConsumables;
    public int characterIdentity, MasteryTokensCollectedThisRun, KeyBullets, Currency, Blanks, ResourcefulRatKeys, spiceCount;
    public bool IsUsingAlternateCostume, CharacterUsesRandomGuns, HasTakenDamageThisRun, HasFiredNonStartingGun, IsTemporaryEeveeForUnlock;
    public float Armor;
    public Gun CurrentGun;
    public PlayerItem CurrentItem;
    public List<StatModifier> ownerlessStatModifiers = new List<StatModifier>();
    public List<Gun> AllGuns;
    public bool delayed;
    public Gun AddGunToInventory(Gun source,bool makeActive) {
        var behavior=new ReturnUnusedCharacters.Characters.Lamey.Items.DotZipCarbine();
        var gun=new Gun { attached=behavior,CurrentOwner=this };
        AllGuns.Add(gun);
        if(!delayed) behavior.Attach(this);
        stats.RecalculateStats(this, false, false);
        gun.mountedVolley = gun.modifiedVolley;
        return gun;
    }
    public List<PassiveItem> passiveItems = new List<PassiveItem>();
    public List<PlayerItem> activeItems = new List<PlayerItem>();
    public PlayerController() { inventory = healthHaver = carriedConsumables = this; }
    public float GetCurrentHealth() { return 1; }
    public object GetComponent<T>() { return null; }
}
static class NpcOxHeldItemRecovery { public static byte Capture(PlayerController player) { return 0; } }
public class RecoveryEquipmentProbe {
    static readonly FieldInfo PlayerOnKilledEnemyContextField = typeof(PlayerController).GetField("OnKilledEnemyContext", BindingFlags.NonPublic | BindingFlags.Instance);
    private class PickupState { public int pickupId,ammo; public byte kind = 2; public List<object> extra = new List<object>(); }
    static RecoveryEquipmentProbe Instance;
    void AssertNpcTradeInventoryCapture() {}
    static PickupState CapturePickupStateCore(PickupObject pickup) { return new PickupState { extra = new List<object>(pickup.nativeExtra) }; }
    static int CaptureRecoveryChallengeMode() { return 0; }
    static void EncodeRecoveryInventory(RecoveryInventory inventory) {}
    void ApplyPickupState(PickupObject pickup, PickupState state, bool inventory) {}
    static void ApplyTransformGunSynergyAmmo(Gun gun,int ammo) {}
    void LogBoth(string message) {}
    bool sessionStarted = true, droppingGunSoulIntoPile, shareKeyConsumed, blockDrops;
    int npcShopPurchasing, dropSaves;
    static bool ReadShareKey(bool press) { return false; }
    PickupObject PrivatePickupToShare() { return null; }
    RecoveryEquipmentProbe pickupShareInputLatch { get { return this; } }
    void ConsumePress() {}
    void LogDropBlockThrottled(string reason, PickupObject item) {}
    bool CanBeginLocalEquipmentDrop(PickupObject item, out string reason) { reason = "not ready"; return !blockDrops; }
    void PersistClientRecovery() { dropSaves++; }
    static bool AllowDrop(PickupObject __0) $($prefix.Body.ToString())
    $($members -join "`n")
    static void RestoreGunSoulRecoveryPlayer(PlayerController player, object gunSoul) {}
    bool failActive;
    PickupObject CreateRecoveryItem(RecoveryEquipment saved, PlayerController player) {
        if (saved.state.pickupId == 71) return new ShotPassive { label = "new" };
        if (saved.state.pickupId == 72) return new VolleyPassive { label = "new" };
        if (saved.state.kind == 2) return new DamagePassive { label = "new passive" };
        if (failActive) throw new InvalidDataException("active creation failed");
        return new DamageActive { label = "new active" };
    }
    void ReplaceItems(PlayerController player, RecoveryInventory inventory, object gunSoul = null) {
        $($initial -join "`n")
        try {
            $($swap -join "`n")
            $($mount -join "`n")
        } finally {
            $($finish -join "`n")
        }
    }
    static RecoveryInventory DamageInventory() {
        var inventory = new RecoveryInventory();
        inventory.passives.Add(new RecoveryEquipment { state = new PickupState { kind = 2 } });
        inventory.actives.Add(new RecoveryEquipment { state = new PickupState { kind = 3 } });
        return inventory;
    }
    static string Dispatch(Action<float, bool, HealthHaver> callbacks) {
        var hit = new HealthHaver();
        callbacks?.Invoke(1, true, hit);
        return string.Join(",", hit);
    }
    static void Observe(float amount, bool fatal, HealthHaver target) { target.Add("static"); }
    static void ObserveBound(DamagePassive item, float amount, bool fatal, HealthHaver target) { target.Add("bound:" + item.label); }
    static void ObserveShot(Projectile shot, float chance) { shot.Add("observer"); }
    static void BoundShot(ShotPassive item, Projectile shot, float chance) { shot.Add("bound:" + item.label); }
    public static void ActiveCapacity(bool blockDrops, int slots) {
        var player = new PlayerController();
        var saved = new RecoveryInventory();
        for (int index = 0; index < 2; index++)
            saved.actives.Add(new RecoveryEquipment { state = new PickupState { pickupId = 100 + index, kind = 3 } });
        var probe = new RecoveryEquipmentProbe { blockDrops = blockDrops };
        Instance = probe;
        try {
            int attempts = 0;
            var other = new DamageActive();
            player.equip = incoming => {
                if (AllowDrop(other) == blockDrops) throw new Exception("unrelated active changed");
                if (player.activeItems.Count < slots) return;
                var first = player.activeItems[0];
                for (; attempts < 100;) {
                    attempts++;
                    if (AllowDrop(first)) { player.activeItems.RemoveAt(0); return; }
                }
                if (!AllowDrop(incoming)) throw new Exception("no progress after 100 denied drops");
            };
            bool failed = false;
            try { probe.ReplaceItems(player, saved); }
            catch (InvalidDataException error) when (error.InnerException is InvalidDataException) { failed = true; }
            if (failed != (slots == 1) || attempts != 2 - slots || player.activeItems.Count != slots
                || probe.dropSaves != (blockDrops ? 0 : 2))
                throw new Exception("active eviction: attempts=" + attempts + ", saves=" + probe.dropSaves + ", aborted=" + failed);
            probe.blockDrops = false;
            if (!AllowDrop(player.activeItems[0])) throw new Exception("drop not released after restore");
        } finally { Instance = null; }
    }
    static void ObserveVolley(ProjectileVolleyData volley) { volley.Add("observer"); }
    static void BoundVolley(VolleyPassive item, ProjectileVolleyData volley) { volley.Add("bound:" + item.label); }
    public static void VolleyReplacement() {
        foreach (bool observerFirst in new[] { true, false })
        foreach (bool early in new[] { false, true }) {
            var player = new PlayerController();
            var probe = new RecoveryEquipmentProbe();
            var saved = new RecoveryInventory();
            saved.guns.Add(new RecoveryEquipment { state = new PickupState { pickupId = 12, kind = 1 } });
            var old = new VolleyPassive { label = "old" };
            if (observerFirst) player.stats.AdditionalVolleyModifiers += ObserveVolley;
            old.Pickup(player);
            if (!observerFirst) player.stats.AdditionalVolleyModifiers += ObserveVolley;
            if (early) old.DisableEffect();
            probe.ReplaceItems(player, saved);
            if (!early) old.DisableEffect();
            var plain = player.AllGuns.Single();
            foreach (var volley in new[] { plain.mountedVolley, plain.modifiedVolley })
                if (volley.automatic || string.Join(",", volley) != "observer")
                    throw new Exception("restored gun automatic=" + volley.automatic + ": " + string.Join(",", volley));
            saved.passives.Add(new RecoveryEquipment { state = new PickupState { pickupId = 72 } });
            for (int restore = 0; restore < 2; restore++) {
                probe.ReplaceItems(player, saved);
                var current = player.AllGuns.Single();
                foreach (var volley in new[] { current.mountedVolley, current.modifiedVolley })
                    if (!volley.automatic || string.Join(",", volley) != "observer,new")
                        throw new Exception("re-equipped volley: " + string.Join(",", volley));
            }
        }
    }
    public static void VolleyOwnership() {
        var player = new PlayerController();
        var other = new PlayerController();
        var old = new VolleyPassive { label = "old" };
        var foreign = new VolleyPassive { label = "foreign" };
        var active = new DamageActive { label = "active" };
        old.Pickup(player);
        active.Pickup(player);
        foreign.Pickup(other);
        player.stats.AdditionalVolleyModifiers += foreign.Modify;
        player.stats.AdditionalVolleyModifiers += active.Modify;
        player.stats.AdditionalVolleyModifiers += volley => volley.Add("closure:" + old.label);
        player.stats.AdditionalVolleyModifiers += old.Modify;
        player.stats.AdditionalVolleyModifiers += new VolleyPassive { label = "unlisted", Owner = player }.Modify;
        var method = typeof(RecoveryEquipmentProbe).GetMethod("BoundVolley", BindingFlags.Static | BindingFlags.NonPublic);
        player.stats.AdditionalVolleyModifiers += (Action<ProjectileVolleyData>)method.CreateDelegate(typeof(Action<ProjectileVolleyData>), old);
        var saved = new RecoveryInventory();
        saved.guns.Add(new RecoveryEquipment { state = new PickupState { pickupId = 12, kind = 1 } });
        new RecoveryEquipmentProbe().ReplaceItems(player, saved);
        other.AllGuns = new List<Gun> { new Gun() };
        other.stats.RecalculateStats(other, false, false);
        string calls = string.Join(",", player.AllGuns.Single().modifiedVolley);
        if (calls != "foreign,closure:old,unlisted,bound:old" || other.AllGuns.Single().modifiedVolley.Single() != "foreign")
            throw new Exception("retained volley callbacks: " + calls);
    }
    public static void ShotReplacement() {
        var saved = new RecoveryInventory();
        saved.passives.Add(new RecoveryEquipment { state = new PickupState { pickupId = 71 } });
        foreach (bool observerFirst in new[] { true, false }) {
            var player = new PlayerController();
            if (observerFirst) player.PostProcessProjectile += ObserveShot;
            new ShotPassive { label = "old" }.Pickup(player);
            if (!observerFirst) player.PostProcessProjectile += ObserveShot;
            var probe = new RecoveryEquipmentProbe();
            for (int restore = 0; restore < 2; restore++) {
                probe.ReplaceItems(player, saved);
                string calls = player.Fire();
                if (calls != "observer,new") throw new Exception("one shot after restore: " + calls);
            }
        }
    }
    public static void ShotOwnership() {
        var player = new PlayerController();
        var other = new PlayerController();
        var old = new ShotPassive { label = "old" };
        var active = new DamageActive { label = "active" };
        var foreign = new ShotPassive { label = "foreign" };
        old.Pickup(player);
        active.Pickup(player);
        foreign.Pickup(other);
        player.PostProcessProjectile += foreign.Process;
        player.PostProcessProjectile += active.Process;
        player.PostProcessProjectile += (shot, chance) => shot.Add("closure:" + old.label);
        player.PostProcessProjectile += old.Process;
        player.PostProcessProjectile += new ShotPassive { label = "unlisted", Owner = player }.Process;
        var method = typeof(RecoveryEquipmentProbe).GetMethod("BoundShot", BindingFlags.Static | BindingFlags.NonPublic);
        player.PostProcessProjectile += (Action<Projectile, float>)method.CreateDelegate(typeof(Action<Projectile, float>), old);
        new RecoveryEquipmentProbe().ReplaceItems(player, new RecoveryInventory());
        string calls = player.Fire();
        if (calls != "foreign,closure:old,unlisted,bound:old" || other.Fire() != "foreign")
            throw new Exception("retained projectile callbacks: " + calls);
    }
    public static void DamageReplacement() {
        var player = new PlayerController();
        new DamagePassive { label = "old passive" }.Pickup(player);
        new DamageActive { label = "old active" }.Pickup(player);
        DamageActive.bosses = 7;
        new RecoveryEquipmentProbe().ReplaceItems(player, DamageInventory());
        if (((DamagePassive)player.passiveItems.Single()).label != "new passive" || ((DamageActive)player.activeItems.Single()).label != "new active")
            throw new Exception("equipment not replaced");
        if (DamageActive.bosses != 7) throw new Exception("shared boss count changed during replacement");
        string calls = Dispatch(player.OnAnyEnemyReceivedDamage);
        if (calls != "new passive,new active" || DamageActive.bosses != 8 || player.beforeClear != null)
            throw new Exception("one fatal hit: " + calls + "; bosses=7->" + DamageActive.bosses);
    }
    public static void DamageOwnership() {
        var player = new PlayerController();
        var other = new PlayerController();
        var foreignPassive = new DamagePassive { label = "foreign passive" };
        var foreignActive = new DamageActive { label = "foreign active" };
        foreignPassive.Pickup(other);
        foreignActive.Pickup(other);
        var passive = new DamagePassive { label = "old" };
        var active = new DamageActive { label = "old active" };
        player.OnAnyEnemyReceivedDamage += Observe;
        passive.Pickup(player);
        var method = typeof(RecoveryEquipmentProbe).GetMethod("ObserveBound", BindingFlags.Static | BindingFlags.NonPublic);
        var bound = (Action<float, bool, HealthHaver>)method.CreateDelegate(typeof(Action<float, bool, HealthHaver>), passive);
        if (!bound.Method.IsStatic || !ReferenceEquals(bound.Target, passive)) throw new Exception("expected a closed static callback");
        player.OnAnyEnemyReceivedDamage += bound;
        player.OnAnyEnemyReceivedDamage += foreignPassive.Dead;
        active.Pickup(player);
        player.OnAnyEnemyReceivedDamage += passive.Other;
        player.OnAnyEnemyReceivedDamage += (amount, fatal, hit) => hit.Add("closure:" + passive.label);
        player.OnAnyEnemyReceivedDamage += passive.Dead;
        player.OnAnyEnemyReceivedDamage += new DamagePassive { label = "unlisted", Owner = player }.Dead;
        player.OnAnyEnemyReceivedDamage += foreignActive.KilledBoss;
        player.OnAnyEnemyReceivedDamage += active.KilledBoss;
        player.OnAnyEnemyReceivedDamage += Observe;
        var probe = new RecoveryEquipmentProbe();
        probe.ReplaceItems(player, new RecoveryInventory());
        if (player.passiveItems.Count != 0 || player.activeItems.Count != 0) throw new Exception("old equipment retained");
        const string kept = "static,bound:old,foreign passive,closure:old,unlisted,foreign active,static";
        string actual = Dispatch(player.OnAnyEnemyReceivedDamage);
        if (actual != kept || Dispatch(player.beforeClear) != kept || Dispatch(other.OnAnyEnemyReceivedDamage) != "foreign passive,foreign active")
            throw new Exception("retained damage callbacks: " + actual);
        probe.ReplaceItems(new PlayerController(), new RecoveryInventory());
    }
    public static void KillAndRoomReplacement() {
        foreach (bool observerFirst in new[] { true, false }) {
            var probe = new RecoveryEquipmentProbe();
            var player = new PlayerController();
            var other = new PlayerController();
            var old = new DamagePassive { label = "old" };
            var foreign = new DamagePassive { label = "foreign" };
            foreign.Pickup(other);
            void ObserveEvents() {
                player.OnKilledEnemyContext += foreign.Kill;
                player.OnRoomClearEvent += foreign.Clear;
                player.OnKilledEnemyContext += (owner, hit) => hit.Add("closure:" + old.label);
                player.OnRoomClearEvent += owner => owner.clears.Add("closure:" + old.label);
            }
            if (observerFirst) ObserveEvents();
            old.Pickup(player);
            new PlatinumBulletsItem().Pickup(player);
            new DamageActive { label = "old active" }.Pickup(player);
            player.OnKilledEnemyContext += old.Kill;
            player.OnRoomClearEvent += old.Clear;
            if (!observerFirst) ObserveEvents();
            for (int pass = 0; pass < 2; pass++) {
                probe.ReplaceItems(player, DamageInventory());
                player.CheckEvents("foreign,closure:old,new passive,new active");
            }
            probe.ReplaceItems(player, new RecoveryInventory());
            player.CheckEvents("foreign,closure:old");
            other.CheckEvents("foreign");
        }
    }
    public static void DamagePreparation() {
        var player = new PlayerController();
        var passive = new DamagePassive { label = "old passive" };
        var active = new DamageActive { label = "old active" };
        passive.Pickup(player);
        active.Pickup(player);
        player.PostProcessProjectile += active.Process;
        player.stats.AdditionalVolleyModifiers += active.Modify;
        player.AllGuns = new List<Gun> { new Gun() };
        try {
            new RecoveryEquipmentProbe { failActive = true }.ReplaceItems(player, DamageInventory());
            throw new Exception("active creation failure ignored");
        } catch (InvalidDataException error) when (error.Message == "active creation failed") {}
        player.CheckEvents("old passive,old active");
        player.stats.RecalculateStats(player, false, false);
        if (!ReferenceEquals(player.passiveItems.Single(), passive) || !ReferenceEquals(player.activeItems.Single(), active)
            || player.AllGuns.Single().modifiedVolley.Single() != "old active"
            || Dispatch(player.OnAnyEnemyReceivedDamage) != "old passive,old active" || player.beforeClear != null
            || player.Fire() != "old active")
            throw new Exception("failed preparation changed live equipment or subscriptions");
    }
    static void Mount(RecoveryEquipment saved, PassiveItem clone, bool expected) {
        if (!new RecoveryEquipmentProbe().MountRecoveryItem(clone, saved, new PlayerController()) || clone.SpentAtPickup != expected)
            throw new Exception(clone.GetType().Name + " consumption at Pickup should be " + expected);
    }
    static BepInEx.PluginInfo Register(string guid, Version version) {
        var plugin = new BepInEx.PluginInfo { Instance = new RecoveryEquipmentProbe(), Version = version };
        BepInEx.Bootstrap.Chainloader.PluginInfos[guid] = plugin;
        return plugin;
    }
    static void OneShotControls(PassiveItem spent, Func<PassiveItem> create, string guid, BepInEx.PluginInfo plugin) {
        var owner = spent.Owner;
        var saved = CaptureRecoveryInventory(owner).passives[0];
        if (!saved.state.extra.SequenceEqual(new object[] { true }) || spent.nativeExtra.Count != 0)
            throw new Exception("spent fact not captured independently");
        Mount(saved, new OtherPassive(), false);
        var other = new OtherPassive { gaveMoney = true, hasRevived = true };
        other.Pickup(owner);
        if (CaptureRecoveryInventory(owner).passives.Last().state.extra.Count != 0) throw new Exception("unrelated boolean captured");
        foreach (object[] extra in new[] { new object[0], new object[] { false }, new object[] { 1 }, new object[] { true, 2 } })
            Mount(new RecoveryEquipment { state = new PickupState { extra = extra.ToList() } }, create(), false);
        spent.nativeExtra.Add(42);
        var native = CaptureRecoveryInventory(owner).passives[0];
        if (!native.state.extra.SequenceEqual(new object[] { 42 })) throw new Exception("native extra overwritten");
        Mount(native, create(), false);
        spent.nativeExtra.Clear();
        var version = plugin.Version;
        plugin.Version = new Version(1,0,0,0);
        Mount(saved, create(), false);
        if (CaptureRecoveryInventory(owner).passives[0].state.extra.Count != 0) throw new Exception("wrong version captured");
        plugin.Version = version;
        plugin.Instance = new object();
        Mount(saved, create(), false);
        if (CaptureRecoveryInventory(owner).passives[0].state.extra.Count != 0) throw new Exception("wrong assembly captured");
        BepInEx.Bootstrap.Chainloader.PluginInfos.Remove(guid);
        Mount(saved, create(), false);
        if (CaptureRecoveryInventory(owner).passives[0].state.extra.Count != 0) throw new Exception("missing plugin captured");
    }
    public static void BankerPayment() {
        const string guid = "spapi.etg.bankeritems";
        var plugin = Register(guid, new Version(1,2,6));
        var owner = new PlayerController { Currency = 80 };
        var spent = new BankerItem { gaveMoney = true };
        spent.Pickup(owner);
        new BankerItem().Pickup(owner);
        var saved = CaptureRecoveryInventory(owner);
        for (int index = 0; index < 2; index++) {
            var clone = new BankerItem();
            var restored = new PlayerController();
            new RecoveryEquipmentProbe().MountRecoveryItem(clone, saved.passives[index], restored);
            restored.Currency = saved.currency;
            clone.LateUpdate();
            clone.LateUpdate();
            int expected = index == 0 ? 80 : 200;
            if (restored.Currency != expected || clone.SpentAtPickup != (index == 0))
                throw new Exception("Banker payment: expected " + expected + ", got " + restored.Currency + ", spent at Pickup=" + clone.SpentAtPickup);
        }
        if (saved.passives[1].state.extra.Count != 0) throw new Exception("unpaid heart marked spent");
        OneShotControls(spent, () => new BankerItem(), guid, plugin);
    }
    public static void AngelRevival() {
        const string guid = "Ricky2148.etg.LOLItems";
        var plugin = Register(guid, new Version(3,2,1));
        var owner = new PlayerController();
        var spent = new GuardianAngel();
        spent.Pickup(owner);
        if (!spent.Rebirth()) throw new Exception("fixture failed to consume");
        new GuardianAngel().Pickup(owner);
        var saved = CaptureRecoveryInventory(owner).passives;
        for (int index = 0; index < 2; index++) {
            var clone = new GuardianAngel();
            new RecoveryEquipmentProbe().MountRecoveryItem(clone, saved[index], new PlayerController());
            if (!clone.subscribed) throw new Exception("Pickup subscription skipped");
            bool revived = clone.Rebirth();
            if (revived != (index == 1) || clone.SpentAtPickup != (index == 0) || clone.Rebirth())
                throw new Exception("GuardianAngel spent at Pickup=" + clone.SpentAtPickup + ", revived=" + revived);
            Mount(CaptureRecoveryInventory(clone.Owner).passives[0], new GuardianAngel(), true);
        }
        if (saved[1].state.extra.Count != 0) throw new Exception("unused angel marked spent");
        OneShotControls(spent, () => new GuardianAngel(), guid, plugin);
    }
    static void CheckModifiers(PlayerController owner, string label, params StatModifier[] expected) {
        var live = owner.ownerlessStatModifiers;
        var prior = live.Select(mod => new { mod, mod.statToBoost, mod.modifyType, mod.amount, mod.isMeatBunBuff, mod.ignoredForSaveData }).ToArray();
        var saved = CaptureRecoveryInventory(owner).modifiers;
        if (live != owner.ownerlessStatModifiers || !prior.SequenceEqual(live.Select(mod =>
            new { mod, mod.statToBoost, mod.modifyType, mod.amount, mod.isMeatBunBuff, mod.ignoredForSaveData })))
            throw new Exception(label + ": live modifiers changed");
        if (saved.Count != expected.Length) throw new Exception(label + ": expected " + expected.Length + ", got " + saved.Count);
        for (int index = 0; index < saved.Count; index++) {
            var copy = saved[index];
            var source = expected[index];
            if (copy == source || copy.amount != source.amount || copy.statToBoost != source.statToBoost ||
                copy.modifyType != source.modifyType || copy.isMeatBunBuff != source.isMeatBunBuff)
                throw new Exception(label + ": wrong modifier at " + index);
        }
    }
    public static void FirstPickupReward() {
        const string guid = "creator.etg.lordfortress";
        var plugin = Register(guid, new Version(1,0,3));
        var owner = new PlayerController();
        var original = new LccMod.Chunkan();
        original.Pickup(owner);
        var stored = CaptureRecoveryInventory(owner);
        if (stored.passives.Count != 2 || stored.armor != 2) throw new Exception("first reward missing");
        var restored = new PlayerController();
        var clone = new LccMod.Chunkan();
        var probe = new RecoveryEquipmentProbe();
        probe.MountRecoveryItem(clone, stored.passives[0], restored);
        probe.MountRecoveryItem(new PassiveItem(), stored.passives[1], restored);
        if (restored.passiveItems.Count != 2 || restored.Armor != 0 || !clone.SpentAtPickup)
            throw new Exception("repeat reward: passives=" + restored.passiveItems.Count + ", armor=" + restored.Armor);
        Mount(CaptureRecoveryInventory(restored).passives[0], new LccMod.Chunkan(), true);
        OneShotControls(original, () => new LccMod.Chunkan(), guid, plugin);
    }
    public static void DerivedBonus() {
        var plugin = Register("somebunny.etg.ellerymod", new Version(1,0,2));
        var owner = new PlayerController();
        var permanent = new StatModifier { statToBoost = 4, amount = 3 };
        owner.ownerlessStatModifiers.Add(permanent);
        var item = new DimensionHopper.Goggles();
        item.Pickup(owner);
        item.nativeExtra.Add(42);
        item.Recalculate(2);
        var snapshot = CaptureRecoveryInventory(owner);
        if (!snapshot.passives[0].state.extra.SequenceEqual(new object[] {42})) throw new Exception("native data lost");
        var restored = new PlayerController {ownerlessStatModifiers = snapshot.modifiers};
        var clone = new DimensionHopper.Goggles();
        new RecoveryEquipmentProbe().MountRecoveryItem(clone, snapshot.passives[0], restored);
        clone.Recalculate(2);
        clone.Recalculate(4);
        if (restored.ownerlessStatModifiers.Sum(mod => mod.amount) != 9) throw new Exception("stale Coolness after curse change");
        CheckModifiers(restored, "recalculated", permanent);
        item.Recalculate(4);
        CheckModifiers(owner, "replaced", permanent);
        item.Owner = restored;
        CheckModifiers(owner, "other owner", permanent, item.Coolness);
        item.Owner = owner;
        plugin.Version = new Version(1,0,3);
        CheckModifiers(owner, "other version", permanent, item.Coolness);
    }
    public static void CompanionModifiers() {
        const string guid = "notsoai.etg.gunrev";
        foreach (var module in new EnergyCell.EnergyModuleCompanionBehaviour[] {
            new EnergyCell.EnergyModuleCompanionBehaviour(), new EnergyCell.MoxModuleCompanionBehaviour()
        }) {
            var plugin = Register(guid, new Version(0,1,0));
            var owner = new PlayerController();
            var other = new PlayerController();
            var item = new CompanionItem();
            item.Pickup(owner);
            var permanent = new StatModifier { statToBoost = 1, modifyType = 1, amount = 2f };
            owner.ownerlessStatModifiers.Add(permanent);
            module.Bind(owner);
            module.Charge();
            var all = owner.ownerlessStatModifiers.ToArray();
            CheckModifiers(owner, "missing companion", all);
            item.ExtantCompanion = new GameObject { component = module };
            item.Owner = other;
            CheckModifiers(owner, "foreign companion item", all);
            item.Owner = owner;
            module.Bind(other);
            CheckModifiers(owner, "foreign companion controller", all);
            module.Bind(owner);
            plugin.Version = new Version(0,1,1);
            CheckModifiers(owner, "unsupported companion version", all);
            plugin.Version = new Version(0,1,0);
            plugin.Instance = new object();
            CheckModifiers(owner, "foreign companion assembly", all);
            plugin.Instance = new RecoveryEquipmentProbe();
            module.Discharge();
            CheckModifiers(owner, "discharged", permanent);
            owner.ownerlessStatModifiers.AddRange(all.Skip(1));
            CheckModifiers(owner, "inactive companion references", all);
            owner.ownerlessStatModifiers.RemoveRange(1, all.Length - 1);
            module.Charge();
            CheckModifiers(owner, "charged " + module.GetType().Name, permanent);
            permanent.amount = 3f;
            item.nativeExtra.Add(42);
            CheckModifiers(owner, "exact companion references with native data", permanent);
            var snapshot = CaptureRecoveryInventory(owner);
            if (!snapshot.passives.Single().state.extra.SequenceEqual(new object[] { 42 }))
                throw new Exception("companion native data lost");
            var restored = new PlayerController { ownerlessStatModifiers = snapshot.modifiers };
            var fresh = new EnergyCell.EnergyModuleCompanionBehaviour();
            fresh.Bind(restored);
            fresh.Charge();
            fresh.Discharge();
            CheckModifiers(restored, "discharge after recovery", permanent);
        }
        BepInEx.Bootstrap.Chainloader.PluginInfos.Remove(guid);
    }
    public static void GunAffixModifiers() {
        const string guid = "notsoai.etg.gunrev";
        var plugin = Register(guid, new Version(0,1,0));
        var owner = new PlayerController { AllGuns = new List<Gun>() };
        var other = new PlayerController();
        var behaviour = new GunAffixBehaviour { player = owner };
        var gun = new Gun { CurrentOwner = owner, attached = behaviour };
        owner.AllGuns.Add(gun);
        owner.CurrentGun = gun;
        var permanent = new StatModifier { statToBoost = 1, modifyType = 1, amount = 1.1f };
        owner.ownerlessStatModifiers.Add(permanent);
        behaviour.CurrentAffixes.Add(new GunAffixBehaviour.Affix());
        behaviour.SetEquipped(true);
        CheckModifiers(owner, "non-stat affix only", permanent);
        behaviour.SetEquipped(false);
        behaviour.CurrentAffixes.Add(new GunAffixBehaviour.Affix { StatModifiers = new List<StatModifier> {
            new StatModifier { statToBoost = 1, modifyType = 1, amount = 1.1f }
        } });
        behaviour.CurrentAffixes.Add(new GunAffixBehaviour.Affix { StatModifiers = new List<StatModifier> {
            new StatModifier { statToBoost = 2, modifyType = 1, amount = .8f },
            new StatModifier { statToBoost = 26, modifyType = 0, amount = .2f }
        } });
        behaviour.SetEquipped(true);
        var all = owner.ownerlessStatModifiers.ToArray();
        gun.CurrentOwner = other;
        CheckModifiers(owner, "foreign gun", all);
        gun.CurrentOwner = owner;
        behaviour.player = other;
        CheckModifiers(owner, "foreign affix player", all);
        behaviour.player = owner;
        plugin.Version = new Version(0,1,1);
        CheckModifiers(owner, "unsupported affix version", all);
        plugin.Version = new Version(0,1,0);
        plugin.Instance = new object();
        CheckModifiers(owner, "foreign affix assembly", all);
        plugin.Instance = new RecoveryEquipmentProbe();
        behaviour.SetEquipped(false);
        owner.ownerlessStatModifiers.AddRange(all.Skip(1));
        CheckModifiers(owner, "inactive affix references", all);
        owner.ownerlessStatModifiers.RemoveRange(1, all.Length - 1);
        behaviour.SetEquipped(true);
        CheckModifiers(owner, "held gun mixed affixes", permanent);
        permanent.amount = 1.3f;
        gun.nativeExtra.Add(2f);
        CheckModifiers(owner, "exact affix references with native data", permanent);
        var snapshot = CaptureRecoveryInventory(owner);
        if (snapshot.selectedGun != 0 || !snapshot.guns.Single().state.extra.SequenceEqual(new object[] { 2f }))
            throw new Exception("affixes changed selected gun or native data");
        var restored = new PlayerController { ownerlessStatModifiers = snapshot.modifiers };
        var fresh = new GunAffixBehaviour { player = restored, CurrentAffixes = behaviour.CurrentAffixes };
        fresh.SetEquipped(true);
        fresh.SetEquipped(false);
        CheckModifiers(restored, "switch after recovery", permanent);
        owner.CurrentGun = new Gun { CurrentOwner = owner };
        owner.AllGuns.Add(owner.CurrentGun);
        behaviour.SetEquipped(false);
        CheckModifiers(owner, "switched away", permanent);
        BepInEx.Bootstrap.Chainloader.PluginInfos.Remove(guid);
    }
    public static void KillStreak() {
        const string guid="Lynceus.etg.Minstrel";
        var plugin=Register(guid,new Version(1,2,0));
        var owner=new PlayerController();
        var first=new Minstrel.Neumetronome(); var second=new Minstrel.Neumetronome();
        first.Pickup(owner); second.Pickup(owner); first.Kill(); first.Kill(); second.Kill();
        var records=CaptureRecoveryInventory(owner).passives;
        var clone=new Minstrel.Neumetronome(); var other=new Minstrel.Neumetronome();
        Mount(records[0],clone,false); Mount(records[1],other,false);
        if(clone.AtPickup!=2 || other.AtPickup!=1) throw new Exception("counts at Pickup: "+clone.AtPickup+"/"+other.AtPickup);
        var unrelated=new OtherPassive(); Mount(records[0],unrelated,false);
        if(unrelated.Kills!=0) throw new Exception("streak applied to unrelated passive");
        clone.Kill(); if(clone.Kills!=3) throw new Exception("did not continue streak");
        clone.Break(); if(CaptureRecoveryInventory(clone.Owner).passives[0].state.extra.Count!=0) throw new Exception("reset persisted");
        first.nativeExtra.Add(17);
        var native=CaptureRecoveryInventory(owner).passives[0];
        var unmarked=new Minstrel.Neumetronome(); Mount(native,unmarked,false);
        if(unmarked.Kills!=0 || !native.state.extra.SequenceEqual(new object[]{17})) throw new Exception("opaque native count");
        plugin.Version=new Version(1,3,0);
        var wrong=new Minstrel.Neumetronome(); Mount(records[0],wrong,false);
        if(wrong.Kills!=0 || CaptureRecoveryInventory(owner).passives[1].state.extra.Count!=0) throw new Exception("unsupported version");
        BepInEx.Bootstrap.Chainloader.PluginInfos.Remove(guid);
    }
    public static void GunGrowth() {
        const string guid="spapi.etg.cutcharactersreborn";
        var plugin=Register(guid,new Version(1,1,4));
        var owner=new PlayerController { AllGuns=new List<Gun>() };
        var gun=owner.AddGunToInventory(new Gun(),false);
        var source=(ReturnUnusedCharacters.Characters.Lamey.Items.DotZipCarbine)gun.attached;
        source.Grow(); source.Grow();
        var permanent=new StatModifier { statToBoost=9,amount=source.stats };
        owner.ownerlessStatModifiers.Add(permanent);
        CheckModifiers(owner,"capacity copies",permanent);
        var record=CaptureRecoveryInventory(owner).guns[0];
        foreach(bool delayed in new[]{false,true}) {
            var receiver=new PlayerController { AllGuns=new List<Gun>(),delayed=delayed };
            var clone=new RecoveryEquipmentProbe().MountRecoveryGun(record,receiver);
            var behavior=(ReturnUnusedCharacters.Characters.Lamey.Items.DotZipCarbine)clone.attached;
            if(delayed) behavior.Attach(receiver);
            if(behavior.stats!=source.stats || receiver.ownerlessStatModifiers.Count!=2 || receiver.ownerlessStatModifiers.Any(mod=>mod.amount!=source.stats) || clone.deserialized.Count!=0)
                throw new Exception("growth and both bound modifiers must survive mounting");
            behavior.Grow(); if(behavior.stats<=source.stats || receiver.ownerlessStatModifiers.Any(mod=>mod.amount!=behavior.stats)) throw new Exception("growth continuation");
            behavior.Drop(receiver); if(receiver.ownerlessStatModifiers.Count!=0) throw new Exception("growth orphaned after drop");
        }
        var legacy=new RecoveryEquipment { state=new PickupState {kind=1} };
        var fresh=new RecoveryEquipmentProbe().MountRecoveryGun(legacy,new PlayerController { AllGuns=new List<Gun>() });
        if(fresh.deserialized.Count!=0 || fresh.CurrentOwner.ownerlessStatModifiers.Any(mod=>mod.amount!=1f)) throw new Exception("invented old gun growth");
        gun.nativeExtra.Add(2f);
        var native=CaptureRecoveryInventory(owner);
        var old=new RecoveryEquipmentProbe().MountRecoveryGun(native.guns[0],new PlayerController { AllGuns=new List<Gun>() });
        if(native.modifiers.Count!=3 || !old.deserialized.SequenceEqual(new object[]{2f}) || old.CurrentOwner.ownerlessStatModifiers[0].amount!=1f)
            throw new Exception("native gun data consumed");
        gun.nativeExtra.Clear(); gun.CurrentOwner=new PlayerController();
        if(CaptureRecoveryInventory(owner).modifiers.Count!=3) throw new Exception("foreign gun");
        gun.CurrentOwner=owner; plugin.Version=new Version(1,1,5);
        if(CaptureRecoveryInventory(owner).modifiers.Count!=3) throw new Exception("wrong version");
        BepInEx.Bootstrap.Chainloader.PluginInfos.Remove(guid);
    }
    public static void PlayerBuff() {
        const string guid="milz.etg.loopthegungeon";
        var plugin=Register(guid,new Version(1,1,5));
        var rage=new HellRage.HellRageOnCombat(); var player=new PlayerController { attached=rage };
        var buff=new StatModifier { amount=2 }; var permanent=new StatModifier { amount=2 };
        player.ownerlessStatModifiers.AddRange(new[]{buff,permanent});
        rage.Bind(player,buff,true); CheckModifiers(player,"active player buff",permanent);
        rage.Bind(player,buff,false); CheckModifiers(player,"expired buff",buff,permanent);
        rage.Bind(new PlayerController(),buff,true); CheckModifiers(player,"foreign owner",buff,permanent);
        rage.Bind(player,buff,true); plugin.Version=new Version(1,1,6); CheckModifiers(player,"other version",buff,permanent);
        plugin.Version=new Version(1,1,5); plugin.Instance=new object(); CheckModifiers(player,"other assembly",buff,permanent);
        BepInEx.Bootstrap.Chainloader.PluginInfos.Remove(guid); CheckModifiers(player,"missing plugin",buff,permanent);
    }
    public static void BankerModifier() {
        var plugin = Register("spapi.etg.bankeritems", new Version(1,2,6));
        var owner = new PlayerController();
        var heart = new BankerItem();
        heart.Pickup(owner);
        var permanent = new StatModifier { statToBoost = 3 };
        owner.ownerlessStatModifiers.Add(permanent);
        owner.ownerlessStatModifiers.Add(new StatModifier { ignoredForSaveData = true });
        var saved = CaptureRecoveryInventory(owner);
        var restored = new PlayerController { ownerlessStatModifiers = saved.modifiers.ToList() };
        var clone = new BankerItem();
        new RecoveryEquipmentProbe().MountRecoveryItem(clone, saved.passives[0], restored);
        clone.DisableEffect();
        if (restored.ownerlessStatModifiers.Count != 1 || restored.ownerlessStatModifiers.Contains(clone.mod))
            throw new Exception("Banker after DisableEffect: expected 1 permanent, got " + restored.ownerlessStatModifiers.Count);
        restored.passiveItems.Clear();
        new BankerItem().Pickup(restored);
        CheckModifiers(restored, "next checkpoint", restored.ownerlessStatModifiers[0]);
        CheckModifiers(owner, "same value", permanent);
        permanent.amount = 2;
        heart.gaveMoney = true;
        heart.nativeExtra.Add(42);
        CheckModifiers(owner, "paid, native extra", permanent);
        var temporary = heart.mod;
        heart.mod = null;
        CheckModifiers(owner, "no reference", temporary, permanent);
        heart.mod = temporary;
        heart.Owner = new PlayerController();
        CheckModifiers(owner, "another player", temporary, permanent);
        heart.Owner = owner;
        heart.PreventSaveSerialization = true;
        CheckModifiers(owner, "not saved", temporary, permanent);
        heart.PreventSaveSerialization = false;
        plugin.Version = new Version(1,2,7);
        CheckModifiers(owner, "other version", temporary, permanent);
        plugin.Version = new Version(1,2,6);
        plugin.Instance = new object();
        CheckModifiers(owner, "other assembly", temporary, permanent);
        plugin.Instance = new RecoveryEquipmentProbe();
        owner.passiveItems.Clear();
        new OtherPassive { mod = temporary }.Pickup(owner);
        CheckModifiers(owner, "unheld and unrelated", temporary, permanent);
    }
    public static void TimedModifiers() {
        const string guid = "qaday.etg.blammcocatalogue";
        var plugin = Register(guid, new Version(2,2,3));
        var owner = new PlayerController();
        var soda = new Bonk_Soda();
        var steak = new Buffalo_Steak();
        soda.StartEffect(owner);
        steak.StartEffect(owner);
        var six = owner.ownerlessStatModifiers.ToArray();
        CheckModifiers(owner, "not held", six);
        owner.activeItems.AddRange(new PlayerItem[] { soda, steak });
        CheckModifiers(owner, "Bonk and Buffalo six active fields");
        soda.PreventSaveSerialization = true;
        CheckModifiers(owner, "unsaved soda", six[0], six[1]);
        soda.PreventSaveSerialization = false;
        steak.PreventSaveSerialization = true;
        CheckModifiers(owner, "unsaved steak", six.Skip(2).ToArray());
        steak.PreventSaveSerialization = false;
        soda.LastOwner = steak.LastOwner = new PlayerController();
        CheckModifiers(owner, "other owner", six);
        soda.LastOwner = steak.LastOwner = owner;
        plugin.Version = new Version(2,2,1);
        CheckModifiers(owner, "other version", six);
        plugin.Version = new Version(2,2,3);
        plugin.Instance = new object();
        CheckModifiers(owner, "other assembly", six);
        BepInEx.Bootstrap.Chainloader.PluginInfos.Remove(guid);
        CheckModifiers(owner, "no matching plugin", six);
        Register(guid, new Version(2,2,3));
        var other = new OtherActive { LastOwner = owner };
        owner.activeItems.Add(other);
        var permanent = six.Select(mod => new StatModifier { amount = mod.amount, statToBoost = mod.statToBoost, modifyType = mod.modifyType }).ToList();
        permanent.Add(other.Bonus);
        permanent.Add(new StatModifier { modifyType = 1, amount = .65f });
        permanent.Add(new StatModifier { statToBoost = 10, modifyType = 1, amount = .8f });
        permanent.Add(new StatModifier { statToBoost = 1, modifyType = 1, amount = 1.2f });
        owner.ownerlessStatModifiers.AddRange(permanent);
        CheckModifiers(owner, "same values and unrelated effects", permanent.ToArray());
        foreach (var mod in permanent.Take(6)) mod.amount += 3;
        CheckModifiers(owner, "exact references", permanent.ToArray());
        soda.EndEffect();
        steak.EndEffect();
        owner.ownerlessStatModifiers.AddRange(six);
        CheckModifiers(owner, "expired references", permanent.Concat(six).ToArray());
        var second = new Bonk_Soda();
        second.StartEffect(owner);
        owner.activeItems.Add(second);
        CheckModifiers(owner, "same type, only second active", permanent.Concat(six).ToArray());
        Register("spapi.etg.bankeritems", new Version(1,2,6));
        new BankerItem().Pickup(owner);
        Register("spapi.etg.lichitems", new Version(1,0,11));
        var book = new LichsBookItem();
        var zone = new LichsBook();
        var bonus = new StatModifier { amount = -1000 };
        book.Place(zone);
        zone.Enter(owner, bonus);
        owner.activeItems.Add(book);
        owner.ownerlessStatModifiers.Add(bonus);
        CheckModifiers(owner, "soda, heart and book coexist", permanent.Concat(six).ToArray());
    }
    public static void CultPassives() {
        var plugin = new BepInEx.PluginInfo { Instance = new RecoveryEquipmentProbe(), Version = new Version(1,1,1) };
        BepInEx.Bootstrap.Chainloader.PluginInfos.Add("Ricky2148.etg.GungeonCOTL", plugin);
        var owner = new PlayerController();
        var revive = new CrownUpgradeResurrection();
        revive.Consume();
        owner.passiveItems.AddRange(new PassiveItem[] { new DoctrineOfSin { ChestSpawned = true }, revive,
            new DoctrineOfSin(), new CrownUpgradeResurrection(), new PassiveItem(),
            new DoctrineOfSin { ChestSpawned = true, nativeExtra = { 42 } } });
        var saved = CaptureRecoveryInventory(owner).passives;
        Mount(saved[0], new DoctrineOfSin(), true);
        Mount(saved[1], new CrownUpgradeResurrection(), true);
        Mount(saved[2], new DoctrineOfSin(), false);
        Mount(saved[3], new CrownUpgradeResurrection(), false);
        if (saved[4].state.extra.Count != 0) throw new Exception("unrelated passive modified");
        if (saved[5].state.extra.Count != 1 || !42.Equals(saved[5].state.extra[0])) throw new Exception("native state modified");
        var legacy = new RecoveryEquipment { state = new PickupState() };
        Mount(legacy, new DoctrineOfSin(), false);
        legacy.state.extra.Add(1);
        Mount(legacy, new CrownUpgradeResurrection(), false);
        legacy.state.extra.Clear();
        legacy.state.extra.Add(false);
        Mount(legacy, new DoctrineOfSin(), false);
        plugin.Version = new Version(1,1,2);
        Mount(saved[0], new DoctrineOfSin(), false);
        if (CaptureRecoveryInventory(owner).passives[1].state.extra.Count != 0) throw new Exception("other version modified");
        plugin.Version = new Version(1,1,1);
        plugin.Instance = new object();
        Mount(saved[0], new DoctrineOfSin(), false);
        BepInEx.Bootstrap.Chainloader.PluginInfos.Clear();
        Mount(saved[1], new CrownUpgradeResurrection(), false);
    }
    public static void BookZone() {
        var plugin = new BepInEx.PluginInfo { Instance = new RecoveryEquipmentProbe(), Version = new Version(1,0,11) };
        BepInEx.Bootstrap.Chainloader.PluginInfos.Add("spapi.etg.lichitems", plugin);
        var book = new LichsBookItem();
        var zone = new LichsBook();
        var temporary = new StatModifier { amount = -1000 };
        var permanent = new StatModifier { amount = -1000 };
        var owner = new PlayerController {
            activeItems = new List<PlayerItem> { book }, CurrentItem = book,
            ownerlessStatModifiers = new List<StatModifier> { temporary, permanent, new StatModifier { ignoredForSaveData = true } }
        };
        if (CaptureRecoveryInventory(owner).modifiers.Count != 2) throw new Exception("inactive book filtered a modifier");
        book.Place(zone);
        zone.Enter(new PlayerController(), permanent);
        if (CaptureRecoveryInventory(owner).modifiers.Count != 2) throw new Exception("another player's zone applied");
        zone.Enter(owner, temporary);
        var saved = CaptureRecoveryInventory(owner);
        if (saved.modifiers.Count != 1 || saved.modifiers[0].amount != -1000 || saved.selectedItem != 0 || saved.actives.Count != 1)
            throw new Exception("expected only the permanent reload modifier in the checkpoint");
        if (temporary.ignoredForSaveData || owner.ownerlessStatModifiers.Count != 3) throw new Exception("live zone mutated");
        permanent.amount = 12;
        if (CaptureRecoveryInventory(owner).modifiers[0].amount != 12) throw new Exception("wrong modifier retained");
        plugin.Version = new Version(1,0,12);
        if (CaptureRecoveryInventory(owner).modifiers.Count != 2) throw new Exception("other book version modified");
        plugin.Version = new Version(1,0,11);
        zone.Exit(owner);
        if (CaptureRecoveryInventory(owner).modifiers.Count != 2) throw new Exception("stale zone applied");
        zone.Enter(owner, temporary);
        book.Place(null);
        if (CaptureRecoveryInventory(owner).modifiers.Count != 2) throw new Exception("missing book component filtered a modifier");
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/nowarn:0649'
[RecoveryEquipmentProbe]::CultPassives()
'PASS recovery passive one-shots: capture, pre-Pickup restore, unspent, legacy, unrelated, version and plugin identity'
[RecoveryEquipmentProbe]::BookZone()
'PASS recovery book zone: held item, exact player and modifier, same value, inactive, expired, native exclusions and version'
$failed = @()
foreach ($slots in 1,2) {
    foreach ($denied in $true,$false) {
        $scenario = "ActiveCapacity slots=$slots denied=$denied"
        try {
            [RecoveryEquipmentProbe]::ActiveCapacity($denied, $slots)
            "PASS recovery $scenario"
        } catch {
            $failed += $scenario
            "FAIL recovery ${scenario}: $($_.Exception.GetBaseException().Message)"
        }
    }
}
foreach ($case in 'BankerPayment','AngelRevival','BankerModifier','TimedModifiers','KillStreak','GunGrowth','PlayerBuff',
    'FirstPickupReward','DerivedBonus','CompanionModifiers','GunAffixModifiers','DamageReplacement','DamageOwnership','DamagePreparation',
    'ShotReplacement','ShotOwnership','VolleyReplacement','VolleyOwnership','KillAndRoomReplacement') {
    try {
        [RecoveryEquipmentProbe]::$case()
        "PASS recovery $case"
    } catch {
        $failed += $case
        "FAIL recovery ${case}: $($_.Exception.GetBaseException().Message)"
    }
}
if ($failed.Count) { throw "Failed recovery cases: $($failed -join ', ')" }
