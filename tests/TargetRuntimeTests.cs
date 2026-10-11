using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using UnityEngine;

public sealed partial class RuntimeSmokeTests
{
    private void TestRemoteEnemyTargets()
    {
        Dictionary<FieldInfo, object> saved = SaveCombatContext();
        IDictionary connections = (IDictionary)GetModField("peers");
        IDictionary players = (IDictionary)GetModField("remotePlayers");
        Hashtable oldConnections = new Hashtable(connections);
        Hashtable oldPlayers = new Hashtable(players);
        AIActor enemy = null;
        PlayerController local = GameManager.Instance.PrimaryPlayer;
        using (UdpClient transport = NewTestSocket())
        using (UdpClient sender = NewTestSocket())
        {
            try
            {
                Invoke("ClearEnemies");
                Invoke("ResetCombatSession");
                SetField(mod, "udp", transport);
                SetField(mod, "manualPeer", null);
                SetField(mod, "hosting", true);
                SetField(mod, "sessionStarted", true);
                SetField(mod, "sessionEpoch", (uint)556);
                SetField(mod, "hostFloorCounter", 1);
                SetField(mod, "mySlot", (byte)0);
                connections.Clear();
                players.Clear();
                AddAssignedConnection(connections, (IPEndPoint)sender.Client.LocalEndPoint, 1);
                Vector2 point = (Vector2)local.transform.position + Vector2.right * 4f;
                byte[] position = PlayerPacket(3, point.x, point.y);
                Put(position, 22, BitConverter.GetBytes((ushort)1));
                SendThroughModSocket(sender, position);
                SendThroughModSocket(sender, WorldEnvelope(VitalsReport(1, 3f, 0f, 0d), 556, 1));
                SetField(players[1], "velocity", new Vector2(0.5f, -0.25f));
                DisableFlightObstructions(local);
                enemy = AIActor.Spawn(EnemyDatabase.GetOrLoadByGuid(BulletKinGuid),
                    (Vector2)local.transform.position + Vector2.right * 2.8f, local.CurrentRoom,
                    false, AIActor.AwakenAnimationType.Default, false);
                enemy.enabled = false;
                enemy.behaviorSpeculator.enabled = false;
                enemy.aiShooter.enabled = false;
                enemy.bulletBank.enabled = false;
                enemy.State = AIActor.ActorState.Normal;
                enemy.IsGone = false;
                enemy.specRigidbody.Reinitialize();
                Invoke("TickRemoteTargets", 1f);
                IDictionary targets = (IDictionary)GetModField("remoteTargetBodies");
                SpeculativeRigidbody body = targets[1] as SpeculativeRigidbody;
                Check(body != null && body.GetComponent<PlayerController>() == null && body.healthHaver == null,
                    "remote target proxy cannot act as an extra native player or own local health");
                if (body == null) return;
                Check(enemy.HasLineOfSightToRigidbody(body), "native enemy line-of-sight can see the remote hitbox proxy");
                Check(enemy.TargetRigidbody == body, "enemy selects a closer live remote player through its native target API");
                Vector3 separated = enemy.transform.position;
                Vector2 sightOrigin = enemy.LosPoint != null ? enemy.LosPoint.transform.position.XY() : enemy.specRigidbody.UnitCenter;
                enemy.transform.position += (Vector3)(body.GetUnitCenter(ColliderType.HitBox) - sightOrigin);
                enemy.specRigidbody.Reinitialize();
                sightOrigin = enemy.LosPoint != null ? enemy.LosPoint.transform.position.XY() : enemy.specRigidbody.UnitCenter;
                Check((sightOrigin - body.GetUnitCenter(ColliderType.HitBox)).sqrMagnitude < 0.000001f,
                    "overlap regression has a genuinely zero-length native sight ray");
                Check(enemy.HasLineOfSightToRigidbody(body),
                    "an overlapping eligible remote hitbox remains visible to native targeting");
                Invoke("TickRemoteTargets", 1f);
                Check(enemy.TargetRigidbody == body,
                    "zero-length sight cannot discard a valid remote enemy target");
                ((IDictionary)GetModField("networkEnemyTargets")).Clear();
                enemy.OverrideTarget = null;
                enemy.IsGone = true;
                Invoke("TickRemoteTargets", 1f);
                Check(enemy.TargetRigidbody == body,
                    "an already gone enemy can first bind a remote hitbox at the same point");
                body.PrimaryPixelCollider.Enabled = false;
                Check(!enemy.HasLineOfSightToRigidbody(body), "overlap handling cannot see a disabled remote hitbox");
                body.PrimaryPixelCollider.Enabled = true;
                body.CollideWithOthers = false;
                Check(!enemy.HasLineOfSightToRigidbody(body), "overlap handling cannot revive a noncollidable target");
                body.CollideWithOthers = true;
                enemy.CanTargetPlayers = false;
                Check(!enemy.HasLineOfSightToRigidbody(body), "overlap handling respects the native player-target mask");
                enemy.CanTargetPlayers = true;
                sightOrigin = enemy.LosPoint != null ? enemy.LosPoint.transform.position.XY() : enemy.specRigidbody.UnitCenter;
                enemy.transform.position += (Vector3)(local.specRigidbody.GetUnitCenter(ColliderType.HitBox) - sightOrigin);
                enemy.specRigidbody.Reinitialize();
                Check(!enemy.HasLineOfSightToRigidbody(local.specRigidbody),
                    "ordinary local-player sight queries keep the unmodified native result");
                enemy.IsGone = false;
                enemy.transform.position = separated;
                enemy.specRigidbody.Reinitialize();
                Invoke("TickRemoteTargets", 1f);
                enemy.IsGone = true;
                Invoke("TickRemoteTargets", 1f);
                Check(enemy.TargetRigidbody == body,
                    "an enemy temporarily gone during teleport retains its valid remote target");
                ((IDictionary)GetModField("networkEnemyTargets")).Clear();
                enemy.OverrideTarget = null;
                Invoke("TickRemoteTargets", 1f);
                Check(enemy.TargetRigidbody == body,
                    "a remote target can first bind while an enemy is already temporarily gone");
                enemy.OverrideTarget = null;
                Invoke("UpdateNetworkEnemyTarget", enemy);
                Check(enemy.TargetRigidbody == body,
                    "the native teleport boundary restores a retained target without waiting for the selection timer");
                enemy.IsGone = false;
                Invoke("TickRemoteTargets", 1f);
                Check(enemy.TargetRigidbody == body, "the same remote target remains after the enemy reappears");
                Check(!body.PrimaryPixelCollider.CanCollideWith(local.specRigidbody.HitboxPixelCollider)
                    && (body.PrimaryPixelCollider.CollisionLayerIgnoreOverride &
                        CollisionMask.LayerToMask(CollisionLayer.Projectile)) != 0,
                    "target proxy cannot block or receive physical player/projectile collisions");
                enemy.bulletBank.FixedPlayerRigidbody = body;
                Check((enemy.bulletBank.PlayerPosition() - body.GetUnitCenter(ColliderType.HitBox)).sqrMagnitude < 0.001f,
                    "native bullet bank aims at remote position instead of its velocity");
                Check(enemy.bulletBank.PlayerVelocity() == new Vector2(0.5f, -0.25f),
                    "native bullet bank leads the observed remote velocity");
                enemy.bulletBank.FixedPlayerPosition = new Vector2(7f, 8f);
                Check(enemy.bulletBank.PlayerPosition() == new Vector2(7f, 8f),
                    "explicit bullet-script aim overrides keep their native meaning");
                enemy.bulletBank.FixedPlayerPosition = null;
                enemy.bulletBank.FixedPlayerRigidbody = null;
                TestRemoteViewport(enemy, body, sender, connections);
                enemy.OverrideTarget = local.specRigidbody;
                Invoke("TickRemoteTargets", 1f);
                Check(enemy.OverrideTarget == local.specRigidbody, "network targeting never replaces a native decoy override");
                enemy.OverrideTarget = body;
                enemy.CanTargetEnemies = true;
                Invoke("TickRemoteTargets", 1f);
                Check(enemy.OverrideTarget == null, "charmed enemy targeting releases the network-owned player target");
                enemy.CanTargetEnemies = false;
                Invoke("TickRemoteTargets", 1f);
                enemy.IsGone = true;
                SetField(players[1], "floor", (ushort)2);
                Invoke("TickRemoteTargets", 1f);
                Check(targets.Count == 0 && enemy.OverrideTarget == null,
                    "leaving the current floor immediately removes the remote target and stale aim override");
            }
            catch (Exception e) { Check(false, "remote target fixture: " + e); }
            finally
            {
                RestoreFlightObstructions();
                Invoke("ClearRemoteTargets");
                if (enemy != null) UnityEngine.Object.Destroy(enemy.gameObject);
                Invoke("ClearEnemies");
                Invoke("ResetCombatSession");
                foreach (KeyValuePair<FieldInfo, object> entry in saved) entry.Key.SetValue(mod, entry.Value);
                connections.Clear();
                foreach (DictionaryEntry entry in oldConnections) connections.Add(entry.Key, entry.Value);
                players.Clear();
                foreach (DictionaryEntry entry in oldPlayers) players.Add(entry.Key, entry.Value);
            }
        }
    }
}
