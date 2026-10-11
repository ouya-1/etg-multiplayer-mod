using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using UnityEngine;

public sealed partial class RuntimeSmokeTests
{
    private IEnumerator TestCombatWithPlayer()
    {
        PlayerController player = GameManager.Instance != null ? GameManager.Instance.PrimaryPlayer : null;
        if (player == null) { Check(false, "combat tests have a real local player"); yield break; }
        yield return StartCoroutine(TestNativeClientHit(player));
        try
        {
            TestHostDamageArbitration(player);
            TestGodModeOptOut(player);
        }
        catch (Exception e) { Check(false, "combat fixture exception: " + e); }
    }

    private IEnumerator TestNativeClientHit(PlayerController player)
    {
        Dictionary<FieldInfo, object> saved = SaveCombatContext();
        UdpClient transport = NewTestSocket();
        UdpClient observer = NewTestSocket();
        Projectile projectile = null;
        AIActor target = null;
        float before = 0f;
        bool ready = false;
        bool collided = false;
        try
        {
            SetField(mod, "udp", transport);
            SetField(mod, "manualPeer", observer.Client.LocalEndPoint);
            SetField(mod, "hosting", false);
            SetField(mod, "mySlot", (byte)1);
            SetField(mod, "sessionStarted", false);
            Invoke("ClearEnemies");
            Spawn(63000);
            target = GetActor(63000);
            Check(target != null, "native projectile test has a client enemy replica");
            if (target != null)
            {
                Check(target.specRigidbody.enabled && target.specRigidbody.CollideWithOthers,
                    "client enemy exposes its native hit colliders");
                Vector3 position = player.transform.position + new Vector3(3f, 0f, 0f);
                target.transform.position = position;
                target.specRigidbody.Reinitialize();
                object state = States()[63000];
                SetField(state, "prev", position);
                SetField(state, "net", position);
                SetField(state, "lastPacket", Time.unscaledTime);
                SetField(state, "floor", 1);
                before = target.healthHaver.GetCurrentHealth();
                SetField(mod, "sessionStarted", true);
                SetField(mod, "sessionEpoch", (uint)99);
                SetField(mod, "myFloor", 1);
                SetField(mod, "followLoadTimer", -1f);
                Vector2 center = target.specRigidbody.UnitCenter;
                Gun gun = player.CurrentGun != null ? player.CurrentGun : player.inventory.AllGuns[0];
                Projectile prefab = gun.DefaultModule.projectiles[0];
                GameObject shot = SpawnManager.SpawnProjectile(prefab.gameObject,
                    center + Vector2.left * 2f, Quaternion.identity, true);
                projectile = shot.GetComponent<Projectile>();
                projectile.Owner = player;
                projectile.Shooter = player.specRigidbody;
                projectile.collidesWithEnemies = true;
                projectile.collidesWithPlayer = false;
                projectile.baseData.damage = 4f;
                projectile.baseData.speed = 18f;
                projectile.baseData.range = 8f;
                projectile.baseData.force = 0f;
                projectile.UpdateSpeed();
                projectile.SendInDirection(Vector2.right, true);
                projectile.specRigidbody.CollideWithTileMap = false;
                projectile.OnHitEnemy += delegate(Projectile p, SpeculativeRigidbody body, bool killed)
                {
                    if (target != null && body == target.specRigidbody) collided = true;
                };
                ready = true;
            }
        }
        catch (Exception e) { Check(false, "native projectile setup: " + e); }

        byte[] hit = null;
        if (ready)
        {
            float deadline = Time.realtimeSinceStartup + 2f;
            while (Time.realtimeSinceStartup < deadline && hit == null)
            {
                if (observer.Available > 0)
                    foreach (byte[] packet in ReadDatagrams(observer))
                    {
                        byte[] inner = Unwrap(packet);
                        if (inner.Length >= 32 && inner[4] == 0x20) hit = inner;
                    }
                yield return null;
            }
            Check(collided, "a real moving projectile collides with the client replica");
            Check(hit != null && BitConverter.ToUInt16(hit, 8) == 63000,
                "native projectile collision sends an enemy hit request");
            Check(target != null && target.healthHaver.GetCurrentHealth() == before,
                "client hit does not mutate authoritative enemy health locally");
            if (hit != null)
            {
                Check(BitConverter.ToSingle(hit, 16) > 0f, "hit request carries native positive damage");
                byte[] ack = Packet(0x21, 24);
                Put(ack, 8, BitConverter.GetBytes(BitConverter.ToUInt32(hit, 12)));
                Put(ack, 12, BitConverter.GetBytes(4f));
                Put(ack, 16, BitConverter.GetBytes(before - 4f));
                Put(ack, 20, BitConverter.GetBytes((ushort)63000));
                Receive(WorldEnvelope(ack, 99, 1));
                FieldInfo pending = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField("pendingEnemyHits", Hidden);
                Check(pending != null && ((IDictionary)pending.GetValue(mod)).Count == 0,
                    "acknowledgement retires the pending client hit");
            }
        }
        if (projectile != null) projectile.DieInAir(true, false, false);
        foreach (KeyValuePair<FieldInfo, object> entry in saved) entry.Key.SetValue(mod, entry.Value);
        Invoke("ClearEnemies");
        FieldInfo pendingHits = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField("pendingEnemyHits", Hidden);
        if (pendingHits != null) ((IDictionary)pendingHits.GetValue(mod)).Clear();
        transport.Close();
        observer.Close();
    }

    private void TestHostDamageArbitration(PlayerController player)
    {
        Dictionary<FieldInfo, object> saved = SaveCombatContext();
        IDictionary connections = (IDictionary)GetModField("peers");
        Hashtable savedConnections = new Hashtable(connections);
        AIActor actor = null;
        using (UdpClient transport = NewTestSocket())
        using (UdpClient observer = NewTestSocket())
        {
            try
            {
                SetField(mod, "udp", transport);
                SetField(mod, "manualPeer", null);
                SetField(mod, "hosting", true);
                SetField(mod, "mySlot", (byte)0);
                SetField(mod, "sessionStarted", true);
                SetField(mod, "sessionEpoch", (uint)88);
                SetField(mod, "hostFloorCounter", 1);
                Invoke("ClearEnemies");
                connections.Clear();
                AddAssignedConnection(connections, (IPEndPoint)observer.Client.LocalEndPoint, 1);
                actor = AIActor.Spawn(EnemyDatabase.GetOrLoadByGuid(BulletKinGuid),
                    (Vector2)player.transform.position + Vector2.right * 4f, player.CurrentRoom,
                    false, AIActor.AwakenAnimationType.Default, false);
                actor.enabled = false;
                if (actor.behaviorSpeculator != null) actor.behaviorSpeculator.enabled = false;
                if (actor.aiShooter != null) actor.aiShooter.enabled = false;
                if (actor.bulletBank != null) actor.bulletBank.enabled = false;
                actor.State = AIActor.ActorState.Normal;
                actor.IsGone = false;
                actor.specRigidbody.enabled = true;
                actor.specRigidbody.CollideWithOthers = true;
                actor.healthHaver.flashesOnDamage = false;
                actor.healthHaver.PreventAllDamage = false;
                actor.healthHaver.IsVulnerable = true;
                actor.healthHaver.SetHealthMaximum(40f);
                actor.healthHaver.ForceSetCurrentHealth(40f);
                actor.healthHaver.minimumHealth = 0.5f;
                actor.healthHaver.AllDamageMultiplier = 0.5f;
                actor.healthHaver.Update();
                ushort id = 0;
                bool found = false;
                foreach (DictionaryEntry entry in States())
                    if ((AIActor)entry.Value.GetType().GetField("actor").GetValue(entry.Value) == actor)
                    { id = (ushort)(int)entry.Key; found = true; break; }
                Check(found, "host native enemy is assigned a network ID");
                if (!found) return;
                ReadDatagrams(observer);
                byte[] request = WorldEnvelope(HitRequest(id, 1, 8f, 3), 88, 1);
                SendThroughModSocket(observer, request);
                Check(actor.healthHaver.GetCurrentHealth() == 36f,
                    "host applies native damage modifiers to a client hit");
                Check(ContainsInner(ReadDatagrams(observer), 0x21), "host sends a hit acknowledgement");
                float healthAfterFirstHit = actor.healthHaver.GetCurrentHealth();
                SendThroughModSocket(observer, request);
                Check(actor.healthHaver.GetCurrentHealth() == healthAfterFirstHit, "retried hit does not apply damage twice");
                Check(ContainsInner(ReadDatagrams(observer), 0x21), "retried hit is acknowledged again");

                FieldInfo statsField = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField("runStats", Hidden);
                Check(statsField != null, "authoritative per-player statistics exist");
                if (statsField != null)
                {
                    IDictionary stats = (IDictionary)statsField.GetValue(mod);
                    Check(StatsDamage(stats, 1) == 4d && StatsDamage(stats, 3) == 0d,
                        "damage is attributed to the assigned endpoint, not the claimed slot");
                }
                SendThroughModSocket(observer, WorldEnvelope(HitRequest(id, 2, float.NaN, 1), 88, 1));
                Check(actor.healthHaver.GetCurrentHealth() == healthAfterFirstHit, "non-finite reported damage is rejected");
                ReadDatagrams(observer);
                SendThroughModSocket(observer, WorldEnvelope(HitRequest(id, 2, 8f, 1), 88, 2));
                Check(actor.healthHaver.GetCurrentHealth() == healthAfterFirstHit, "wrong-floor hit cannot damage a current enemy");

                SendThroughModSocket(observer, WorldEnvelope(HitRequest(id, 5, 2f, 1), 88, 1));
                SendThroughModSocket(observer, WorldEnvelope(HitRequest(id, 4, 2f, 1), 88, 1));
                Check(actor.healthHaver.GetCurrentHealth() == healthAfterFirstHit - 2f,
                    "distinct out-of-order hits are each applied once");
                float beforeInactiveHit = actor.healthHaver.GetCurrentHealth();
                actor.specRigidbody.CollideWithOthers = false;
                SendThroughModSocket(observer, WorldEnvelope(HitRequest(id, 6, 2f, 1), 88, 1));
                Check(actor.healthHaver.GetCurrentHealth() == beforeInactiveHit,
                    "client cannot damage an enemy whose host hitbox is inactive");
                actor.specRigidbody.CollideWithOthers = true;
                float beforeLocalHit = actor.healthHaver.GetCurrentHealth();
                actor.healthHaver.ApplyDamage(6f, Vector2.right, "primaryplayer", CoreDamageTypes.None,
                    DamageCategory.Normal, true, null, false);
                Check(actor.healthHaver.GetCurrentHealth() == beforeLocalHit - 3f, "native host-player damage still works");
                if (statsField != null)
                    Check(StatsDamage((IDictionary)statsField.GetValue(mod), 0) == 3d,
                        "host-local statistics use actual health loss");
                SendThroughModSocket(observer, WorldEnvelope(HitRequest(id, 3, 100f, 1), 88, 1));
                Check(actor.healthHaver.GetCurrentHealth() == 0.5f, "host preserves the native minimum-health rule");
                if (statsField != null)
                    Check(StatsDamage((IDictionary)statsField.GetValue(mod), 1) == 36.5d,
                        "overkill is not counted as damage beyond actual health loss");

                MethodInfo broadcast = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetMethod("BroadcastRunStats", Hidden);
                Check(broadcast != null, "per-player statistics can be broadcast");
                if (broadcast != null)
                {
                    ReadDatagrams(observer);
                    broadcast.Invoke(mod, null);
                    Check(ContainsInner(ReadDatagrams(observer), 0x22), "statistics are sent through the real UDP transport");
                }
            }
            finally
            {
                States().Clear();
                if (actor != null) UnityEngine.Object.Destroy(actor.gameObject);
                foreach (KeyValuePair<FieldInfo, object> entry in saved) entry.Key.SetValue(mod, entry.Value);
                connections.Clear();
                foreach (DictionaryEntry entry in savedConnections) connections.Add(entry.Key, entry.Value);
                Invoke("ClearEnemies");
            }
        }
    }

    private void TestGodModeOptOut(PlayerController player)
    {
        FieldInfo option = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField("godModeOverride", Hidden);
        Check(option != null, "observation invulnerability can be explicitly disabled");
        if (option == null) return;
        object beforeOption = option.GetValue(mod);
        float hp = player.healthHaver.GetCurrentHealth();
        float armor = player.healthHaver.Armor;
        try
        {
            option.SetValue(mod, (bool?)false);
            Invoke("TickGodMode", 1f);
            Check(!player.healthHaver.PreventAllDamage, "disabling GodMode releases mod-owned invulnerability");
            player.healthHaver.IsVulnerable = true;
            player.healthHaver.ApplyDamage(0.5f, Vector2.zero, "test environment",
                CoreDamageTypes.None, DamageCategory.Normal, true);
            Check(armor > 0f
                ? player.healthHaver.Armor == armor - 1f && player.healthHaver.GetCurrentHealth() == hp
                : player.healthHaver.GetCurrentHealth() == hp - 0.5f,
                "real player takes native armor or health damage with GodMode off");
            player.healthHaver.Armor = 0f;
            player.healthHaver.ForceSetCurrentHealth(player.healthHaver.GetMaxHealth());
            player.healthHaver.IsVulnerable = true;
            float unarmoredHealth = player.healthHaver.GetCurrentHealth();
            player.healthHaver.ApplyDamage(0.5f, Vector2.zero, "test unarmored damage",
                CoreDamageTypes.None, DamageCategory.Normal, true);
            Check(player.healthHaver.GetCurrentHealth() == unarmoredHealth - 0.5f,
                "unarmored real player loses health when GodMode is off");
        }
        finally
        {
            player.healthHaver.ForceSetCurrentHealth(hp);
            player.healthHaver.Armor = armor;
            option.SetValue(mod, beforeOption);
            Invoke("TickGodMode", 1f);
        }
    }

    private Dictionary<FieldInfo, object> SaveCombatContext()
    {
        Dictionary<FieldInfo, object> saved = new Dictionary<FieldInfo, object>();
        foreach (string name in new string[] { "udp", "manualPeer", "hosting", "mySlot", "sessionStarted",
            "sessionEpoch", "myFloor", "hostFloorCounter", "followLoadTimer", "pendingStartSeen",
            "currentFloorDescriptor", "clientLoadingFloor", "hostFloorLoading", "nativeFloorLoadDepth",
            "lastFollowedFloor", "sessionSeedCache", "startLoadTimer", "hasPendingRoomSeal", "pendingRoomSealed" })
        {
            FieldInfo field = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField(name, Hidden);
            saved[field] = field.GetValue(mod);
        }
        return saved;
    }

    private static byte[] HitRequest(ushort id, uint sequence, float damage, byte slot)
    {
        byte[] packet = Packet(0x20, 32);
        packet[5] = slot;
        packet[6] = 1;
        Put(packet, 8, BitConverter.GetBytes(id));
        Put(packet, 10, BitConverter.GetBytes(ushort.MaxValue));
        Put(packet, 12, BitConverter.GetBytes(sequence));
        Put(packet, 16, BitConverter.GetBytes(damage));
        Put(packet, 20, BitConverter.GetBytes(1f));
        return packet;
    }

    private static byte[] Unwrap(byte[] packet)
    {
        if (packet[4] != 0x0F) return packet;
        byte[] inner = new byte[packet.Length - 12];
        Array.Copy(packet, 12, inner, 0, inner.Length);
        return inner;
    }

    private static bool ContainsInner(List<byte[]> packets, byte type)
    {
        foreach (byte[] packet in packets) if (Unwrap(packet)[4] == type) return true;
        return false;
    }

    private static double StatsDamage(IDictionary stats, int slot)
    {
        object state = stats[slot];
        return state == null ? 0d : (double)state.GetType().GetField("damageDealt").GetValue(state);
    }
}
