using System;
using System.Collections.Generic;

namespace UnityEngine
{
    public static class Mathf
    {
        public static float Max(float left, float right) { return Math.Max(left, right); }
    }
}

public class PickupObject
{
    public int PickupObjectId;
    public string name;
}

public class PassiveItem : PickupObject { }

public class BlankModificationItem : PassiveItem
{
    public bool MakeBlankDealDamage;
    public bool BlankReflectsEnemyBullets;
    public float BlankDamage;
    public float BlankDamageRadius;
    public float BlankForceMultiplier = 1f;
    public float BlankStunTime;
    public float BlankFireChance, BlankPoisonChance, BlankFreezeChance;
}

public class PlayerController
{
    public List<PassiveItem> passiveItems = new List<PassiveItem>();
}

public class PickupObjectDatabase
{
    private static readonly Dictionary<int, PickupObject> items = new Dictionary<int, PickupObject>();

    public static PickupObject GetById(int id)
    {
        PickupObject item;
        return items.TryGetValue(id, out item) ? item : null;
    }

    public static void Add(PickupObject item)
    {
        items[item.PickupObjectId] = item;
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int checks, failures;

        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition)
            {
                failures++;
                Console.WriteLine("FAIL " + name);
            }
        }

        private static BlankModificationItem Modifier(int id, string name, float force = 1f,
            bool damage = false, float blankDamage = 0f, float radius = 25f)
        {
            return new BlankModificationItem
            {
                PickupObjectId = id,
                name = name,
                BlankForceMultiplier = force,
                MakeBlankDealDamage = damage,
                BlankDamage = blankDamage,
                BlankDamageRadius = radius
            };
        }

        private static uint RevisionFor(params int[] ids)
        {
            uint revision = 2166136261u;
            for (int index = 0; index < ids.Length; index++)
                revision = (revision ^ (uint)ids[index]) * 16777619u;
            return revision;
        }

        public static int Main()
        {
            Check(BlankCapabilitySlots == 255, "capability slots use full byte count");
            BlankModificationItem forceFive = Modifier(322, "Magnet Ammolet", 5f);
            forceFive.BlankStunTime = 3f;
            BlankModificationItem statusTriple = Modifier(325, "Chaos Ammolet");
            statusTriple.BlankFireChance = 0.5f;
            statusTriple.BlankPoisonChance = 0.5f;
            statusTriple.BlankFreezeChance = 0.5f;
            statusTriple.BlankStunTime = 1f;
            BlankModificationItem poison = Modifier(342, "Uranium Ammolet", radius: 30f);
            poison.BlankPoisonChance = 0.5f;
            poison.BlankStunTime = 1f;
            BlankModificationItem fire = Modifier(343, "Copper Ammolet");
            fire.BlankFireChance = 0.5f;
            fire.BlankStunTime = 1f;
            BlankModificationItem freeze = Modifier(344, "Frost Ammolet");
            freeze.BlankFreezeChance = 0.5f;
            freeze.BlankStunTime = 1f;
            BlankModificationItem damage = Modifier(321, "Gold Ammolet", damage: true, blankDamage: 50f, radius: 25f);
            damage.BlankStunTime = 1f;
            PickupObjectDatabase.Add(forceFive);
            PickupObjectDatabase.Add(statusTriple);
            PickupObjectDatabase.Add(poison);
            PickupObjectDatabase.Add(fire);
            PickupObjectDatabase.Add(freeze);
            PickupObjectDatabase.Add(damage);

            PlayerController player = new PlayerController();
            player.passiveItems.Add(forceFive);
            player.passiveItems.Add(new PassiveItem { PickupObjectId = 999, name = "Not a blank modifier" });
            player.passiveItems.Add(statusTriple);
            player.passiveItems.Add(forceFive);
            player.passiveItems.Add(poison);
            player.passiveItems.Add(fire);
            player.passiveItems.Add(freeze);
            player.passiveItems.Add(damage);
            uint revision;
            int[] collected = CollectBlankCapabilityIds(player, out revision);
            int[] expected = { 322, 325, 322, 342, 343, 344, 321 };
            Check(collected.Length == expected.Length, "collect includes every blank modifier only");
            bool sameOrder = collected.Length == expected.Length;
            for (int index = 0; sameOrder && index < expected.Length; index++)
                sameOrder &= collected[index] == expected[index];
            Check(sameOrder, "collect preserves inventory order and duplicate pickup ids");
            Check(revision == RevisionFor(expected), "revision reflects ordered duplicate ids");

            int rejected;
            freeze.BlankReflectsEnemyBullets = true;
            BlankEffectSpec spec = ResolveBlankCapability(revision, collected, 2, out rejected);
            Check(spec.reflectsEnemyBullets, "reflection derives from named items");
            Check(!ResolveBlankCapability(revision, new[] { 322 }, 2, out rejected).reflectsEnemyBullets,
                "ordinary modifier does not reflect");
            Check(spec != null && rejected == 0 && spec.itemCount == expected.Length,
                "resolve preserves each repeated item entry");
            Check(spec != null && spec.items.Count == expected.Length
                && ReferenceEquals(spec.items[0], forceFive) && ReferenceEquals(spec.items[1], statusTriple)
                && ReferenceEquals(spec.items[2], forceFive) && ReferenceEquals(spec.items[3], poison)
                && ReferenceEquals(spec.items[4], fire) && ReferenceEquals(spec.items[5], freeze)
                && ReferenceEquals(spec.items[6], damage),
                "resolved item references follow received id order");
            Check(spec != null && spec.forceMultiplier == 25f, "force multipliers use native product");
            Check(spec != null && spec.damage == 50f && spec.damageRadius == 25f,
                "existing damage aggregation is preserved");
            Check(spec != null && spec.items.Count > 0 && spec.sourceSlot == 2 && spec.capabilityRevision == revision,
                "modifier profile retains its source slot and revision");

            BlankEffectSpec repeatedDamage = ResolveBlankCapability(0, new int[] { 321, 321 }, 1, out rejected);
            Check(repeatedDamage != null && rejected == 0 && repeatedDamage.itemCount == 2
                && repeatedDamage.items.Count == 2 && ReferenceEquals(repeatedDamage.items[0], damage)
                && ReferenceEquals(repeatedDamage.items[1], damage), "duplicate damage modifiers remain distinct entries");
            Check(repeatedDamage != null && repeatedDamage.damage == 100f && repeatedDamage.damageRadius == 25f,
                "duplicate damage aggregation remains additive");

            BlankModificationItem zeroDamage = Modifier(390, "Zero Damage Modifier", damage: true, radius: 30f);
            PickupObjectDatabase.Add(zeroDamage);
            BlankEffectSpec zeroDamageSpec = ResolveBlankCapability(0, new int[] { 390 }, 1, out rejected);
            Check(zeroDamageSpec != null && zeroDamageSpec.damage == 0f && zeroDamageSpec.damageRadius == 30f
                && zeroDamageSpec.items.Count == 1, "blank damage flag contributes radius even when authored damage is zero");
            BlankEffectSpec expandedDamage = ResolveBlankCapability(0, new int[] { 321, 390 }, 1, out rejected);
            Check(expandedDamage != null && expandedDamage.damage == 50f && expandedDamage.damageRadius == 30f,
                "zero damage modifier expands combined damage radius");
            BlankModificationItem disabledDamage = Modifier(391, "Disabled Damage Modifier", blankDamage: 90f, radius: 40f);
            PickupObjectDatabase.Add(disabledDamage);
            BlankEffectSpec disabledDamageSpec = ResolveBlankCapability(0, new int[] { 321, 391 }, 1, out rejected);
            Check(disabledDamageSpec != null && disabledDamageSpec.damage == 50f && disabledDamageSpec.damageRadius == 25f
                && disabledDamageSpec.items.Count == 2 && ReferenceEquals(disabledDamageSpec.items[1], disabledDamage),
                "disabled blank damage flag excludes scalar contribution but retains item");

            BlankEffectSpec partial = ResolveBlankCapability(0, new int[] { 322, 12345, 344 }, 0, out rejected);
            Check(partial != null && rejected == 1 && partial.items.Count == 2
                && ReferenceEquals(partial.items[0], forceFive) && ReferenceEquals(partial.items[1], freeze),
                "unknown database id is rejected without reordering valid entries");
            BlankEffectSpec none = ResolveBlankCapability(0, new int[] { 12345 }, 0, out rejected);
            Check(none == null && rejected == 1, "all unknown ids retain empty profile behavior");
            BlankEffectSpec empty = ResolveBlankCapability(0, new int[0], 0, out rejected);
            Check(empty == null && rejected == 0, "empty id list remains no profile");
            int[] oversized = new int[BlankCapabilitySlots + 1];
            for (int index = 0; index < oversized.Length; index++) oversized[index] = 344;
            BlankEffectSpec maximum = ResolveBlankCapability(0, oversized, 0, out rejected);
            Check(maximum != null && maximum.itemCount == 255 && maximum.items.Count == 255,
                "resolve accepts maximum byte count");
            player.passiveItems.Clear();
            for (int index = 0; index < 257; index++) player.passiveItems.Add(freeze);
            int[] capped = CollectBlankCapabilityIds(player, out revision);
            Check(capped.Length == 255 && capped[0] == 344 && capped[254] == 344,
                "collect caps at 255 without deduplicating");

            player.passiveItems = new List<PassiveItem> { damage, forceFive, statusTriple, poison, fire, freeze };
            int[] sixIds = CollectBlankCapabilityIds(player, out revision);
            Check(sixIds.Length == 6 && sixIds[0] == 321 && sixIds[1] == 322 && sixIds[2] == 325
                && sixIds[3] == 342 && sixIds[4] == 343 && sixIds[5] == 344,
                "all six native ammolet ids collected in order");
            BlankEffectSpec six = ResolveBlankCapability(revision, sixIds, 3, out rejected);
            Check(six != null && six.items.Count == 6 && six.itemCount == 6 && rejected == 0
                && ReferenceEquals(six.items[0], damage) && ReferenceEquals(six.items[1], forceFive)
                && ReferenceEquals(six.items[2], statusTriple) && ReferenceEquals(six.items[3], poison)
                && ReferenceEquals(six.items[4], fire) && ReferenceEquals(six.items[5], freeze),
                "all six native ammolet templates resolved in order");
            Check(six != null && six.forceMultiplier == 5f && six.damage == 50f && six.damageRadius == 25f
                && six.stunTime == 3f, "six ammolet aggregation preserves damage and maximum stun summary");
            BlankEffectSpec statusOnly = ResolveBlankCapability(0, new int[] { 325, 342, 343, 344 }, 1, out rejected);
            Check(statusOnly != null && statusOnly.items.Count == 4 && statusOnly.damage == 0f
                && statusOnly.forceMultiplier == 1f,
                "status-only modifiers remain gameplay capabilities");
            uint forwardRevision = revision;
            player.passiveItems.Reverse();
            int[] reversed = CollectBlankCapabilityIds(player, out revision);
            Check(reversed.Length == 6 && reversed[0] == 344 && reversed[5] == 321
                && revision != forwardRevision, "inventory reorder updates ids and revision");
            Check(forceFive.BlankForceMultiplier == 5f && forceFive.BlankStunTime == 3f
                && damage.BlankDamage == 50f && poison.BlankDamageRadius == 30f
                && statusTriple.BlankFireChance == 0.5f && statusTriple.BlankPoisonChance == 0.5f
                && statusTriple.BlankFreezeChance == 0.5f && fire.BlankFireChance == 0.5f
                && freeze.BlankFreezeChance == 0.5f, "resolving does not mutate database templates");

            int[] noItems = CollectBlankCapabilityIds(null, out revision);
            Check(noItems == null && revision == 0, "null player retains empty collection behavior");
            Console.WriteLine("BLANK-CAPABILITY-PROFILE checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
