using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using UnityEngine;

public sealed partial class RuntimeSmokeTests
{
    // Test-flight fixture hygiene: the foyer Silencer and character-select NPC
    // bodies (BulletBlocker layer) destroy or stop any projectile near the
    // player, and post-damage incorporeality leaves a projectile ignore on the
    // player's colliders. Clear them so replica flights exercise native
    // projectile-vs-player collision deterministically.
    private readonly List<PixelCollider> disabledBlockers = new List<PixelCollider>();

    private void DisableFlightObstructions(PlayerController player)
    {
        disabledBlockers.Clear();
        SilencerInstance silencer = UnityEngine.Object.FindObjectOfType<SilencerInstance>();
        if (silencer != null) UnityEngine.Object.Destroy(silencer);
        Vector2 center = player.specRigidbody.UnitCenter;
        foreach (SpeculativeRigidbody body in UnityEngine.Object.FindObjectsOfType<SpeculativeRigidbody>())
        {
            if (body == null || ((Vector2)body.UnitCenter - center).sqrMagnitude > 144f) continue;
            for (int i = 0; i < body.PixelColliders.Count; i++)
            {
                PixelCollider collider = body.PixelColliders[i];
                if (collider.Enabled && (collider.CollisionLayer == CollisionLayer.BulletBlocker
                    || collider.CollisionLayer == CollisionLayer.BulletBreakable
                    || collider.CollisionLayer == CollisionLayer.EnemyBulletBlocker))
                {
                    collider.Enabled = false;
                    disabledBlockers.Add(collider);
                }
            }
        }
        Write("flight fixture: " + disabledBlockers.Count + " bullet blocker collider(s) disabled");
    }

    private void RestoreFlightObstructions()
    {
        foreach (PixelCollider collider in disabledBlockers) collider.Enabled = true;
        disabledBlockers.Clear();
    }

    private IEnumerator TestEnemyProjectileReplication()
    {
        PlayerController player = GameManager.Instance != null ? GameManager.Instance.PrimaryPlayer : null;
        if (player == null) { Check(false, "enemy projectile test has a real player"); yield break; }
        MethodInfo tick = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetMethod("TickProjectileSync", Hidden);
        Check(tick != null, "enemy projectile synchronization is implemented");
        if (tick == null) yield break;
        DisableFlightObstructions(player);

        Dictionary<FieldInfo, object> saved = SaveCombatContext();
        IDictionary connections = (IDictionary)GetModField("peers");
        Hashtable savedConnections = new Hashtable(connections);
        UdpClient transport = NewTestSocket();
        UdpClient observer = NewTestSocket();
        Projectile original = null;
        AIActor enemy = null;
        float hp = player.healthHaver.GetCurrentHealth();
        float armor = player.healthHaver.Armor;
        object godMode = GetModField("godModeOverride");
        byte[] snapshot = null;
        bool ready = false;
        try
        {
            SetField(mod, "udp", transport);
            SetField(mod, "manualPeer", observer.Client.LocalEndPoint);
            SetField(mod, "hosting", false);
            SetField(mod, "sessionStarted", false);
            Invoke("ClearEnemies");
            Spawn(64000);
            enemy = GetActor(64000);
            SetField(mod, "manualPeer", null);
            SetField(mod, "hosting", true);
            connections.Clear();
            AddAssignedConnection(connections, (IPEndPoint)observer.Client.LocalEndPoint, 1);
            Vector2 start = player.specRigidbody.GetUnitCenter(ColliderType.HitBox) - Vector2.right * 3f;
            original = enemy.bulletBank.CreateProjectileFromBank(start, 0f, "default", null, true).GetComponent<Projectile>();
            original.baseData.damage = 0.5f;
            original.baseData.speed = 8f;
            original.UpdateSpeed();
            original.SendInDirection(Vector2.right, true);
            original.specRigidbody.RegisterSpecificCollisionException(player.specRigidbody);
            original.specRigidbody.CollideWithTileMap = false;
            tick.Invoke(mod, new object[] { 0.1f });
            foreach (byte[] packet in ReadDatagrams(observer))
                if (Unwrap(packet)[4] == 0x30) snapshot = packet;
            Check(snapshot != null, "native enemy bank projectile is sent through UDP");
            if (snapshot != null)
            {
                byte[] inner = Unwrap(snapshot);
                Check(inner[6] > 0 && inner.Length <= 1208, "projectile state contains bounded real entries");
                SetField(mod, "manualPeer", observer.Client.LocalEndPoint);
                SetField(mod, "hosting", false);
                SetField(mod, "mySlot", (byte)1);
                SetField(mod, "godModeOverride", (bool?)false);
                Invoke("TickGodMode", 1f);
                player.healthHaver.Armor = 0f;
                player.healthHaver.IsVulnerable = true;
                Receive(snapshot);
                FieldInfo replicas = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField("remoteProjectiles", Hidden);
                Check(replicas != null && ((IDictionary)replicas.GetValue(mod)).Count > 0,
                    "client constructs a native projectile replica");
                if (replicas != null) TestProjectileRecordValidation(snapshot, (IDictionary)replicas.GetValue(mod));
                ready = true;
            }
        }
        catch (Exception e) { Check(false, "enemy projectile fixture: " + e); }

        if (ready)
        {
            // the preceding tests damage the real player; wait out the blink and
            // clear its leftover projectile ignore before flying the replica.
            float blinkDeadline = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < blinkDeadline
                && player.spriteAnimator.QueryInvulnerabilityFrame()) yield return null;
            player.specRigidbody.RemoveCollisionLayerIgnoreOverride(
                CollisionMask.LayerToMask(CollisionLayer.EnemyCollider, CollisionLayer.EnemyHitBox, CollisionLayer.Projectile));
            // fly the replica with synthetic snapshots on a fresh id: the host
            // original dies against the foyer wall and its REMOVE would destroy
            // a same-id replica before it can reach the player.
            byte[] inner = Unwrap(snapshot);
            byte[] record = new byte[48];
            Array.Copy(inner, 12, record, 0, 48);
            uint syntheticId = BitConverter.ToUInt32(inner, 12) + 900000;
            Put(record, 0, BitConverter.GetBytes(syntheticId));
            record[7] |= 2; // collidesWithPlayer
            Put(record, 28, BitConverter.GetBytes(0.5f));
            Put(record, 32, BitConverter.GetBytes((int)CoreDamageTypes.None));
            // emulate the host projectile's motion in the synthetic snapshots:
            // the client dead-reckons from each packet's position, so a constant
            // position would pin the replica near the launch point forever.
            Vector2 shotPosition = player.specRigidbody.GetUnitCenter(ColliderType.HitBox) - Vector2.right * 2f;
            uint flySequence = 900000;
            float until = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < until && player.healthHaver.GetCurrentHealth() == hp)
            {
                shotPosition += Vector2.right * 8f * Time.unscaledDeltaTime;
                Put(record, 12, BitConverter.GetBytes(shotPosition.x));
                Put(record, 16, BitConverter.GetBytes(shotPosition.y));
                Put(record, 20, BitConverter.GetBytes(8f));
                Put(record, 24, BitConverter.GetBytes(0f));
                object enemyState = States().Contains(64000) ? States()[64000] : null;
                if (enemyState != null)
                    SetField(enemyState, "lastPacket", Time.unscaledTime); // keep the owner dummy alive
                byte[] packet = new byte[60];
                Array.Copy(BitConverter.GetBytes(0x4D475445u), 0, packet, 0, 4);
                packet[4] = 0x30;
                packet[6] = 1;
                Array.Copy(BitConverter.GetBytes(++flySequence), 0, packet, 8, 4);
                Array.Copy(record, 0, packet, 12, 48);
                Receive(packet);
                yield return null;
            }
            Check(Math.Abs(player.healthHaver.GetCurrentHealth() - (hp - 0.5f)) < 0.001f,
                "replica flight hits the native player hitbox and removes exactly half a heart (before="
                + hp + ", after=" + player.healthHaver.GetCurrentHealth() + ", armor=" + player.healthHaver.Armor
                + ", protected=" + player.healthHaver.PreventAllDamage + ", vulnerable=" + player.healthHaver.IsVulnerable + ")");
        }
        MethodInfo clear = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetMethod("ClearProjectileState", Hidden);
        if (clear != null) clear.Invoke(mod, null);
        if (original != null) UnityEngine.Object.Destroy(original.gameObject);
        foreach (KeyValuePair<FieldInfo, object> entry in saved) entry.Key.SetValue(mod, entry.Value);
        Invoke("ClearEnemies");
        connections.Clear();
        foreach (DictionaryEntry entry in savedConnections) connections.Add(entry.Key, entry.Value);
        player.healthHaver.ForceSetCurrentHealth(hp);
        player.healthHaver.Armor = armor;
        SetField(mod, "godModeOverride", godMode);
        Invoke("TickGodMode", 1f);
        RestoreFlightObstructions();
        transport.Close();
        observer.Close();
    }

    private void TestProjectileRecordValidation(byte[] captured, IDictionary replicas)
    {
        byte[] packet = Unwrap(captured);
        uint id = BitConverter.ToUInt32(packet, 12);
        object state = replicas[id];
        if (state == null) { Check(false, "projectile record exists for validation"); return; }
        Vector3 position = (Vector3)state.GetType().GetField("position").GetValue(state);
        uint sequence = BitConverter.ToUInt32(packet, 8);
        byte[] invalid = (byte[])packet.Clone();
        Put(invalid, 8, BitConverter.GetBytes(sequence + 50));
        Put(invalid, 24, BitConverter.GetBytes(float.NaN));
        Receive(invalid);
        object afterInvalid = replicas[id];
        Check((Vector3)afterInvalid.GetType().GetField("position").GetValue(afterInvalid) == position
            && (uint)afterInvalid.GetType().GetField("sequence").GetValue(afterInvalid) == sequence,
            "a malformed newer projectile snapshot cannot mutate an existing live replica");

        byte[] changed = (byte[])packet.Clone();
        Put(changed, 8, BitConverter.GetBytes(sequence + 60));
        Put(changed, 32, BitConverter.GetBytes(0f));
        Put(changed, 36, BitConverter.GetBytes(4f));
        Receive(changed);
        object turned = replicas[id];
        Check((Vector2)turned.GetType().GetField("velocity").GetValue(turned) == new Vector2(0f, 4f),
            "a live projectile accepts a host direction and speed change");
        Receive(packet);
        Check((uint)replicas[id].GetType().GetField("sequence").GetValue(replicas[id]) == sequence + 60,
            "a late projectile snapshot cannot undo a newer direction change");
        Put(packet, 8, BitConverter.GetBytes(sequence + 70));
        Receive(packet);
        byte[] removal = Packet(0x31, 12);
        removal[6] = 1;
        uint removedId = id + 10000;
        Put(removal, 8, BitConverter.GetBytes(removedId));
        Receive(removal);
        byte[] late = (byte[])packet.Clone();
        Put(late, 12, BitConverter.GetBytes(removedId));
        Receive(late);
        Check(!replicas.Contains(removedId) && !((IDictionary)GetModField("pendingProjectiles")).Contains(removedId),
            "projectile removal before its first snapshot prevents late resurrection");
    }
}
