using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        internal const int BlankCapabilitySlots = byte.MaxValue;

        internal sealed class BlankEffectSpec
        {
            public int sourceSlot = -1;
            public uint capabilityRevision;
            public int itemCount;
            public readonly List<BlankModificationItem> items = new List<BlankModificationItem>();
            public float damage;
            public float damageRadius;
            public float forceMultiplier = 1f;
            public float stunTime;
            public string itemNames = "none";

            public bool HasGameplay { get { return items.Count > 0; } }

            public string Describe()
            {
                return "slot=" + sourceSlot + " rev=" + capabilityRevision + " items=" + itemCount
                    + " damage=" + damage + " radius=" + damageRadius + " force=" + forceMultiplier
                    + " stun=" + stunTime + " [" + itemNames + "]";
            }
        }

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
                spec.items.Add(item);
                if (item.MakeBlankDealDamage && item.BlankDamage > 0f)
                {
                    spec.damage += item.BlankDamage;
                    radius = Mathf.Max(radius, item.BlankDamageRadius);
                }
                spec.forceMultiplier *= item.BlankForceMultiplier;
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
                    ids.Add(item.PickupObjectId);
                }
            }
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
