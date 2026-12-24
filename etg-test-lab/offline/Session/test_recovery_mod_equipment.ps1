#requires -Version 7.0
param([string]$SourceRoot = (Join-Path $PSScriptRoot '../../..'))
$ErrorActionPreference = 'Stop'
. (Join-Path $SourceRoot 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceFiles (Join-Path $SourceRoot 'src/Session/EtgMultiplayerRecoveryState.cs')
$names = 'RecoveryEquipment','RecoveryInventory','CaptureRecoveryEquipment','CaptureRecoveryInventory',
    'MatchesRecoveryPlugin','CultOneShotField','LichBookZoneModifier','RequireRecovery','RecoveryItemMounted','MountRecoveryItem'
$members = $index.Compilation.SyntaxTrees[0].GetRoot().DescendantNodes() | Where-Object {
    $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
    $_.Parent.Identifier.ValueText -eq 'EtgMultiplayerPlugin' -and $_.Identifier.ValueText -in $names
} | ForEach-Object ToString
$code = @"
using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using GungeonCOTL.passive_items;
using LichItems;
namespace UnityEngine { static class Object { public static void Destroy(object instance) {} } }
namespace BepInEx {
    class PluginInfo { public object Instance; public PluginInfo Metadata { get { return this; } } public Version Version; }
    namespace Bootstrap { static class Chainloader { public static Dictionary<string, PluginInfo> PluginInfos = new Dictionary<string, PluginInfo>(); } }
}
class PickupObject {
    public bool PreventSaveSerialization;
    public object gameObject;
    public List<object> nativeExtra = new List<object>();
    public virtual void Pickup(PlayerController player) {}
}
class PassiveItem : PickupObject {
    public bool SpentAtPickup;
    public override void Pickup(PlayerController player) { player.passiveItems.Add(this); }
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
class Gun : PickupObject { public List<int> DuctTapeMergedGunIDs; }
class PlayerItem : PickupObject {}
class GameObject {
    public object component;
    public object GetComponent(Type type) { return type.IsInstanceOfType(component) ? component : null; }
}
namespace LichItems {
    class LichsBookItem : PlayerItem {
        private GameObject m_instanceBook;
        public void Place(LichsBook zone) { m_instanceBook = new GameObject { component = zone }; }
    }
    class LichsBook {
        private readonly Dictionary<PlayerController,StatModifier> statModifiers = new Dictionary<PlayerController,StatModifier>();
        public void Enter(PlayerController player, StatModifier bonus) { statModifiers.Add(player, bonus); }
        public void Exit(PlayerController player) { statModifiers.Remove(player); }
    }
}
class Bloodthirst {}
class StatModifier { public int statToBoost, modifyType; public bool ignoredForSaveData, isMeatBunBuff; public float amount; }
class PlayerController {
    public PlayerController inventory, healthHaver, carriedConsumables;
    public int characterIdentity, MasteryTokensCollectedThisRun, KeyBullets, Currency, Blanks, ResourcefulRatKeys, spiceCount;
    public bool IsUsingAlternateCostume, CharacterUsesRandomGuns, HasTakenDamageThisRun, HasFiredNonStartingGun, IsTemporaryEeveeForUnlock;
    public float Armor;
    public Gun CurrentGun;
    public PlayerItem CurrentItem;
    public List<StatModifier> ownerlessStatModifiers;
    public List<Gun> AllGuns;
    public List<PassiveItem> passiveItems = new List<PassiveItem>();
    public List<PlayerItem> activeItems;
    public PlayerController() { inventory = healthHaver = carriedConsumables = this; }
    public float GetCurrentHealth() { return 1; }
    public object GetComponent<T>() { return null; }
}
static class NpcOxHeldItemRecovery { public static byte Capture(PlayerController player) { return 0; } }
public class RecoveryEquipmentProbe {
    private class PickupState { public int pickupId; public byte kind = 2; public List<object> extra = new List<object>(); }
    static RecoveryEquipmentProbe Instance;
    void AssertNpcTradeInventoryCapture() {}
    static PickupState CapturePickupStateCore(PickupObject pickup) { return new PickupState { extra = new List<object>(pickup.nativeExtra) }; }
    static int CaptureRecoveryChallengeMode() { return 0; }
    static void EncodeRecoveryInventory(RecoveryInventory inventory) {}
    void ApplyPickupState(PickupObject pickup, PickupState state, bool inventory) {}
    void LogBoth(string message) {}
    $($members -join "`n")
    static void Mount(RecoveryEquipment saved, PassiveItem clone, bool expected) {
        if (!new RecoveryEquipmentProbe().MountRecoveryItem(clone, saved, new PlayerController()) || clone.SpentAtPickup != expected)
            throw new Exception(clone.GetType().Name + " consumption at Pickup should be " + expected);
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
