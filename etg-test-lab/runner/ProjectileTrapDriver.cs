using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class EtgLabDriver
{
    IEnumerator ObserveProjectileTraps(EtgMultiplayerPlugin mod, PlayerController player)
    {
        sweepDeadline = SynNow + 45;
        while (player.IsInputOverridden || player.IsFalling || player.CurrentRoom != GameManager.Instance.Dungeon.data.Entrance)
        {
            CheckSyn(SynNow < sweepDeadline, "Waiting for entrance");
            yield return null;
        }
        bool host = role == "host";
        if (host) OwnFile("trap-origin", SSPosition(player.CenterPosition));
        foreach (object tick in RegressionBarrier("trap-ready")) yield return null;
        var room = player.CurrentRoom;
        var origin = SSParsePosition(PickupRead("trap-origin")).ToIntVector2(VectorConversions.Floor) - room.area.basePosition;
        var state = StateOwner(mod, "projectilesState");
        var network = (IDictionary)Member(state, host ? "hostProjectiles" : "remoteProjectiles");
        var roots = new List<GameObject>();
        var traps = new List<ProjectileTrapController>();
        var seen = new HashSet<uint>();
        var mapped = new Dictionary<Projectile, uint>();
        var previous = new HashSet<Projectile>();
        var local = new HashSet<Projectile>();
        var overlaps = new HashSet<int>();
        long shots = (long)Member(state, "hostTrapModuleShots");
        long replicas = (long)Member(state, "clientTrapModuleReplicas");
        long suppressed = (long)Member(state, "clientTrapSuppressed");
        try
        {
            var bundle = ResourceManager.LoadAssetBundle("shared_auto_002");
            var path = bundle.GetAllAssetNames().First(name => name.EndsWith("forge_face_shootseast.prefab", StringComparison.OrdinalIgnoreCase));
            var prefab = bundle.LoadAsset<GameObject>(path).GetComponent<DungeonPlaceableBehaviour>();
            foreach (int lane in new[] { -3, 2 })
            {
                var root = prefab.InstantiateObject(room, origin + new IntVector2(-5, lane), false);
                roots.Add(root);
                var trap = root.GetComponentInChildren<ProjectileTrapController>(true);
                traps.Add(trap);
                CheckSyn(trap.triggerMethod == BasicTrapController.TriggerMethod.Timer, "Need a native timed trap");
                EmitEvent("trap_ready", "{\"asset\":" + Quote(path) + ",\"muzzle\":" + Quote(SSPosition(trap.shootPoint.position))
                    + ",\"delay\":" + PickupNum(trap.triggerTimerDelay) + ",\"offset\":" + PickupNum(trap.triggerTimerOffset) + "}");
            }
            float elapsed = 0;
            while (true)
            {
                CheckSyn(SynNow < sweepDeadline, "Trap sample timeout");
                if (elapsed >= 13f) foreach (object tick in RegressionBarrier("trap-drained")) yield return null;
                mapped.Clear();
                foreach (DictionaryEntry pair in network)
                {
                    var shot = (Projectile)Member(pair.Value, "projectile");
                    if (shot == null || (int)Member(pair.Value, "owner") != 65535 || (byte)Member(pair.Value, "kind") != 0) continue;
                    if (!shot.gameObject.activeInHierarchy || shot.sprite == null || !shot.sprite.renderer.enabled) continue;
                    mapped.Add(shot, (uint)pair.Key);
                    if (!seen.Add((uint)pair.Key)) continue;
                    EmitEvent("trap_shot", "{\"id\":" + pair.Key + ",\"template\":" + Member(pair.Value, "template")
                        + ",\"module\":" + Member(pair.Value, "module") + ",\"variant\":" + Member(pair.Value, "variant")
                        + ",\"native\":" + SynBool(traps.Contains(shot.TrapOwner)) + ",\"position\":" + Quote(SSPosition(shot.sprite.WorldCenter))
                        + ",\"elapsed\":" + PickupNum(elapsed) + "}");
                }
                local.Clear();
                foreach (var shot in StaticReferenceManager.AllProjectiles)
                {
                    if (shot == null || mapped.ContainsKey(shot) || !traps.Contains(shot.TrapOwner) || !shot.gameObject.activeInHierarchy
                        || shot.sprite == null || !shot.sprite.renderer.enabled || shot.specRigidbody == null || !shot.specRigidbody.enabled) continue;
                    local.Add(shot);
                    int instance = shot.GetInstanceID();
                    if (!previous.Contains(shot))
                    {
                        EmitEvent("trap_extra", "{\"instance\":" + instance + ",\"playerCollision\":" + SynBool(shot.collidesWithPlayer) + "}");
                        continue;
                    }
                    if (overlaps.Contains(instance)) continue;
                    foreach (var replica in mapped)
                    {
                        if (Mathf.Abs(replica.Key.sprite.WorldCenter.y - shot.sprite.WorldCenter.y) > .01f) continue;
                        overlaps.Add(instance);
                        EmitEvent("trap_overlap", "{\"instance\":" + instance + ",\"id\":" + replica.Value
                            + ",\"local\":" + Quote(SSPosition(shot.sprite.WorldCenter))
                            + ",\"replica\":" + Quote(SSPosition(replica.Key.sprite.WorldCenter)) + "}");
                        break;
                    }
                }
                previous.Clear();
                previous.UnionWith(local);
                if (elapsed >= 13f) break;
                yield return null;
                elapsed += BraveTime.DeltaTime;
                if (elapsed >= 9f && traps[0].enabled) foreach (var trap in traps) trap.enabled = false;
            }
            EmitEvent("trap_end", "{\"hostShots\":" + ((long)Member(state, "hostTrapModuleShots") - shots)
                + ",\"replicas\":" + ((long)Member(state, "clientTrapModuleReplicas") - replicas)
                + ",\"suppressed\":" + ((long)Member(state, "clientTrapSuppressed") - suppressed)
                + ",\"remaining\":" + (mapped.Count + local.Count) + "}");
        }
        finally
        {
            foreach (var root in roots) if (root != null) UnityEngine.Object.Destroy(root);
        }
    }
}
