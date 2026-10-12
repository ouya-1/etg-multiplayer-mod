using System;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static void RunRetirementReviewTests()
        {
            Case("review-control-live-host-update", delegate {
                EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot();
                plugin.RegisterHostProjectile(p, 42, 0, 0, 0, 0);
                p.Update();
                Require(p.updates == 1 && p.specRigidbody.enabled
                    && plugin.hostProjectileIds.ContainsKey(p) && plugin.removedPackets.Count == 0,
                    "The live-host control did not enter the installed Update hook.");
            });
            Case("review-control-remove-packet-and-tables", delegate {
                EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot();
                plugin.RegisterHostProjectile(p, 42, 0, 0, 0, 0);
                uint id = plugin.hostProjectileIds[p];
                plugin.RemoveHostProjectile(id);
                Require(!plugin.hostProjectileIds.ContainsKey(p) && !plugin.hostProjectiles.ContainsKey(id)
                    && plugin.removedPackets.Count == 1 && plugin.removedPackets[0].Length == 12
                    && plugin.removedPackets[0][4] == MsgProjectileRemove
                    && BitConverter.ToUInt32(plugin.removedPackets[0], 8) == id,
                    "The actual removal member did not retire the old network id.");
            });
            Case("review-require-registered-host-stopped", delegate {
                EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot();
                plugin.RegisterHostProjectile(p, 42, 0, 0, 0, 0);
                plugin.RemoveHostProjectile(plugin.hostProjectileIds[p]);
                if (p.gameObject.activeInHierarchy && p.enabled) p.Update();
                Require(!p.gameObject.activeInHierarchy || (!p.specRigidbody.enabled && p.updates == 0),
                    "Network removal left the old native object active: updates=" + p.updates
                    + ", projectileEnabled=" + p.enabled + ", bodyEnabled=" + p.specRigidbody.enabled + ".");
            });
            Case("review-require-retired-endpoint-gate-stays-closed", delegate {
                EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot();
                Reflect(p, GameManager.Instance.PrimaryPlayer);
                HostProjectileReflection old = Applied(plugin, p);
                plugin.RemoveHostProjectile(old.id);
                Require(!old.endpoint.CanSimulate && plugin.hostProjectileReflections.Count == 0,
                    "The endpoint-retirement control did not run.");
                if (p.gameObject.activeInHierarchy && p.enabled) p.Update();
                Require(!NetworkProjectileUpdate(p) && p.updates == 0,
                    "Closed endpoint was forgotten by the native Update gate: allowed="
                    + NetworkProjectileUpdate(p) + ", updates=" + p.updates + ".");
            });
            Case("review-require-retired-object-cannot-register-again", delegate {
                EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot();
                plugin.RegisterHostProjectile(p, 42, 0, 0, 0, 0);
                uint oldId = plugin.hostProjectileIds[p];
                plugin.RemoveHostProjectile(oldId);
                // Explicit registration models the rescan output, not resource discovery or Unity pooling.
                plugin.RegisterHostProjectile(p, 42, 0, 0, 0, 0);
                uint newId;
                bool registered = plugin.hostProjectileIds.TryGetValue(p, out newId);
                Require(!registered && plugin.published.Count == 1,
                    "The same live enemy-owned object acquired another world id: old=" + oldId
                    + ", new=" + newId + ", births=" + plugin.published.Count + ".");
            });
            Case("review-require-client-execution-waits-for-grant", delegate {
                EtgMultiplayerPlugin a = Plugin(); a.hosting = false; a.IsClient = true; a.mySlot = 1;
                Projectile pa = Shot();
                a.remoteProjectileIds.Add(pa, 1);
                a.remoteProjectiles.Add(1, new NetworkProjectile { id = 1, projectile = pa });
                Reflect(pa, GameManager.Instance.PrimaryPlayer);
                EtgMultiplayerPlugin b = Plugin(); b.hosting = false; b.IsClient = true; b.mySlot = 2;
                Projectile pb = Shot();
                b.remoteProjectileIds.Add(pb, 1);
                b.remoteProjectiles.Add(1, new NetworkProjectile { id = 1, projectile = pb });
                Reflect(pb, GameManager.Instance.PrimaryPlayer);
                Require(a.hostProjectileReflections.Count == 0 && b.hostProjectileReflections.Count == 0,
                    "The no-grant control unexpectedly created host transactions.");
                Require(pa.calls == 0 && pb.calls == 0,
                    "Both client replicas entered the fixture reflection body before any grant: first="
                    + pa.calls + ", second=" + pb.calls + ".");
            });
        }
    }
}
