using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class RuntimeSmokeTests
{
    private void TestBossAndRocketProtocol()
    {
        byte revision = (byte)typeof(EtgMultiplayerPlugin).GetField("ProtocolRevision", PickupStatic).GetRawConstantValue();
        Invoke("ClearBossState");
        Invoke("ClearRocketState");
        byte[] boss = Packet(0x70, 92);
        boss[6] = 1; boss[7] = revision;
        Put(boss, 8, BitConverter.GetBytes(1u));
        Put(boss, 12, BitConverter.GetBytes((ushort)77));
        boss[14] = 6;
        Put(boss, 20, BitConverter.GetBytes(50f));
        Put(boss, 24, BitConverter.GetBytes(100f));
        Put(boss, 40, BitConverter.GetBytes(1f));
        Check(IsComplete(boss) && !IsComplete(Packet(0x70, 91)), "boss snapshots enforce the full record length");
        Invoke("HandleBossState", boss);
        object observed = PickupMap("bossFrames")[77];
        Check(observed != null && (float)observed.GetType().GetField("health").GetValue(observed) == 50f,
            "boss snapshots preserve authoritative health");
        byte[] malformed = (byte[])boss.Clone();
        Put(malformed, 8, BitConverter.GetBytes(2u));
        Put(malformed, 24, BitConverter.GetBytes(float.NaN));
        Invoke("HandleBossState", malformed);
        Check(ReferenceEquals(observed, PickupMap("bossFrames")[77]), "malformed boss health is rejected atomically");
        byte[] ended = Packet(0x70, 12);
        ended[7] = revision;
        Put(ended, 8, BitConverter.GetBytes(3u));
        Invoke("HandleBossState", ended);
        Invoke("HandleBossState", boss);
        Check(PickupMap("bossFrames").Count == 0, "late boss snapshots cannot restore an ended encounter");

        Type type = typeof(EtgMultiplayerPlugin).GetNestedType("RocketFrame", BindingFlags.NonPublic);
        object frame = Activator.CreateInstance(type, true);
        SetField(frame, "id", 77); SetField(frame, "sequence", 1u);
        SetField(frame, "template", "RocketTest"); SetField(frame, "ownerGuid", "");
        SetField(frame, "radius", 4f); SetField(frame, "damage", 0.5f);
        byte[] state = (byte[])PickupStaticCall("BuildRocketPacket", (byte)0x71, frame);
        byte[] truncated = new byte[state.Length - 1];
        Array.Copy(state, truncated, truncated.Length);
        Check(IsComplete(state) && !IsComplete(truncated), "rocket snapshots enforce bounded template and exact length");
        Check(IsComplete(Packet(0x73, 24)) && !IsComplete(Packet(0x73, 23)), "rocket acknowledgements reject truncation");
        Invoke("HandleRocketState", state);
        object visual = PickupMap("rocketVisuals")[77];
        Check(visual != null, "rocket snapshot creates one pending visual");
        byte[] poison = (byte[])state.Clone();
        Put(poison, 12, BitConverter.GetBytes(2u));
        Put(poison, 16, BitConverter.GetBytes(float.NaN));
        Invoke("HandleRocketState", poison);
        object retained = visual.GetType().GetField("frame").GetValue(visual);
        Check((uint)retained.GetType().GetField("sequence").GetValue(retained) == 1u,
            "malformed newer rocket state does not mutate a live record");
        byte[] terminal = (byte[])state.Clone(); terminal[4] = 0x72;
        Invoke("HandleRocketEnd", terminal);
        Invoke("HandleRocketEnd", terminal);
        Invoke("HandleRocketState", state);
        Check(PickupMap("rocketVisuals").Count == 0 && PickupMap("rocketEnds").Count == 1,
            "duplicate rocket endings collapse and late flight packets cannot resurrect a rocket");
        Check((bool)PickupStaticCall("IsWorldPayload", (byte)0x70)
            && (bool)PickupStaticCall("IsWorldPayload", (byte)0x71)
            && (bool)PickupStaticCall("IsWorldPayload", (byte)0x72),
            "bosses and rockets use session-and-floor-isolated world envelopes");
        Invoke("ClearBossState");
        Invoke("ClearRocketState");
    }

    private IEnumerator TestWorldLootAndRocketAssets()
    {
        AIActor gull = null;
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
            if (entry != null && entry.name.IndexOf("gull", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                AIActor candidate = entry.GetPrefab<AIActor>();
                if (candidate != null && candidate.GetComponent<GatlingGullIntroDoer>() != null) { gull = candidate; break; }
            }
        Check(gull != null, "the native Gatling Gull prefab is identified by its actual intro component");
        SkyRocket template = null;
        if (gull != null)
            foreach (AttackBehaviorBase behavior in gull.behaviorSpeculator.AttackBehaviors)
            {
                AttackBehaviorGroup group = behavior as AttackBehaviorGroup;
                if (group == null) continue;
                foreach (AttackBehaviorGroup.AttackGroupItem item in group.AttackBehaviors)
                {
                    GatlingGullRocketBehavior rocket = item.Behavior as GatlingGullRocketBehavior;
                    if (rocket != null) template = rocket.Rocket.GetComponent<SkyRocket>();
                }
            }
        Check(template != null && template.LandingTargetSprite != null, "native boss rocket and warning marker assets exist");
        if (template != null)
        {
            Type type = typeof(EtgMultiplayerPlugin).GetNestedType("RocketFrame", BindingFlags.NonPublic);
            object frame = Activator.CreateInstance(type, true);
            SetField(frame, "template", template.name); SetField(frame, "ownerGuid", gull.EnemyGuid);
            Check((SkyRocket)Invoke("ResolveRocketTemplate", frame) == template, "the network descriptor resolves the exact native rocket template");
            Write("ROCKET owner=" + gull.EnemyGuid + " template=" + template.name + " radius=" + template.ExplosionData.GetDefinedDamageRadius());
        }

        Dictionary<string, object> saved = new Dictionary<string, object>();
        foreach (string name in new string[] { "manualPeer", "sessionStarted", "hosting", "participantId", "hostFloorCounter" })
            saved[name] = typeof(EtgMultiplayerPlugin).GetField(name, Hidden).GetValue(mod);
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        int originalKeys = player.carriedConsumables.KeyBullets;
        float health = player.healthHaver.GetCurrentHealth();
        float armor = player.healthHaver.Armor;
        try
        {
            Invoke("ResetPickupSession");
            SetField(mod, "manualPeer", null); SetField(mod, "sessionStarted", true);
            SetField(mod, "hosting", true); SetField(mod, "hostFloorCounter", 1);
            Guid own = new Guid("00000000-0000-0000-0000-000000000011");
            SetField(mod, "participantId", own);
            PickupObject keySource = null;
            PickupObject heartSource = null;
            foreach (PickupObject candidate in PickupObjectDatabase.Instance.Objects)
            {
                if (candidate is KeyBulletPickup && !((KeyBulletPickup)candidate).IsRatKey) keySource = candidate;
                if (candidate is HealthPickup && ((HealthPickup)candidate).healAmount > 0f
                    && ((HealthPickup)candidate).armorAmount == 0) heartSource = candidate;
                if (keySource != null && heartSource != null) break;
            }
            Check(keySource != null && heartSource != null, "native key and heart pickup templates are available");
            if (keySource == null || heartSource == null) yield break;
            object keyState = PickupStaticCall("CapturePickupState", keySource);
            object entry = Invoke("CreateOwnedSharedPickup", 600, keyState, player.CenterPosition + Vector2.right * 5f,
                new Guid("00000000-0000-0000-0000-000000000022"));
            PickupObject foreign = (PickupObject)entry.GetType().GetField("pickup").GetValue(entry);
            foreign.Pickup(player);
            Check(player.carriedConsumables.KeyBullets == originalKeys && !foreign.gameObject.activeInHierarchy,
                "another identity's personal reward is hidden and cannot be collected locally");
            object ownEntry = Invoke("CreateOwnedSharedPickup", 601, keyState, player.CenterPosition + Vector2.right * 5f, own);
            PickupObject ownKey = (PickupObject)ownEntry.GetType().GetField("pickup").GetValue(ownEntry);
            ownKey.Pickup(player);
            ownKey.Pickup(player);
            Check(player.carriedConsumables.KeyBullets == originalKeys + ((KeyBulletPickup)keySource).numberKeyBullets
                && PickupMap("pickupOutcomes").Contains(601),
                "a personal key uses native inventory mutation exactly once");
            object heartState = PickupStaticCall("CapturePickupState", heartSource);
            object heartEntry = Invoke("CreateOwnedSharedPickup", 602, heartState, player.CenterPosition + Vector2.right * 5f, own);
            HealthPickup heart = (HealthPickup)heartEntry.GetType().GetField("pickup").GetValue(heartEntry);
            player.healthHaver.ForceSetCurrentHealth(player.healthHaver.GetMaxHealth());
            MethodInfo trigger = typeof(HealthPickup).GetMethod("PrePickupLogic", Hidden);
            trigger.Invoke(heart, new object[] { player.specRigidbody, heart.specRigidbody });
            yield return null;
            Check(heart != null && PickupMap("netPickupsById").Contains(602),
                "a full-health trigger cannot consume or destroy a shared heart before arbitration");
            player.healthHaver.ForceSetCurrentHealth(player.healthHaver.GetMaxHealth() - 0.5f);
            trigger.Invoke(heart, new object[] { player.specRigidbody, heart.specRigidbody });
            Check(player.healthHaver.GetCurrentHealth() == player.healthHaver.GetMaxHealth()
                && PickupMap("pickupOutcomes").Contains(602), "a needed shared heart heals through the native pickup path");
            yield return null;
            Check(heart == null, "the granted heart is removed after its native pickup");
        }
        finally
        {
            foreach (object entry in PickupMap("netPickupsById").Values)
            {
                PickupObject pickup = (PickupObject)entry.GetType().GetField("pickup").GetValue(entry);
                if (pickup != null) Invoke("DestroyGroundPickup", pickup);
            }
            Invoke("ResetPickupSession");
            foreach (KeyValuePair<string, object> field in saved) SetField(mod, field.Key, field.Value);
            player.carriedConsumables.KeyBullets = originalKeys;
            player.healthHaver.ForceSetCurrentHealth(health);
            player.healthHaver.Armor = armor;
        }
    }
}
