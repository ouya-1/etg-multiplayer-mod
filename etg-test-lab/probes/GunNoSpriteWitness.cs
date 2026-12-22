using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Read-only adapter for a receiver census (also callable at the actual draw-refusal
// site). The caller passes the slot's accepted footer peer, not the hidden shadow gun.
// No prefab resolution, FX instantiation, lease recovery or second muzzle path.
internal static class GunNoSpriteWitness
{
    // rejection must be the observed draw decision for this exact footer or null.
    // Missing tables/fields and unread ownership remain unknown, never zero claims.
    internal static Dictionary<string, object> Capture(int slot, object peer, object weapons,
        string actualPrefab, string rejection)
    {
        var row = new Dictionary<string, object>();
        row["slot"] = slot;
        row["effectiveGun"] = Field(peer, "remoteGunId");
        row["phase"] = Field(peer, "remotePhase");
        row["operationId"] = Field(peer, "remoteOperationId");
        row["actualPrefab"] = actualPrefab;
        row["descriptorPrefabRejection"] = rejection;
        var descriptors = Field(weapons, "remoteGunDescriptors") as IDictionary;
        var descriptor = descriptors == null ? null : descriptors[slot];
        row["descriptorPresent"] = descriptor == null && descriptors != null
            ? (object)false : Field(descriptor, "present");
        row["descriptorGun"] = Field(descriptor, "gunId");
        row["descriptorKind"] = Field(descriptor, "kind");
        row["descriptorCollectionHash"] = Field(descriptor, "collectionHash");
        row["descriptorBaseSprite"] = Field(descriptor, "baseSpriteId");
        var visuals = Field(weapons, "remoteGunVisuals") as IDictionary;
        var visual = visuals == null ? null : visuals[slot];
        var hand = Field(visual, "go") as GameObject;
        row["handGun"] = Field(visual, "gunId");
        row["handExists"] = visuals == null ? null : (object)(hand != null);
        row["handId"] = hand == null ? null : (object)hand.GetInstanceID();
        row["handActive"] = hand == null ? null : (object)hand.activeInHierarchy;
        row["drawReady"] = Field(visual, "drawReady");
        row["handPhase"] = Field(visual, "lastPhase");
        row["handOperation"] = Field(visual, "lastOperationId");
        var leases = Field(weapons, "remoteGunVfxLeases") as IDictionary;
        // Independent of drawReady. An actual, successful slot lookup may prove
        // absence; the existing shot_census default muzzleClaims=0 cannot.
        var lease = leases == null ? null : leases[slot];
        row["leaseRead"] = leases != null;
        row["leasePresent"] = leases == null ? null : (object)(lease != null);
        row["leaseHandMatches"] = lease == null || hand == null ? null
            : (object)object.ReferenceEquals(Field(lease, "go"), hand);
        row["leaseOperation"] = Field(lease, "muzzleOperation");
        row["leaseEnded"] = Field(lease, "muzzleEnded");
        row["leaseClaims"] = Field(lease, "continuousRoots");
        var spawned = Field(lease, "spawned") as IEnumerable;
        var owners = Field(weapons, "remoteGunVfxOwners") as IDictionary;
        var roots = new List<Dictionary<string, object>>();
        row["roots"] = spawned == null ? null : roots;
        if (spawned != null)
            foreach (object entry in spawned)
            {
                var fx = Field(entry, "instance") as GameObject;
                var root = new Dictionary<string, object>();
                root["continuous"] = Field(entry, "continuous");
                root["rootId"] = fx == null ? null : (object)fx.GetInstanceID();
                root["rootName"] = fx == null ? null : fx.name;
                root["active"] = fx == null ? null : (object)fx.activeInHierarchy;
                root["owned"] = fx == null || owners == null ? null
                    : (object)object.ReferenceEquals(owners[fx], lease);
                roots.Add(root);
            }
        return row;
    }

    private static object Field(object obj, string name)
    {
        if (obj == null) return null;
        var field = HarmonyLib.AccessTools.Field(obj.GetType(), name);
        return field == null ? null : field.GetValue(obj);
    }
}
