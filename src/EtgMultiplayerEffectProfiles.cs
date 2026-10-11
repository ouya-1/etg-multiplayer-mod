using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    // R9 (plan section 12.4) enhanced Blank: what a blank really does in the authoritative world is
    // derived from the *initiator's* capabilities, not from whoever replays it.  This is the first
    // slice of the profile layer the plan asks for, and the slice is stated exactly so nothing
    // pretends to be broader:
    //
    //   supported   - BlankModificationItem.MakeBlankDealDamage / BlankDamage: extra damage applied to
    //                 real enemies inside BlankDamageRadius, at the blank's own center; and
    //                 BlankForceMultiplier, applied to the ring's push force.
    //   recorded    - BlankStunTime (captured for evidence, not applied in this slice).
    //   unsupported - reflector, fire/poison chances and effects, custom projectile callbacks.
    //                 These are ignored and counted, never guessed at.
    //
    // The wire carries item *ids* only, never numbers: the host looks each id up in its own
    // PickupObjectDatabase and recomputes every value, so a client cannot inflate a blank's strength
    // by reporting one.  Ids that are not blank-modification items in this build are rejected and
    // counted instead of being trusted.
    public partial class EtgMultiplayerPlugin
    {
        internal const int BlankCapabilitySlots = 4;

        internal sealed class BlankEffectSpec
        {
            public int sourceSlot = -1;
            public uint capabilityRevision;
            public int itemCount;
            public float damage;
            public float damageRadius;
            public float forceMultiplier = 1f;
            public float stunTime;
            public string itemNames = "none";

            public bool HasGameplay { get { return damage > 0f || forceMultiplier > 1.0001f; } }

            public string Describe()
            {
                return "slot=" + sourceSlot + " rev=" + capabilityRevision + " items=" + itemCount
                    + " damage=" + damage + " radius=" + damageRadius + " force=" + forceMultiplier
                    + " stun=" + stunTime + " [" + itemNames + "]";
            }
        }

        // Turns a list of capability item ids into the numbers the host will actually apply.  Every
        // value comes from this process's own database; a null return means "no supported
        // capability", which leaves the blank exactly as it behaved before this feature.
        internal static BlankEffectSpec ResolveBlankCapability(uint revision, int[] ids, int sourceSlot,
            out int rejected)
        {
            rejected = 0;
            if (ids == null || ids.Length == 0) return null;
            BlankEffectSpec spec = new BlankEffectSpec();
            spec.sourceSlot = sourceSlot;
            spec.capabilityRevision = revision;
            List<string> names = new List<string>();
            float radius = 0f;
            for (int i = 0; i < ids.Length && i < BlankCapabilitySlots; i++)
            {
                if (ids[i] <= 0) { rejected++; continue; }
                BlankModificationItem item = null;
                try { item = PickupObjectDatabase.GetById(ids[i]) as BlankModificationItem; }
                catch (Exception) { item = null; }
                if (item == null) { rejected++; continue; }
                spec.itemCount++;
                if (item.MakeBlankDealDamage && item.BlankDamage > 0f)
                {
                    spec.damage += item.BlankDamage;
                    radius = Mathf.Max(radius, item.BlankDamageRadius);
                }
                if (item.BlankForceMultiplier > spec.forceMultiplier) spec.forceMultiplier = item.BlankForceMultiplier;
                if (item.BlankStunTime > spec.stunTime) spec.stunTime = item.BlankStunTime;
                names.Add(item.PickupObjectId.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + ":" + item.name);
            }
            if (spec.itemCount == 0) return null;
            spec.damageRadius = radius;
            spec.itemNames = string.Join(",", names.ToArray());
            return spec;
        }

        // The readable capabilities of a real player: used for the local side of the wire (which ids
        // to name) and for the diagnostic that proves the host did not read its own inventory.
        internal static int[] CollectBlankCapabilityIds(PlayerController player, out uint revision)
        {
            revision = 0;
            if (player == null) return null;
            List<int> ids = new List<int>();
            if (player.passiveItems != null)
        {
                foreach (PassiveItem passive in player.passiveItems)
                {
                    BlankModificationItem item = passive as BlankModificationItem;
                    if (item == null || ids.Count >= BlankCapabilitySlots) continue;
                    if (!item.MakeBlankDealDamage && !(item.BlankForceMultiplier > 1.0001f)
                        && !(item.BlankStunTime > 0f)) continue;
                    if (ids.Contains(item.PickupObjectId)) continue;
                    ids.Add(item.PickupObjectId);
                }
            }
            // The revision is a digest of the id set, so a stale capability is visible as a mismatch
            // without shipping a counter the host would have to track an order for.
            uint digest = 2166136261u;
            for (int i = 0; i < ids.Count; i++) digest = (digest ^ (uint)ids[i]) * 16777619u;
            revision = digest;
            return ids.ToArray();
        }

        // Host side: applies the initiator's capability to the authoritative world, exactly once per
        // admitted activation (the caller runs inside the blank transaction's execution).
        internal int ApplyBlankCapabilityGameplay(BlankEffectSpec spec, Vector2 center, out string detail)
        {
            detail = "none";
            if (spec == null || !(spec.damage > 0f)) return 0;
            float radius = spec.damageRadius > 0f ? spec.damageRadius : 25f;
            float sqrRadius = radius * radius;
            int hits = 0;
            float dealt = 0f;
            List<AIActor> enemies = StaticReferenceManager.AllEnemies;
            if (enemies == null) return 0;
            // Backwards: a killed actor leaves the list while we are walking it.
            for (int i = enemies.Count - 1; i >= 0; i--)
            {
                AIActor actor = enemies[i];
                if (actor == null || actor.healthHaver == null || actor.healthHaver.IsDead) continue;
                Vector2 point = actor.CenterPosition;
                if (!IsFinite(point.x) || !IsFinite(point.y)) continue;
                if ((point - center).sqrMagnitude > sqrRadius) continue;
                float before = actor.healthHaver.GetCurrentHealth();
                actor.healthHaver.ApplyDamage(spec.damage, Vector2.zero, "coop-blank-capability",
                    CoreDamageTypes.None, DamageCategory.Normal, true);
                float after = actor.healthHaver.GetCurrentHealth();
                hits++;
                dealt += Mathf.Max(0f, before - after);
                blankCapabilityDamageEvents++;
            }
            blankCapabilityExtraDamage += dealt;
            detail = "hits=" + hits + " dealt=" + dealt + " radius=" + radius;
            return hits;
        }
    }
}
